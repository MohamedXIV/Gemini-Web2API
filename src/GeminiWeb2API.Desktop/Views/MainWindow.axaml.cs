using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using GeminiWeb2API.Desktop.ViewModels;

namespace GeminiWeb2API.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private async void OnBrowseExecutableClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select the existing Gemini Web2API Go server executable",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Windows executable")
                    {
                        Patterns = ["*.exe"]
                    }
                ]
            });

            var selectedPath = files.FirstOrDefault()?.TryGetLocalPath();
            if (selectedPath is not null)
            {
                viewModel.ServerExecutablePath = selectedPath;
            }
        }
        catch (Exception exception)
        {
            viewModel.OperationMessage = $"Could not open the executable picker: {exception.Message}";
        }
    }

    private async void OnBrowseConfigurationClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select the existing Go server config.json",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("JSON configuration")
                    {
                        Patterns = ["*.json"]
                    }
                ]
            });

            var selectedPath = files.FirstOrDefault()?.TryGetLocalPath();
            if (selectedPath is not null)
            {
                viewModel.ServerConfigurationPath = selectedPath;
            }
        }
        catch (Exception exception)
        {
            viewModel.OperationMessage = $"Could not open the configuration picker: {exception.Message}";
        }
    }

    private async void OnForceStopClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel || !viewModel.CanForceStopServer)
        {
            return;
        }

        var confirmation = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var message = new StackPanel
        {
            Spacing = 12,
            Margin = new Avalonia.Thickness(22)
        };
        message.Children.Add(new TextBlock
        {
            Text = "The pinned Go server does not expose a graceful shutdown path.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        });
        message.Children.Add(new TextBlock
        {
            Text = "Force Stop may interrupt active requests. Only the process started and verified by this desktop app will be targeted.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        });

        var cancel = new Button { Content = "Cancel", MinWidth = 92 };
        var stop = new Button { Content = "Force Stop", MinWidth = 110 };
        var actions = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Spacing = 10,
            Margin = new Avalonia.Thickness(22, 0, 22, 18)
        };
        actions.Children.Add(cancel);
        actions.Children.Add(stop);

        var content = new DockPanel();
        DockPanel.SetDock(actions, Avalonia.Controls.Dock.Bottom);
        content.Children.Add(actions);
        content.Children.Add(message);

        var dialog = new Window
        {
            Title = "Confirm force stop",
            Width = 440,
            Height = 240,
            MinWidth = 440,
            MaxWidth = 440,
            MinHeight = 240,
            MaxHeight = 240,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = content
        };

        cancel.Click += (_, _) =>
        {
            confirmation.TrySetResult(false);
            dialog.Close();
        };
        stop.Click += (_, _) =>
        {
            confirmation.TrySetResult(true);
            dialog.Close();
        };
        dialog.Closed += (_, _) => confirmation.TrySetResult(false);

        await dialog.ShowDialog(this);

        if (await confirmation.Task)
        {
            await viewModel.ForceStopOwnedServerAfterConfirmationAsync();
        }
    }
}
