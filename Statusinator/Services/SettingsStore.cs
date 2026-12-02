using System.IO;
using System.Text.Json;
using Statusinator.Models;

namespace Statusinator.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Statusinator",
        "settings.json");

    public async Task<StatusSettings> LoadAsync()
    {
        if (!File.Exists(_settingsPath))
        {
            return StatusSettings.Default;
        }

        await using var stream = File.OpenRead(_settingsPath);
        var settings = await JsonSerializer.DeserializeAsync<StatusSettings>(stream, JsonOptions);
        if (settings is null || settings.Components is null)
        {
            throw new JsonException("The settings file is empty or invalid.");
        }

        return settings;
    }

    public async Task SaveAsync(StatusSettings settings)
    {
        var directory = Path.GetDirectoryName(_settingsPath)
            ?? throw new InvalidOperationException("The settings directory could not be determined.");
        Directory.CreateDirectory(directory);

        var temporaryPath = $"{_settingsPath}.tmp";
        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer.SerializeAsync(stream, settings, JsonOptions);
        }

        File.Move(temporaryPath, _settingsPath, overwrite: true);
    }
}
