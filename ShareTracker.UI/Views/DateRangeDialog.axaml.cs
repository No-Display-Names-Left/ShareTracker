using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using System;

namespace ShareTracker.UI.Views;

public partial class DateRangeDialog : Window
{
    public DateTimeOffset? FromDate { get; private set; }
    public DateTimeOffset? ToDate { get; private set; }

    public DateRangeDialog()
    {
        InitializeComponent();
    }

    public DateRangeDialog(DateTimeOffset? initialFrom, DateTimeOffset? initialTo) : this()
    {
        var fromPicker = this.FindControl<DatePicker>("FromDatePicker");
        var toPicker = this.FindControl<DatePicker>("ToDatePicker");
        
        if (fromPicker != null)
            fromPicker.SelectedDate = initialFrom;
        if (toPicker != null)
            toPicker.SelectedDate = initialTo;
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        var fromPicker = this.FindControl<DatePicker>("FromDatePicker");
        var toPicker = this.FindControl<DatePicker>("ToDatePicker");
        var errorText = this.FindControl<TextBlock>("ErrorText");

        var from = fromPicker?.SelectedDate;
        var to = toPicker?.SelectedDate;

        if (from == null && to == null)
        {
            if (errorText != null)
                errorText.Text = "Please select at least one date.";
            return;
        }

        if (from != null && to != null && from > to)
        {
            if (errorText != null)
                errorText.Text = "From date must be before To date.";
            return;
        }

        FromDate = from;
        ToDate = to;
        Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
