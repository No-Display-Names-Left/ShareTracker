using System;
using System.Diagnostics;
using System.IO;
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
            try
            {
                Serilog.Log.Information("Application exit requested from UI");
            }
            catch
            {
            }
            Close();
        }

        private void OnAboutMenu(object? sender, RoutedEventArgs e)
        {
            var aboutWindow = new AboutWindow();
            aboutWindow.ShowDialog(this);
        }

        private void OnDocumentationMenu(object? sender, RoutedEventArgs e)
        {
            var docsPath = Path.Combine(AppContext.BaseDirectory, "docs", "index.html");

            if (File.Exists(docsPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = docsPath,
                    UseShellExecute = true
                });
            }
        }

        private void OnShowLogMenu(object? sender, RoutedEventArgs e)
        {
            var logWindow = new LogViewerWindow();
            logWindow.ShowDialog(this);
        }
    }
}