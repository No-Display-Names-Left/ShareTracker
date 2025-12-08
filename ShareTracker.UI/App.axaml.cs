using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Extensions.Logging;
using ShareTracker.UI.ViewModels;
using ShareTracker.UI.Views;

namespace ShareTracker.UI
{
    public partial class App : Application
    {
        private static Microsoft.Extensions.Logging.ILogger? _logger;

        public override void Initialize()
        {
            // Configure Serilog before anything else
            ConfigureLogging();
            
            AvaloniaXamlLoader.Load(this);
        }

        private static void ConfigureLogging()
        {
            var logDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShareTracker", "Logs");
            Directory.CreateDirectory(logDirectory);

            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(
                    path: Path.Combine(logDirectory, "sharetracker-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 30,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext} - {Message:lj}{NewLine}{Exception}")
                .CreateLogger();

            var loggerFactory = new SerilogLoggerFactory(Log.Logger);
            _logger = loggerFactory.CreateLogger<App>();
            
            _logger.LogInformation("ShareTracker application starting");
        }

        public override void OnFrameworkInitializationCompleted()
        {
            try
            {
                if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                {
                    _logger?.LogInformation("Initializing desktop application");
                    
                    // Avoid duplicate validations from both Avalonia and the CommunityToolkit. 
                    // More info: https://docs.avaloniaui.net/docs/guides/development-guides/data-validation#manage-validationplugins
                    DisableAvaloniaDataAnnotationValidation();
                    
                    // create repository/service and ensure DB
                    var cs = "Data Source=sharetracker.db";
                    _logger?.LogInformation("Creating database repository with connection string: {ConnectionString}", cs);
                    
                    var loggerFactory = new SerilogLoggerFactory(Log.Logger);
                    var repo = new ShareTracker.Data.Repository(cs, loggerFactory.CreateLogger<ShareTracker.Data.Repository>());
                    repo.Initialize();
                    
                    var service = new ShareTracker.Logic.ShareService(repo, loggerFactory.CreateLogger<ShareTracker.Logic.ShareService>());

                    desktop.MainWindow = new MainWindow
                    {
                        DataContext = new MainWindowViewModel(service),
                    };
                    
                    _logger?.LogInformation("Main window created successfully");
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Fatal error during application initialization");
                throw;
            }

            base.OnFrameworkInitializationCompleted();
        }

        private void DisableAvaloniaDataAnnotationValidation()
        {
            // Get an array of plugins to remove
            var dataValidationPluginsToRemove =
                BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

            // remove each entry found
            foreach (var plugin in dataValidationPluginsToRemove)
            {
                BindingPlugins.DataValidators.Remove(plugin);
            }
        }
    }
}