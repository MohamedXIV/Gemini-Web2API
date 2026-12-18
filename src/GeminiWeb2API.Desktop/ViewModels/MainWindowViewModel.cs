using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Desktop.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly ServerStatusSnapshot _serverStatus;

    [ObservableProperty]
    private string selectedSection = "Overview";

    public MainWindowViewModel(IServerStatusProvider serverStatusProvider)
    {
        _serverStatus = serverStatusProvider.GetCurrentSnapshot();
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

    public string ServerStateText => _serverStatus.State.ToString();

    public string ServerStatusSummary => _serverStatus.Summary;

    public string ServerEndpointText => _serverStatus.Endpoint?.ToString() ?? "http://127.0.0.1:8083";

    public string ProcessIdText => _serverStatus.ProcessId?.ToString() ?? "Not available";

    [RelayCommand]
    private void NavigateTo(string? section)
    {
        if (string.IsNullOrWhiteSpace(section) || SelectedSection == section)
        {
            return;
        }

        SelectedSection = section;
    }

    partial void OnSelectedSectionChanged(string value)
    {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
    }
}
