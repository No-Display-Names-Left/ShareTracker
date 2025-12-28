using System;
using System.Linq;
using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Serilog.Sinks.File;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShareTracker.UI.ViewModels;
using ShareTracker.UI.Views;

namespace ShareTracker.UI
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                // Avoid duplicate validations from both Avalonia and the CommunityToolkit. 
                // More info: https://docs.avaloniaui.net/docs/guides/development-guides/data-validation#manage-validationplugins
                DisableAvaloniaDataAnnotationValidation();
                // create repository/service and ensure DB
                var cs = "Data Source=sharetracker.db";
                // Resolve services from Generic Host if available, otherwise fall back to manual Serilog setup
                var host = Program.AppHost;
                Microsoft.Extensions.Logging.ILoggerFactory loggerFactory;
                if (host != null)
                {
                    loggerFactory = host.Services.GetService(typeof(Microsoft.Extensions.Logging.ILoggerFactory)) as Microsoft.Extensions.Logging.ILoggerFactory ?? Microsoft.Extensions.Logging.LoggerFactory.Create(_ => { });
                }
                else
                {
                    var logsPath = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "ShareTracker", "Logs");
                    System.IO.Directory.CreateDirectory(logsPath);
                    var loggerConfig = new Serilog.LoggerConfiguration()
                        .MinimumLevel.Information()
                        .WriteTo.File(System.IO.Path.Combine(logsPath, "sharetracker-.log"), rollingInterval: Serilog.RollingInterval.Day, retainedFileCountLimit: 30, shared: true, outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}");
                    Serilog.Log.Logger = loggerConfig.CreateLogger();
                    loggerFactory = Microsoft.Extensions.Logging.LoggerFactory.Create(builder => builder.AddSerilog(Serilog.Log.Logger, dispose: false));
                    AppDomain.CurrentDomain.ProcessExit += (_, __) => Serilog.Log.CloseAndFlush();
                }

                // Prefer to resolve repository/service from host services if available
                ShareTracker.Data.IRepository repo;
                ShareTracker.Logic.ShareService service;

                if (host != null)
                {
                    repo = host.Services.GetService(typeof(ShareTracker.Data.IRepository)) as ShareTracker.Data.IRepository
                        ?? new ShareTracker.Data.Repository(cs, loggerFactory.CreateLogger("ShareTracker.Data.Repository"));
                    repo.Initialize();
                    var svc = host.Services.GetService(typeof(ShareTracker.Logic.ShareService)) as ShareTracker.Logic.ShareService;
                    if (svc != null)
                        service = svc;
                    else
                        service = new ShareTracker.Logic.ShareService(repo, loggerFactory.CreateLogger<ShareTracker.Logic.ShareService>());
                }
                else
                {
                    var repoLoggerLocal = loggerFactory.CreateLogger("ShareTracker.Data.Repository");
                    repo = new ShareTracker.Data.Repository(cs, repoLoggerLocal);
                    repo.Initialize();
                    var serviceLoggerLocal = loggerFactory.CreateLogger<ShareTracker.Logic.ShareService>();
                    var yfLoggerLocal = loggerFactory.CreateLogger<ShareTracker.Logic.YahooFinanceApiProvider>();
                    var priceProviderLocal = new ShareTracker.Logic.YahooFinanceApiProvider(yfLoggerLocal);
                    service = new ShareTracker.Logic.ShareService(repo, serviceLoggerLocal, priceProviderLocal);
                }

                desktop.MainWindow = new MainWindow
                {
                    DataContext = new MainWindowViewModel(service),
                };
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