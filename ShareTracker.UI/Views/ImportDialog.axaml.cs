using Avalonia.Controls;
using Avalonia.Interactivity;
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using Serilog;
using ShareTracker.Logic;
using ShareTracker.UI.ViewModels;

namespace ShareTracker.UI.Views;

public partial class ImportDialog : Window
{
    private readonly ILogger<ImportDialog> _logger;
    private List<ShareTracker.Logic.ImportResult>? _lastResults;
    private List<TradeViewModel> _preview = new();
    private ShareTracker.Logic.ShareService? _service;
    public System.Collections.ObjectModel.ObservableCollection<ShareTracker.UI.ViewModels.ImportRowViewModel> Rows { get; } = new();

    public ImportDialog()
    {
        var loggerFactory = new Serilog.Extensions.Logging.SerilogLoggerFactory(Log.Logger);
        _logger = loggerFactory.CreateLogger<ImportDialog>();
        
        InitializeComponent();
        DataContext = this;
        // show an empty placeholder row so the DataGrid and its headers render immediately
        if (Rows.Count == 0)
            Rows.Add(new ShareTracker.UI.ViewModels.ImportRowViewModel { Row = 0, Include = false, Date = string.Empty, Side = string.Empty, Ticker = string.Empty, Quantity = 0, Price = 0m, Error = string.Empty });
    }

    public ImportDialog(ShareTracker.Logic.ShareService? service = null)
    {
        var loggerFactory = new Serilog.Extensions.Logging.SerilogLoggerFactory(Log.Logger);
        _logger = loggerFactory.CreateLogger<ImportDialog>();
        
        InitializeComponent();
        _service = service;
        DataContext = this;
        if (Rows.Count == 0)
            Rows.Add(new ShareTracker.UI.ViewModels.ImportRowViewModel { Row = 0, Include = false, Date = string.Empty, Side = string.Empty, Ticker = string.Empty, Quantity = 0, Price = 0m, Error = string.Empty });
    }

    private async void SelectCsv_Click(object? sender, RoutedEventArgs e)
    {
        _logger.LogInformation("Opening CSV file selection dialog");
        try
        {
            var dlg = new OpenFileDialog { AllowMultiple = false, Filters = { new FileDialogFilter { Name = "CSV", Extensions = { "csv" } } } };
            var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
            var res = await dlg.ShowAsync(top!);
            if (res == null || res.Length == 0)
            {
                _logger.LogInformation("CSV file selection cancelled");
                return;
            }
            var path = res[0];
            _logger.LogInformation("CSV file selected: {FilePath}", path);
            this.FindControl<TextBlock>("SelectedPath").Text = path;

            // parse preview using BrokerImporter to get row-level errors
            var previewRows = BrokerImporter.ParsePreviewFromFile(path);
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
            _logger.LogInformation("Parsed {RowCount} rows from CSV", Rows.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error selecting or parsing CSV file");
        }
    }

    private static ShareTracker.Logic.ShareService CreateTempService()
    {
        var loggerFactory = new Serilog.Extensions.Logging.SerilogLoggerFactory(Log.Logger);
        var repo = new ShareTracker.Data.Repository("Data Source=sharetracker.db", loggerFactory.CreateLogger<ShareTracker.Data.Repository>());
        repo.Initialize();
        return new ShareTracker.Logic.ShareService(repo, loggerFactory.CreateLogger<ShareTracker.Logic.ShareService>());
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        _logger.LogInformation("Importing selected trades");
        try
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
                .OrderBy(x => x.Parsed.Value)
                .ThenBy(x => x.Vm.Row)
                .ToList();

            _logger.LogInformation("Persisting {Count} trades", rowsToPersist.Count);
            
            foreach (var item in rowsToPersist)
            {
                var r = item.Vm;
                var dt = item.Parsed!.Value;
                var side = r.Side.ToUpperInvariant();
                if (side == "BUY") svc.Buy(r.Ticker, dt, r.Quantity, r.Price, 0m);
                else svc.Sell(r.Ticker, dt, r.Quantity, r.Price, 0m);
            }
            
            _logger.LogInformation("Import completed successfully: {Count} trades imported", rowsToPersist.Count);
            Close(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error importing trades");
            throw;
        }
    }
}
