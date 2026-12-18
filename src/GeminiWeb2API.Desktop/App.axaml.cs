using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GeminiWeb2API.Desktop.ViewModels;
using GeminiWeb2API.Desktop.Views;
using GeminiWeb2API.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace GeminiWeb2API.Desktop;

// Fully qualify Avalonia's base type because this solution also has a
// GeminiWeb2API.Application namespace.
public partial class App : Avalonia.Application
{
    private ServiceProvider? _serviceProvider;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new ServiceCollection();
            services.AddInfrastructure();
            services.AddSingleton<MainWindowViewModel>();

            _serviceProvider = services.BuildServiceProvider();

            desktop.MainWindow = new MainWindow
            {
                DataContext = _serviceProvider.GetRequiredService<MainWindowViewModel>()
            };

            desktop.MainWindow.Closing += (_, _) =>
                (desktop.MainWindow.DataContext as MainWindowViewModel)?.SaveSettings();

            desktop.Exit += (_, _) => _serviceProvider.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
