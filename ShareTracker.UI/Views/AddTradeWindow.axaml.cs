using Avalonia.Controls;
using Avalonia.Interactivity;
using System;
using ShareTracker.UI.ViewModels;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace ShareTracker.UI.Views;

public partial class AddTradeWindow : Window
{
    public AddTradeWindow()
    {
        InitializeComponent();
        var vm = new AddTradeViewModel();
        // populate tickers from repository if available via App's service
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d && d.MainWindow is not null)
        {
            try
            {
                // locate MainWindow's DataContext to access the service
                var mw = d.MainWindow.DataContext as ShareTracker.UI.ViewModels.MainWindowViewModel;
                var serviceField = typeof(ShareTracker.UI.ViewModels.MainWindowViewModel)
                    .GetField("_service", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var svc = serviceField?.GetValue(mw) as ShareTracker.Logic.ShareService;
                if (svc != null)
                {
                    var rows = svc.GetPortfolioSummaryAsync().GetAwaiter().GetResult();
                    foreach (var r in rows)
                        vm.KnownTickers.Add(r.Ticker);
                }
            }
            catch
            {
                // ignore
            }
        }
        DataContext = vm;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        var vm = DataContext as AddTradeViewModel;
        var res = vm?.CreateResult();
        if (res is null)
        {
            // validation failed; keep dialog open so user can fix inputs
            return;
        }

        Close(res);
    }
}
