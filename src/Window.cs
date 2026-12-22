#if WINDOW
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WontStart
{
    /// <summary>Drop a program on it and read why it does not start.</summary>
    public sealed class Window : Form
    {
        private static readonly Color Red = Color.FromArgb(179, 38, 30), Green = Color.FromArgb(20, 108, 46), Grey = Color.FromArgb(95, 99, 104), Paper = Color.FromArgb(250, 250, 249);

        private readonly FlowLayoutPanel _list = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Paper };
        private readonly Button _copy = new Button { AutoSize = true, Enabled = false, FlatStyle = FlatStyle.System };
        private string _report;

        public Window(string file)
        {
            Text = "wontstart";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            ClientSize = new Size(720, 560);
            MinimumSize = new Size(480, 320);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            _list.Padding = new Padding(20, 14, 20, 14);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(14, 10, 14, 10), BackColor = Color.White };
            var open = new Button { Text = Words.T("Choose a program...", "Program seç..."), AutoSize = true, FlatStyle = FlatStyle.System };
            _copy.Text = Words.T("Copy the result", "Sonucu kopyala");
            open.Click += (s, e) => Choose();
            _copy.Click += (s, e) => { if (_report != null) Clipboard.SetText(_report); };
            bar.Controls.Add(open);
            bar.Controls.Add(_copy);
            Controls.Add(_list);
            Controls.Add(bar);
            DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) => Check(((string[])e.Data.GetData(DataFormats.FileDrop))[0]);
            _list.Resize += (s, e) => Fit();
            Line(Words.T("Drop a program that does not start here.", "Açılmayan programı buraya bırak."), 14, FontStyle.Regular, Color.Black, 0);
            Line(Words.T("It is only read, never started. Nothing is sent.", "Yalnızca okunur, hiç başlatılmaz. Hiçbir şey gönderilmez."), 10, FontStyle.Regular, Grey, 0);
            if (file != null) Shown += (s, e) => Check(file);
        }

        private void Choose()
        {
            using (var dialog = new OpenFileDialog { Filter = Words.T("Programs", "Programlar") + "|*.exe;*.lnk|" + Words.T("All files", "Bütün dosyalar") + "|*.*" })
                if (dialog.ShowDialog(this) == DialogResult.OK) Check(dialog.FileName);
        }

        private void Check(string file)
        {
            file = Target(file);
            Clear();
            Line(Words.T("Reading...", "Okunuyor..."), 10, FontStyle.Regular, Grey, 0);
            Task.Factory.StartNew(() => new Diagnosis(file)).ContinueWith(task =>
            {
                Clear();
                if (task.Exception != null) Line(task.Exception.InnerException.Message, 10, FontStyle.Regular, Red, 0);
                else Show(task.Result);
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

        private void Clear()
        {
            _report = null;
            _copy.Enabled = false;
            foreach (var old in _list.Controls.Cast<Control>().ToList()) old.Dispose();
        }

        private void Show(Diagnosis d)
        {
            _report = Words.Report(d);
            _copy.Enabled = true;
            _list.SuspendLayout();
            Line(Path.GetFileName(d.Path), 9, FontStyle.Regular, Grey, 0);
            if (d.Clean) Line(Words.Good(d), 11, FontStyle.Regular, Green, 6);
            foreach (var f in d.Findings.OrderBy(f => !f.Stops))
            {
                Line(f.Title, 13, FontStyle.Bold, f.Stops ? Red : Grey, 14);
                if (!string.IsNullOrEmpty(f.Why)) Line(f.Why, 10, FontStyle.Regular, Color.Black, 2);
                Line(f.Fix, 10, FontStyle.Regular, Green, 2);
                if (f.Link != null) Link(f.Link);
            }
            _list.ResumeLayout();
            Fit();
        }

        private void Line(string text, float size, FontStyle style, Color color, int above)
        {
            _list.Controls.Add(new Label { Text = text, AutoSize = true, UseMnemonic = false, Font = new Font("Segoe UI", size, style), ForeColor = color, Margin = new Padding(0, above, 0, 2) });
            Fit();
        }

        private void Link(string address)
        {
            var link = new LinkLabel { Text = address, AutoSize = true, Margin = new Padding(0, 2, 0, 2) };
            // only addresses that are written in this program
            link.LinkClicked += (s, e) => Process.Start(address);
            _list.Controls.Add(link);
        }

        private void Fit()
        {
            int width = Math.Max(200, _list.ClientSize.Width - _list.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
            foreach (Control c in _list.Controls) c.MaximumSize = new Size(width, 0);
        }

        /// <summary>Draws the window with a result into a file, for the README and the tests.</summary>
        public static void Picture(string program, string to)
        {
            using (var window = new Window(null))
            {
                window.StartPosition = FormStartPosition.Manual;
                window.Location = new Point(-4000, -4000);
                window.ShowInTaskbar = false;
                window.Show();
                window.Clear();
                window.Show(new Diagnosis(program));
                Application.DoEvents();
                using (var image = new Bitmap(window.Width, window.Height))
                {
                    window.DrawToBitmap(image, new Rectangle(0, 0, window.Width, window.Height));
                    image.Save(to);
                }
            }
        }
    }
}
#endif
