using System;
using System.IO;
using Avalonia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Microsoft.Extensions.Logging;
using ShareTracker.Logic;
using ShareTracker.Data;

namespace ShareTracker.UI
{
    internal sealed class Program
    {
        // Initialization code. Don't use any Avalonia, third-party APIs or any
        // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
        // yet and stuff might break.
        public static IHost? AppHost;

        [STAThread]
        public static void Main(string[] args)
        {
            // Build generic host
            AppHost = Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder(args)
                .ConfigureAppConfiguration((ctx, cfg) =>
                {
                    cfg.SetBasePath(Directory.GetCurrentDirectory());
                    cfg.AddJsonFile("appsettings.json", optional: true, reloadOnChange: true);
                })
                .UseSerilog((ctx, services, configuration) =>
                {
                    configuration.ReadFrom.Configuration(ctx.Configuration);
                })
                .ConfigureServices((ctx, services) =>
                {
                    // Make configuration available
                    services.AddSingleton<IConfiguration>(ctx.Configuration);

                    // Register repository using configured connection string (as interface)
                    services.AddSingleton<IRepository>(sp =>
                    {
                        var cfg = sp.GetRequiredService<IConfiguration>();
                        var cs = cfg.GetValue<string>("ConnectionStrings:Default") ?? "Data Source=sharetracker.db";
                        var logger = sp.GetRequiredService<ILogger<Repository>>();
                        return new Repository(cs, logger);
                    });

                    // Register price provider and share service
                    services.AddSingleton<IPriceProvider, YahooFinanceApiProvider>();
                    services.AddSingleton<ShareService>(sp =>
                    {
                        var repo = sp.GetRequiredService<IRepository>();
                        var logger = sp.GetRequiredService<ILogger<ShareService>>();
                        var provider = sp.GetService<IPriceProvider>();
                        return new ShareService((Repository)repo, logger, provider);
                    });
                })
                .Build();

            try
            {
                BuildAvaloniaApp()
                    .StartWithClassicDesktopLifetime(args);
            }
            finally
            {
                AppHost?.Dispose();
                Log.CloseAndFlush();
            }
        }

        // Avalonia configuration, don't remove; also used by visual designer.
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();
    }
}
