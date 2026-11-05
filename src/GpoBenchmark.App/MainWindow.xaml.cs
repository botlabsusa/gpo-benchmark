using System.Collections.ObjectModel;
using System.Reflection;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using GpoBenchmark.Core.Compare;
using GpoBenchmark.Core.LocalScan;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Parsing;
using GpoBenchmark.Core.Presentation;
using GpoBenchmark.Core.Reports;

namespace GpoBenchmark.App;

public sealed class BaselineOption
{
    public string Id { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public override string ToString() => DisplayName;
}

public partial class MainWindow : Window
{
    ScoreReport? _report;
    ResultsPresentation? _presentation;
    readonly ObservableCollection<SettingRowVm> _view = new();

    public MainWindow()
    {
        InitializeComponent();

        var baselines = BaselineStore.ListIds()
            .Select(id => new BaselineOption { Id = id, DisplayName = BaselineStore.DisplayNameFor(id) })
            .ToList();
        BaselineCombo.ItemsSource = baselines;
        BaselineCombo.SelectedItem = baselines.FirstOrDefault(b => b.Id.Contains("26h2-v2"))
                                     ?? baselines.FirstOrDefault();

        StatusFilter.Items.Add("All");
        foreach (var s in Enum.GetNames<CompareStatus>())
            StatusFilter.Items.Add(s);
        StatusFilter.SelectedIndex = 0;

        CategoryFilter.Items.Add("All");
        CategoryFilter.SelectedIndex = 0;

        SeverityFilter.Items.Add("All");
        foreach (var s in new[] { "High", "Medium", "Match", "Stronger", "Unknown", "Unscored", "Other" })
            SeverityFilter.Items.Add(s);
        SeverityFilter.SelectedIndex = 0;

        ResultsGrid.ItemsSource = _view;
        GenerateReportBtn.IsEnabled = false;
        
        var ver = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
            ?? "0.9.0-beta";
        Title = $"GPO Benchmark {ver}";
        if (AppTitle is not null)
            AppTitle.Text = $"GPO Benchmark {ver}";

        UpdateElevationBadge();
    }

    string SelectedBaselineId()
    {
        if (BaselineCombo.SelectedItem is BaselineOption opt && !string.IsNullOrEmpty(opt.Id))
            return opt.Id;
        if (BaselineCombo.SelectedValue is string id && !string.IsNullOrEmpty(id))
            return id;
        throw new InvalidOperationException("Pick a baseline");
    }

    void UpdateElevationBadge()
    {
        var elevated = WindowsLocalScan.IsProcessElevated();
        if (elevated)
        {
            ElevatedBadge.Background = new SolidColorBrush(Color.FromRgb(0x14, 0x53, 0x2D));
            ElevatedBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
            ElevatedText.Text = "Elevated";
            ElevatedText.Foreground = new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC));
        }
        else
        {
            ElevatedBadge.Background = new SolidColorBrush(Color.FromRgb(0x7C, 0x2D, 0x12));
            ElevatedBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(0xEA, 0x58, 0x0C));
            ElevatedText.Text = "Not elevated";
            ElevatedText.Foreground = new SolidColorBrush(Color.FromRgb(0xFD, 0xBA, 0x74));
        }
    }

    void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select GPO backup folder (or cancel to pick a file)" };
        if (dlg.ShowDialog() == true)
        {
            InputPath.Text = dlg.FolderName;
            return;
        }
        var fd = new OpenFileDialog
        {
            Title = "Select PolicyRules / gpresult / rules JSON",
            Filter = "Supported|*.PolicyRules;*.xml;*.json|All|*.*"
        };
        if (fd.ShowDialog() == true)
            InputPath.Text = fd.FileName;
    }

    void Run_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var baseline = SelectedBaselineId();
            var input = InputPath.Text.Trim();
            if (string.IsNullOrEmpty(input)) throw new InvalidOperationException("Pick an input");
            StatusLine.Text = "Comparing…";
            var ms = BaselineStore.Load(baseline);
            var cand = File.Exists(input) && input.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? BaselineStore.LoadFromFile(input)
                : InputLoader.Load(input);
            ShowReport(new ScoringEngine().Compare(ms, cand, cand.BaselineId));
            StatusLine.Text = $"Compare complete · {_presentation!.FormattedGeneratedAt}";
            ResultsTabs.SelectedItem = SummaryTab;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Compare failed", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusLine.Text = "Compare failed.";
        }
    }

    async void ScanLocal_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ScanBtn.IsEnabled = false;
            var baseline = SelectedBaselineId();
            if (!OperatingSystem.IsWindows())
                throw new InvalidOperationException("Local scan requires Windows.");

            UpdateElevationBadge();
            var ms = BaselineStore.Load(baseline);
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var outRoot = Path.Combine(desktop, "GpoBenchmark-test", WindowsLocalScan.IsProcessElevated() ? "admin" : "nonadmin");
            Directory.CreateDirectory(outRoot);
            var rawDir = Path.Combine(outRoot, "raw");

            StatusLine.Text = $"Scanning this PC (elevated={WindowsLocalScan.IsProcessElevated()})…";
            var scanner = new WindowsLocalScan();
            var bundle = await scanner.ScanAgainstBaselineAsync(ms, new LocalScanOptions { RawDumpDirectory = rawDir });
            var report = new ScoringEngine().Compare(ms, bundle.Candidate, bundle.Candidate.BaselineId);
            var needsElev = bundle.Checks.Where(c => c.NeedsElevation).Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var row in report.HighImpactRows)
            {
                if (needsElev.Contains(row.Id) && row.Actual is null)
                    row.Actual = "(needs elevation)";
            }

            JsonReportWriter.Write(report, Path.Combine(outRoot, "report.json"));

            ShowReport(report);
            var needsElevationCount = bundle.Checks.Count(c => c.NeedsElevation);
            StatusLine.Text =
                $"Scan complete · elev={bundle.IsElevated} · regOK={bundle.RegistryReadOk} · notConfigured={bundle.RegistryMissing} · NeedsElevationCount={needsElevationCount} · raw → {rawDir}";
            ResultsTabs.SelectedItem = SummaryTab;

            if (!bundle.IsElevated && needsElevationCount > 0)
            {
                MessageBox.Show(
                    "Scan completed without elevation. Some SYSTEM/policy checks are marked '(needs elevation)'.\n\n" +
                    "This build requests Administrator at launch; if you continue without elevating, results stay partial.\n\n" +
                    "Raw dump: " + outRoot,
                    "Needs elevation", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Local scan failed", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusLine.Text = "Local scan failed.";
        }
        finally
        {
            ScanBtn.IsEnabled = true;
        }
    }

    void ShowReport(ScoreReport report)
    {
        _report = report;
        _presentation = new ResultsPresentation(report);
        GenerateReportBtn.IsEnabled = true;

        Gauge.HasResults = true;
        Gauge.Score = _presentation.OverallScore;
        VerdictText.Text = _presentation.Verdict;
        CategoryBars.Items = _presentation.CategoryBars;
        CategoryBars.InvalidateVisual();

        var bd = _presentation.Breakdown;
        Donut.Pass = bd.Pass;
        Donut.NotConfigured = bd.NotConfigured;
        Donut.Different = bd.Different;
        Donut.Stronger = bd.Stronger;
        Donut.InvalidateVisual();

        BdPass.Text = $"Pass (match): {bd.Pass}";
        BdNc.Text = $"Not configured: {bd.NotConfigured}";
        BdDiff.Text = $"Configured differently: {bd.Different}";
        BdStrong.Text = $"Stronger: {bd.Stronger}";
        BdFull.Text = _presentation.FullMatchSummary;

        TopRisksList.ItemsSource = _presentation.TopRisks;
        NoRisksText.Visibility = _presentation.TopRisks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        MetaLine.Text =
            $"Baseline {_report.BaselineId} · {_report.CandidateLabel} · {_presentation.FormattedGeneratedAt}\n{_report.Attribution}";

        CategoryFilter.Items.Clear();
        CategoryFilter.Items.Add("All");
        foreach (var c in _presentation.DetailRows.Select(r => r.Category).Distinct().OrderBy(x => x))
            CategoryFilter.Items.Add(c);
        CategoryFilter.SelectedIndex = 0;
        ApplyFilter();
    }

    void GotoDetail_Click(object sender, RoutedEventArgs e) => ResultsTabs.SelectedItem = DetailTab;

    void Filter_Changed(object sender, SelectionChangedEventArgs e) => ApplyFilter();
    void FilterCheck_Changed(object sender, RoutedEventArgs e) => ApplyFilter();
    void Search_Changed(object sender, TextChangedEventArgs e) => ApplyFilter();

    void ApplyFilter()
    {
        _view.Clear();
        if (_presentation is null) return;
        var st = StatusFilter.SelectedItem as string;
        var cat = CategoryFilter.SelectedItem as string;
        var sev = SeverityFilter.SelectedItem as string;
        var search = SearchBox.Text;
        var full = FullBaselineCheck.IsChecked == true;
        foreach (var r in _presentation.FilterDetail(st, cat, sev, search, full))
            _view.Add(r);
        ClearRowDetails();
    }

    void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResultsGrid.SelectedItem is not SettingRowVm row)
        {
            ClearRowDetails();
            return;
        }
        DetailTitle.Text = row.Setting;
        DetailMeta.Text = $"{row.Category} · {row.Severity} · {row.StatusLabel} · pts {row.Points?.ToString("0.#") ?? "—"}";
        DetailWhy.Text = row.WhyItMatters;
        DetailPaths.Text =
            $"Expected: {row.Expected}\nActual: {row.Actual}\nGPO: {row.GpoPath}\nRegistry: {row.RegistryDisplay}";
    }

    void ClearRowDetails()
    {
        DetailTitle.Text = "Select a row";
        DetailMeta.Text = "";
        DetailWhy.Text = "";
        DetailPaths.Text = "";
    }

    void GenerateReport_Click(object sender, RoutedEventArgs e)
    {
        if (_report is null || _presentation is null)
        {
            MessageBox.Show("Run a compare or Scan this PC first.", "Generate Report",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new SaveFileDialog
        {
            Filter = "PDF presentation|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = _presentation.DefaultExportBaseName() + ".pdf"
        };
        if (dlg.ShowDialog() != true)
            return;

        try
        {
            PdfReportWriter.Write(_report, dlg.FileName);
            StatusLine.Text = $"Report saved · {dlg.FileName}";
            var open = MessageBox.Show(
                $"Saved:\n{dlg.FileName}\n\nOpen the PDF now?",
                "Generate Report",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);
            if (open == MessageBoxResult.Yes)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = dlg.FileName,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Generate Report failed", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusLine.Text = "Generate Report failed.";
        }
    }
    // --- Snapshot / verification helpers (used by --render-snapshots only) ---
    internal void LoadReportForSnapshots(ScoreReport report) => ShowReport(report);

    internal void ShowSummaryTabForSnapshots()
    {
        ResultsTabs.SelectedItem = SummaryTab;
        UpdateLayout();
    }

    internal void ShowDetailTabWithFirstRowSelectedForSnapshots()
    {
        ResultsTabs.SelectedItem = DetailTab;
        UpdateLayout();
        if (_view.Count > 0)
        {
            ResultsGrid.SelectedIndex = 0;
            ResultsGrid.ScrollIntoView(_view[0]);
        }
        UpdateLayout();
    }

    internal IEnumerable<BaselineOption> BaselineOptionsForSnapshots() =>
        BaselineCombo.ItemsSource as IEnumerable<BaselineOption>
        ?? BaselineCombo.Items.OfType<BaselineOption>();

    void About_Click(object sender, RoutedEventArgs e)
    {
        var asm = Assembly.GetExecutingAssembly();
        var ver = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                  ?? asm.GetName().Version?.ToString()
                  ?? "0.9.0-beta";
        var company = asm.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? "Botlabs USA";
        var copyright = asm.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright
                        ?? "Copyright (c) 2026 Botlabs USA";
        MessageBox.Show(
            this,
            $"GPO Benchmark {ver}\n\n" +
            $"{copyright}\n" +
            $"Publisher: {company}\n\n" +
            "Read-only GPO / security scoring against Microsoft SCT baselines.\n" +
            "This build is an unsigned beta.\n\n" +
            "Support: support@botlabsusa.com\n" +
            "License: MIT",
            "About GPO Benchmark",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

}
