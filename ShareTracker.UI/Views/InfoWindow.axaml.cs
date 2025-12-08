using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ShareTracker.UI.Views;

public partial class InfoWindow : Window
{
    public InfoWindow()
    {
        InitializeComponent();
    }

    public InfoWindow(string message) : this()
    {
        var tb = this.FindControl<TextBlock>("MessageText");
        if (tb != null) tb.Text = message;
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void InitializeComponent() { }
}
