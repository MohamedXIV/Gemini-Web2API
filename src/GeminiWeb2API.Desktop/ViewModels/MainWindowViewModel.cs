using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Domain.Server;

namespace GeminiWeb2API.Desktop.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly IServerStatusProvider _serverStatusProvider;

    [ObservableProperty]
    private string selectedSection = "Overview";

    [ObservableProperty]
    private ServerStatusSnapshot serverStatus = ServerStatusSnapshot.NotImplemented;

    [ObservableProperty]
    private bool isRefreshing;

    public MainWindowViewModel(IServerStatusProvider serverStatusProvider)
    {
        _serverStatusProvider = serverStatusProvider;
        _ = RefreshServerStatusAsync();
    }

    public string PageTitle => SelectedSection;

    public string PageDescription => SelectedSection switch
    {
        "Overview" => "A single place to manage the local Gemini Web2API server.",
        "Server" => "Process lifecycle, ownership, startup, shutdown, and runtime state.",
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
        if (IsRefreshing)
        {
            return;
        }

        IsRefreshing = true;
        OnPropertyChanged(nameof(ServerStatusSummary));

        try
        {
            ServerStatus = await _serverStatusProvider.GetCurrentSnapshotAsync();
        }
        finally
        {
            IsRefreshing = false;
            OnPropertyChanged(nameof(ServerStatusSummary));
        }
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
    }
}
