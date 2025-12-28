using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace ShareTracker.UI.Views;

public partial class LogViewerWindow : Window
{
    private string? _logFilePath;

    public LogViewerWindow()
    {
        InitializeComponent();
        LoadLogFile();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void LoadLogFile()
    {
        try
        {
            // Get the log directory in LocalApplicationData
            var logDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ShareTracker",
                "Logs");

            // Find the most recent log file matching the pattern sharetracker-YYYYMMDD.log
            if (Directory.Exists(logDirectory))
            {
                var logFiles = Directory.GetFiles(logDirectory, "sharetracker-*.log")
                    .Select(f => new FileInfo(f))
                    .OrderByDescending(fi => fi.LastWriteTimeUtc)
                    .Select(fi => fi.FullName)
                    .ToList();

                if (logFiles.Count > 0)
                {
                    _logFilePath = logFiles[0];
                    UpdateLogPathDisplay();
                    LoadLogContent();
                    return;
                }
            }

            // Also check the application's base directory as a fallback
            var baseLogDirectory = Path.Combine(AppContext.BaseDirectory, "Logs");
            if (Directory.Exists(baseLogDirectory))
            {
                var logFiles = Directory.GetFiles(baseLogDirectory, "sharetracker-*.log")
                    .Select(f => new FileInfo(f))
                    .OrderByDescending(fi => fi.LastWriteTimeUtc)
                    .Select(fi => fi.FullName)
                    .ToList();

                if (logFiles.Count > 0)
                {
                    _logFilePath = logFiles[0];
                    UpdateLogPathDisplay();
                    LoadLogContent();
                    return;
                }
            }

            // No log files found
            UpdateLogPathDisplay("No log files found");
            SetLogContent("No log files were found.\n\nExpected location: " + logDirectory);
        }
        catch (Exception ex)
        {
            // Log warning so we can diagnose failures while still showing friendly UI
            Serilog.Log.Warning(ex, "Failed to load log file list");
            UpdateLogPathDisplay("Error loading log");
            SetLogContent($"Error loading log file: {ex.Message}");
        }
    }

    private void LoadLogContent()
    {
        if (string.IsNullOrEmpty(_logFilePath) || !File.Exists(_logFilePath))
        {
            SetLogContent("Log file not found.");
            return;
        }

        try
        {
            // Read the file with sharing mode to allow reading while Serilog may be writing
            using var fileStream = new FileStream(_logFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fileStream);
            var content = reader.ReadToEnd();

            SetLogContent(string.IsNullOrWhiteSpace(content) ? "(Log file is empty)" : content);
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "Failed to read log file {LogFile}", _logFilePath);
            SetLogContent($"Error reading log file: {ex.Message}");
        }
    }

    private void UpdateLogPathDisplay(string? customMessage = null)
    {
        var logPathText = this.FindControl<TextBlock>("LogPathText");
        if (logPathText != null)
        {
            logPathText.Text = customMessage ?? $"Log file: {_logFilePath}";
        }
    }

    private void SetLogContent(string content)
    {
        var logContentText = this.FindControl<TextBox>("LogContentText");
        if (logContentText != null)
        {
            logContentText.Text = content;
        }
    }

    private void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        LoadLogFile();
    }

    private void OpenFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_logFilePath))
            return;

        var directory = Path.GetDirectoryName(_logFilePath);
        if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = directory,
                UseShellExecute = true
            });
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
