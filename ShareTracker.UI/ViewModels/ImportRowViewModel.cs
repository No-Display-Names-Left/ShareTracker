using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia.Media;

namespace ShareTracker.UI.ViewModels;

public partial class ImportRowViewModel : ObservableObject
{
    [ObservableProperty]
    private int row;

    [ObservableProperty]
    private string date = string.Empty; // editable text like "2025-01-01"

    [ObservableProperty]
    private string side = string.Empty; // BUY or SELL

    [ObservableProperty]
    private string ticker = string.Empty;

    [ObservableProperty]
    private int quantity;

    [ObservableProperty]
    private decimal price;

    [ObservableProperty]
    private bool include = true;

    [ObservableProperty]
    private string error = string.Empty;

    // Background brush for the row; set by importer to indicate success (green) or error (red)
    [ObservableProperty]
    private IBrush? rowBackground = Brushes.Transparent;
}
