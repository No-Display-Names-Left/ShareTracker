using System;
using System.IO;
using Avalonia;
using System.Threading.Tasks;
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
            // Immediate startup diagnostic: write a small file to LocalApplicationData so we can
            // confirm the process starts and has permission to create files in the expected logs folder.
            try
            {
                var localAppDataEarly = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var earlyLogsDir = Path.Combine(localAppDataEarly, "ShareTracker", "Logs");
                Directory.CreateDirectory(earlyLogsDir);
                var earlyFile = Path.Combine(earlyLogsDir, "startup-diagnostic.txt");
                File.AppendAllText(earlyFile, $"{DateTime.UtcNow:o} - process entered Main\n");
            }
            catch
            {
                // ignore any diagnostic failures
            }

            // Bootstrap a simple Serilog logger immediately so early lifecycle events are recorded.
            try
            {
                var localAppDataForLog = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var logsDirBootstrap = Path.Combine(localAppDataForLog, "ShareTracker", "Logs");
                Directory.CreateDirectory(logsDirBootstrap);
                Log.Logger = new Serilog.LoggerConfiguration()
                    .MinimumLevel.Information()
                    .Enrich.WithProperty("User", Environment.UserName ?? "unknown")
                    .WriteTo.File(Path.Combine(logsDirBootstrap, "sharetracker-.log"), rollingInterval: Serilog.RollingInterval.Day, retainedFileCountLimit: 30, shared: true,
                        outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
                    .CreateLogger();
                Log.Information("Bootstrap logger initialized");
            }
            catch (Exception ex)
            {
                try { Serilog.Log.Warning(ex, "Bootstrap logger initialization failed"); } catch { }
            }

            // Unconditional diagnostic to temp path and console to help verify Main is executed
            try
            {
                var tmp = Path.GetTempPath();
                var f = Path.Combine(tmp, "sharetracker-main-executed.txt");
                File.AppendAllText(f, $"{DateTime.UtcNow:o} - Main executed\n");
                Console.WriteLine($"ShareTracker main executed; diagnostic file written: {f}");
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "Failed to write main executed diagnostic");
            }

            // Global exception handlers - capture any uncaught exceptions and log with context
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try
                {
                    var ex = e.ExceptionObject as Exception;
                    Serilog.Log.Fatal(ex, "Unhandled exception (AppDomain) - IsTerminating={IsTerminating}", e.IsTerminating);
                }
                catch { }
            };
            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                try
                {
                    Serilog.Log.Fatal(e.Exception, "Unobserved task exception");
                    e.SetObserved();
                }
                catch { }
            };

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

                    try
                    {
                        // If the configuration used an environment placeholder for LOCALAPPDATA, expand it and add
                        // a File sink pointing to the user's LocalApplicationData to ensure logs are written there.
                        var configuredPath = ctx.Configuration["Serilog:WriteTo:0:Args:path"];
                        if (!string.IsNullOrWhiteSpace(configuredPath))
                        {
                            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                            var expanded = configuredPath
                                .Replace("${LOCALAPPDATA}", localAppData)
                                .Replace("%LOCALAPPDATA%", localAppData);

                            // If expanded path still contains unresolved tokens, fall back to LocalApplicationData root
                            if (expanded.Contains("${") || expanded.Contains("%"))
                            {
                                expanded = Path.Combine(localAppData, "ShareTracker", "Logs", "sharetracker-.log");
                            }

                            var dir = Path.GetDirectoryName(expanded) ?? Path.Combine(localAppData, "ShareTracker", "Logs");
                            Directory.CreateDirectory(dir);

                            // Add an explicit File sink to the expanded path (daily rolling, 30 days retention)
                            configuration.WriteTo.File(
                                expanded,
                                rollingInterval: Serilog.RollingInterval.Day,
                                retainedFileCountLimit: 30,
                                shared: true,
                                outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Serilog.Log.Warning(ex, "Failed while expanding Serilog path from configuration");
                    }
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

            // Ensure a logger is available and record application start
            try
            {
                // Try to write a start message using the configured/global Serilog logger
                Log.Information("Application starting");
            }
            catch (Exception ex)
            {
                try { Serilog.Log.Warning(ex, "Initial Log.Information failed"); } catch { }
                // Fallback: create a minimal file logger in LocalApplicationData so logs are available
                try
                {
                    var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    var logsDir = Path.Combine(localAppData, "ShareTracker", "Logs");
                    Directory.CreateDirectory(logsDir);
                    Log.Logger = new Serilog.LoggerConfiguration()
                        .MinimumLevel.Information()
                        .Enrich.WithProperty("User", Environment.UserName ?? "unknown")
                        .WriteTo.File(Path.Combine(logsDir, "sharetracker-.log"), rollingInterval: Serilog.RollingInterval.Day, retainedFileCountLimit: 30, shared: true,
                            outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
                        .CreateLogger();
                    Log.Information("Application starting (fallback logger)");
                }
                catch (Exception ex2)
                {
                    try { Serilog.Log.Warning(ex2, "Fallback logger initialization also failed"); } catch { }
                }
            }

            try
            {
                BuildAvaloniaApp()
                    .StartWithClassicDesktopLifetime(args);

                // Application run completed; write termination information
                try
                {
                    Log.Information("Application stopping");
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning(ex, "Failed to write application stopping message");
                }
            }
            finally
            {
                AppHost?.Dispose();
                Log.CloseAndFlush();
            }

            // Diagnostic: attempt to write a simple file directly to the expected logs folder so we can
            // verify the application can create files there even if Serilog isn't writing.
            try
            {
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var logsDir = Path.Combine(localAppData, "ShareTracker", "Logs");
                Directory.CreateDirectory(logsDir);
                var diagFile = Path.Combine(logsDir, "diagnostic.txt");
                var serilogToday = Path.Combine(logsDir, $"sharetracker-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(diagFile, $"{DateTime.UtcNow:o} - diagnostic write to diagnostic.txt\n");
                File.AppendAllText(serilogToday, $"{DateTime.UtcNow:o} [INF] Diagnostic write to serilog file path\n");
            }
            catch
            {
                // Swallow any exceptions from diagnostics - we don't want to crash the process during cleanup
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
