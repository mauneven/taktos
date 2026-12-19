using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Taktos;

public sealed record UiLabelsDto(
    [property: JsonPropertyName("edit")] string Edit,
    [property: JsonPropertyName("done")] string Done,
    [property: JsonPropertyName("master")] string Master,
    [property: JsonPropertyName("new_reminder")] string NewReminder,
    [property: JsonPropertyName("delete")] string Delete,
    [property: JsonPropertyName("name_placeholder")] string NamePlaceholder,
    [property: JsonPropertyName("off")] string Off,
    [property: JsonPropertyName("paused")] string Paused,
    [property: JsonPropertyName("nothing_scheduled")] string NothingScheduled,
    [property: JsonPropertyName("empty")] string Empty,
    [property: JsonPropertyName("start_at_login")] string StartAtLogin,
    [property: JsonPropertyName("hint_normal")] string HintNormal,
    [property: JsonPropertyName("hint_editing")] string HintEditing,
    [property: JsonPropertyName("snooze")] string Snooze,
    [property: JsonPropertyName("tray_open")] string TrayOpen,
    [property: JsonPropertyName("tray_turn_on")] string TrayTurnOn,
    [property: JsonPropertyName("tray_turn_off")] string TrayTurnOff,
    [property: JsonPropertyName("tray_quit")] string TrayQuit
);

public sealed record ReminderStateDto(
    [property: JsonPropertyName("id")] uint Id,
    [property: JsonPropertyName("preset")] string? Preset,
    [property: JsonPropertyName("custom_name")] string? CustomName,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("minutes")] uint Minutes,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("remaining_secs")] ulong? RemainingSecs,
    [property: JsonPropertyName("countdown_text")] string CountdownText,
    [property: JsonPropertyName("minutes_text")] string MinutesText
);

public sealed record AppStateDto(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("is_first_run")] bool IsFirstRun,
    [property: JsonPropertyName("configured_language")] string ConfiguredLanguage,
    [property: JsonPropertyName("effective_language")] string EffectiveLanguage,
    [property: JsonPropertyName("tray_icon")] string TrayIcon,
    [property: JsonPropertyName("is_rtl")] bool IsRtl,
    [property: JsonPropertyName("status_text")] string StatusText,
    [property: JsonPropertyName("tray_tooltip")] string TrayTooltip,
    [property: JsonPropertyName("config_path")] string ConfigPath,
    [property: JsonPropertyName("labels")] UiLabelsDto Labels,
    [property: JsonPropertyName("reminders")] List<ReminderStateDto> Reminders
);

public sealed record DueNotificationDto(
    [property: JsonPropertyName("id")] uint Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("snooze_label")] string SnoozeLabel,
    [property: JsonPropertyName("minutes")] uint Minutes
);

public sealed record TickResultDto(
    [property: JsonPropertyName("state")] AppStateDto State,
    [property: JsonPropertyName("due")] List<DueNotificationDto> Due
);

public sealed record CountdownItemDto(
    [property: JsonPropertyName("id")] uint Id,
    [property: JsonPropertyName("remaining_secs")] ulong? RemainingSecs,
    [property: JsonPropertyName("countdown_text")] string CountdownText
);

public sealed record FastTickResultDto(
    [property: JsonPropertyName("status_text")] string StatusText,
    [property: JsonPropertyName("tray_tooltip")] string TrayTooltip,
    [property: JsonPropertyName("items")] List<CountdownItemDto> Items,
    [property: JsonPropertyName("due")] List<DueNotificationDto> Due,
    [property: JsonPropertyName("needs_full_sync")] bool NeedsFullSync
);

public sealed record AddReminderResultDto(
    [property: JsonPropertyName("created_id")] uint CreatedId,
    [property: JsonPropertyName("state")] AppStateDto State
);

public sealed record LanguageInfoDto(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("native_name")] string NativeName,
    [property: JsonPropertyName("is_rtl")] bool IsRtl
);

public sealed record FfiEnvelope<T>(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("data")] T? Data,
    [property: JsonPropertyName("error")] string? Error
);

/// Source-generated System.Text.Json metadata: eliminates System.Linq.Expressions & reflection emit at startup.
[JsonSerializable(typeof(FfiEnvelope<AppStateDto>))]
[JsonSerializable(typeof(FfiEnvelope<TickResultDto>))]
[JsonSerializable(typeof(FfiEnvelope<FastTickResultDto>))]
[JsonSerializable(typeof(FfiEnvelope<AddReminderResultDto>))]
[JsonSerializable(typeof(FfiEnvelope<List<DueNotificationDto>>))]
[JsonSerializable(typeof(FfiEnvelope<List<LanguageInfoDto>>))]
[JsonSerializable(typeof(PersonalizationState))]
internal sealed partial class TaktosJsonContext : JsonSerializerContext
{
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(PersonalizationState))]
internal sealed partial class TaktosPrettyJsonContext : JsonSerializerContext
{
}

public static class CoreBridge
{
    private const string DllName = "taktos_core.dll";

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_init([MarshalAs(UnmanagedType.LPUTF8Str)] string systemLocale);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void taktos_free_string(IntPtr ptr);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_get_state();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_tick();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_tick_fast();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern long taktos_next_due_ms();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_poll_due();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_set_master([MarshalAs(UnmanagedType.I1)] bool enabled);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_set_reminder_enabled(uint id, [MarshalAs(UnmanagedType.I1)] bool enabled);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_set_reminder_minutes(uint id, uint minutes);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_rename_reminder(uint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string text);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_add_reminder();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_delete_reminder(uint id);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_snooze(uint id, uint minutes);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_set_language([MarshalAs(UnmanagedType.LPUTF8Str)] string code);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_set_tray_icon([MarshalAs(UnmanagedType.LPUTF8Str)] string style);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr taktos_get_languages();

    /// Zero-copy UTF-8 span deserialization directly from native Rust buffer using source-generated metadata.
    private static unsafe (T? Data, string? Error) Unwrap<T>(IntPtr ptr, JsonTypeInfo<FfiEnvelope<T>> typeInfo)
    {
        if (ptr == IntPtr.Zero) return (default, "Internal error reading response");
        try
        {
            var utf8 = MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)ptr);
            var env = JsonSerializer.Deserialize(utf8, typeInfo);
            if (env is null) return (default, "Internal error reading response");
            return env.Ok ? (env.Data, null) : (default, env.Error ?? "Unknown error");
        }
        catch (Exception ex)
        {
            return (default, ex.Message);
        }
        finally
        {
            taktos_free_string(ptr);
        }
    }

    public static (AppStateDto? Data, string? Error) Init(string systemLocale) =>
        Unwrap(taktos_init(systemLocale), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static (AppStateDto? Data, string? Error) GetState() =>
        Unwrap(taktos_get_state(), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static (TickResultDto? Data, string? Error) Tick() =>
        Unwrap(taktos_tick(), TaktosJsonContext.Default.FfiEnvelopeTickResultDto);

    public static (FastTickResultDto? Data, string? Error) TickFast() =>
        Unwrap(taktos_tick_fast(), TaktosJsonContext.Default.FfiEnvelopeFastTickResultDto);

    /// Returns milliseconds until next reminder fires (clamped to [250, 15000]), or -1 if nothing is scheduled.
    public static long NextDueMs() => taktos_next_due_ms();

    /// Zero-allocation fast path for hidden/minimized background polling:
    /// returns null without parsing JSON whenever no reminders are due.
    public static List<DueNotificationDto>? PollDue()
    {
        IntPtr ptr = taktos_poll_due();
        if (ptr == IntPtr.Zero) return null;
        var (data, _) = Unwrap(ptr, TaktosJsonContext.Default.FfiEnvelopeListDueNotificationDto);
        return data;
    }

    public static (AppStateDto? Data, string? Error) SetMaster(bool enabled) =>
        Unwrap(taktos_set_master(enabled), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static (AppStateDto? Data, string? Error) SetReminderEnabled(uint id, bool enabled) =>
        Unwrap(taktos_set_reminder_enabled(id, enabled), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static (AppStateDto? Data, string? Error) SetReminderMinutes(uint id, uint minutes) =>
        Unwrap(taktos_set_reminder_minutes(id, minutes), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static (AppStateDto? Data, string? Error) RenameReminder(uint id, string text) =>
        Unwrap(taktos_rename_reminder(id, text), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static (AddReminderResultDto? Data, string? Error) AddReminder() =>
        Unwrap(taktos_add_reminder(), TaktosJsonContext.Default.FfiEnvelopeAddReminderResultDto);

    public static (AppStateDto? Data, string? Error) DeleteReminder(uint id) =>
        Unwrap(taktos_delete_reminder(id), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static (AppStateDto? Data, string? Error) Snooze(uint id, uint minutes = 5) =>
        Unwrap(taktos_snooze(id, minutes), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static (AppStateDto? Data, string? Error) SetLanguage(string code) =>
        Unwrap(taktos_set_language(code), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static (AppStateDto? Data, string? Error) SetTrayIcon(string style) =>
        Unwrap(taktos_set_tray_icon(style), TaktosJsonContext.Default.FfiEnvelopeAppStateDto);

    public static List<LanguageInfoDto> GetLanguages()
    {
        var (data, _) = Unwrap(taktos_get_languages(), TaktosJsonContext.Default.FfiEnvelopeListLanguageInfoDto);
        return data ?? new List<LanguageInfoDto>();
    }
}
