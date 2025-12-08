using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Serilog;

namespace ShareTracker.UI.ViewModels
{
    public partial class MainWindowViewModel : ViewModelBase
    {
        private readonly ILogger<MainWindowViewModel>? _logger;
        
        public string Greeting { get; } = "Welcome to Avalonia!";

        public ObservableCollection<string> Sides { get; } = new() { "ALL", "BUY", "SELL" };

        [ObservableProperty]
        private string selectedSide = "ALL";

        [ObservableProperty]
        private DateTimeOffset? fromDate = null;

        [ObservableProperty]
        private DateTimeOffset? toDate = null;

        public ObservableCollection<TradeViewModel> Trades { get; } = new();

        public ObservableCollection<TradeViewModel> FilteredTrades { get; } = new();

    public ObservableCollection<ShareTracker.Data.PortfolioRow> Portfolio { get; } = new();

    [ObservableProperty]
    private int selectedTabIndex = 0; // 0 = Portfolio

        public ICommand ApplyFilterCommand { get; }
        public ICommand AddTradeCommand { get; }
        public ICommand ImportCommand { get; }
        public ICommand ExportCommand { get; }
        public ICommand ShowAllocationAuditCommand { get; }

        private readonly ShareTracker.Logic.ShareService? _service;

        // parameterless ctor for designer/sample
        public MainWindowViewModel()
        {
            ApplyFilterCommand = new RelayCommand(ApplyFilter);
            AddTradeCommand = new RelayCommand(OnAddTrade);
            ImportCommand = new RelayCommand(OnImport);
            ExportCommand = new RelayCommand(OnExport);
            ShowAllocationAuditCommand = new RelayCommand(OnShowAllocationAudit);
            LoadSampleTrades();
            ApplyFilter();
        }

        // ctor for runtime - inject ShareService
        public MainWindowViewModel(ShareTracker.Logic.ShareService service)
        {
            _service = service;
            var loggerFactory = new Serilog.Extensions.Logging.SerilogLoggerFactory(Log.Logger);
            _logger = loggerFactory.CreateLogger<MainWindowViewModel>();
            _logger.LogInformation("MainWindowViewModel initialized");
            
            ApplyFilterCommand = new RelayCommand(ApplyFilter);
            AddTradeCommand = new RelayCommand(OnAddTrade);
            ImportCommand = new RelayCommand(OnImport);
            ExportCommand = new RelayCommand(OnExport);
            ShowAllocationAuditCommand = new RelayCommand(OnShowAllocationAudit);
            
            try
            {
                LoadTradesFromService();
                LoadPortfolio();
                ApplyFilter();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during MainWindowViewModel initialization");
            }
        }

        private async void OnImport()
        {
            _logger?.LogInformation("Import dialog opening");
            var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
            var dlg = new ShareTracker.UI.Views.ImportDialog(_service);
            var res = await dlg.ShowDialog<bool?>(top!);
            if (res == true)
            {
                _logger?.LogInformation("Import completed, reloading data");
                try
                {
                    // reload from service
                    LoadTradesFromService();
                    LoadPortfolio();
                    ApplyFilter();
                    // If AllocationAuditWindow is open, refresh its rows so allocations from the import are visible
                    try
                    {
                        var desktop = App.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
                        if (desktop != null && _service != null)
                        {
                            var rows = _service.GetAllocationsAudit();
                            foreach (var w in desktop.Windows)
                            {
                                if (w is ShareTracker.UI.Views.AllocationAuditWindow aw)
                                {
                                    aw.SetRows(rows);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Failed to refresh AllocationAuditWindow after import");
                        // ignore any UI refresh errors
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error reloading data after import");
                }
            }
            else
            {
                _logger?.LogInformation("Import cancelled by user");
            }
        }

        private async void OnShowAllocationAudit()
        {
            _logger?.LogInformation("Opening Allocation Audit window");
            try
            {
                // Show all allocations by default (pass a specific sell txn id only when explicitly needed)
                // Previously we tried to infer a sellTxnId from the selection which can cause the window to show
                // only allocations for that single sell. To inspect all allocations use no filter.
                var rows = _service?.GetAllocationsAudit();
                var top = App.Current.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null!;
                var win = new ShareTracker.UI.Views.AllocationAuditWindow();
                win.SetRows(rows ?? new System.Collections.Generic.List<ShareTracker.Data.AllocationAuditDto>());
                await win.ShowDialog(top);
                _logger?.LogInformation("Allocation Audit window closed");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error opening Allocation Audit window");
            }
        }

        private void LoadSampleTrades()
        {
            Trades.Add(new TradeViewModel(1, "BHP", "BUY", new DateTime(2025,7,10), 100, 40m, 0m));
            Trades.Add(new TradeViewModel(2, "BHP", "BUY", new DateTime(2025,9,1), 50, 42m, 0m));
            Trades.Add(new TradeViewModel(3, "BHP", "SELL", new DateTime(2026,2,15), 120, 45m, 0m));
        }

        private void LoadPortfolio()
        {
            if (_service == null) return;
            _logger?.LogDebug("Loading portfolio");
            try
            {
                Portfolio.Clear();
                var rows = _service.GetPortfolioSummary();
                foreach (var r in rows)
                    Portfolio.Add(r);
                _logger?.LogDebug("Portfolio loaded: {Count} positions", Portfolio.Count);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error loading portfolio");
            }
        }

    public void LoadPortfolioDetails(string ticker)
    {
        if (_service == null) return;
        var lots = _service.GetLotDetailsByTicker(ticker);
        // For now we just log or could expose a Details collection; left as example
    }

    public void ExportAllocationsAuditCsv(string? ticker = null)
    {
        if (_service == null) return;
        var rows = _service.GetAllocationsAudit(ticker);
        var sfd = new Avalonia.Controls.SaveFileDialog { DefaultExtension = "csv", Filters = { new Avalonia.Controls.FileDialogFilter { Name = "CSV", Extensions = { "csv" } } } };
        var top = App.Current.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null!;
        var pathTask = sfd.ShowAsync(top);
        pathTask.ContinueWith(t =>
        {
            var path = t.Result;
            if (string.IsNullOrEmpty(path)) return;
            using var sw = new System.IO.StreamWriter(path);
            sw.WriteLine("AllocationId,SellTxnId,LotId,QtyUsed,Ticker,BuyDate,SellDate,BuyPrice,SellPrice,BuyBrokerage,SellBrokerage,CostPerShare,SellBrokerageAllocated,RealizedPnl,HoldingDays,CreatedAt");
            foreach (var r in rows)
            {
                sw.WriteLine(string.Join(",",
                    r.AllocationId,
                    r.SellTxnId,
                    r.LotId,
                    r.QtyUsed,
                    QuoteCsv(r.Ticker),
                    r.BuyDate.ToString("yyyy-MM-dd"),
                    r.SellDate.ToString("yyyy-MM-dd"),
                    r.BuyPrice,
                    r.SellPrice,
                    r.BuyBrokerage,
                    r.SellBrokerage,
                    r.CostPerShare,
                    r.SellBrokerageAllocated,
                    r.RealizedPnl,
                    r.HoldingDays,
                    r.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss")));
            }
        });
    }

        private void LoadTradesFromService()
        {
            if (_service == null) return;
            _logger?.LogDebug("Loading trades from service");
            try
            {
                // load an extended date range to include all trades
                var from = new DateTime(1900, 1, 1);
                var to = new DateTime(9999, 12, 31);
                var items = _service.GetTradesWithTickerInRange(from, to);
                Trades.Clear();
                foreach (var (trade, ticker) in items)
                {
                    Trades.Add(new TradeViewModel(trade.Id, ticker, trade.Side, trade.TradeDate, trade.Quantity, trade.PriceAud, trade.BrokerageAud));
                }
                _logger?.LogDebug("Trades loaded: {Count} trades", Trades.Count);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error loading trades from service");
            }
        }

        private void ApplyFilter()
        {
            FilteredTrades.Clear();
            var items = Trades.AsEnumerable();
            if (!string.Equals(SelectedSide, "ALL", StringComparison.OrdinalIgnoreCase))
                items = items.Where(t => string.Equals(t.Side, SelectedSide, StringComparison.OrdinalIgnoreCase));
            if (FromDate != null)
            {
                var f = FromDate.Value.Date;
                items = items.Where(t => t.TradeDate.Date >= f);
            }
            if (ToDate != null)
            {
                var tt = ToDate.Value.Date;
                items = items.Where(t => t.TradeDate.Date <= tt);
            }

            foreach (var it in items)
                FilteredTrades.Add(it);
        }

        // Auto-apply filter when selection or date range changes in the UI
        partial void OnSelectedSideChanged(string value)
        {
            ApplyFilter();
        }

        partial void OnFromDateChanged(DateTimeOffset? value)
        {
            ApplyFilter();
        }

        partial void OnToDateChanged(DateTimeOffset? value)
        {
            ApplyFilter();
        }

        private async void OnAddTrade()
        {
            _logger?.LogInformation("Opening Add Trade dialog");
            var window = new ShareTracker.UI.Views.AddTradeWindow();
            var top = App.Current.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null!;
            var result = await window.ShowDialog<AddTradeResult?>(top);
            if (result is null)
            {
                _logger?.LogInformation("Add Trade cancelled by user");
                return;
            }

            try
            {
                if (_service != null)
                {
                    _logger?.LogInformation("Adding trade: Ticker={Ticker}, Side={Side}, Quantity={Quantity}", 
                        result.Ticker, result.Side, result.Quantity);
                    
                    if (result.Side == "BUY") _service.Buy(result.Ticker, result.Date, result.Quantity, result.Price, result.Brokerage);
                    else _service.Sell(result.Ticker, result.Date, result.Quantity, result.Price, result.Brokerage);

                    LoadTradesFromService();
                    LoadPortfolio();
                    ApplyFilter();
                    
                    _logger?.LogInformation("Trade added successfully: Ticker={Ticker}, Side={Side}", result.Ticker, result.Side);

                    var info = new ShareTracker.UI.Views.InfoWindow("Trade added successfully.");
                    await info.ShowDialog(top);
                }
            }
            catch (System.Exception ex)
            {
                _logger?.LogError(ex, "Error adding trade: Ticker={Ticker}, Side={Side}, Quantity={Quantity}", 
                    result.Ticker, result.Side, result.Quantity);
                var info = new ShareTracker.UI.Views.InfoWindow($"Error adding trade: {ex.Message}");
                await info.ShowDialog(top);
            }
        }

        private async void OnExport()
        {
            _logger?.LogInformation("Exporting data: TabIndex={TabIndex}", SelectedTabIndex);
            try
            {
                // choose which grid to export
                if (SelectedTabIndex == 0)
                {
                    var sfd = new Avalonia.Controls.SaveFileDialog { DefaultExtension = "csv", Filters = { new Avalonia.Controls.FileDialogFilter { Name = "CSV", Extensions = { "csv" } } } };
                    var top = App.Current.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null!;
                    var path = await sfd.ShowAsync(top);
                    if (string.IsNullOrEmpty(path))
                    {
                        _logger?.LogInformation("Export cancelled by user");
                        return;
                    }

                    using var sw = new System.IO.StreamWriter(path);
                    sw.WriteLine("Ticker,QtyOpen,AvgPrice");
                    foreach (var r in Portfolio)
                        sw.WriteLine(string.Join(",", QuoteCsv(r.Ticker), r.QtyOpen.ToString(), r.AvgPrice.ToString()));
                    _logger?.LogInformation("Portfolio exported successfully to {FilePath}", path);
                }
                else
                {
                    var sfd = new Avalonia.Controls.SaveFileDialog { DefaultExtension = "csv", Filters = { new Avalonia.Controls.FileDialogFilter { Name = "CSV", Extensions = { "csv" } } } };
                    var top = App.Current.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null!;
                    var path = await sfd.ShowAsync(top);
                    if (string.IsNullOrEmpty(path))
                    {
                        _logger?.LogInformation("Export cancelled by user");
                        return;
                    }

                    using var sw = new System.IO.StreamWriter(path);
                    sw.WriteLine("Id,Ticker,Side,Date,Quantity,Price,Brokerage");
                    foreach (var t in FilteredTrades)
                        sw.WriteLine(string.Join(",",
                            t.Id.ToString(),
                            QuoteCsv(t.Ticker),
                            t.Side,
                            t.TradeDate.ToString("yyyy-MM-dd"),
                            t.Quantity.ToString(),
                            t.PriceAud.ToString(),
                            t.BrokerageAud.ToString()));
                    _logger?.LogInformation("Trades exported successfully to {FilePath}", path);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error exporting data");
            }
        }

        private static string QuoteCsv(string s)
        {
            if (s == null) return "";
            if (s.Contains(',') || s.Contains('"') || s.Contains('\n'))
                return '"' + s.Replace("\"", "\"\"") + '"';
            return s;
        }
    }

    public sealed record TradeViewModel(int Id, string Ticker, string Side, DateTime TradeDate, int Quantity, decimal PriceAud, decimal BrokerageAud);
}
