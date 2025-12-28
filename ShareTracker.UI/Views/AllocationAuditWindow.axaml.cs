using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using System;
using System.Linq;
using Avalonia.Markup.Xaml;
using ShareTracker.Data;

namespace ShareTracker.UI.Views;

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

public partial class AllocationAuditWindow : Window
{
    public AllocationAuditWindow()
    {
        InitializeComponent();
    }

    private async void ExportFiscalPnl_Click(object? sender, RoutedEventArgs e)
    {
        // export summary grid data for selected fiscal year
        var combo = this.FindControl<ComboBox>("FiscalYearCombo");
        var selected = combo?.SelectedItem as string ?? "All Years";
        // build SQL range if a specific FY selected
        DateTime? fyStart = null, fyEnd = null;
        if (selected != "All Years")
        {
            var parts = selected.Split('-');
            if (parts.Length >= 1 && int.TryParse(parts[0], out var sy))
            {
                fyStart = new DateTime(sy, 7, 1);
                fyEnd = fyStart.Value.AddYears(1).AddDays(-1);
            }
        }

        // compute summary via repository if available
        try
        {
            var desktop = App.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
            var mw = desktop?.MainWindow?.DataContext as ShareTracker.UI.ViewModels.MainWindowViewModel;
            var serviceField = typeof(ShareTracker.UI.ViewModels.MainWindowViewModel).GetField("_service", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var svc = serviceField?.GetValue(mw) as ShareTracker.Logic.ShareService;
            if (svc == null) return;

            var rows = svc.GetAllocationsAudit();
            var filtered = rows.Where(r => fyStart == null || (r.SellDate >= fyStart && r.SellDate <= fyEnd)).ToList();
            var groups = filtered.GroupBy(r => r.Ticker).Select(g => new TickerSummary(g.Key, g.Sum(x => x.RealizedPnl), g.Sum(x => x.HoldingDays > 365 ? x.RealizedPnl * 0.5m : x.RealizedPnl))).ToList();

            // prompt save using IStorageProvider
            var top = desktop?.MainWindow;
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
            await sw.WriteLineAsync("Ticker,Gross,PostDiscount");
            foreach (var g in groups)
                await sw.WriteLineAsync(string.Join(",", g.Ticker, g.Gross.ToString("F2"), g.Post.ToString("F2")));
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Error exporting fiscal P&L");
            // Surface a simple error dialog to the user
            try
            {
                var top = App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null;
                var info = new ShareTracker.UI.Views.InfoWindow($"Error exporting fiscal P&L: {ex.Message}");
                _ = info.ShowDialog(top);
            }
            catch
            {
                // ignore UI failure
            }
        }
    }

    private System.Collections.Generic.List<AllocationAuditDto>? _pendingRows;
    private System.Collections.Generic.List<AllocationAuditDto>? _allRows;

    public void SetRows(System.Collections.Generic.List<AllocationAuditDto> rows)
    {
        var auditGrid = this.FindControl<DataGrid>("AuditGrid");
        if (auditGrid != null)
        {
            _allRows = rows;
            PopulateFiscalYearsAndApply();
        }
        else
        {
            // If the visual tree hasn't been loaded yet, save and apply after window opens
            _pendingRows = rows;
            this.Opened += AllocationAuditWindow_Opened!;
        }
    }

    private void PopulateFiscalYearsAndApply()
    {
        var combo = this.FindControl<ComboBox>("FiscalYearCombo");
        var totalText = this.FindControl<TextBlock>("TotalPnlText");
        if (combo == null || _allRows == null) return;

        var years = new System.Collections.Generic.SortedSet<string>();
        foreach (var r in _allRows)
        {
            var sell = r.SellDate;
            var fyStart = (sell.Month >= 7) ? sell.Year : sell.Year - 1;
            var label = $"{fyStart}-{(fyStart + 1) % 100:D2}";
            years.Add(label);
        }

        var items = new System.Collections.ObjectModel.ObservableCollection<string>();
        items.Add("All Years");
        foreach (var y in years) items.Add(y);
        combo.ItemsSource = items;
        combo.SelectedIndex = 0;
        ApplyFiscalFilterAndTotals();
    }

    private void FiscalYearCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        ApplyFiscalFilterAndTotals();
    }

    private void ApplyFiscalFilterAndTotals()
    {
        var combo = this.FindControl<ComboBox>("FiscalYearCombo");
        var totalText = this.FindControl<TextBlock>("TotalPnlText");
        var summaryGrid = this.FindControl<DataGrid>("SummaryGrid");
        var auditGrid = this.FindControl<DataGrid>("AuditGrid");
        
        if (_allRows == null || auditGrid == null) return;

        var selected = combo?.SelectedItem as string ?? "All Years";
        System.Collections.Generic.List<AllocationAuditDto> rowsToShow;
        if (selected == "All Years")
        {
            rowsToShow = _allRows;
        }
        else
        {
            var parts = selected.Split('-');
            if (parts.Length >= 1 && int.TryParse(parts[0], out var startYear))
            {
                var fyStart = new DateTime(startYear, 7, 1);
                var fyEnd = fyStart.AddYears(1).AddDays(-1);
                rowsToShow = _allRows.Where(r => r.SellDate >= fyStart && r.SellDate <= fyEnd).ToList();
            }
            else rowsToShow = _allRows;
        }

        auditGrid.ItemsSource = rowsToShow;

        var total = rowsToShow.Sum(r => r.RealizedPnl);
        if (totalText != null)
            totalText.Text = $"Total P&L: {total:F2}";

        // Populate summary grid with per-ticker totals
        if (summaryGrid != null)
        {
            var summary = rowsToShow
                .GroupBy(r => r.Ticker)
                .Select(g => new TickerSummary(
                    g.Key,
                    g.Sum(x => x.RealizedPnl),
                    g.Sum(x => x.HoldingDays > 365 ? x.RealizedPnl * 0.5m : x.RealizedPnl)
                ))
                .ToList();
            summaryGrid.ItemsSource = summary;
        }
    }

    private void AllocationAuditWindow_Opened(object? sender, EventArgs e)
    {
        this.Opened -= AllocationAuditWindow_Opened;
        var auditGrid = this.FindControl<DataGrid>("AuditGrid");
        if (_pendingRows != null && auditGrid != null)
        {
            _allRows = _pendingRows;
            _pendingRows = null;
            PopulateFiscalYearsAndApply();
        }
    }

    private async void Export_Click(object? sender, RoutedEventArgs e)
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
        
        var rows = (AuditGrid.ItemsSource as System.Collections.IEnumerable)?.Cast<AllocationAuditDto>().ToList();
        
        await using var stream = await file.OpenWriteAsync();
        await using var sw = new System.IO.StreamWriter(stream);
        await sw.WriteLineAsync("AllocationId,SellTxnId,LotId,QtyUsed,Ticker,BuyDate,SellDate,BuyPrice,SellPrice,CostPerShare,SellBrokerageAllocated,RealizedPnl,HoldingDays,CreatedAt");
        if (rows != null)
        {
            foreach (var r in rows)
            {
                await sw.WriteLineAsync(string.Join(",",
                    r.AllocationId,
                    r.SellTxnId,
                    r.LotId,
                    r.QtyUsed,
                    Quote(r.Ticker),
                    r.BuyDate.ToString("yyyy-MM-dd"),
                    r.SellDate.ToString("yyyy-MM-dd"),
                    r.BuyPrice,
                    r.SellPrice,
                    r.CostPerShare,
                    r.SellBrokerageAllocated,
                    r.RealizedPnl,
                    r.HoldingDays,
                    r.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss")));
            }
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private static string Quote(string s)
    {
        if (s == null) return "";
        if (s.Contains(',') || s.Contains('"') || s.Contains('\n')) return '"' + s.Replace("\"", "\"\"") + '"';
        return s;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
