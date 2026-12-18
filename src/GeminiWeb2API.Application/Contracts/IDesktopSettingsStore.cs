using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Application.Contracts;

public interface IDesktopSettingsStore
{
    DesktopSettings Load();
    void Save(DesktopSettings settings);
}
