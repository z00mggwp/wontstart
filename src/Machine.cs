using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace WontStart
{
    /// <summary>Everything that is asked from this Windows. Only reads.</summary>
    public static class Machine
    {
        [DllImport("kernelbase.dll", CharSet = CharSet.Ansi)]
        private static extern bool IsApiSetImplemented(string contract);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);

        [DllImport("ntdll.dll")]
        private static extern int RtlGetVersion(ref OsVersion version);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OsVersion
        {
            public int Size, Major, Minor, Build, Platform;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string ServicePack;
        }

        public static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        public static int Native
        {
            get
            {
                var name = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
                return name == "ARM64" ? Pe.Arm64 : name == "x86" ? Pe.X86 : Pe.X64;
            }
        }

        public static Version Version
        {
            get
            {
                var v = new OsVersion();
                v.Size = Marshal.SizeOf(v);
                RtlGetVersion(ref v);
                return new Version(v.Major, v.Minor, v.Build);
            }
        }

        public static bool Runs(int machine)
        {
            if (machine == Native || machine == Pe.X86) return true;
            // Windows 11 on ARM also runs programs for x64
            return Native == Pe.Arm64 && machine == Pe.X64 && Version.Build >= 22000;
        }

        /// <summary>The folder of the DLLs of Windows for programs of this kind.</summary>
        public static string SystemFolder(int machine)
        {
            return Path.Combine(Windows, machine == Pe.X86 && Native != Pe.X86 ? "SysWOW64" : "System32");
        }

        private static HashSet<string> _known;

        /// <summary>For these Windows takes its own file, even if there is another one next to the program.</summary>
        public static bool IsKnownDll(string dll)
        {
            if (_known == null)
            {
                _known = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ntdll.dll", "kernelbase.dll" };
                using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\KnownDLLs"))
                    if (key != null)
                        foreach (var name in key.GetValueNames()) _known.Add(key.GetValue(name) as string ?? "");
            }
            return _known.Contains(dll);
        }

        /// <summary>Names such as api-ms-win-core-file-l1-1-0 are no files, Windows answers for them itself.</summary>
        public static bool? ApiSet(string dll)
        {
            var name = dll.ToLowerInvariant();
            if (!name.StartsWith("api-") && !name.StartsWith("ext-")) return null;
            try { return IsApiSetImplemented(name.EndsWith(".dll") ? name.Substring(0, name.Length - 4) : name); }
            catch (EntryPointNotFoundException) { return true; }
            catch (DllNotFoundException) { return true; }
        }

        /// <summary>Did Windows note that this file comes from the internet?</summary>
        public static bool FromInternet(string path)
        {
            using (var handle = CreateFile(path + ":Zone.Identifier", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid) return false;
                try
                {
                    using (var reader = new StreamReader(new FileStream(handle, FileAccess.Read), Encoding.UTF8))
                    {
                        var text = reader.ReadToEnd();
                        return text.Contains("ZoneId=3") || text.Contains("ZoneId=4");
                    }
                }
                catch (IOException) { return false; }
            }
        }

        public static List<Version> DotNet(string framework, int machine)
        {
            var found = new List<Version>();
            var roots = new List<string> { Environment.GetEnvironmentVariable(machine == Pe.X86 && Native != Pe.X86 ? "DOTNET_ROOT(x86)" : "DOTNET_ROOT") };
            var programs = Environment.GetEnvironmentVariable(machine == Pe.X86 && Native != Pe.X86 ? "ProgramFiles(x86)" : "ProgramW6432") ?? Environment.GetEnvironmentVariable("ProgramFiles");
            if (programs != null) roots.Add(Path.Combine(programs, "dotnet"));
            if (programs != null && machine == Pe.X64 && Native == Pe.Arm64) roots.Add(Path.Combine(programs, "dotnet", "x64"));
            foreach (var root in roots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                var folder = Path.Combine(root, "shared", framework);
                if (!Directory.Exists(folder)) continue;
                foreach (var one in Directory.GetDirectories(folder))
                {
                    Version version;
                    if (Version.TryParse(Path.GetFileName(one).Split('-')[0], out version)) found.Add(version);
                }
            }
            return found;
        }

        public sealed class Crash { public DateTime When; public string Module; public string Code; }

        /// <summary>The last crash of a program with this file name that Windows wrote down.</summary>
        public static Crash LastCrash(string file)
        {
            try
            {
                var name = Path.GetFileName(file);
                if (name.IndexOf('\'') >= 0) return null;
                var query = new EventLogQuery("Application", PathType.LogName, "*[System[Provider[@Name='Application Error'] and EventID=1000] and EventData[Data='" + name + "']]") { ReverseDirection = true };
                using (var reader = new EventLogReader(query))
                using (var record = reader.ReadEvent())
                {
                    if (record == null || record.Properties.Count < 7) return null;
                    if (!string.Equals(record.Properties[0].Value as string, name, StringComparison.OrdinalIgnoreCase)) return null;
                    return new Crash { When = record.TimeCreated ?? DateTime.MinValue, Module = record.Properties[3].Value as string, Code = (record.Properties[6].Value as string ?? "").ToLowerInvariant() };
                }
            }
            catch (EventLogException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }
}
