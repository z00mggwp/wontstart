#if WINDOW
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using Microsoft.Win32;
using Path = System.Windows.Shapes.Path;

namespace WontStart
{
    /// <summary>The small set of parts the window is made of: colours, text, icons and buttons.</summary>
    internal static class Ui
    {
        public static bool Dark = IsDark();

        private static bool IsDark()
        {
            var value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            return value is int && (int)value == 0;
        }

        public static Color Color(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }

        public static ResourceDictionary Style(string accent)
        {
            ResourceDictionary all;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("style.xaml")) all = (ResourceDictionary)XamlReader.Load(stream);
            var colours = new Dictionary<string, string>
            {
                { "Accent", accent }, { "Black", "#17150F" },
                { "Paper", Dark ? "#1B1B1A" : "#FFFFFF" }, { "Ink", Dark ? "#F3F2EE" : "#17150F" }, { "Muted", Dark ? "#B1AFA8" : "#5C5A53" },
                { "Line", Dark ? "#343431" : "#E6E5E1" }, { "Edge", Dark ? "#5A5954" : "#BDBBB4" }, { "Hover", Dark ? "#272725" : "#F5F4F1" },
                { "Well", Dark ? "#262624" : "#F3F2EF" }, { "Bad", Dark ? "#FF8F7E" : "#B3261E" }, { "Good", Dark ? "#7FD3A0" : "#1B6B3A" },
            };
            foreach (var one in colours) all[one.Key] = new SolidColorBrush(Color(one.Value));
            return all;
        }

        public static TextBlock Text(string text, double size, string colour, FontWeight? weight = null, Thickness? margin = null)
        {
            var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = weight ?? FontWeights.Normal, Margin = margin ?? new Thickness(0) };
            block.SetResourceReference(TextBlock.ForegroundProperty, colour);
            if (size < 20) block.LineHeight = Math.Round(size * 1.45);
            return block;
        }

        public static TextBlock Headline(string text, double size, string colour)
        {
            var block = Text(text, size, colour, FontWeights.SemiBold);
            block.FontFamily = new FontFamily("Bahnschrift, Segoe UI Variable Display, Segoe UI");
            block.LineHeight = Math.Round(size * 1.12);
            return block;
        }

        public static TextBlock Code(string text, double size)
        {
            var block = Text(text, size, "Ink");
            block.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            return block;
        }

        /// <summary>Icons on a grid of 24, drawn with one kind of line.</summary>
        public static Path Icon(string data, double size, string colour, double line = 1.8)
        {
            var path = new Path
            {
                Data = Geometry.Parse(data), Width = 24, Height = 24, StrokeThickness = line, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                LayoutTransform = new ScaleTransform(size / 24, size / 24), VerticalAlignment = VerticalAlignment.Center,
            };
            path.SetResourceReference(Shape.StrokeProperty, colour);
            return path;
        }

        public const string Check = "M5,12.5 L10,17.5 L19,7", Cross = "M6.5,6.5 L17.5,17.5 M17.5,6.5 L6.5,17.5", Dash = "M7,12 L17,12",
            Out = "M9,6 L18,6 L18,15 M18,6 L7,17", Copy = "M9,9 L19,9 L19,20 L9,20 Z M15,9 L15,4 L5,4 L5,15 L9,15", Drop = "M12,4 L12,15 M7,10.5 L12,15.5 L17,10.5 M5,20 L19,20",
            Folder = "M4,6 L10,6 L12,8.5 L20,8.5 L20,18.5 L4,18.5 Z", Down = "M7,10 L12,15 L17,10", Info = "M12,11 L12,17 M12,7.2 L12,7.3";

        public static Button Button(string text, string icon, string style, Action click)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            var button = new Button { Content = content };
            button.SetResourceReference(FrameworkElement.StyleProperty, style);
            if (icon != null)
            {
                var path = Icon(icon, 16, "Ink", 2.2);
                path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
                path.Margin = new Thickness(0, 0, 8, 0);
                content.Children.Add(path);
            }
            content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            System.Windows.Automation.AutomationProperties.SetName(button, text);
            button.Click += (s, e) => click();
            return button;
        }

        /// <summary>The window draws its own title bar, but keeps the shadow, the snapping and the round corners of Windows.</summary>
        public static Panel Frame(Window window, UIElement content, string captionColour)
        {
            WindowChrome.SetWindowChrome(window, new WindowChrome { CaptionHeight = 36, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            var root = new Grid();
            root.SetResourceReference(Panel.BackgroundProperty, "Paper");
            root.Children.Add(content);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            Action<string, string, Action> add = (name, data, act) =>
            {
                var button = new Button { Content = Icon(data, 15, captionColour, 1.6), ToolTip = name };
                button.SetResourceReference(FrameworkElement.StyleProperty, "Caption");
                System.Windows.Automation.AutomationProperties.SetName(button, name);
                WindowChrome.SetIsHitTestVisibleInChrome(button, true);
                button.Click += (s, e) => act();
                buttons.Children.Add(button);
            };
            add(Words.T("Minimize", "Küçült"), "M5,12 L19,12", () => window.WindowState = WindowState.Minimized);
            add(Words.T("Maximize", "Büyüt"), "M6,6 L18,6 L18,18 L6,18 Z", () => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            add(Words.T("Close", "Kapat"), "M6,6 L18,18 M18,6 L6,18", window.Close);
            root.Children.Add(buttons);
            // a maximized window without a normal frame is some pixels larger than the screen
            window.StateChanged += (s, e) => root.Margin = window.WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            return root;
        }

        /// <summary>The icon of a program, or null.</summary>
        public static ImageSource ProgramIcon(string file)
        {
            try
            {
                if (!File.Exists(file)) return null;
                using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(file))
                {
                    var image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    image.Freeze();
                    return image;
                }
            }
            catch (ArgumentException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
        }

        /// <summary>Draws a window into a file, twice as large, for the README and the tests.</summary>
        public static void Save(Window window, string to)
        {
            // what is in a window that was never shown is not drawn, so the content is taken out
            var content = (UIElement)window.Content;
            window.Content = null;
            var root = new Border { Resources = window.Resources, UseLayoutRounding = true, Child = content };
            System.Windows.Documents.TextElement.SetFontFamily(root, window.FontFamily);
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            var size = new Size(window.Width, window.Height);
            for (int i = 0; i < 2; i++)
            {
                root.Measure(size);
                root.Arrange(new Rect(size));
                root.UpdateLayout();
                root.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ContextIdle);
            }
            var image = new RenderTargetBitmap((int)(size.Width * 2), (int)(size.Height * 2), 192, 192, PixelFormats.Pbgra32);
            image.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(to)) png.Save(file);
        }
    }
}
#endif
