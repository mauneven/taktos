using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Taktos;

/// Visual-only personalization preferences for Taktos Supporter ($2.99 lifetime add-on).
/// Stored locally in %LOCALAPPDATA%\Taktos\personalization.json.
/// Zero functional reminder features are ever paywalled — strictly cosmetic customization.
public sealed record PersonalizationState(
    [property: JsonPropertyName("theme_mode")] string ThemeMode = "default",
    [property: JsonPropertyName("backdrop_material")] string BackdropMaterial = "mica",
    [property: JsonPropertyName("accent_preset")] string AccentPreset = "system",
    [property: JsonPropertyName("card_style")] string CardStyle = "cards",
    [property: JsonPropertyName("show_progress_bar")] bool ShowProgressBar = false,
    [property: JsonPropertyName("ambient_glow")] bool AmbientGlow = false
)
{
    public static PersonalizationState Default { get; } = new();

    public PersonalizationState Normalize() => new(
        ThemeMode: ThemeMode is "oled" ? "oled" : "default",
        BackdropMaterial: BackdropMaterial is "mica_alt" or "acrylic" or "solid" ? BackdropMaterial : "mica",
        AccentPreset: AccentPalettes.IsValidPreset(AccentPreset) ? AccentPreset : "system",
        CardStyle: CardStyle is "compact" or "glass" ? CardStyle : "cards",
        ShowProgressBar: ShowProgressBar,
        AmbientGlow: AmbientGlow
    );
}

public sealed record AccentPresetInfo(
    string Id,
    string LabelKey,
    byte R,
    byte G,
    byte B
);

public static class AccentPalettes
{
    public static IReadOnlyList<AccentPresetInfo> All { get; } = new[]
    {
        new AccentPresetInfo("system", "pers_accent_system", 0, 120, 212),
        new AccentPresetInfo("azure", "pers_accent_azure", 56, 189, 248),
        new AccentPresetInfo("emerald", "pers_accent_emerald", 52, 211, 153),
        new AccentPresetInfo("coral", "pers_accent_coral", 255, 90, 95),
        new AccentPresetInfo("violet", "pers_accent_violet", 167, 139, 250),
        new AccentPresetInfo("amber", "pers_accent_amber", 245, 158, 11),
        new AccentPresetInfo("monochrome", "pers_accent_monochrome", 228, 228, 231),
    };

    public static bool IsValidPreset(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static AccentPresetInfo? GetPreset(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return All[i];
        }
        return null;
    }
}

public static class PersonalizationStore
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Taktos",
        "personalization.json");

    public static PersonalizationState Load(string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            if (!File.Exists(file)) return PersonalizationState.Default;
            var utf8 = File.ReadAllBytes(file);
            var parsed = JsonSerializer.Deserialize(utf8, TaktosJsonContext.Default.PersonalizationState);
            return parsed?.Normalize() ?? PersonalizationState.Default;
        }
        catch
        {
            return PersonalizationState.Default;
        }
    }

    public static void Save(PersonalizationState state, string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var utf8 = JsonSerializer.SerializeToUtf8Bytes(state.Normalize(), TaktosPrettyJsonContext.Default.PersonalizationState);
            File.WriteAllBytes(file, utf8);
        }
        catch { }
    }

    /// Non-supporters always receive clean defaults while preserving saved preferences if re-verified.
    public static PersonalizationState Effective(PersonalizationState raw, bool isSupporter) =>
        isSupporter ? raw.Normalize() : PersonalizationState.Default;
}
