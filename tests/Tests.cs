using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using WontStart;

/// <summary>
/// Makes small programs that are broken in one way each, lets Windows start them,
/// and compares what Windows says with what wontstart said before.
/// </summary>
public static class Tests
{
    [DllImport("kernel32.dll")]
    private static extern uint SetErrorMode(uint mode);

    private const uint NotFound = 0xC0000135, NoFunction = 0xC0000139, NoOrdinal = 0xC0000138, BadImage = 0xC000007B, NotAnImage = 0xC000012F, NoStart = 1, SideBySide = 2;
    private static int _count, _failed;

    private static void Same(object wanted, object got, string what)
    {
        _count++;
        if (Equals(wanted, got)) return;
        _failed++;
        Console.WriteLine("FAILED " + what + "\n  wanted " + wanted + "\n  got    " + got);
    }

    // ---- a very small linker

    private static byte[] Make(int machine, string[] imports, string[] exports = null, string manifest = null)
    {
        bool wide = machine != Pe.X86;
        const int va = 0x1000, raw = 0x200;
        var body = new MemoryStream();
        var w = new BinaryWriter(body);
        Func<int> here = () => { while (body.Position % 8 != 0) w.Write((byte)0); return va + (int)body.Position; };
        Action<int, uint> patch = (at, value) => { long p = body.Position; body.Position = at - va; w.Write(value); body.Position = p; };
        w.Write(new byte[] { 0x31, 0xC0, 0xC3 }); // xor eax, eax; ret
        int importAt = 0, importSize = 0, exportAt = 0, exportSize = 0, resourceAt = 0, resourceSize = 0;
        if (imports.Length > 0)
        {
            var dlls = imports.Select(i => i.Split('!')).GroupBy(i => i[0]).ToList();
            importAt = here();
            importSize = (dlls.Count + 1) * 20;
            w.Write(new byte[importSize]);
            for (int d = 0; d < dlls.Count; d++)
            {
                var names = new List<ulong>();
                foreach (var function in dlls[d].Select(i => i[1]))
                {
                    if (function[0] == '#') { names.Add((wide ? 1UL << 63 : 1UL << 31) | ulong.Parse(function.Substring(1))); continue; }
                    names.Add((ulong)here());
                    w.Write((ushort)0);
                    w.Write(Encoding.ASCII.GetBytes(function + "\0"));
                }
                names.Add(0);
                var tables = new int[2];
                for (int t = 0; t < 2; t++)
                {
                    tables[t] = here();
                    foreach (var n in names) { if (wide) w.Write(n); else w.Write((uint)n); }
                }
                int name = here();
                w.Write(Encoding.ASCII.GetBytes(dlls[d].Key + "\0"));
                patch(importAt + d * 20, (uint)tables[0]);
                patch(importAt + d * 20 + 12, (uint)name);
                patch(importAt + d * 20 + 16, (uint)tables[1]);
            }
        }
        if (exports != null)
        {
            var sorted = exports.OrderBy(e => e, StringComparer.Ordinal).ToArray();
            exportAt = here();
            w.Write(new byte[40]);
            int functions = here(); foreach (var e in sorted) w.Write((uint)va);
            int names = here(); w.Write(new byte[4 * sorted.Length]);
            int ordinals = here(); for (int i = 0; i < sorted.Length; i++) w.Write((ushort)i);
            for (int i = 0; i < sorted.Length; i++) { patch(names + 4 * i, (uint)here()); w.Write(Encoding.ASCII.GetBytes(sorted[i] + "\0")); }
            int own = here(); w.Write(Encoding.ASCII.GetBytes("own.dll\0"));
            uint n = (uint)sorted.Length;
            var fields = new uint[] { (uint)own, 1, n, n, (uint)functions, (uint)names, (uint)ordinals };
            for (int i = 0; i < fields.Length; i++) patch(exportAt + 12 + 4 * i, fields[i]);
            exportSize = va + (int)body.Position - exportAt;
        }
        if (manifest != null)
        {
            var text = Encoding.UTF8.GetBytes(manifest);
            resourceAt = here();
            for (int level = 0; level < 3; level++)
            {
                w.Write(new byte[14]); w.Write((ushort)1);
                w.Write((uint)new[] { 24, 1, 1033 }[level]);
                w.Write(level < 2 ? 0x80000000u + (uint)(24 * (level + 1)) : 72u);
            }
            w.Write((uint)(resourceAt + 88)); w.Write((uint)text.Length); w.Write(0UL);
            w.Write(text);
            resourceSize = va + (int)body.Position - resourceAt;
        }
        while (body.Position % 0x200 != 0) w.Write((byte)0);
        int size = (int)body.Position;

        var file = new MemoryStream();
        w = new BinaryWriter(file);
        w.Write((ushort)0x5a4d); w.Write(new byte[58]); w.Write(64);
        w.Write(0x4550); w.Write((ushort)machine); w.Write((ushort)1); w.Write(new byte[12]);
        w.Write((ushort)(wide ? 240 : 224)); w.Write((ushort)((exports != null ? 0x2000 : 0) | 0x3 | (wide ? 0x20 : 0x100)));
        w.Write((ushort)(wide ? 0x20b : 0x10b)); w.Write((ushort)14); w.Write(size); w.Write(0); w.Write(0);
        w.Write(exports != null ? 0 : va); w.Write(va);
        ulong at0 = exports != null ? (wide ? 0x180000000UL : 0x10000000UL) + (ulong)(_bases++ * 0x100000) : wide ? 0x140000000UL : 0x400000UL;
        if (wide) w.Write(at0); else { w.Write(va); w.Write((uint)at0); }
        w.Write(0x1000); w.Write(0x200); w.Write((ushort)6); w.Write((ushort)0); w.Write(0); w.Write((ushort)6); w.Write((ushort)0); w.Write(0);
        w.Write(va + ((size + 0xfff) & ~0xfff)); w.Write(raw); w.Write(0); w.Write((ushort)3); w.Write((ushort)0x100);
        foreach (var n in new[] { 0x100000, 0x1000, 0x100000, 0x1000 }) { if (wide) w.Write((ulong)n); else w.Write(n); }
        w.Write(0); w.Write(16);
        var directories = new int[32];
        directories[0] = exportAt; directories[1] = exportSize; directories[2] = importAt; directories[3] = importSize; directories[4] = resourceAt; directories[5] = resourceSize;
        foreach (var d in directories) w.Write(d);
        w.Write(Encoding.ASCII.GetBytes(".text\0\0\0")); w.Write(size); w.Write(va); w.Write(size); w.Write(raw); w.Write(new byte[12]); w.Write(0xE0000060);
        w.Write(new byte[raw - file.Position]);
        w.Write(body.ToArray());
        return file.ToArray();
    }

    private static int _bases;

    // ---- starting

    private static uint Start(string path)
    {
        try
        {
            using (var p = Process.Start(new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() }))
            {
                if (!p.WaitForExit(60000)) { p.Kill(); Console.WriteLine("no answer from " + path + " in 60 s, is the computer busy?"); return 99; }
                return (uint)p.ExitCode;
            }
        }
        catch (System.ComponentModel.Win32Exception e) { return e.NativeErrorCode == 14001 ? SideBySide : NoStart; }
    }

    private static string _root;

    private static void Case(string name, uint windows, string keys, params object[] files)
    {
        foreach (var machine in new[] { Pe.X64, Pe.X86 })
        {
            int other = machine == Pe.X64 ? Pe.X86 : Pe.X64;
            var folder = Path.Combine(_root, name.Replace(' ', '-') + "-" + Pe.Name(machine));
            Directory.CreateDirectory(folder);
            for (int i = 0; i < files.Length; i += 2)
                File.WriteAllBytes(Path.Combine(folder, (string)files[i]), ((Func<int, int, byte[]>)files[i + 1])(machine, other));
            var program = Path.Combine(folder, "app.exe");
            var said = new Diagnosis(program);
            var title = name + ", " + Pe.Name(machine);
            Same(keys, string.Join(" ", said.Findings.Where(f => f.Stops).Select(f => f.Key + (f.Files.Count > 0 ? ":" + string.Join("+", f.Files) : ""))), title);
            Same("0x" + windows.ToString("x"), "0x" + Start(program).ToString("x"), title + ", what Windows says");
            foreach (var turkish in new[] { false, true })
            {
                Words.Turkish = turkish;
                Same(true, Words.Report(new Diagnosis(program)).Length > 40, title + ", report");
            }
            Words.Turkish = false;
        }
    }

    private static Func<int, int, byte[]> Exe(params string[] imports) { return (m, o) => Make(m, imports); }
    private static Func<int, int, byte[]> Dll(string[] imports, params string[] exports) { return (m, o) => Make(m, imports, exports); }
    private static Func<int, int, byte[]> Other(params string[] exports) { return (m, o) => Make(o, new string[0], exports); }

    private static string Manifest(string assembly, string token)
    {
        return "<assembly xmlns='urn:schemas-microsoft-com:asm.v1' manifestVersion='1.0'><dependency><dependentAssembly><assemblyIdentity type='win32' name='" + assembly
            + "' version='6.0.0.0' processorArchitecture='*' publicKeyToken='" + token + "' language='*'/></dependentAssembly></dependency></assembly>";
    }

    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--example")
        {
            // the broken program in the picture of the README
            File.WriteAllBytes(args[1], Make(Pe.X86, new[] { "kernel32.dll!ExitProcess", "d3dx9_43.dll!D3DXCreateFontW", "msvcr90.dll!malloc", "physics.dll!Simulate" }));
            return 0;
        }
        // no message boxes, the programs started from here inherit it
        SetErrorMode(0x8007);
        Words.Turkish = false;
        _root = Path.Combine(Path.GetTempPath(), "wontstart-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var path = Environment.GetEnvironmentVariable("PATH");
        try
        {
            var none = new string[0];
            Case("fine", 0, "", "app.exe", Exe("kernel32.dll!ExitProcess", "own.dll!One", "own.dll!#2", "api-ms-win-core-file-l1-1-0.dll!CreateFileW"), "own.dll", Dll(new[] { "user32.dll!MessageBoxW" }, "One", "Two"));
            Case("missing", NotFound, "missing-dll:nope.dll", "app.exe", Exe("kernel32.dll!ExitProcess", "nope.dll!One"));
            Case("missing without extension", NotFound, "missing-dll:nope", "app.exe", Exe("nope!One"));
            Case("missing one step further", NotFound, "missing-dll:nope.dll", "app.exe", Exe("own.dll!One"), "own.dll", Dll(new[] { "nope.dll!Two" }, "One"));
            Case("circle", 0, "", "app.exe", Exe("a.dll!One"), "a.dll", Dll(new[] { "b.dll!Two" }, "One"), "b.dll", Dll(new[] { "a.dll!One" }, "Two"));
            Case("old dll", NoFunction, "old-dll:own.dll", "app.exe", Exe("own.dll!New"), "own.dll", Dll(none, "Old"));
            Case("old dll by number", NoOrdinal, "old-dll:own.dll", "app.exe", Exe("own.dll!#7"), "own.dll", Dll(none, "Old"));
            Case("old windows", NoFunction, "old-dll:kernel32.dll", "app.exe", Exe("kernel32.dll!FunctionOfTheYear2099"));
            Case("future windows", NotFound, "newer-windows:api-ms-win-core-future-l9-1-0.dll", "app.exe", Exe("api-ms-win-core-future-l9-1-0.dll!One"));
            Case("wrong kind", BadImage, "wrong-dll:own.dll", "app.exe", Exe("own.dll!One"), "own.dll", Other("One"));
            Case("wrong kind of a windows dll", 0, "", "app.exe", Exe("version.dll!GetFileVersionInfoW"), "version.dll", Other("GetFileVersionInfoW"));
            Case("damaged dll", NotAnImage, "damaged-dll:own.dll", "app.exe", Exe("own.dll!One"), "own.dll", (Func<int, int, byte[]>)((m, o) => Encoding.ASCII.GetBytes("<html>404</html>")));
            Case("known dll", 0, "", "app.exe", Exe("kernel32.dll!ExitProcess"), "kernel32.dll", Dll(none, "Nothing"));
            Case("debug", NotFound, "debug:msvcr110d.dll", "app.exe", Exe("msvcr110d.dll!memcpy"));
            Case("directx", NotFound, "directx:d3dx9_43.dll", "app.exe", Exe("d3dx9_43.dll!D3DXCreateFontW"));
            Case("visual c 2008", NotFound, "vc2008:msvcr90.dll", "app.exe", Exe("msvcr90.dll!malloc"));
            Case("empty", NoStart, "empty", "app.exe", (Func<int, int, byte[]>)((m, o) => none.Select(n => (byte)0).ToArray()));
            Case("half", NoStart, "damaged", "app.exe", (Func<int, int, byte[]>)((m, o) => Make(m, new[] { "kernel32.dll!ExitProcess" }).Take(700).ToArray()));
            Case("web page", NoStart, "not-a-program", "app.exe", (Func<int, int, byte[]>)((m, o) => Encoding.ASCII.GetBytes("<!DOCTYPE html><html></html>")));
            Case("a dll", NoStart, "dll", "app.exe", Dll(none, "One"));
            Case("side by side", SideBySide, "side-by-side:Example.Missing", "app.exe", (Func<int, int, byte[]>)((m, o) => Make(m, none, null, Manifest("Example.Missing", "0123456789abcdef"))));
            Case("common controls 6", 0, "", "app.exe", (Func<int, int, byte[]>)((m, o) => Make(m, new[] { "comctl32.dll!TaskDialogIndirect" }, null, Manifest("Microsoft.Windows.Common-Controls", "6595b64144ccf1df"))));
            Case("common controls 5", NoFunction, "old-dll:comctl32.dll", "app.exe", Exe("comctl32.dll!TaskDialogIndirect"));

            // the right file further back in the PATH
            var far = Path.Combine(_root, "far");
            Directory.CreateDirectory(far);
            File.WriteAllBytes(Path.Combine(far, "far64.dll"), Make(Pe.X64, none, new[] { "One" }));
            File.WriteAllBytes(Path.Combine(far, "far32.dll"), Make(Pe.X86, none, new[] { "One" }));
            Environment.SetEnvironmentVariable("PATH", far + ";" + path);
            Case("in the path", 0, "", "app.exe", (Func<int, int, byte[]>)((m, o) => Make(m, new[] { (m == Pe.X64 ? "far64" : "far32") + ".dll!One" })));

            Same(true, Packages.Year("MSVCP140_ATOMIC_WAIT.dll") == 2015 && Packages.Year("mfc100u.dll") == 2010 && Packages.Year("msvcrt.dll") == 0 && Packages.Year("msvcr71.dll") == 0, "packages");
            Same(true, Packages.IsDebug("ucrtbased.dll") && Packages.IsDebug("MSVCP140D.dll") && !Packages.IsDebug("msvcp140.dll") && !Packages.IsDebug("mfcd.dll"), "debug names");
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            Directory.Delete(_root, true);
        }
        Console.WriteLine(_count + " checks, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }
}
