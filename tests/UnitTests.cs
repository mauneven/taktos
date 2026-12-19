using System.IO;
using Taktos;
using Xunit;

namespace Taktos.Tests;

public sealed class CoreBridgeFfiTests
{
    private static readonly object InitLock = new();
    private static string? _tempConfigDir;

    private static AppStateDto EnsureInitialized()
    {
        lock (InitLock)
        {
            if (_tempConfigDir is null)
            {
                _tempConfigDir = Path.Combine(
                    Path.GetTempPath(),
                    $"taktos_xunit_{Environment.ProcessId}_{Guid.NewGuid():N}");
                Directory.CreateDirectory(_tempConfigDir);
                Environment.SetEnvironmentVariable("TAKTOS_CONFIG_DIR", _tempConfigDir);
            }

            var (state, err) = CoreBridge.Init("en-US");
            Assert.Null(err);
            Assert.NotNull(state);
            return state!;
        }
    }

    [Fact]
    public void Languages_All50EmbeddedCatalogsAvailable()
    {
        var langs = CoreBridge.GetLanguages();
        Assert.Equal(50, langs.Count);
        Assert.Contains(langs, l => l.Code == "en" && !l.IsRtl);
        Assert.Contains(langs, l => l.Code == "es-MX" && !l.IsRtl);
        Assert.Contains(langs, l => l.Code == "ar" && l.IsRtl);
        Assert.Contains(langs, l => l.Code == "he" && l.IsRtl);
        Assert.Contains(langs, l => l.Code == "ja" && !l.IsRtl);
    }

    [Fact]
    public void FfiRoundtrip_AddRenameMinutesSnoozeLanguageDelete()
    {
        var initial = EnsureInitialized();
        Assert.True(initial.Reminders.Count >= 5);

        // Add reminder
        var (added, addErr) = CoreBridge.AddReminder();
        Assert.Null(addErr);
        Assert.NotNull(added);
        uint createdId = added!.CreatedId;
        Assert.Contains(added.State.Reminders, r => r.Id == createdId);

        // Rename reminder
        var (renamed, renErr) = CoreBridge.RenameReminder(createdId, "Feed the cat");
        Assert.Null(renErr);
        Assert.NotNull(renamed);
        Assert.Equal("Feed the cat", renamed!.Reminders.First(r => r.Id == createdId).DisplayName);

        // Adjust minutes (including clamping)
        var (adjusted, minErr) = CoreBridge.SetReminderMinutes(createdId, 999);
        Assert.Null(minErr);
        Assert.Equal(120u, adjusted!.Reminders.First(r => r.Id == createdId).Minutes);

        // Toggle enabled
        var (disabled, disErr) = CoreBridge.SetReminderEnabled(createdId, false);
        Assert.Null(disErr);
        Assert.False(disabled!.Reminders.First(r => r.Id == createdId).Enabled);

        var (reenabled, reErr) = CoreBridge.SetReminderEnabled(createdId, true);
        Assert.Null(reErr);
        Assert.True(reenabled!.Reminders.First(r => r.Id == createdId).Enabled);

        // Snooze 5 minutes
        var (snoozed, snzErr) = CoreBridge.Snooze(createdId, 5);
        Assert.Null(snzErr);
        var snoozedItem = snoozed!.Reminders.First(r => r.Id == createdId);
        Assert.True(snoozedItem.RemainingSecs is >= 295 and <= 300);

        // Language switching translates presets while preserving custom names
        var (esState, esErr) = CoreBridge.SetLanguage("es-MX");
        Assert.Null(esErr);
        Assert.Equal("es-MX", esState!.EffectiveLanguage);
        Assert.Equal("Feed the cat", esState.Reminders.First(r => r.Id == createdId).DisplayName);
        Assert.Equal("Abrir", esState.Labels.TrayOpen);

        var (arState, arErr) = CoreBridge.SetLanguage("ar");
        Assert.Null(arErr);
        Assert.True(arState!.IsRtl);

        // Restore English and delete created reminder
        var (_, enErr) = CoreBridge.SetLanguage("en");
        Assert.Null(enErr);

        var (deleted, delErr) = CoreBridge.DeleteReminder(createdId);
        Assert.Null(delErr);
        Assert.DoesNotContain(deleted!.Reminders, r => r.Id == createdId);

        // Master pause / resume + tick + fast tick + event-driven next_due_ms
        var (paused, pErr) = CoreBridge.SetMaster(false);
        Assert.Null(pErr);
        Assert.False(paused!.Enabled);
        Assert.Equal("Paused", paused.StatusText);
        Assert.Equal(-1L, CoreBridge.NextDueMs());

        var (resumed, rErr) = CoreBridge.SetMaster(true);
        Assert.Null(rErr);
        Assert.True(resumed!.Enabled);
        long nextDueMs = CoreBridge.NextDueMs();
        Assert.InRange(nextDueMs, 250L, 15_000L);

        var (tick, tErr) = CoreBridge.Tick();
        Assert.Null(tErr);
        Assert.NotNull(tick);
        Assert.True(tick!.State.Enabled);

        var (fastTick, ftErr) = CoreBridge.TickFast();
        Assert.Null(ftErr);
        Assert.NotNull(fastTick);
        Assert.False(fastTick!.NeedsFullSync);
        Assert.Equal(tick.State.Reminders.Count, fastTick.Items.Count);
        Assert.False(string.IsNullOrWhiteSpace(fastTick.StatusText));

        // Zero-allocation background due poll returns null when nothing is due
        Assert.Null(CoreBridge.PollDue());

        // Tray icon persistence via Rust core
        var (trayBell, tbErr) = CoreBridge.SetTrayIcon("bell");
        Assert.Null(tbErr);
        Assert.Equal("bell", trayBell!.TrayIcon);

        var (trayApp, taErr) = CoreBridge.SetTrayIcon("app");
        Assert.Null(taErr);
        Assert.Equal("app", trayApp!.TrayIcon);
    }

    [Fact]
    public void PersonalizationStore_NormalizesAndRespectsSupporterEntitlement()
    {
        var raw = new PersonalizationState(
            ThemeMode: "oled",
            BackdropMaterial: "acrylic",
            AccentPreset: "violet",
            CardStyle: "glass",
            ShowProgressBar: true,
            AmbientGlow: true);

        var nonSupporter = PersonalizationStore.Effective(raw, isSupporter: false);
        Assert.Equal(PersonalizationState.Default, nonSupporter);

        var supporter = PersonalizationStore.Effective(raw, isSupporter: true);
        Assert.Equal("oled", supporter.ThemeMode);
        Assert.Equal("acrylic", supporter.BackdropMaterial);
        Assert.Equal("violet", supporter.AccentPreset);
        Assert.Equal("glass", supporter.CardStyle);
        Assert.True(supporter.ShowProgressBar);
        Assert.True(supporter.AmbientGlow);

        var invalid = new PersonalizationState("unknown", "invalid", "nope", "weird").Normalize();
        Assert.Equal(PersonalizationState.Default, invalid);
    }

    [Fact]
    public void SettingsStrings_LazyPerLanguageAndFallbackWork()
    {
        Assert.Equal("Settings", SettingsStrings.Get("en-US", "settings"));
        Assert.Equal("Configuración", SettingsStrings.Get("es-MX", "settings"));
        Assert.Equal("Configurações", SettingsStrings.Get("pt-BR", "settings"));
        Assert.Equal("Paramètres", SettingsStrings.Get("fr-FR", "settings"));
        Assert.Equal("Einstellungen", SettingsStrings.Get("de-DE", "settings"));
        // Partial language falls back cleanly to English
        Assert.Equal("Open config.toml", SettingsStrings.Get("fr-FR", "open_config"));
        // Unlisted language falls back cleanly to English
        Assert.Equal("Settings", SettingsStrings.Get("ja-JP", "settings"));
        // Unknown key returns key itself
        Assert.Equal("nonexistent_key", SettingsStrings.Get("en", "nonexistent_key"));
    }
}
