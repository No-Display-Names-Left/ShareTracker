using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ShareTracker.UI.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
        }

        private void OnExitMenu(object? sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}