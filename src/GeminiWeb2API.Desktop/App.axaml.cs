using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GeminiWeb2API.Desktop.ViewModels;
using GeminiWeb2API.Desktop.Views;
using GeminiWeb2API.Domain.Server;
using GeminiWeb2API.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace GeminiWeb2API.Desktop;

public partial class App : Avalonia.Application
{
    private ServiceProvider? _serviceProvider;
    private bool _allowMainWindowClose;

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

            desktop.MainWindow.Closing += MainWindow_OnClosing;
            desktop.MainWindow.Closing += (_, _) =>
                (desktop.MainWindow.DataContext as MainWindowViewModel)?.SaveSettings();

            desktop.Exit += (_, _) => _serviceProvider.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void MainWindow_OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowMainWindowClose)
        {
            return;
        }

        e.Cancel = true;

        if (sender is Window window)
        {
            window.Hide();
            window.ShowInTaskbar = false;
        }
    }

    private void TrayIcon_OnClicked(object? sender, EventArgs e) => ShowDashboard();

    private void ShowDashboard_OnClick(object? sender, EventArgs e) => ShowDashboard();

    private void RefreshStatus_OnClick(object? sender, EventArgs e)
    {
        if (GetMainViewModel() is { } viewModel &&
            viewModel.RefreshServerStatusCommand.CanExecute(null))
        {
            viewModel.RefreshServerStatusCommand.Execute(null);
        }
    }

    private void OpenWebAdmin_OnClick(object? sender, EventArgs e)
    {
        try
        {
            var endpoint = GetMainViewModel()?.ServerEndpointText ?? "http://127.0.0.1:8083";
            var adminUri = new Uri(new Uri(endpoint, UriKind.Absolute), "/admin");

            Process.Start(new ProcessStartInfo(adminUri.AbsoluteUri)
            {
                UseShellExecute = true
            });
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException or Win32Exception)
        {
            ShowDashboard();

            if (GetMainViewModel() is { } viewModel)
            {
                viewModel.OperationMessage = $"Could not open Web Admin: {exception.Message}";
            }
        }
    }

    private async void Quit_OnClick(object? sender, EventArgs e)
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop ||
            desktop.MainWindow is not { } mainWindow)
        {
            return;
        }

        ShowDashboard();

        if (GetMainViewModel() is { } viewModel)
        {
            await viewModel.RefreshServerStatusCommand.ExecuteAsync(null);

            var status = viewModel.ServerStatus;
            var requiresChoice = status.State is
                ServerState.Running or
                ServerState.ExternalRunning or
                ServerState.Starting or
                ServerState.Faulted or
                ServerState.Unknown;

            if (requiresChoice)
            {
                var message = status.State switch
                {
                    ServerState.Running or ServerState.Starting or ServerState.Faulted
                        when status.ProcessId.HasValue =>
                        $"The desktop-owned server (PID {status.ProcessId}) is still running. Quitting will leave it running in the background. Use Force Stop from the dashboard first if you want to stop it.",
                    ServerState.ExternalRunning =>
                        "A compatible server is running, but it was not started by this desktop app. It will be left untouched when the desktop app quits.",
                    _ =>
                        "The app cannot currently prove ownership of the server process. For safety, it will not stop any process when quitting."
                };

                var confirmed = await ShowQuitConfirmationAsync(mainWindow, message);
                if (!confirmed)
                {
                    return;
                }
            }
        }

        _allowMainWindowClose = true;
        mainWindow.Close();
    }

    private void ShowDashboard()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop ||
            desktop.MainWindow is not { } window)
        {
            return;
        }

        window.ShowInTaskbar = true;
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Show();
        window.Activate();
    }

    private MainWindowViewModel? GetMainViewModel() =>
        ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow?.DataContext as MainWindowViewModel
            : null;

    private static async Task<bool> ShowQuitConfirmationAsync(Window owner, string message)
    {
        var confirmed = false;
        var dialog = new Window
        {
            Title = "Quit Gemini Web2API Desktop?",
            Width = 480,
            Height = 260,
            MinWidth = 480,
            MaxWidth = 480,
            MinHeight = 260,
            MaxHeight = 260,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        var content = new StackPanel
        {
            Margin = new Thickness(22),
            Spacing = 18
        };
        content.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        });

        var quit = new Button
        {
            Content = "Quit desktop",
            MinWidth = 120
        };
        var cancel = new Button
        {
            Content = "Cancel",
            MinWidth = 92
        };
        var actions = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Spacing = 10
        };
        actions.Children.Add(cancel);
        actions.Children.Add(quit);

        var layout = new DockPanel();
        DockPanel.SetDock(actions, Avalonia.Controls.Dock.Bottom);
        layout.Children.Add(actions);
        layout.Children.Add(content);
        dialog.Content = layout;

        quit.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();

        await dialog.ShowDialog(owner);
        return confirmed;
    }
}
