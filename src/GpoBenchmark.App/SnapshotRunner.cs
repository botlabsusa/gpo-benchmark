using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Reports;

namespace GpoBenchmark.App;

/// <summary>
/// Hidden GUI verification: render PNGs of key UI states without scanning or writing policy.
/// Invoked by: GpoBenchmark.exe --render-snapshots &lt;dir&gt;
/// </summary>
internal static class SnapshotRunner
{
    public static void Run(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var manifest = new StringBuilder();
        manifest.AppendLine($"GpoBenchmark GUI snapshots  {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        manifest.AppendLine("Read-only. No scan / no policy changes.");
        manifest.AppendLine();

        var win = new MainWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            Width = 1280,
            Height = 820,
            ShowInTaskbar = false,
            ShowActivated = false
        };
        win.Show();
        win.UpdateLayout();
        DoEvents();

        // (a) fresh launch — Generate Report disabled
        Save(win, outputDir, "01-fresh-launch-generate-report-disabled.png", manifest,
            "Fresh launch: Generate Report disabled (muted dark gray, not white).");

        // (b) baseline list rendered separately (popup often not captured by RenderTargetBitmap)
        Save(BuildBaselineListVisual(win), outputDir, "02-baseline-combo-items.png", manifest,
            "Baseline ComboBox item list (friendly DisplayName + dark item chrome).");

        // Also capture closed combo area of the main window chrome
        Save(win, outputDir, "02b-baseline-combo-closed.png", manifest,
            "Main window with baseline ComboBox closed (selected friendly name visible).");

        // (c) Summary with sampleLow fixture
        var sampleLow = LoadFixture("sample-unconfigured.json");
        win.LoadReportForSnapshots(sampleLow);
        win.ShowSummaryTabForSnapshots();
        DoEvents();
        Save(win, outputDir, "03-summary-sample-unconfigured.png", manifest,
            "Summary tab after loading embedded synthetic unconfigured sample fixture.");

        var vs = LoadFixture("sample-25h2-vs-26h2-v2.json");
        win.LoadReportForSnapshots(vs);
        win.ShowSummaryTabForSnapshots();
        DoEvents();
        Save(win, outputDir, "03b-summary-sample-25h2-vs-26h2-v2.png", manifest,
            "Summary tab after loading embedded synthetic Win11-25H2 vs 26H2-v2 fixture.");

        // (d) Detailed tab with a row selected
        win.LoadReportForSnapshots(sampleLow);
        win.ShowDetailTabWithFirstRowSelectedForSnapshots();
        DoEvents();
        Save(win, outputDir, "04-detailed-grid-row-selected.png", manifest,
            "Detailed view with filters + grid + first row selected / details pane.");

        // (e) button state strip
        Save(BuildButtonStateStrip(), outputDir, "05-button-states.png", manifest,
            "Button states: Disabled / Normal / Hover-look / Pressed-look (custom template).");

        File.WriteAllText(Path.Combine(outputDir, "snapshot-manifest.txt"), manifest.ToString(), Encoding.UTF8);
        win.Close();
    }

    static ScoreReport LoadFixture(string fileName)
    {
        var asm = typeof(SnapshotRunner).Assembly;
        var name = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase)
                                 || n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException(
                $"Embedded fixture not found: {fileName}. Resources: {string.Join(", ", asm.GetManifestResourceNames())}");
        using var s = asm.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException(name);
        return JsonReportWriter.LoadFromStream(s, name);
    }

    static FrameworkElement BuildBaselineListVisual(MainWindow win)
    {
        var items = win.BaselineOptionsForSnapshots().ToList();
        // Popup rarely appears in RenderTargetBitmap — paint the same item chrome/text separately.
        var panel = new StackPanel { Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x23, 0x32)) };
        var title = new TextBlock
        {
            Text = "Baseline dropdown items",
            Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA7, 0xB8)),
            Margin = new Thickness(12, 10, 12, 6),
            FontSize = 12
        };
        panel.Children.Add(title);
        foreach (var opt in items)
        {
            var row = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x23, 0x32)),
                Padding = new Thickness(12, 8, 12, 8),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x35, 0x44)),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            row.Child = new TextBlock
            {
                Text = opt.DisplayName,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE7, 0xEC, 0xF3)),
                FontSize = 13
            };
            panel.Children.Add(row);
        }
        var host = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x0F, 0x14, 0x19)),
            Padding = new Thickness(16),
            Child = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x35, 0x44)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Child = panel,
                Width = 460
            }
        };
        MeasureArrange(host, 500, Math.Max(200, 40 + items.Count * 36));
        return host;
    }

    static FrameworkElement BuildButtonStateStrip()
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Background = new SolidColorBrush(Color.FromRgb(0x0F, 0x14, 0x19)),
            Margin = new Thickness(16)
        };

        panel.Children.Add(LabeledButton("Disabled", enabled: false, bg: null));
        panel.Children.Add(LabeledButton("Normal", enabled: true, bg: "#8B5CF6"));
        // Hover-look: same purple with white overlay simulated via lighter brush
        panel.Children.Add(LabeledButton("Hover look", enabled: true, bg: "#A78BFA"));
        panel.Children.Add(LabeledButton("Pressed look", enabled: true, bg: "#6D28D9"));

        var host = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x0F, 0x14, 0x19)),
            Padding = new Thickness(24),
            Child = panel,
            Width = 900,
            Height = 180
        };
        MeasureArrange(host, 900, 180);
        return host;
    }

    static UIElement LabeledButton(string label, bool enabled, string? bg)
    {
        var stack = new StackPanel { Margin = new Thickness(12, 0, 12, 0), Width = 170 };
        stack.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA7, 0xB8)),
            Margin = new Thickness(0, 0, 0, 8),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var btn = new Button
        {
            Content = "Generate Report",
            IsEnabled = enabled,
            Padding = new Thickness(14, 6, 14, 6),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        if (bg is not null)
            btn.Background = (SolidColorBrush)new BrushConverter().ConvertFromString(bg)!;
        stack.Children.Add(btn);
        return stack;
    }

    static void Save(FrameworkElement element, string dir, string fileName, StringBuilder manifest, string note)
    {
        MeasureArrange(element,
            element.ActualWidth > 1 ? element.ActualWidth : (element.Width > 1 ? element.Width : 1280),
            element.ActualHeight > 1 ? element.ActualHeight : (element.Height > 1 ? element.Height : 820));

        var w = (int)Math.Ceiling(element.RenderSize.Width);
        var h = (int)Math.Ceiling(element.RenderSize.Height);
        if (w < 2 || h < 2)
        {
            w = (int)Math.Max(2, element.Width);
            h = (int)Math.Max(2, element.Height);
            MeasureArrange(element, w, h);
            w = (int)Math.Ceiling(element.RenderSize.Width);
            h = (int)Math.Ceiling(element.RenderSize.Height);
        }

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(element);

        var path = Path.Combine(dir, fileName);
        using (var fs = File.Create(path))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            encoder.Save(fs);
        }

        var size = new FileInfo(path).Length;
        manifest.AppendLine($"{fileName}  ({w}x{h}, {size} bytes)");
        manifest.AppendLine($"  {note}");
        manifest.AppendLine();
    }

    static void MeasureArrange(FrameworkElement el, double w, double h)
    {
        el.Measure(new Size(w, h));
        el.Arrange(new Rect(0, 0, w, h));
        el.UpdateLayout();
    }

    static void DoEvents()
    {
        // Allow layout / bindings to flush once.
        Application.Current?.Dispatcher.Invoke(
            System.Windows.Threading.DispatcherPriority.Background,
            new Action(() => { }));
    }
}
