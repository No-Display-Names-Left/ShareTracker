using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ShareTracker.UI.ViewModels;

public partial class AddTradeViewModel : ObservableObject
{
    [ObservableProperty]
    private string ticker = string.Empty;
    [ObservableProperty]
    private string tickerError = string.Empty;

    [ObservableProperty]
    private string side = "BUY";

    [ObservableProperty]
    private DateTimeOffset? tradeDate = DateTimeOffset.Now.Date;

    // list of known tickers for ComboBox (not generated)
    public System.Collections.ObjectModel.ObservableCollection<string> KnownTickers { get; } = new();

    // can add ticker when side is BUY
    public bool CanAddTicker => string.Equals(Side, "BUY", StringComparison.OrdinalIgnoreCase);

    [ObservableProperty]
    private string quantity = "0";
    [ObservableProperty]
    private string quantityError = string.Empty;

    [ObservableProperty]
    private string price = "0";
    [ObservableProperty]
    private string priceError = string.Empty;

    [ObservableProperty]
    private string brokerage = "29.95";

    [ObservableProperty]
    private bool drp = true;

    [ObservableProperty]
    private bool brokerageEditable = false;

    public IRelayCommand? OkCommand { get; set; }
    public IRelayCommand? CancelCommand { get; set; }

    public AddTradeViewModel()
    {
        OkCommand = null;
        CancelCommand = null;

        // initialize defaults per new DRP behavior: DRP enabled -> brokerage 0.00 and not editable
        Drp = true;
        Brokerage = "0.00";
        BrokerageEditable = false;
    }

    public AddTradeResult? CreateResult()
    {
        // validate and populate errors
        TickerError = string.Empty;
        QuantityError = string.Empty;
        PriceError = string.Empty;

        var valid = true;
        if (string.IsNullOrWhiteSpace(Ticker))
        {
            TickerError = "Ticker required";
            valid = false;
        }
        // parse and validate numeric inputs
        if (!int.TryParse(Quantity, out var q) || q <= 0)
        {
            QuantityError = "Quantity must be an integer > 0";
            valid = false;
        }
        if (!decimal.TryParse(Price, out var p) || p <= 0)
        {
            PriceError = "Price must be a number > 0";
            valid = false;
        }

        if (!decimal.TryParse(Brokerage, out var b))
        {
            // treat invalid brokerage as 0
            b = 0m;
        }

        if (!valid) return null;
        // get date component from nullable DateTimeOffset
        var dt = TradeDate.HasValue ? TradeDate.Value.DateTime.Date : DateTime.Today;
        return new AddTradeResult(Ticker.Trim(), Side, dt, q, p, b, Drp);
    }

    partial void OnSideChanged(string value)
    {
        // notify computed property changed
        OnPropertyChanged(nameof(CanAddTicker));
    }

    partial void OnDrpChanged(bool value)
    {
        // when DRP enabled, default brokerage to 0.00 and make non-editable
        if (value)
        {
            Brokerage = "0.00";
            BrokerageEditable = false;
        }
        else
        {
            // when DRP disabled, default brokerage to 4.95 but allow editing
            Brokerage = "4.95";
            BrokerageEditable = true;
        }
    }
}

public record AddTradeResult(string Ticker, string Side, DateTime Date, int Quantity, decimal Price, decimal Brokerage, bool Drp);
