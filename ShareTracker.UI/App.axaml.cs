using System.Linq;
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
                var repoLogger = NullLogger<ShareTracker.Data.Repository>.Instance;
                var repo = new ShareTracker.Data.Repository(cs, repoLogger);
                repo.Initialize();
                var serviceLogger = NullLogger<ShareTracker.Logic.ShareService>.Instance;
                var service = new ShareTracker.Logic.ShareService(repo, serviceLogger);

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