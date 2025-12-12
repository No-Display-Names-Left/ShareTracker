using System;
using System.Collections.Generic;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace ShareTracker.UI.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        LoadVersionInfo();
        LoadComponents();
    }

    private void LoadVersionInfo()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version;
        var versionString = version != null 
            ? $"Version {version.Major}.{version.Minor}.{version.Build}" 
            : "Version 1.0.0";

        var versionText = this.FindControl<TextBlock>("VersionText");
        if (versionText != null)
        {
            versionText.Text = versionString;
        }
    }

    private void LoadComponents()
    {
        var componentsList = this.FindControl<StackPanel>("ComponentsList");
        if (componentsList == null) return;

        var components = GetInstalledComponents();

        foreach (var component in components)
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8
            };

            var nameText = new TextBlock
            {
                Text = component.Name,
                Width = 200,
                FontWeight = FontWeight.SemiBold
            };

            var versionText = new TextBlock
            {
                Text = component.Version,
                Foreground = new SolidColorBrush(Color.Parse("#666"))
            };

            panel.Children.Add(nameText);
            panel.Children.Add(versionText);
            componentsList.Children.Add(panel);
        }
    }

    private static List<ComponentInfo> GetInstalledComponents()
    {
        var components = new List<ComponentInfo>();

        // App version
        var appAssembly = Assembly.GetExecutingAssembly();
        var appVersion = appAssembly.GetName().Version;
        components.Add(new ComponentInfo(
            "ASX Portfolio Manager",
            appVersion != null ? $"{appVersion.Major}.{appVersion.Minor}.{appVersion.Build}" : "1.0.0"));

        // .NET Runtime
        components.Add(new ComponentInfo(
            ".NET Runtime",
            Environment.Version.ToString()));

        // Try to get Avalonia version
        var avaloniaVersion = GetPackageVersion("Avalonia");
        if (avaloniaVersion != null)
        {
            components.Add(new ComponentInfo("Avalonia UI", avaloniaVersion));
        }

        // Try to get Microsoft.Data.Sqlite version
        var sqliteVersion = GetPackageVersion("Microsoft.Data.Sqlite");
        if (sqliteVersion != null)
        {
            components.Add(new ComponentInfo("Microsoft.Data.Sqlite", sqliteVersion));
        }

        // Try to get CommunityToolkit.Mvvm version
        var mvvmVersion = GetPackageVersion("CommunityToolkit.Mvvm");
        if (mvvmVersion != null)
        {
            components.Add(new ComponentInfo("CommunityToolkit.Mvvm", mvvmVersion));
        }

        // Try to get Serilog version
        var serilogVersion = GetPackageVersion("Serilog");
        if (serilogVersion != null)
        {
            components.Add(new ComponentInfo("Serilog", serilogVersion));
        }

        return components;
    }

    private static string? GetPackageVersion(string packageName)
    {
        try
        {
            // Try to find the assembly by name pattern
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var name = assembly.GetName().Name;
                if (name != null && name.Equals(packageName, StringComparison.OrdinalIgnoreCase))
                {
                    var version = assembly.GetName().Version;
                    if (version != null)
                    {
                        return $"{version.Major}.{version.Minor}.{version.Build}";
                    }
                }
            }
        }
        catch
        {
            // Ignore errors when trying to get package versions
        }

        return null;
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private record ComponentInfo(string Name, string Version);
}
