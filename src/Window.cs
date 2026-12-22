#if WINDOW
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace WontStart
{
    /// <summary>
    /// First one big yellow place to drop a program on. Then the yellow makes room:
    /// on it stay the program and the steps of Windows, next to it what is wrong.
    /// </summary>
    public sealed class MainWindow : Window
    {
        private const double Side = 292;

        private readonly Grid _yellow = new Grid();
        private readonly Border _panel = new Border { HorizontalAlignment = HorizontalAlignment.Left };
        private readonly StackPanel _answers = new StackPanel { Margin = new Thickness(36, 52, 30, 36) };
        private readonly ScrollViewer _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(Side, 36, 0, 0), Visibility = Visibility.Hidden };
        private bool _aside;

        public MainWindow(string file)
        {
            Title = "wontstart";
            Width = 900;
            Height = 600;
            MinWidth = 680;
            MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            UseLayoutRounding = true;
            Resources = Ui.Style("#FFC72C");
            _panel.SetResourceReference(Border.BackgroundProperty, "Accent");
            _panel.Child = _yellow;
            _scroll.Content = _answers;
            _answers.Margin = new Thickness(36, 14, 24, 36);
            var all = new Grid();
            all.Children.Add(_scroll);
            all.Children.Add(_panel);
            Content = Ui.Frame(this, all, "CaptionInk");
            CaptionInk("Black");
            SizeChanged += (s, e) => { if (!_aside) { _panel.BeginAnimation(WidthProperty, null); _panel.Width = ActualWidth; } };
            AllowDrop = true;
            DragEnter += (s, e) => { if (Files(e) != null && !_aside) _yellow.Opacity = 0.72; };
            DragLeave += (s, e) => _yellow.Opacity = 1;
            DragOver += (s, e) => { e.Effects = Files(e) != null ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            Drop += (s, e) => { _yellow.Opacity = 1; if (Files(e) != null) Check(Files(e)[0]); };
            KeyDown += (s, e) => { if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control) Choose(); };
            Empty();
            if (file != null) Loaded += (s, e) => Check(file);
        }

        private void CaptionInk(string from) { Resources["CaptionInk"] = Resources[from]; }

        private static string[] Files(DragEventArgs e) { return e.Data.GetData(DataFormats.FileDrop) as string[]; }

        // ---- before

        private void Empty()
        {
            _yellow.Children.Clear();
            var place = new Grid { Margin = new Thickness(28, 48, 28, 28) };
            var border = new Rectangle { RadiusX = 14, RadiusY = 14, StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 5, 4 }, Opacity = 0.55 };
            border.SetResourceReference(Shape.StrokeProperty, "Black");
            place.Children.Add(border);
            var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(44, 0, 44, 0), MaxWidth = 600, HorizontalAlignment = HorizontalAlignment.Left };
            var headline = Ui.Headline(Words.T("Drop the program that won't start", "Açılmayan programı buraya bırak"), 54, "Black");
            headline.MaxWidth = 520;
            headline.HorizontalAlignment = HorizontalAlignment.Left;
            middle.Children.Add(headline);
            middle.Children.Add(Ui.Text(Words.T("You learn what is missing and where to get it. The program is only read, never started, and nothing leaves your computer.", "Neyin eksik olduğunu ve nereden alacağını öğrenirsin. Program yalnızca okunur, hiç başlatılmaz; bilgisayarından dışarı bir şey çıkmaz."), 15, "Black", null, new Thickness(0, 16, 0, 26)));
            var choose = Ui.Button(Words.T("Choose a program", "Program seç"), Ui.Folder, "OnColour", Choose);
            choose.HorizontalAlignment = HorizontalAlignment.Left;
            choose.FontSize = 15;
            choose.Padding = new Thickness(20, 12, 20, 12);
            middle.Children.Add(choose);
            place.Children.Add(middle);
            _yellow.Children.Add(place);
        }

        private void Choose()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Words.T("Programs", "Programlar") + "|*.exe;*.lnk|" + Words.T("All files", "Bütün dosyalar") + "|*.*" };
            if (dialog.ShowDialog(this) == true) Check(dialog.FileName);
        }

        private void Check(string file)
        {
            file = Target(file);
            Aside(file, null);
            _answers.Children.Clear();
            Task.Factory.StartNew(() => new Diagnosis(file)).ContinueWith(task =>
            {
                if (task.Exception == null) { Show(task.Result); return; }
                _answers.Children.Clear();
                _answers.Children.Add(Ui.Headline(Words.T("This file cannot be read", "Bu dosya okunamıyor"), 30, "Ink"));
                _answers.Children.Add(Ui.Text(task.Exception.InnerException.Message, 14, "Muted", null, new Thickness(0, 10, 0, 0)));
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>People have shortcuts on the desktop, not programs.</summary>
        private static string Target(string file)
        {
            if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return file;
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                string target = shell.CreateShortcut(file).TargetPath;
                return File.Exists(target) ? target : file;
            }
            catch (System.Runtime.InteropServices.COMException) { return file; }
        }

        // ---- after: the yellow side

        private void Aside(string file, Diagnosis d)
        {
            _yellow.Children.Clear();
            var side = new DockPanel { Width = Side, HorizontalAlignment = HorizontalAlignment.Left, LastChildFill = false };
            var top = new StackPanel { Margin = new Thickness(26, 48, 20, 0) };
            DockPanel.SetDock(top, Dock.Top);
            var icon = Ui.ProgramIcon(file);
            if (icon != null)
            {
                var image = new Image { Source = icon, Width = 40, Height = 40, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                top.Children.Add(image);
            }
            var name = Ui.Headline(Path.GetFileName(file), 24, "Black");
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.MaxHeight = 58;
            name.ToolTip = file;
            top.Children.Add(name);
            if (d != null && d.Program.Machine != 0) top.Children.Add(Ui.Text(Pe.Name(d.Program.Machine) + (d.Program.Clr != null ? ", .NET Framework" : ""), 13, "Black", null, new Thickness(0, 3, 0, 0)));
            var steps = new StackPanel { Margin = new Thickness(0, 28, 0, 0) };
            foreach (var step in Step.All(d)) steps.Children.Add(Line(step));
            top.Children.Add(steps);
            side.Children.Add(top);
            var other = Ui.Button(Words.T("Another program", "Başka program"), Ui.Folder, "QuietOnColour", Choose);
            other.HorizontalAlignment = HorizontalAlignment.Left;
            other.Margin = new Thickness(26, 0, 0, 26);
            DockPanel.SetDock(other, Dock.Bottom);
            side.Children.Add(other);
            _yellow.Children.Add(side);
            if (_aside) return;
            _aside = true;
            CaptionInk("Ink");
            _scroll.Visibility = Visibility.Visible;
            _panel.Width = Side;
            if (SystemParameters.ClientAreaAnimation && IsVisible)
                _panel.BeginAnimation(WidthProperty, new DoubleAnimation(ActualWidth, Side, TimeSpan.FromMilliseconds(420)) { EasingFunction = new ExponentialEase { Exponent = 6, EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }

        private static UIElement Line(Step step)
        {
            var line = new Grid { Margin = new Thickness(0, 0, 0, 13) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            var mark = new Grid { Width = 22, Height = 22, HorizontalAlignment = HorizontalAlignment.Left };
            var circle = new Ellipse { StrokeThickness = 1.6 };
            circle.SetResourceReference(Shape.StrokeProperty, "Black");
            if (step.State == State.Bad) circle.SetResourceReference(Shape.FillProperty, "Black");
            mark.Children.Add(circle);
            if (step.State != State.Waiting) mark.Children.Add(Center(Ui.Icon(step.State == State.Good ? Ui.Check : Ui.Cross, 13, step.State == State.Good ? "Black" : "Accent", 3)));
            line.Children.Add(mark);
            var text = Ui.Text(step.Name, 14, "Black", step.State == State.Bad ? FontWeights.Bold : FontWeights.Normal);
            text.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(text, 1);
            line.Children.Add(text);
            line.Opacity = step.State == State.Waiting ? 0.62 : 1;
            System.Windows.Automation.AutomationProperties.SetName(line, step.Name + ": " + step.State);
            return line;
        }

        private static FrameworkElement Center(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }

        // ---- after: the answers

        private void Show(Diagnosis d)
        {
            Aside(d.Path, d);
            _answers.Children.Clear();
            var stops = d.Findings.Where(f => f.Stops).ToList();
            var title = stops.Count == 0 ? Words.T("Nothing is missing", "Eksik bir şey yok")
                : stops.Count == 1 ? Words.T("One thing keeps it from starting", "Açılmasını bir şey engelliyor")
                : string.Format(Words.T("{0} things keep it from starting", "Açılmasını {0} şey engelliyor"), stops.Count);
            _answers.Children.Add(Ui.Headline(title, 32, "Ink"));
            if (stops.Count == 0) _answers.Children.Add(Ui.Text(Words.Good(d), 15, "Muted", null, new Thickness(0, 12, 0, 0)));
            foreach (var f in stops) Answer(f, true);
            foreach (var f in d.Findings.Where(f => !f.Stops)) Answer(f, false);
            Button copy = null;
            copy = Ui.Button(Words.T("Copy the result", "Sonucu kopyala"), Ui.Copy, "Quiet", () => { Clipboard.SetText(Words.Report(d)); Said(copy); });
            copy.HorizontalAlignment = HorizontalAlignment.Left;
            copy.Margin = new Thickness(0, 26, 0, 0);
            _answers.Children.Add(copy);
            _scroll.ScrollToTop();
        }

        private static void Said(Button button)
        {
            var text = ((StackPanel)button.Content).Children.OfType<TextBlock>().First();
            var before = text.Text;
            text.Text = Words.T("Copied", "Kopyalandı");
            button.IsEnabled = false;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
            timer.Tick += (s, e) => { timer.Stop(); text.Text = before; button.IsEnabled = true; };
            timer.Start();
        }

        private void Answer(Finding f, bool bad)
        {
            var line = new Border { Height = 1, Margin = new Thickness(0, 24, 0, 22) };
            line.SetResourceReference(Border.BackgroundProperty, "Line");
            _answers.Children.Add(line);
            var part = new StackPanel { MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
            part.Children.Add(Ui.Text(f.Title, 18, bad ? "Ink" : "Muted", FontWeights.SemiBold));
            if (f.Files.Count > 0)
            {
                var files = new WrapPanel { Margin = new Thickness(0, 8, 0, 2) };
                foreach (var file in f.Files.Take(12))
                {
                    var name = Ui.Code(file, 13);
                    name.SetResourceReference(TextBlock.ForegroundProperty, "Bad");
                    var well = new Border { Child = name, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 6) };
                    well.SetResourceReference(Border.BackgroundProperty, "Well");
                    files.Children.Add(well);
                }
                part.Children.Add(files);
            }
            // the names are above already
            if (!string.IsNullOrEmpty(f.Why) && !f.JustNames) part.Children.Add(Ui.Text(f.Why, 14, "Muted", null, new Thickness(0, 4, 0, 0)));
            part.Children.Add(Ui.Text(f.Fix, 14, "Ink", null, new Thickness(0, 6, 0, 0)));
            if (f.Link != null)
            {
                bool file = f.Link.EndsWith(".exe");
                var go = Ui.Button(file ? Words.T("Download from Microsoft", "Microsoft'tan indir") : string.Format(Words.T("Open {0}", "{0} sitesini aç"), new Uri(f.Link).Host.Replace("www.", "")), file ? Ui.Drop : Ui.Out, "Main", () => Process.Start(f.Link));
                go.ToolTip = f.Link;
                go.HorizontalAlignment = HorizontalAlignment.Left;
                go.Margin = new Thickness(0, 14, 0, 0);
                part.Children.Add(go);
            }
            _answers.Children.Add(part);
        }

        /// <summary>Draws the window with a result into a file, or empty if there is no program.</summary>
        public static void Picture(string program, string to)
        {
            var window = new MainWindow(null);
            window._panel.Width = window.Width;
            if (File.Exists(program)) window.Show(new Diagnosis(Target(program)));
            Ui.Save(window, to);
        }
    }

    public enum State { Good, Bad, Waiting }

    /// <summary>What Windows looks at one after the other before a program runs.</summary>
    public sealed class Step
    {
        public string Name;
        public State State;

        private static readonly string[][] Keys =
        {
            new[] { "empty", "damaged", "not-a-program", "too-old", "dll", "driver" }, new[] { "wrong-machine" }, new[] { "newer-windows" },
            new[] { "net35", "dotnet", "vc2005", "vc2008", "vc2010", "vc2012", "vc2013", "vc2015", "directx", "media" },
        };

        public static List<Step> All(Diagnosis d)
        {
            var names = new[]
            {
                Words.T("The file is a whole program", "Dosya sağlam bir program"), Words.T("It fits this processor", "Bu işlemciye uygun"), Words.T("Windows is new enough", "Windows yeterince yeni"),
                Words.T("Packages from Microsoft", "Microsoft paketleri"), Words.T("Its own files", "Kendi dosyaları"),
            };
            var bad = new bool[names.Length];
            if (d != null)
                foreach (var f in d.Findings.Where(f => f.Stops))
                {
                    int at = Array.FindIndex(Keys, k => k.Contains(f.Key));
                    bad[at < 0 ? names.Length - 1 : at] = true;
                }
            // after one of the first three Windows does not look any further, except for a missing part of a newer Windows
            int end = Array.FindIndex(bad, b => b);
            bool early = end == 0 || end == 1 || end == 2 && d.Looked == 1;
            return names.Select((n, i) => new Step { Name = n, State = d == null || early && i > end ? State.Waiting : bad[i] ? State.Bad : State.Good }).ToList();
        }
    }
}
#endif
