using System.IO;
using System.Windows;

namespace GpoBenchmark.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var args = e.Args ?? Array.Empty<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--render-snapshots", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    MessageBox.Show("Usage: GpoBenchmark.exe --render-snapshots <output-dir>",
                        "Render snapshots", MessageBoxButton.OK, MessageBoxImage.Information);
                    Shutdown(2);
                    return;
                }

                var dir = args[i + 1];
                try
                {
                    SnapshotRunner.Run(dir);
                    Shutdown(0);
                }
                catch (Exception ex)
                {
                    try
                    {
                        Directory.CreateDirectory(dir);
                        File.WriteAllText(Path.Combine(dir, "snapshot-error.txt"), ex.ToString());
                    }
                    catch { /* ignore */ }
                    MessageBox.Show(ex.Message, "Render snapshots failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    Shutdown(1);
                }
                return;
            }
        }

        var main = new MainWindow();
        MainWindow = main;
        main.Show();
    }
}
