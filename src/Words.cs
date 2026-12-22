using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace WontStart
{
    public static class Words
    {
        public static bool Turkish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";

        public static string T(string en, string tr) { return Turkish ? tr : en; }

        /// <summary>What an error number of Windows means.</summary>
        public static string Code(string code)
        {
            switch ((code ?? "").Replace("0x", "").ToLowerInvariant())
            {
                case "c0000005": return T("The program used memory that is not its own. This is a mistake in the program or in one of its add-ons.", "Program kendine ait olmayan belleği kullandı. Bu, programdaki ya da bir eklentisindeki bir hatadır.");
                case "c000001d": return T("The processor does not know a command. The program is made for a newer processor.", "İşlemci bir komutu tanımıyor. Program daha yeni bir işlemci için yapılmış.");
                case "c0000409": return T("The program ended itself after it noticed a mistake.", "Program bir hata fark edip kendini kapattı.");
                case "c0000374": return T("The memory of the program was damaged.", "Programın belleği bozuldu.");
                case "e0434352": return T("A .NET program did not handle an error.", "Bir .NET programı bir hatayı karşılayamadı.");
                case "80000003": return T("The program ended itself on purpose.", "Program kendini bilerek kapattı.");
                default: return null;
            }
        }

        public static string Report(Diagnosis d)
        {
            var text = new StringBuilder();
            // no folders: people paste this into forums, and the path often has their name in it
            text.AppendLine(System.IO.Path.GetFileName(d.Path));
            if (d.Program.Machine != 0) text.AppendLine(Pe.Name(d.Program.Machine) + (d.Program.Clr != null ? ", .NET Framework" : ""));
            text.AppendLine();
            if (d.Clean) text.AppendLine(Good(d)).AppendLine();
            foreach (var f in d.Findings.OrderBy(f => !f.Stops))
            {
                text.AppendLine((f.Stops ? "x " : "i ") + f.Title);
                foreach (var line in new[] { f.Why, f.Fix, f.Link }) if (!string.IsNullOrEmpty(line)) text.AppendLine("  " + line);
                text.AppendLine();
            }
            return text.ToString();
        }

        public static string Good(Diagnosis d)
        {
            return string.Format(T("Nothing is missing. {0} files were looked at.", "Eksik bir şey yok. {0} dosyaya bakıldı."), d.Looked) + " "
                + T("If it still does not start, the reason is inside the program, or an antivirus program stops it.", "Yine de açılmıyorsa neden programın içinde ya da bir antivirüs programı onu durduruyor.");
        }
    }
}
