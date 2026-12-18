using System.Text.Json;
using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Infrastructure.Persistence;

/// <summary>
/// Persists only paths and UI preferences. No tokens, API keys, or cookies are stored here.
/// </summary>
public sealed class JsonDesktopSettingsStore : IDesktopSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _installationRoot;
    private readonly string _settingsFilePath;

    public JsonDesktopSettingsStore(string? localApplicationDataPath = null)
    {
        var localDataPath = string.IsNullOrWhiteSpace(localApplicationDataPath)
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : localApplicationDataPath;

        _installationRoot = Path.Combine(localDataPath, "GeminiWeb2API");
        _settingsFilePath = Path.Combine(_installationRoot, "desktop", "settings.json");
    }

    public DesktopSettings Load()
    {
        var defaults = CreateDefaults();

        if (!File.Exists(_settingsFilePath))
        {
            return defaults;
        }

        try
        {
            var json = File.ReadAllText(_settingsFilePath);
            var stored = JsonSerializer.Deserialize<DesktopSettings>(json);

            return stored is null
                ? defaults
                : new DesktopSettings(
                    stored.ServerExecutablePath ?? defaults.ServerExecutablePath,
                    stored.ServerConfigurationPath ?? defaults.ServerConfigurationPath);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // Keep the app usable and let the user repair paths from the Server page.
            return defaults;
        }
    }

    public void Save(DesktopSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var directory = Path.GetDirectoryName(_settingsFilePath)
            ?? throw new IOException("The desktop settings directory is invalid.");

        Directory.CreateDirectory(directory);

        var temporaryPath = _settingsFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, _settingsFilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private DesktopSettings CreateDefaults()
    {
        var genericExecutable = Path.Combine(_installationRoot, "gemini-web2api-go.exe");
        var executablePath = File.Exists(genericExecutable)
            ? genericExecutable
            : DiscoverSingleVersionedExecutable();

        return new DesktopSettings(
            executablePath,
            Path.Combine(_installationRoot, "config.json"));
    }

    private string DiscoverSingleVersionedExecutable()
    {
        if (!Directory.Exists(_installationRoot))
        {
            return string.Empty;
        }

        try
        {
            var candidates = Directory.GetFiles(
                _installationRoot,
                "gemini-web2api-go*_windows_amd64.exe",
                SearchOption.TopDirectoryOnly);

            return candidates.Length == 1 ? candidates[0] : string.Empty;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}
