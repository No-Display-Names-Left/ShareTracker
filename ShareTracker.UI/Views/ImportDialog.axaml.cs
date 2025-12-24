using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShareTracker.Logic;
using ShareTracker.UI.ViewModels;

namespace ShareTracker.UI.Views;

public partial class ImportDialog : Window
{
    private readonly List<TradeViewModel> _preview = new();
    private ShareTracker.Logic.ShareService? _service;
    public System.Collections.ObjectModel.ObservableCollection<ShareTracker.UI.ViewModels.ImportRowViewModel> Rows { get; } = new();

    public ImportDialog()
    {
        InitializeComponent();
        DataContext = this;
        // show an empty placeholder row so the DataGrid and its headers render immediately
        if (Rows.Count == 0)
            Rows.Add(new ShareTracker.UI.ViewModels.ImportRowViewModel { Row = 0, Include = false, Date = string.Empty, Side = string.Empty, Ticker = string.Empty, Quantity = 0, Price = 0m, Error = string.Empty });
    }

    public ImportDialog(ShareTracker.Logic.ShareService? service = null)
    {
        InitializeComponent();
        _service = service;
        DataContext = this;
        if (Rows.Count == 0)
            Rows.Add(new ShareTracker.UI.ViewModels.ImportRowViewModel { Row = 0, Include = false, Date = string.Empty, Side = string.Empty, Ticker = string.Empty, Quantity = 0, Price = 0m, Error = string.Empty });
    }

    private async void SelectCsv_Click(object? sender, RoutedEventArgs e)
    {
        var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
        if (top == null) return;
        
        var storageProvider = top.StorageProvider;
        var options = new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } }
        };
        var res = await storageProvider.OpenFilePickerAsync(options);
        if (res == null || res.Count == 0) return;
        
        var path = res[0].Path.LocalPath;
        this.FindControl<TextBlock>("SelectedPath")!.Text = path;

        // Try to auto-detect the format based on file name or let user choose
        IBrokerImporter importer = DetectImporter(path);

        // parse preview using the selected importer to get row-level errors
        var previewRows = importer.ParsePreviewFromFile(path);
        Rows.Clear();
        int max = 1000;
        foreach (var r in previewRows.Take(max))
        {
            var rowVm = new ShareTracker.UI.ViewModels.ImportRowViewModel
            {
                Row = r.Row,
                Date = r.Date?.ToString("yyyy-MM-dd") ?? string.Empty,
                Side = r.Side == 'B' ? "BUY" : r.Side == 'S' ? "SELL" : string.Empty,
                Ticker = r.Ticker ?? string.Empty,
                Quantity = r.Quantity ?? 0,
                Price = r.Price ?? 0m,
                Include = string.IsNullOrEmpty(r.Error),
                Error = r.Error ?? string.Empty,
                RowBackground = string.IsNullOrEmpty(r.Error) ? (Avalonia.Media.IBrush?)Avalonia.Media.Brushes.LightGreen : (Avalonia.Media.IBrush?)Avalonia.Media.Brushes.LightCoral
            };
            Rows.Add(rowVm);
        }
        // update row background by setting a Tag or decorating Error; we can't set row background from code-behind easily,
        // the styles in XAML trigger on Error being empty/null to display green via DataGrid's row template. Since Avalonia XAML DataTriggers are limited,
        // we'll rely on a converter-less approach: the Error column text is set and the DataGrid will display it. If you want colored rows programmatically,
        // we can wrap each ImportRowViewModel with a property exposing a Background brush and use a CellTemplate for the first column to set row background.
    }

    private IBrokerImporter DetectImporter(string path)
    {
        // Auto-detect based on filename
        var fileName = System.IO.Path.GetFileName(path).ToLowerInvariant();
        if (fileName.Contains("simple"))
        {
            return new SimpleBrokerImporter();
        }
        
        // Default to Westpac format
        return new WestpacBrokerImporter();
    }

    private static ShareTracker.Logic.ShareService CreateTempService()
    {
        var repoLogger = NullLogger<ShareTracker.Data.Repository>.Instance;
        var repo = new ShareTracker.Data.Repository("Data Source=sharetracker.db", repoLogger);
        repo.Initialize();
        var serviceLogger = NullLogger<ShareTracker.Logic.ShareService>.Instance;
        return new ShareTracker.Logic.ShareService(repo, serviceLogger);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }

        private async void Ok_Click(object? sender, RoutedEventArgs e)
    {
        // persist preview using the provided service or application's service
        var svc = _service ?? CreateTempService();
        // parse included rows and sort by trade date (oldest first) before persisting
        var rowsToPersist = Rows
            .Where(x => x.Include)
            .Select(r => {
                var ok = System.DateTime.TryParse(r.Date, out var d);
                DateTime? p = ok ? d : null;
                return new { Vm = r, Parsed = p };
            })
            .Where(x => x.Parsed.HasValue) // skip rows with invalid dates
            .OrderBy(x => x.Parsed!.Value)
            .ThenBy(x => x.Vm.Row)
            .ToList();

        foreach (var item in rowsToPersist)
        {
            var r = item.Vm;
            var dt = item.Parsed.GetValueOrDefault();
            var side = r.Side.ToUpperInvariant();
            if (side == "BUY") await svc.BuyAsync(r.Ticker, dt, r.Quantity, r.Price, 0m).ConfigureAwait(false);
            else await svc.SellAsync(r.Ticker, dt, r.Quantity, r.Price, 0m).ConfigureAwait(false);
        }
        Close(true);
    }
}
