using System.Text.Json;
using System.Text.Json.Serialization;
using Relay.Core.Models;

namespace Relay.Core.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public string SettingsFilePath { get; }
    public string DataDirectory { get; }
    public bool IsPortableMode { get; }

    public SettingsStore(string? customDataDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(customDataDirectory))
        {
            DataDirectory = customDataDirectory;
            IsPortableMode = true;
        }
        else
        {
            var portableMarker = Path.Combine(AppContext.BaseDirectory, "relay.portable");
            if (File.Exists(portableMarker))
            {
                DataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
                IsPortableMode = true;
            }
            else
            {
                DataDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Relay");
                IsPortableMode = false;
            }
        }

        Directory.CreateDirectory(DataDirectory);
        SettingsFilePath = Path.Combine(DataDirectory, "settings.json");
    }

    public RelaySettings Load()
    {
        if (!File.Exists(SettingsFilePath))
            return Normalize(new RelaySettings());

        try
        {
            var json = File.ReadAllText(SettingsFilePath);
            var settings = JsonSerializer.Deserialize<RelaySettings>(json, JsonOptions);
            return Normalize(settings ?? new RelaySettings());
        }
        catch
        {
            return Normalize(new RelaySettings());
        }
    }

    public void Save(RelaySettings settings)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var json = JsonSerializer.Serialize(Normalize(settings), JsonOptions);
            var tempPath = SettingsFilePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsFilePath, overwrite: true);
        }
        catch (UnauthorizedAccessException)
        {
            // Fallback when atomic rename is blocked by AV or restricted profile directory
            try
            {
                var json = JsonSerializer.Serialize(Normalize(settings), JsonOptions);
                File.WriteAllText(SettingsFilePath, json);
            }
            catch { }
        }
    }

    private RelaySettings Normalize(RelaySettings s)
    {
        s.LiveTranslationDebounceMs = Math.Clamp(s.LiveTranslationDebounceMs, 150, 2500);
        s.OverlayAutoHideSeconds = Math.Clamp(s.OverlayAutoHideSeconds, 0, 60);
        s.LocalModelIdleUnloadMinutes = Math.Clamp(s.LocalModelIdleUnloadMinutes, 1, 120);
        s.LocalModelIdleUnloadSeconds = Math.Clamp(s.LocalModelIdleUnloadSeconds, 15, 600);
        if (string.IsNullOrWhiteSpace(s.NativeLanguageCode) || s.NativeLanguageCode == "auto")
            s.NativeLanguageCode = "ru";

        if (string.IsNullOrWhiteSpace(s.LocalModelsDirectory))
            s.LocalModelsDirectory = Path.Combine(DataDirectory, "models");

        if (s.Hotkeys == null || s.Hotkeys.Count == 0)
            s.Hotkeys = HotkeyBinding.CreateDefaults();
        else
        {
            foreach (var def in HotkeyBinding.CreateDefaults())
            {
                if (!s.Hotkeys.Any(h => h.Action == def.Action))
                    s.Hotkeys.Add(def);
            }
        }

        if (s.Integrations == null || s.Integrations.Count == 0)
            s.Integrations = new RelaySettings().Integrations;

        // Upgrade any deprecated Gemini model string automatically
        if (string.IsNullOrWhiteSpace(s.GeminiModel) ||
            s.GeminiModel.StartsWith("gemini-1.", StringComparison.OrdinalIgnoreCase) ||
            s.GeminiModel.StartsWith("gemini-2.", StringComparison.OrdinalIgnoreCase))
        {
            s.GeminiModel = "gemini-4-hydrogen";
        }

        return s;
    }
}
