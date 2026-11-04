using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using GpoBenchmark.Core.Compare;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Parsing;
using GpoBenchmark.Core.Reports;

namespace GpoBenchmark.App;

public partial class MainWindow : Window
{
    ScoreReport? _report;
    readonly ObservableCollection<SettingResult> _view = new();

    public MainWindow()
    {
        InitializeComponent();
        foreach (var id in BaselineStore.ListIds())
            BaselineCombo.Items.Add(id);
        if (BaselineCombo.Items.Count > 0)
            BaselineCombo.SelectedItem = BaselineCombo.Items.Cast<string>().FirstOrDefault(s => s.Contains("26h2-v2")) ?? BaselineCombo.Items[0];
        StatusFilter.Items.Add("All");
        foreach (var s in Enum.GetNames<CompareStatus>())
            StatusFilter.Items.Add(s);
        StatusFilter.SelectedIndex = 0;
        CategoryFilter.Items.Add("All");
        CategoryFilter.SelectedIndex = 0;
        ResultsGrid.ItemsSource = _view;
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
            var baseline = BaselineCombo.SelectedItem as string ?? throw new InvalidOperationException("Pick a baseline");
            var input = InputPath.Text.Trim();
            if (string.IsNullOrEmpty(input)) throw new InvalidOperationException("Pick an input");
            var ms = BaselineStore.Load(baseline);
            var cand = File.Exists(input) && input.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? BaselineStore.LoadFromFile(input)
                : InputLoader.Load(input);
            _report = new ScoringEngine().Compare(ms, cand, cand.BaselineId);
            ScoreSummary.Text = $"Overall {_report.OverallScore:0.0} (MS=100) · Full {_report.FullBaseline.Matched}/{_report.FullBaseline.Total} ({_report.FullBaseline.MatchPercent:0.0}%) · Missing {_report.FullBaseline.Missing} · Different {_report.FullBaseline.Different}";
            CategoryFilter.Items.Clear();
            CategoryFilter.Items.Add("All");
            foreach (var c in _report.HighImpactRows.Select(r => r.Category).Distinct().OrderBy(x => x))
                CategoryFilter.Items.Add(c);
            CategoryFilter.SelectedIndex = 0;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Compare failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    void Filter_Changed(object sender, SelectionChangedEventArgs e) => ApplyFilter();

    void ApplyFilter()
    {
        _view.Clear();
        if (_report is null) return;
        var st = StatusFilter.SelectedItem as string;
        var cat = CategoryFilter.SelectedItem as string;
        foreach (var r in _report.HighImpactRows)
        {
            if (st is not null and not "All" && r.Status.ToString() != st) continue;
            if (cat is not null and not "All" && r.Category != cat) continue;
            _view.Add(r);
        }
    }

    void ExportHtml_Click(object sender, RoutedEventArgs e) => Export(".html", HtmlReportWriter.Write);
    void ExportPdf_Click(object sender, RoutedEventArgs e) => Export(".pdf", PdfReportWriter.Write);
    void ExportJson_Click(object sender, RoutedEventArgs e) => Export(".json", JsonReportWriter.Write);

    void Export(string ext, Action<ScoreReport, string> write)
    {
        if (_report is null) { MessageBox.Show("Run a compare first."); return; }
        var dlg = new SaveFileDialog
        {
            Filter = ext switch
            {
                ".html" => "HTML|*.html",
                ".pdf" => "PDF|*.pdf",
                _ => "JSON|*.json"
            },
            FileName = $"gpo-benchmark-{_report.BaselineId}{ext}"
        };
        if (dlg.ShowDialog() == true)
        {
            write(_report, dlg.FileName);
            MessageBox.Show($"Wrote {dlg.FileName}");
        }
    }
}
