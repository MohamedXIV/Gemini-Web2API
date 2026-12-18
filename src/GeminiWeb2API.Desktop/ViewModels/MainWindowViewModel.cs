using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Domain.Server;

namespace GeminiWeb2API.Desktop.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(30);

    private readonly IServerProcessManager _serverProcessManager;
    private readonly IDesktopSettingsStore _settingsStore;

    [ObservableProperty]
    private string selectedSection = "Overview";

    [ObservableProperty]
    private ServerStatusSnapshot serverStatus = ServerStatusSnapshot.NotImplemented;

    [ObservableProperty]
    private bool isRefreshing;

    [ObservableProperty]
    private bool isOperating;

    [ObservableProperty]
    private string serverExecutablePath;

    [ObservableProperty]
    private string serverConfigurationPath;

    [ObservableProperty]
    private string operationMessage = "Choose the Go server executable to enable process controls.";

    public MainWindowViewModel(
        IServerProcessManager serverProcessManager,
        IDesktopSettingsStore settingsStore)
    {
        _serverProcessManager = serverProcessManager;
        _settingsStore = settingsStore;

        var settings = _settingsStore.Load();
        serverExecutablePath = settings.ServerExecutablePath;
        serverConfigurationPath = settings.ServerConfigurationPath;

        _ = RefreshServerStatusAsync();
    }

    public string PageTitle => SelectedSection;

    public string PageDescription => SelectedSection switch
    {
        "Overview" => "A single place to manage the local Gemini Web2API server.",
        "Server" => "Start and monitor the Go server without touching an external process.",
        "Diagnostics" => "Connection checks, authentication checks, and API capability probes.",
        "Models" => "Discover the models exposed by the configured local server.",
        "Logs" => "Review server activity while keeping credentials and cookies out of view.",
        "Updates" => "Review verified server releases and apply updates with your approval.",
        "Administration" => "Open the upstream Web Admin for advanced server operations.",
        _ => "This section is planned and will be implemented through its tracked issue."
    };

    public string ServerStateText => ServerStatus.State switch
    {
        ServerState.ExternalRunning => "EXTERNAL SERVER",
        ServerState.PortConflict => "PORT CONFLICT",
        ServerState.Running => "RUNNING",
        ServerState.Stopped => "STOPPED",
        ServerState.Starting => "STARTING",
        ServerState.Stopping => "STOPPING",
        ServerState.Faulted => "FAULTED",
        _ => "CHECKING"
    };

    public string ServerStatusSummary => IsRefreshing && ServerStatus.State == ServerState.Unknown
        ? "Checking the configured local endpoint…"
        : ServerStatus.Summary;

    public string ServerEndpointText =>
        ServerStatus.Endpoint?.ToString() ?? "http://127.0.0.1:8083";

    public string ServerVersionText => ServerStatus.ServerVersion is { Length: > 0 } version
        ? $"Version {version}"
        : "Version not detected";

    public string ProcessIdText => ServerStatus.ProcessId?.ToString() ?? "Not available";

    public bool CanStartServer =>
        !IsOperating &&
        ServerStatus.State == ServerState.Stopped &&
        !string.IsNullOrWhiteSpace(ServerExecutablePath) &&
        !string.IsNullOrWhiteSpace(ServerConfigurationPath);

    public bool CanForceStopServer =>
        !IsOperating &&
        ServerStatus.ProcessId.HasValue &&
        ServerStatus.State is ServerState.Running or ServerState.Faulted or ServerState.Starting;

    [RelayCommand]
    private void NavigateTo(string? section)
    {
        if (string.IsNullOrWhiteSpace(section) || SelectedSection == section)
        {
            return;
        }

        SelectedSection = section;
    }

    [RelayCommand]
    private async Task RefreshServerStatusAsync()
    {
        if (IsRefreshing || IsOperating)
        {
            return;
        }

        IsRefreshing = true;
        OnPropertyChanged(nameof(ServerStatusSummary));
        OnPropertyChanged(nameof(CanStartServer));
        OnPropertyChanged(nameof(CanForceStopServer));

        try
        {
            ServerStatus = await _serverProcessManager.GetCurrentSnapshotAsync();
            OperationMessage = ServerStatus.Summary;
        }
        catch (Exception exception)
        {
            OperationMessage = $"Status check failed: {exception.Message}";
        }
        finally
        {
            IsRefreshing = false;
            OnPropertyChanged(nameof(ServerStatusSummary));
            OnPropertyChanged(nameof(CanStartServer));
            OnPropertyChanged(nameof(CanForceStopServer));
        }
    }

    [RelayCommand]
    private async Task StartServerAsync()
    {
        if (IsOperating)
        {
            return;
        }

        var configurationPath = ServerConfigurationPath?.Trim() ?? string.Empty;
        var executablePath = ServerExecutablePath?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(executablePath))
        {
            OperationMessage = "Select the existing gemini-web2api-go Windows executable first.";
            return;
        }

        if (string.IsNullOrWhiteSpace(configurationPath))
        {
            OperationMessage = "Select the existing config.json file first.";
            return;
        }

        IsOperating = true;
        OnPropertyChanged(nameof(CanStartServer));
        OnPropertyChanged(nameof(CanForceStopServer));

        try
        {
            _settingsStore.Save(new DesktopSettings(executablePath, configurationPath));

            var fullConfigurationPath = Path.GetFullPath(configurationPath);
            var workingDirectory = Path.GetDirectoryName(fullConfigurationPath)
                ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "GeminiWeb2API");

            ServerStatus = await _serverProcessManager.StartAsync(new GoServerLaunchOptions(
                ExecutablePath: executablePath,
                ConfigurationPath: fullConfigurationPath,
                WorkingDirectory: workingDirectory,
                StartupTimeout: StartupTimeout));

            OperationMessage = ServerStatus.Summary;
        }
        catch (Exception exception)
        {
            OperationMessage = $"Start failed: {exception.Message}";
        }
        finally
        {
            IsOperating = false;
            OnPropertyChanged(nameof(CanStartServer));
            OnPropertyChanged(nameof(CanForceStopServer));
            OnPropertyChanged(nameof(ServerStatusSummary));
        }
    }

    public async Task ForceStopOwnedServerAfterConfirmationAsync()
    {
        if (IsOperating || !CanForceStopServer)
        {
            return;
        }

        IsOperating = true;
        OnPropertyChanged(nameof(CanStartServer));
        OnPropertyChanged(nameof(CanForceStopServer));

        try
        {
            ServerStatus = await _serverProcessManager.ForceStopOwnedProcessAsync(
                userConfirmedForceStop: true);
            OperationMessage = ServerStatus.Summary;
        }
        catch (Exception exception)
        {
            OperationMessage = $"Force stop failed: {exception.Message}";
        }
        finally
        {
            IsOperating = false;
            OnPropertyChanged(nameof(CanStartServer));
            OnPropertyChanged(nameof(CanForceStopServer));
            OnPropertyChanged(nameof(ServerStatusSummary));
        }
    }

    [RelayCommand]
    private void SaveServerPaths()
    {
        try
        {
            PersistSettings();
            OperationMessage = "Server paths saved to desktop settings.";
        }
        catch (Exception exception)
        {
            OperationMessage = $"Could not save desktop settings: {exception.Message}";
        }
    }

    public void SaveSettings()
    {
        try
        {
            PersistSettings();
        }
        catch (Exception exception)
        {
            OperationMessage = $"Could not save desktop settings: {exception.Message}";
        }
    }

    private void PersistSettings()
    {
        _settingsStore.Save(new DesktopSettings(
            ServerExecutablePath?.Trim() ?? string.Empty,
            ServerConfigurationPath?.Trim() ?? string.Empty));
    }

    partial void OnSelectedSectionChanged(string value)
    {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
    }

    partial void OnServerStatusChanged(ServerStatusSnapshot value)
    {
        OnPropertyChanged(nameof(ServerStateText));
        OnPropertyChanged(nameof(ServerStatusSummary));
        OnPropertyChanged(nameof(ServerEndpointText));
        OnPropertyChanged(nameof(ServerVersionText));
        OnPropertyChanged(nameof(ProcessIdText));
        OnPropertyChanged(nameof(CanStartServer));
        OnPropertyChanged(nameof(CanForceStopServer));
    }

    partial void OnIsOperatingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanStartServer));
        OnPropertyChanged(nameof(CanForceStopServer));
    }

    partial void OnServerExecutablePathChanged(string value)
    {
        OnPropertyChanged(nameof(CanStartServer));
    }

    partial void OnServerConfigurationPathChanged(string value)
    {
        OnPropertyChanged(nameof(CanStartServer));
    }
}
