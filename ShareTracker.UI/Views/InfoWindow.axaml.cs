using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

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
        if (tb != null)
            Dispatcher.UIThread.Post(() => tb.Text = message);
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
