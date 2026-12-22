using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace WontStart
{
    public static class Program
    {
        public const string Version = "0.1.0";

        [STAThread]
        public static int Main(string[] args)
        {
#if WINDOW
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 4 && args[0] == "--picture")
            {
                Words.Turkish = args[3] == "tr";
                Window.Picture(args[1], args[2]);
                return 0;
            }
            Application.Run(new Window(args.FirstOrDefault(File.Exists)));
            return 0;
#else
            Console.OutputEncoding = new UTF8Encoding(false);
            var files = args.Where(a => !a.StartsWith("--")).ToList();
            foreach (var option in args.Where(a => a.StartsWith("--")))
            {
                if (option == "--en" || option == "--tr") Words.Turkish = option == "--tr";
                else if (option == "--version") { Console.WriteLine("wontstart " + Version); return 0; }
                else if (option != "--short") { files.Clear(); break; }
            }
            if (files.Count == 0)
            {
                Console.WriteLine("wontstart: tells why a program does not start, without starting it\n\n  wontstart-cli [--en|--tr] PROGRAM.exe ...\n\n  --short     one line per program\n  --version\n\nEnds with 0 when nothing is missing, 1 with a problem, 2 after a mistake in the command.");
                return 2;
            }
            int result = 0;
            foreach (var file in files)
            {
                try
                {
                    var d = new Diagnosis(file);
                    if (!d.Clean) result = Math.Max(result, 1);
                    if (args.Contains("--short")) Console.WriteLine((d.Clean ? "ok" : string.Join(",", d.Findings.Where(f => f.Stops).Select(f => f.Key + (f.Files.Count > 0 ? "(" + string.Join(" ", f.Files) + ")" : "")))) + "\t" + file);
                    else Console.Write(Words.Report(d));
                }
                catch (Exception e)
                {
                    if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)) throw;
                    Console.Error.WriteLine("wontstart: " + file + ": " + e.Message);
                    result = 2;
                }
            }
            return result;
#endif
        }
    }
}
