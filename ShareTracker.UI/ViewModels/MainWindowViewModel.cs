using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ShareTracker.UI.ViewModels
{
    public partial class MainWindowViewModel : ViewModelBase
    {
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

    public ObservableCollection<ShareTracker.Data.AllocationAuditDto> Allocations { get; } = new();

    public ObservableCollection<TickerSummary> AllocationSummary { get; } = new();

    [ObservableProperty]
    private decimal allocationTotalPnl;

    public ObservableCollection<string> FiscalYears { get; } = new();

    [ObservableProperty]
    private string selectedPeriod = "All";

    [ObservableProperty]
    private int selectedTabIndex = 0; // 0 = Portfolio

        // View visibility toggles
        [ObservableProperty]
        private bool isToolbarVisible = true;

        [ObservableProperty]
        private bool isStatusBarVisible = true;

        public ICommand ApplyFilterCommand { get; }
        public CommunityToolkit.Mvvm.Input.IAsyncRelayCommand AddTradeCommand { get; }
        public CommunityToolkit.Mvvm.Input.IAsyncRelayCommand ImportCommand { get; }
        public CommunityToolkit.Mvvm.Input.IAsyncRelayCommand ExportCommand { get; }
        public CommunityToolkit.Mvvm.Input.IAsyncRelayCommand ShowAllocationAuditCommand { get; }
        public ICommand ToggleToolbarCommand { get; }
        public ICommand ToggleStatusBarCommand { get; }
        public CommunityToolkit.Mvvm.Input.IAsyncRelayCommand UndoCommand { get; }
        public CommunityToolkit.Mvvm.Input.IAsyncRelayCommand RedoCommand { get; }

        private readonly ShareTracker.Logic.ShareService? _service;

        // Undo/redo stacks supporting persistent (service) and in-memory operations
        private readonly System.Collections.Generic.Stack<UndoEntry> _undoStack = new();
        private readonly System.Collections.Generic.Stack<UndoEntry> _redoStack = new();

        // In-memory-only manager for UI back/forward operations
        private readonly Services.UndoRedoManager<UndoEntry> _inMemoryManager = new Services.UndoRedoManager<UndoEntry>();

        // Status message for status bar
        [ObservableProperty]
        private string statusMessage = "Ready";

        // Total unrealized P/L shown in status bar
        [ObservableProperty]
        private decimal totalUnrealizedPl = 0m;

        private record UndoEntry(bool IsPersistent, int TradeId, AddTradeResult? Data, TradeViewModel? TvModel);

        // parameterless ctor for designer/sample
        public MainWindowViewModel()
        {
            ApplyFilterCommand = new RelayCommand(ApplyFilter);
            // designer commands use simple async wrappers around sync methods
            AddTradeCommand = new AsyncRelayCommand(OnAddTradeAsync);
            ImportCommand = new AsyncRelayCommand(() => Task.CompletedTask);
            ExportCommand = new AsyncRelayCommand(OnExportAsync);
            ShowAllocationAuditCommand = new AsyncRelayCommand(OnShowAllocationAuditAsync);
            ToggleToolbarCommand = new RelayCommand(() => IsToolbarVisible = !IsToolbarVisible);
            ToggleStatusBarCommand = new RelayCommand(() => IsStatusBarVisible = !IsStatusBarVisible);
            UndoCommand = new AsyncRelayCommand(() => Task.Run(() => OnUndo()), () => CanUndo());
            RedoCommand = new AsyncRelayCommand(() => Task.Run(() => OnRedo()), () => CanRedo());
            // monitor in-memory manager state to update command enabled state
            _inMemoryManager.StateChanged += () => { UndoCommand.NotifyCanExecuteChanged(); RedoCommand.NotifyCanExecuteChanged(); };
            PopulateFiscalYears();
            LoadSampleTrades();
            LoadSampleAllocations();
            ApplyFilter();
        }

        private async Task LoadTradesFromServiceAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            if (_service == null) return;
            var from = new DateTime(1900, 1, 1);
            var to = new DateTime(9999, 12, 31);
            var items = await Task.Run(() => _service.GetTradesWithTickerInRange(from, to), cancellationToken).ConfigureAwait(false);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                Trades.Clear();
                foreach (var (trade, ticker) in items)
                {
                    Trades.Add(new TradeViewModel(trade.Id, ticker, trade.Side, trade.TradeDate, trade.Quantity, trade.PriceAud, trade.BrokerageAud));
                }
            });
        }

        // ctor for runtime - inject ShareService
        public MainWindowViewModel(ShareTracker.Logic.ShareService service)
        {
            _service = service;
            ApplyFilterCommand = new RelayCommand(ApplyFilter);
            AddTradeCommand = new AsyncRelayCommand(OnAddTradeAsync);
            ImportCommand = new AsyncRelayCommand(OnImportAsync);
            ExportCommand = new AsyncRelayCommand(OnExportAsync);
            ShowAllocationAuditCommand = new AsyncRelayCommand(OnShowAllocationAuditAsync);
            ToggleToolbarCommand = new RelayCommand(() => IsToolbarVisible = !IsToolbarVisible);
            ToggleStatusBarCommand = new RelayCommand(() => IsStatusBarVisible = !IsStatusBarVisible);
            UndoCommand = new AsyncRelayCommand(OnUndo, () => CanUndo());
            RedoCommand = new AsyncRelayCommand(OnRedoAsync, () => CanRedo());
            // monitor in-memory manager state to update command enabled state
            _inMemoryManager.StateChanged += () => { UndoCommand.NotifyCanExecuteChanged(); RedoCommand.NotifyCanExecuteChanged(); };
            _ = InitializeAsync();
        }

        private Task InitializeAsync() => Task.Run(async () =>
        {
            try
            {
                await LoadTradesFromServiceAsync().ConfigureAwait(false);
                await LoadPortfolioAsync().ConfigureAwait(false);
                await LoadAllocationsAsync().ConfigureAwait(false);
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { PopulateFiscalYears(); ApplyFilter(); });
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "InitializeAsync failed");
                // ignore but log for diagnostics
            }
        });

        private async Task OnImportAsync()
        {
            var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
            var dlg = new ShareTracker.UI.Views.ImportDialog(_service);
            var res = await dlg.ShowDialog<bool?>(top!);
            if (res == true)
            {
                // reload from service
                await LoadTradesFromServiceAsync().ConfigureAwait(false);
                await LoadPortfolioAsync().ConfigureAwait(false);
                await LoadAllocationsAsync().ConfigureAwait(false);
                // apply filter on UI thread
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ApplyFilter());
                // If AllocationAuditWindow is open, refresh its rows so allocations from the import are visible
                try
                {
                    var desktop = App.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
                    if (desktop != null && _service != null)
                    {
                        var rows = await Task.Run(() => _service.GetAllocationsAudit()).ConfigureAwait(false);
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
                    Serilog.Log.Warning(ex, "Error refreshing AllocationAuditWindow rows after import");
                }
            }
        }

        private async Task OnShowAllocationAuditAsync()
        {
            // Show all allocations by default (pass a specific sell txn id only when explicitly needed)
            // Previously we tried to infer a sellTxnId from the selection which can cause the window to show
            // only allocations for that single sell. To inspect all allocations use no filter.
            var rows = _service == null ? new System.Collections.Generic.List<ShareTracker.Data.AllocationAuditDto>() : await Task.Run(() => _service.GetAllocationsAudit()).ConfigureAwait(false);
            var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
            if (top == null) return;
            
            var win = new ShareTracker.UI.Views.AllocationAuditWindow();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => win.SetRows(rows));
            await win.ShowDialog(top);
        }

        private void LoadSampleTrades()
        {
            Trades.Add(new TradeViewModel(1, "BHP", "BUY", new DateTime(2025,7,10), 100, 40m, 0m));
            Trades.Add(new TradeViewModel(2, "BHP", "BUY", new DateTime(2025,9,1), 50, 42m, 0m));
            Trades.Add(new TradeViewModel(3, "BHP", "SELL", new DateTime(2026,2,15), 120, 45m, 0m));
        }

        private async Task LoadPortfolioAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            if (_service == null) return;
            try
            {
                using var cts = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(10));
                var rows = await _service.GetPortfolioSummaryAsync(cts.Token).ConfigureAwait(false);
                // marshal back to UI thread when updating collection
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    Portfolio.Clear();
                    foreach (var r in rows)
                        Portfolio.Add(r);
                    // compute total unrealized P/L
                    TotalUnrealizedPl = Portfolio.Sum(p => p.ProfitLossAmount ?? 0m);
                });
            }
            catch
            {
                // on failure leave portfolio empty
            }
        }

        private async Task LoadAllocationsAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            if (_service == null) return;
            var allRows = await Task.Run(() => _service.GetAllocationsAudit(), cancellationToken).ConfigureAwait(false);

            // Apply date filter based on SellDate
            var filtered = allRows.AsEnumerable();
            if (FromDate != null)
            {
                var f = FromDate.Value.Date;
                filtered = filtered.Where(r => r.SellDate.Date >= f);
            }
            if (ToDate != null)
            {
                var t = ToDate.Value.Date;
                filtered = filtered.Where(r => r.SellDate.Date <= t);
            }
            
            var rowsToShow = filtered.ToList();
            
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                Allocations.Clear();
                foreach (var r in rowsToShow)
                    Allocations.Add(r);
                AllocationTotalPnl = rowsToShow.Sum(r => r.RealizedPnl);

            
            // Build summary by ticker
            AllocationSummary.Clear();
            var groups = rowsToShow
                .GroupBy(r => r.Ticker)
                .Select(g => new TickerSummary(
                    g.Key,
                    g.Sum(x => x.RealizedPnl),
                    g.Sum(x => x.HoldingDays > 365 ? x.RealizedPnl * 0.5m : x.RealizedPnl)))
                .OrderBy(s => s.Ticker);

                foreach (var s in groups)
                    AllocationSummary.Add(s);
            });
        }

        private void LoadSampleAllocations()
        {
            // Sample data for designer mode
            Allocations.Clear();
            AllocationSummary.Clear();
            AllocationTotalPnl = 0m;
        }

        private void PopulateFiscalYears()
        {
            FiscalYears.Clear();
            FiscalYears.Add("All");
            
            if (_service != null)
            {
                var allRows = _service.GetAllocationsAudit();
                var years = new System.Collections.Generic.SortedSet<string>();
                foreach (var r in allRows)
                {
                    var sell = r.SellDate;
                    // Australian fiscal year: July 1 to June 30
                    var fyStart = (sell.Month >= 7) ? sell.Year : sell.Year - 1;
                    var label = $"FY {fyStart}-{(fyStart + 1) % 100:D2}";
                    years.Add(label);
                }
                foreach (var y in years.Reverse())
                    FiscalYears.Add(y);
            }
            
            FiscalYears.Add("Custom...");
            SelectedPeriod = "All";
        }

        partial void OnSelectedPeriodChanged(string value)
        {
            if (value == "All")
            {
                FromDate = null;
                ToDate = null;
            }
            else if (value == "Custom...")
            {
                _ = ShowCustomDateRangeDialogAsync();
            }
            else if (value.StartsWith("FY "))
            {
                // Parse FY YYYY-YY format
                var parts = value.Substring(3).Split('-');
                if (parts.Length >= 1 && int.TryParse(parts[0], out var startYear))
                {
                    FromDate = new DateTimeOffset(new DateTime(startYear, 7, 1));
                    ToDate = new DateTimeOffset(new DateTime(startYear + 1, 6, 30));
                }
            }
        }

        private async Task ShowCustomDateRangeDialogAsync()
        {
            var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
            if (top == null) return;
            
            var dlg = new ShareTracker.UI.Views.DateRangeDialog(FromDate, ToDate);
            var result = await dlg.ShowDialog<bool?>(top);
            
            if (result == true)
            {
                FromDate = dlg.FromDate;
                ToDate = dlg.ToDate;
                // Update status to show the custom range
                if (FromDate != null || ToDate != null)
                {
                    var fromStr = FromDate?.ToString("yyyy-MM-dd") ?? "...";
                    var toStr = ToDate?.ToString("yyyy-MM-dd") ?? "...";
                    StatusMessage = $"Showing: {fromStr} to {toStr}";
                }
            }
            else
            {
                // User cancelled, revert to All
                SelectedPeriod = "All";
            }
        }

        public void LoadPortfolioDetails(string ticker)
    {
        if (_service == null) return;
            // execute sync repository call off UI thread
            _ = Task.Run(() => _service.GetLotDetailsByTicker(ticker));
        // For now we just log or could expose a Details collection; left as example
    }

        public async Task ExportAllocationsAuditCsv(string? ticker = null)
    {
        if (_service == null) return;
        var rows = await System.Threading.Tasks.Task.Run(() => _service.GetAllocationsAudit(ticker)).ConfigureAwait(false);
        var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
        if (top == null) return;
        
        var options = new FilePickerSaveOptions
        {
            DefaultExtension = "csv",
            FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } }
        };
        var file = await top.StorageProvider.SaveFilePickerAsync(options);
        if (file == null) return;
        
        await using var stream = await file.OpenWriteAsync();
        await using var sw = new System.IO.StreamWriter(stream);
        await sw.WriteLineAsync("AllocationId,SellTxnId,LotId,QtyUsed,Ticker,BuyDate,SellDate,BuyPrice,SellPrice,BuyBrokerage,SellBrokerage,CostPerShare,SellBrokerageAllocated,RealizedPnl,HoldingDays,CreatedAt");
        foreach (var r in rows)
        {
            await sw.WriteLineAsync(string.Join(",",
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
    }

        private void LoadTradesFromService()
        {
            if (_service == null) return;

            // load an extended date range to include all trades
            var from = new DateTime(1900, 1, 1);
            var to = new DateTime(9999, 12, 31);
            var items = _service.GetTradesWithTickerInRange(from, to);
            Trades.Clear();
            foreach (var (trade, ticker) in items)
            {
                Trades.Add(new TradeViewModel(trade.Id, ticker, trade.Side, trade.TradeDate, trade.Quantity, trade.PriceAud, trade.BrokerageAud));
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

            // Show most recent trades first
            var ordered = items.OrderByDescending(t => t.TradeDate).ThenByDescending(t => t.Id);
            foreach (var it in ordered)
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
            _ = LoadAllocationsAsync();
        }

        partial void OnToDateChanged(DateTimeOffset? value)
        {
            ApplyFilter();
            _ = LoadAllocationsAsync();
        }

        private async Task OnAddTradeAsync()
        {
            var window = new ShareTracker.UI.Views.AddTradeWindow();
            var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
            if (top == null) return;
            
            var result = await window.ShowDialog<AddTradeResult?>(top);
            if (result is null)
                return;
            try
            {
                if (_service != null)
                {
                    int createdId;
                    if (result.Side == "BUY") createdId = await _service.BuyAsync(result.Ticker, result.Date, result.Quantity, result.Price, result.Brokerage, result.Drp).ConfigureAwait(false);
                    else createdId = await _service.SellAsync(result.Ticker, result.Date, result.Quantity, result.Price, result.Brokerage, result.Drp).ConfigureAwait(false);

                    await LoadTradesFromServiceAsync().ConfigureAwait(false);
                    await LoadPortfolioAsync().ConfigureAwait(false);
                    await LoadAllocationsAsync().ConfigureAwait(false);

                    // Marshal all UI updates back to UI thread to avoid invalid thread access
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        ApplyFilter();
                        // push persistent undo entry
                        _undoStack.Push(new UndoEntry(true, createdId, result, null));
                        _redoStack.Clear();
                        UndoCommand.NotifyCanExecuteChanged();
                        RedoCommand.NotifyCanExecuteChanged();
                        StatusMessage = "Trade added successfully.";
                    });
                }
                else
                {
                    // In-memory mode (designer/sample) - add trade locally and support undo/redo
                    var nextId = Trades.Any() ? Trades.Max(t => t.Id) + 1 : 1;
                    var tvm = new TradeViewModel(nextId, result.Ticker, result.Side, result.Date, result.Quantity, result.Price, result.Brokerage);

                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        Trades.Add(tvm);
                        ApplyFilter();
                        var entry = new UndoEntry(false, tvm.Id, null, tvm);
                        _undoStack.Push(entry);
                        _inMemoryManager.Push(entry);
                        UndoCommand.NotifyCanExecuteChanged();
                        RedoCommand.NotifyCanExecuteChanged();
                        StatusMessage = "Trade added (in-memory). Use Undo to revert.";
                    });
                }
            }
            catch (System.Exception ex)
            {
                Serilog.Log.Error(ex, "Failed to add trade");
                // show error dialog on UI thread
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    var info = new ShareTracker.UI.Views.InfoWindow($"Error adding trade: {ex.Message}");
                    await info.ShowDialog(top);
                });
            }
        }

        private bool CanUndo() => _undoStack.Count > 0 || _inMemoryManager.CanUndo;

        private async Task OnUndo()
        {
            if (!CanUndo()) return;
            var entry = _undoStack.Pop();
            if (entry.IsPersistent && _service != null)
            {
                try
                {
                    await _service.DeleteTradeAsync(entry.TradeId).ConfigureAwait(false);
                    await LoadTradesFromServiceAsync().ConfigureAwait(false);
                    await LoadPortfolioAsync().ConfigureAwait(false);
                    await LoadAllocationsAsync().ConfigureAwait(false);
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ApplyFilter());
                    _redoStack.Push(entry);
                    StatusMessage = "Undo completed (trade removed).";
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning(ex, "Undo failed for trade {TradeId}", entry.TradeId);
                    StatusMessage = $"Undo failed: {ex.Message}";
                    // push back to undo stack to avoid loss
                    _undoStack.Push(entry);
                }
            }
            else if (!entry.IsPersistent && entry.TvModel != null)
            {
                // remove in-memory trade
                Trades.Remove(entry.TvModel);
                FilteredTrades.Remove(entry.TvModel);
                _redoStack.Push(entry);
                StatusMessage = "Undo completed (in-memory trade removed).";
            }
            else if (_inMemoryManager.CanUndo)
            {
                var imEntry = _inMemoryManager.Undo();
                if (imEntry != null && imEntry.TvModel != null)
                {
                    Trades.Remove(imEntry.TvModel);
                    FilteredTrades.Remove(imEntry.TvModel);
                    _redoStack.Push(imEntry);
                    StatusMessage = "Undo completed (in-memory trade removed).";
                }
            }

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                UndoCommand.NotifyCanExecuteChanged();
                RedoCommand.NotifyCanExecuteChanged();
            });
        }

        private async System.Threading.Tasks.Task OnUndoAsync()
        {
            await Task.Run(() => OnUndo()).ConfigureAwait(false);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                UndoCommand.NotifyCanExecuteChanged();
                RedoCommand.NotifyCanExecuteChanged();
            });
        }

        private bool CanRedo() => _redoStack.Count > 0 || _inMemoryManager.CanRedo;

        private async Task OnRedo()
        {
            if (!CanRedo()) return;
            var entry = _redoStack.Pop();
                if (entry.IsPersistent && entry.Data != null && _service != null)
            {
                try
                {
                    var r = entry.Data;
                    int createdId = r.Side == "BUY" ? await _service.BuyAsync(r.Ticker, r.Date, r.Quantity, r.Price, r.Brokerage).ConfigureAwait(false) : await _service.SellAsync(r.Ticker, r.Date, r.Quantity, r.Price, r.Brokerage).ConfigureAwait(false);
                    await LoadTradesFromServiceAsync().ConfigureAwait(false);
                    await LoadPortfolioAsync().ConfigureAwait(false);
                    await LoadAllocationsAsync().ConfigureAwait(false);
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ApplyFilter());
                    _undoStack.Push(new UndoEntry(true, createdId, entry.Data, null));
                    StatusMessage = "Redo completed (trade re-created).";
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning(ex, "Redo failed for trade entry");
                    StatusMessage = $"Redo failed: {ex.Message}";
                    _redoStack.Push(entry);
                }
            }
            else if (!entry.IsPersistent && entry.TvModel != null)
            {
                Trades.Add(entry.TvModel);
                ApplyFilter();
                _undoStack.Push(entry);
                StatusMessage = "Redo completed (in-memory trade restored).";
            }
            else if (_inMemoryManager.CanRedo)
            {
                var imEntry = _inMemoryManager.Redo();
                if (imEntry != null && imEntry.TvModel != null)
                {
                    Trades.Add(imEntry.TvModel);
                    ApplyFilter();
                    _undoStack.Push(imEntry);
                    StatusMessage = "Redo completed (in-memory trade restored).";
                }
            }

            UndoCommand.NotifyCanExecuteChanged();
            RedoCommand.NotifyCanExecuteChanged();
        }

        private async System.Threading.Tasks.Task OnRedoAsync()
        {
            await Task.Run(() => OnRedo()).ConfigureAwait(false);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                UndoCommand.NotifyCanExecuteChanged();
                RedoCommand.NotifyCanExecuteChanged();
            });
        }

        private async Task OnExportAsync()
        {
            var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
            if (top == null) return;
            
            var options = new FilePickerSaveOptions
            {
                DefaultExtension = "csv",
                FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } }
            };
            var file = await top.StorageProvider.SaveFilePickerAsync(options);
            if (file == null) return;
            
            await using var stream = await file.OpenWriteAsync();
            await using var sw = new System.IO.StreamWriter(stream);
            
            // choose which grid to export
            if (SelectedTabIndex == 0)
            {
                await sw.WriteLineAsync("Ticker,QtyOpen,AvgPrice,LastPrice,MarketValue");
                foreach (var r in Portfolio)
                {
                    var last = r.LastPrice.HasValue ? r.LastPrice.Value.ToString("F2") : "";
                    var mv = r.MarketValue.HasValue ? r.MarketValue.Value.ToString("F2") : "";
                    var pct = r.ProfitLossPercent.HasValue ? r.ProfitLossPercent.Value.ToString("F2") : "";
                    await sw.WriteLineAsync(string.Join(",", QuoteCsv(r.Ticker), r.QtyOpen.ToString(), r.AvgPrice.ToString("F2"), last, mv, pct));
                }
            }
            else
            {
                await sw.WriteLineAsync("Id,Ticker,Side,Date,Quantity,Price,Brokerage");
                foreach (var t in FilteredTrades)
                    await sw.WriteLineAsync(string.Join(",",
                        t.Id.ToString(),
                        QuoteCsv(t.Ticker),
                        t.Side,
                        t.TradeDate.ToString("yyyy-MM-dd"),
                        t.Quantity.ToString(),
                        t.PriceAud.ToString(),
                        t.BrokerageAud.ToString()));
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

    public class TickerSummary
    {
        public string Ticker { get; set; }
        public decimal Gross { get; set; }
        public decimal Post { get; set; }

        public TickerSummary(string ticker, decimal gross, decimal post)
        {
            Ticker = ticker;
            Gross = gross;
            Post = post;
        }
    }
}
