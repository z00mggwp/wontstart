using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WontStart
{
    public sealed class Finding
    {
        /// <summary>A short name for programs, such as "missing-dll".</summary>
        public string Key;
        public string Title, Why, Fix, Link;
        /// <summary>False for a remark that does not keep the program from starting.</summary>
        public bool Stops = true;
        /// <summary>Why only repeats the names in Files.</summary>
        public bool JustNames;
        public readonly List<string> Files = new List<string>();
    }

    /// <summary>Follows the steps of Windows when it starts a program, and stops where Windows would stop.</summary>
    public sealed class Diagnosis
    {
        public readonly string Path;
        public readonly List<Finding> Findings = new List<Finding>();
        public Pe Program;
        /// <summary>How many files were looked at.</summary>
        public int Looked;

        private readonly string _folder;
        private readonly string _system;
        private readonly int _machine;
        private readonly Dictionary<string, Pe> _known = new Dictionary<string, Pe>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _sideBySide = new List<string>();

        public bool Clean { get { return Findings.All(f => !f.Stops); } }

        public Diagnosis(string path)
        {
            Path = System.IO.Path.GetFullPath(path);
            _folder = System.IO.Path.GetDirectoryName(Path);
            Program = new Pe(Path);
            Looked = 1;
            if (Whole())
            {
                _machine = Program.Machine;
                // most programs of the .NET Framework run as 64-bit although the file says 32
                if (Program.Clr != null && _machine == Pe.X86 && !Program.ClrOnly32) _machine = Machine.Native;
                _system = Machine.SystemFolder(_machine);
                Framework();
                SideBySide();
                Dlls();
            }
            Remarks();
        }

        private Finding Add(string key, string title, string why, string fix, string link = null, bool stops = true)
        {
            var finding = new Finding { Key = key, Title = title, Why = why, Fix = fix, Link = link, Stops = stops };
            Findings.Add(finding);
            return finding;
        }

        private static string T(string en, string tr) { return Words.T(en, tr); }

        // ---- the file itself

        private bool Whole()
        {
            var again = T("Download it again. If it happens again, look whether the antivirus program holds it back.", "Yeniden indir. Yine olursa antivirüs programının engelleyip engellemediğine bak.");
            switch (Program.Kind)
            {
                case FileKind.Empty:
                    Add("empty", T("The file is empty", "Dosya boş"), T("The download was cut off, or an antivirus program emptied it.", "İndirme yarıda kalmış ya da antivirüs programı içini boşaltmış."), again);
                    return false;
                case FileKind.Damaged:
                    Add("damaged", T("The file is damaged", "Dosya bozuk"), T("It is shorter than it says itself. The download was probably cut off.", "Kendi yazdığından daha kısa. İndirme büyük olasılıkla yarıda kalmış."), again);
                    return false;
                case FileKind.NotAProgram:
                    var what = Program.LooksLike == "zip" ? T("It is a ZIP archive with the name of a program.", "Program adı taşıyan bir ZIP arşivi.")
                        : Program.LooksLike == "html" ? T("It is a web page with the name of a program. The site sent an error page instead of the file.", "Program adı taşıyan bir web sayfası. Site, dosya yerine hata sayfası göndermiş.")
                        : T("It does not begin like a program for Windows.", "Bir Windows programı gibi başlamıyor.");
                    Add("not-a-program", T("This is not a program", "Bu bir program değil"), what, Program.LooksLike == "zip" ? T("Rename it to .zip and unpack it.", "Adını .zip yapıp içinden çıkar.") : again);
                    return false;
                case FileKind.Dos:
                case FileKind.Windows16:
                    Add("too-old", T("This program is too old for this Windows", "Bu program bu Windows için çok eski"),
                        T("It was made for DOS or Windows 3. 64-bit Windows cannot run such programs.", "DOS ya da Windows 3 için yapılmış. 64 bit Windows böyle programları çalıştıramaz."),
                        T("Run it in DOSBox, or in a virtual machine with an old Windows.", "DOSBox'ta ya da eski Windows kurulu bir sanal makinede çalıştır."), "https://www.dosbox.com");
                    return false;
            }
            if (Program.IsDll)
            {
                Add("dll", T("This is a DLL, not a program", "Bu bir DLL, program değil"), T("Other programs use it. It cannot be started.", "Onu başka programlar kullanır. Başlatılamaz."),
                    T("Choose the .exe file instead.", "Onun yerine .exe dosyasını seç."));
                return false;
            }
            if (!Machine.Runs(Program.Machine))
            {
                Add("wrong-machine", T("This program is for another kind of processor", "Bu program başka bir işlemci türü için"),
                    string.Format(T("The program is for {0}, this Windows is {1}.", "Program {0} için, bu Windows ise {1}."), Pe.Name(Program.Machine), Pe.Name(Machine.Native)),
                    string.Format(T("Download the file for {0}.", "{0} için olan dosyayı indir."), Machine.Native == Pe.X86 ? "x86 (32-bit)" : Machine.Native == Pe.X64 ? "x64" : "ARM64"));
                return false;
            }
            if (Program.Subsystem == 1)
            {
                Add("driver", T("This is a driver or a part of Windows", "Bu bir sürücü ya da Windows'un bir parçası"), T("Windows loads it by itself. It cannot be started.", "Windows onu kendisi yükler. Başlatılamaz."), T("If it is a driver, use its setup program.", "Sürücüyse kurulum programını kullan."));
                return false;
            }
            if (Program.NeedsWindows > new Version(Machine.Version.Major, Machine.Version.Minor))
            {
                Add("newer-windows", T("This program needs a newer Windows", "Bu program daha yeni bir Windows istiyor"),
                    string.Format(T("It wants version {0}, this is {1}.", "{0} sürümünü istiyor, bu {1}."), Program.NeedsWindows, Machine.Version), T("Look for an older version of the program.", "Programın eski bir sürümünü ara."));
                return false;
            }
            return true;
        }

        // ---- .NET

        private void Framework()
        {
            if (Program.Clr != null)
            {
                var config = Path + ".config";
                bool four = !Program.Clr.StartsWith("v2.") || File.Exists(config) && Regex.IsMatch(File.ReadAllText(config), "supportedRuntime[^>]*version\\s*=\\s*\"v4");
                if (!four && !File.Exists(System.IO.Path.Combine(Machine.Windows, "Microsoft.NET", _machine == Pe.X64 ? "Framework64" : "Framework", "v2.0.50727", "mscorwks.dll")))
                    Add("net35", T(".NET Framework 3.5 is not switched on", ".NET Framework 3.5 açık değil"), T("The program was made for this older version. It is a part of Windows that is off at first.", "Program bu eski sürüm için yapılmış. Windows'un başta kapalı olan bir parçası."),
                        T("Search for \"Turn Windows features on or off\" in the Start menu and tick .NET Framework 3.5.", "Başlat'ta \"Windows özelliklerini aç veya kapat\" diye ara ve .NET Framework 3.5'i işaretle."), "https://learn.microsoft.com/dotnet/framework/install/dotnet-35-windows");
                return;
            }
            var basis = System.IO.Path.Combine(_folder, System.IO.Path.GetFileNameWithoutExtension(Path));
            if (!File.Exists(basis + ".runtimeconfig.json")) return;
            if (!File.Exists(basis + ".dll"))
                Add("incomplete", T("Files of this program are missing", "Bu programın dosyaları eksik"), string.Format(T("{0} has to be next to it.", "{0} yanında olmalı."), System.IO.Path.GetFileName(basis) + ".dll"),
                    T("Unpack the whole archive and start the program from there.", "Arşivin tamamını çıkar ve programı oradan başlat.")).Files.Add(System.IO.Path.GetFileName(basis) + ".dll");
            var json = File.ReadAllText(basis + ".runtimeconfig.json");
            var included = json.IndexOf("\"includedFrameworks\"", StringComparison.Ordinal);
            if (included >= 0) return;
            bool major = Regex.IsMatch(json, "\"rollForward\"\\s*:\\s*\"(Latest)?Major\"", RegexOptions.IgnoreCase);
            foreach (Match one in Regex.Matches(json, "\"name\"\\s*:\\s*\"(Microsoft\\.[A-Za-z.]+)\"\\s*,\\s*\"version\"\\s*:\\s*\"(\\d+\\.\\d+\\.\\d+)"))
            {
                var name = one.Groups[1].Value;
                var wanted = Version.Parse(one.Groups[2].Value);
                if (Machine.DotNet(name, _machine).Any(v => v >= wanted && (major || v.Major == wanted.Major))) continue;
                // the desktop runtime brings the basic one along
                if (name == "Microsoft.NETCore.App" && json.Contains("Microsoft.WindowsDesktop.App")) continue;
                var title = name == "Microsoft.WindowsDesktop.App" ? ".NET Desktop Runtime " : name == "Microsoft.AspNetCore.App" ? "ASP.NET Core Runtime " : ".NET Runtime ";
                var kind = _machine == Pe.X86 ? "x86" : _machine == Pe.Arm64 ? "Arm64" : "x64";
                Add("dotnet", string.Format(T("{0} is not installed", "{0} kurulu değil"), title + wanted.Major), string.Format(T("The program needs version {0} or a newer {1}.x.", "Program {0} sürümünü ya da daha yeni bir {1}.x istiyor."), wanted, wanted.Major),
                    string.Format(T("Install {0} for {1} from Microsoft.", "Microsoft'tan {1} için {0} kur."), title + wanted.Major, kind), "https://dotnet.microsoft.com/download/dotnet/" + wanted.Major + ".0");
            }
        }

        // ---- side by side assemblies, the way of Visual C++ 2005 and 2008

        private void SideBySide()
        {
            var text = Program.Manifest;
            if (text == null && File.Exists(Path + ".manifest")) text = File.ReadAllText(Path + ".manifest");
            if (text == null) return;
            foreach (Match part in Regex.Matches(Regex.Replace(text, "<!--.*?-->", "", RegexOptions.Singleline), "<([\\w]+:)?dependentAssembly.*?</([\\w]+:)?dependentAssembly", RegexOptions.Singleline))
            {
                var identity = Regex.Match(part.Value, "<([\\w]+:)?assemblyIdentity.*?>", RegexOptions.Singleline).Value;
                Func<string, string> get = name => Regex.Match(identity, "\\b" + name + "\\s*=\\s*[\"']([^\"']*)").Groups[1].Value;
                var assembly = get("name");
                var token = get("publicKeyToken").ToLowerInvariant();
                if (assembly.Length == 0) continue;
                var folders = Assemblies(assembly, token);
                if (folders.Count > 0) { _sideBySide.AddRange(folders); continue; }
                var near = new[] { assembly + ".manifest", assembly + ".dll", System.IO.Path.Combine(assembly, assembly + ".manifest"), System.IO.Path.Combine(assembly, assembly + ".dll") };
                var there = near.Select(n => System.IO.Path.Combine(_folder, n)).FirstOrDefault(File.Exists);
                if (there != null) { _sideBySide.Add(System.IO.Path.GetDirectoryName(there)); continue; }
                var year = assembly.StartsWith("Microsoft.VC80.") ? 2005 : assembly.StartsWith("Microsoft.VC90.") ? 2008 : 0;
                if (year != 0 && Regex.IsMatch(assembly, "Debug"))
                    Debug(assembly);
                else if (year != 0) Package(year, assembly);
                else
                    Add("side-by-side", string.Format(T("{0} is missing", "{0} eksik"), assembly), T("Windows calls this a wrong \"side-by-side configuration\".", "Windows buna yanlış \"yan yana yapılandırma\" diyor."),
                        T("Install the program again, with its own setup.", "Programı kendi kurulumuyla yeniden kur.")).Files.Add(assembly);
            }
        }

        private static string[] _winSxS;

        private List<string> Assemblies(string name, string token)
        {
            var all = System.IO.Path.Combine(Machine.Windows, "WinSxS");
            if (_winSxS == null)
            {
                try { _winSxS = Directory.GetDirectories(all, "*microsoft.*").Select(System.IO.Path.GetFileName).ToArray(); }
                catch (UnauthorizedAccessException) { _winSxS = new string[0]; }
            }
            var arch = _machine == Pe.X86 ? "x86_" : _machine == Pe.X64 ? "amd64_" : "arm64_";
            var start = arch + name.ToLowerInvariant() + "_" + token + "_";
            return _winSxS.Where(f => f.StartsWith(start, StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f).Select(f => System.IO.Path.Combine(all, f)).ToList();
        }

        // ---- DLLs

        private sealed class Step { public Pe File; public string Name; }

        private void Dlls()
        {
            var todo = new Queue<Step>();
            todo.Enqueue(new Step { File = Program, Name = System.IO.Path.GetFileName(Path) });
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (todo.Count > 0)
            {
                var step = todo.Dequeue();
                foreach (var import in step.File.Imports)
                {
                    // Windows starts .NET by itself, whatever is written here
                    if (step.File.Clr != null && import.Dll.Equals("mscoree.dll", StringComparison.OrdinalIgnoreCase)) continue;
                    if (import.Dll.EndsWith("_app.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Findings.All(f => f.Key != "store-app"))
                            Add("store-app", T("This belongs to an app from the Store", "Bu, Store'dan gelen bir uygulamaya ait"), T("Windows gives it the files it needs only when it is started as an app.", "Windows gereken dosyaları yalnızca uygulama olarak başlatılınca verir."),
                                T("Start it from the Start menu.", "Başlat menüsünden aç."));
                        continue;
                    }
                    var set = Machine.ApiSet(import.Dll);
                    if (set == true) continue;
                    bool wrong;
                    var pe = Find(import.Dll, out wrong);
                    if (pe == null)
                    {
                        if (wrong) Wrong(import.Dll, step.Name);
                        else if (set == false) OldWindows(import.Dll, step.Name);
                        else Missing(import.Dll, step.Name);
                        continue;
                    }
                    if (pe.Kind == FileKind.Damaged || pe.Kind == FileKind.Empty || pe.Kind == FileKind.NotAProgram)
                    {
                        if (Findings.All(f => f.Key != "damaged-dll" || !f.Files.Contains(import.Dll)))
                            Add("damaged-dll", string.Format(T("{0} is damaged", "{0} bozuk"), import.Dll), T("Windows cannot read this file.", "Windows bu dosyayı okuyamıyor."), T("Install the program again.", "Programı yeniden kur.")).Files.Add(import.Dll);
                        continue;
                    }
                    Functions(import, pe, step.Name);
                    bool windows = pe.Path.StartsWith(Machine.Windows + "\\", StringComparison.OrdinalIgnoreCase);
                    // Windows takes care of its own files
                    if (!windows && done.Add(pe.Path)) todo.Enqueue(new Step { File = pe, Name = import.Dll });
                }
            }
        }

        private IEnumerable<string> Folders()
        {
            foreach (var one in _sideBySide) yield return one;
            yield return _folder;
            yield return _system;
            yield return System.IO.Path.Combine(Machine.Windows, "System");
            yield return Machine.Windows;
            foreach (var one in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) if (one.Trim().Length > 0) yield return one.Trim().Trim('"');
        }

        /// <summary>32-bit programs that look into System32 are sent to SysWOW64.</summary>
        private string Redirect(string folder)
        {
            var system = Machine.SystemFolder(Machine.Native);
            if (_machine != Pe.X86 || !(folder + "\\").StartsWith(system + "\\", StringComparison.OrdinalIgnoreCase)) return folder;
            return _system + folder.Substring(system.Length);
        }

        /// <summary>Looks in the same places and the same order as Windows.</summary>
        private Pe Find(string dll, out bool wrong)
        {
            wrong = false;
            Pe pe;
            if (_known.TryGetValue(dll, out pe)) return pe;
            if (dll.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) return null;
            var name = System.IO.Path.HasExtension(dll) ? dll : dll + ".dll";
            foreach (var folder in Machine.IsKnownDll(name) ? new[] { _system } : Folders().Select(Redirect))
            {
                string path;
                try
                {
                    path = System.IO.Path.Combine(folder, name);
                    if (!File.Exists(path)) continue;
                    pe = new Pe(path);
                }
                catch (ArgumentException) { continue; }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                Looked++;
                // files without own code fit everywhere
                if (pe.Kind == FileKind.Program && pe.Machine != _machine && !(pe.Clr != null && !pe.ClrOnly32) && !(_machine == Pe.X64 && pe.Machine == Pe.Arm64) && !(_machine == Pe.Arm64 && pe.Machine == Pe.X64))
                {
                    // Windows does the same: it goes on to the next folder
                    wrong = true;
                    continue;
                }
                wrong = false;
                _known[dll] = pe;
                return pe;
            }
            return null;
        }

        private void Functions(Import import, Pe pe, string by)
        {
            var missing = import.Functions.Where(f => !pe.Exports(f)).Concat(import.Ordinals.Where(o => !pe.Exports(o)).Select(o => "#" + o)).ToList();
            if (missing.Count == 0) return;
            bool windows = pe.Path.StartsWith(_system + "\\", StringComparison.OrdinalIgnoreCase);
            int year = Packages.Year(import.Dll);
            var why = string.Format(T("{0} looks for {1} in it.", "{0} içinde {1} arıyor."), by, string.Join(", ", missing.Take(3)) + (missing.Count > 3 ? " ..." : ""));
            if (year != 0 && windows) { var package = Package(year, import.Dll); package.Why = why; package.JustNames = false; return; }
            Add("old-dll", string.Format(windows ? T("{0} of this Windows is too old", "Bu Windows'taki {0} çok eski") : T("{0} is the wrong version", "{0} yanlış sürüm"), import.Dll), why + (windows ? "" : " (" + System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(pe.Path)) + "\\" + import.Dll + ")"),
                windows ? T("Install the updates of Windows. If that does not help, the program needs a newer Windows.", "Windows güncellemelerini kur. Yetmezse program daha yeni bir Windows istiyor.")
                    : T("Install the program again in an empty folder, so that no old files are left.", "Eski dosya kalmaması için programı boş bir klasöre yeniden kur.")).Files.Add(import.Dll);
        }

        private void Wrong(string dll, string by)
        {
            var old = Findings.FirstOrDefault(f => f.Key == "wrong-dll");
            if (old == null)
                old = Add("wrong-dll", T("Files for 32-bit and 64-bit are mixed", "32 bit ve 64 bit dosyalar karışmış"), null,
                    T("Windows shows error 0xc000007b for this. Install the program again. Do not download single DLL files from the internet.", "Windows bunun için 0xc000007b hatası gösterir. Programı yeniden kur. İnternetten tek tek DLL indirme."));
            if (!old.Files.Contains(dll)) old.Files.Add(dll);
            old.Why = string.Format(T("The program is {0}, but not these files: {1}", "Program {0}, ama şu dosyalar değil: {1}"), Pe.Name(_machine), string.Join(", ", old.Files));
        }

        private void OldWindows(string dll, string by)
        {
            var old = Findings.FirstOrDefault(f => f.Key == "newer-windows");
            if (old == null)
                old = Add("newer-windows", T("This program needs a newer Windows", "Bu program daha yeni bir Windows istiyor"), null, T("Install the updates of Windows, or look for an older version of the program.", "Windows güncellemelerini kur ya da programın eski bir sürümünü ara."));
            if (!old.Files.Contains(dll)) old.Files.Add(dll);
            old.JustNames = true;
            old.Why = string.Format(T("This Windows does not have: {0}", "Bu Windows'ta bulunmayanlar: {0}"), string.Join(", ", old.Files));
        }

        private void Missing(string dll, string by)
        {
            if (Packages.IsDebug(dll)) { Debug(dll); return; }
            int year = Packages.Year(dll);
            if (year != 0) { Package(year, dll); return; }
            if (Packages.IsDirectX(dll))
            {
                Group("directx", T("The old DirectX files are missing", "Eski DirectX dosyaları eksik"), dll,
                    T("Install the \"DirectX End-User Runtimes (June 2010)\" from Microsoft. A new DirectX does not contain them.", "Microsoft'un \"DirectX End-User Runtimes (June 2010)\" paketini kur. Yeni DirectX bunları içermez."), "https://www.microsoft.com/download/details.aspx?id=8109");
                return;
            }
            if (Packages.IsMedia(dll))
            {
                Group("media", T("The media part of Windows is missing", "Windows'un medya parçası eksik"), dll,
                    T("Windows N: add the \"Media Feature Pack\" in Settings > System > Optional features. Windows Server: add the feature \"Media Foundation\".", "Windows N: Ayarlar > Sistem > İsteğe bağlı özellikler bölümünden \"Media Feature Pack\" ekle. Windows Server: \"Media Foundation\" özelliğini ekle."), null);
                return;
            }
            Group("missing-dll", T("Files of the program are missing", "Programın dosyaları eksik"), dll,
                T("Unpack the whole archive, or install the program again. Look whether the antivirus program took a file away. Do not download single DLL files from the internet.",
                  "Arşivin tamamını çıkar ya da programı yeniden kur. Antivirüs programının dosya silip silmediğine bak. İnternetten tek tek DLL indirme."), null);
        }

        private void Debug(string dll)
        {
            Group("debug", T("The maker published a test version", "Yapımcı bir deneme sürümü yayınlamış"), dll,
                T("These files exist only on computers of developers. Tell the maker to publish a \"Release\" build.", "Bu dosyalar yalnızca geliştiricilerin bilgisayarında bulunur. Yapımcıya \"Release\" sürümü yayınlamasını söyle."), null);
        }

        private Finding Package(int year, string file)
        {
            var kind = _machine == Pe.X86 ? "x86" : _machine == Pe.Arm64 ? "arm64" : "x64";
            var name = year == 2015 ? "Visual C++ 2015-2022" : "Visual C++ " + year;
            return Group("vc" + year, string.Format(T("{0} ({1}) is not installed", "{0} ({1}) kurulu değil"), name, kind), file,
                string.Format(T("Install the \"{0} Redistributable\" for {1} from Microsoft. The one for another kind does not help.", "Microsoft'un {1} için \"{0} Redistributable\" paketini kur. Başka türde olanı işe yaramaz."), name, kind),
                year == 2015 ? "https://aka.ms/vs/17/release/vc_redist." + kind + ".exe" : "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist");
        }

        private Finding Group(string key, string title, string file, string fix, string link)
        {
            var group = Findings.FirstOrDefault(f => f.Key == key) ?? Add(key, title, null, fix, link);
            if (!group.Files.Contains(file, StringComparer.OrdinalIgnoreCase)) group.Files.Add(file);
            group.JustNames = true;
            group.Why = string.Format(T("Not found: {0}", "Bulunamayan: {0}"), string.Join(", ", group.Files));
            return group;
        }

        // ---- not the reason, but good to know

        private void Remarks()
        {
            if (Clean)
            {
                var crash = Machine.LastCrash(Path);
                if (crash != null)
                {
                    var meaning = Words.Code(crash.Code);
                    Add("crash", string.Format(T("It started and crashed on {0:yyyy-MM-dd HH:mm}", "Başladı ve {0:dd.MM.yyyy HH:mm} tarihinde çöktü"), crash.When),
                        string.Format(T("Error 0x{0} in {1}.", "{1} içinde 0x{0} hatası."), crash.Code.Replace("0x", ""), crash.Module) + (meaning == null ? "" : " " + meaning),
                        T("Search for the name of the program together with this error.", "Programın adını bu hatayla birlikte ara."), null, false);
                }
            }
            if (Machine.FromInternet(Path))
                Add("from-internet", T("Windows may warn, because the file comes from the internet", "Dosya internetten geldiği için Windows uyarabilir"),
                    T("This is no error.", "Bu bir hata değil."), T("If you trust the source: right-click the file > Properties > Unblock.", "Kaynağa güveniyorsan: dosyaya sağ tık > Özellikler > Engellemeyi kaldır."), null, false);
        }
    }

    /// <summary>Which package of Microsoft brings a DLL.</summary>
    public static class Packages
    {
        public static int Year(string dll)
        {
            var name = dll.ToLowerInvariant();
            if (Regex.IsMatch(name, "^(vcruntime140(_1|_threads)?|msvcp140(_\\w+)?|concrt140|vccorlib140|vcomp140|vcamp140|mfc140u?|mfcm140u?)\\.dll$")) return 2015;
            var match = Regex.Match(name, "^(msvcr|msvcp|vcomp|mfc|mfcm|atl|vccorlib|vcamp)(80|90|100|110|120)u?\\.dll$");
            if (!match.Success) return 0;
            switch (match.Groups[2].Value) { case "80": return 2005; case "90": return 2008; case "100": return 2010; case "110": return 2012; default: return 2013; }
        }

        public static bool IsDebug(string dll)
        {
            return Regex.IsMatch(dll, "^((vcruntime140(_1)?|msvcp140(_\\w+)?|concrt140|mfc140u?|msvc[rp]\\d+|mfc\\d+u?|vcomp\\d+)d|ucrtbased)\\.dll$", RegexOptions.IgnoreCase);
        }

        public static bool IsDirectX(string dll)
        {
            return Regex.IsMatch(dll, "^(d3dx(9|10|11)_\\d+|d3dcompiler_(3\\d|4[0-3])|d3dcsx_4\\d|xinput1_[1-3]|xaudio2_[0-7]|xactengine\\d_\\d+|x3daudio1_\\d|xapofx1_\\d)\\.dll$", RegexOptions.IgnoreCase);
        }

        public static bool IsMedia(string dll)
        {
            return Regex.IsMatch(dll, "^(mf|mfplat|mfreadwrite|mfplay|mfcore|evr|wmvcore|wmasf)\\.dll$", RegexOptions.IgnoreCase);
        }
    }
}
