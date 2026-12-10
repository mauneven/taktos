using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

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

    private static string ConsumeString(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return "{}";
        try { return Marshal.PtrToStringUTF8(ptr) ?? "{}"; }
        finally { taktos_free_string(ptr); }
    }

    private static (T? Data, string? Error) Unwrap<T>(IntPtr ptr)
    {
        try
        {
            var json = ConsumeString(ptr);
            var env = JsonSerializer.Deserialize<FfiEnvelope<T>>(json);
            if (env is null) return (default, "Internal error reading response");
            return env.Ok ? (env.Data, null) : (default, env.Error ?? "Unknown error");
        }
        catch (Exception ex)
        {
            return (default, ex.Message);
        }
    }

    public static (AppStateDto? Data, string? Error) Init(string systemLocale) =>
        Unwrap<AppStateDto>(taktos_init(systemLocale));

    public static (AppStateDto? Data, string? Error) GetState() =>
        Unwrap<AppStateDto>(taktos_get_state());

    public static (TickResultDto? Data, string? Error) Tick() =>
        Unwrap<TickResultDto>(taktos_tick());

    /// Zero-allocation fast path for hidden/minimized background polling:
    /// returns null without parsing JSON whenever no reminders are due.
    public static List<DueNotificationDto>? PollDue()
    {
        IntPtr ptr = taktos_poll_due();
        if (ptr == IntPtr.Zero) return null;
        var (data, _) = Unwrap<List<DueNotificationDto>>(ptr);
        return data;
    }

    public static (AppStateDto? Data, string? Error) SetMaster(bool enabled) =>
        Unwrap<AppStateDto>(taktos_set_master(enabled));

    public static (AppStateDto? Data, string? Error) SetReminderEnabled(uint id, bool enabled) =>
        Unwrap<AppStateDto>(taktos_set_reminder_enabled(id, enabled));

    public static (AppStateDto? Data, string? Error) SetReminderMinutes(uint id, uint minutes) =>
        Unwrap<AppStateDto>(taktos_set_reminder_minutes(id, minutes));

    public static (AppStateDto? Data, string? Error) RenameReminder(uint id, string text) =>
        Unwrap<AppStateDto>(taktos_rename_reminder(id, text));

    public static (AddReminderResultDto? Data, string? Error) AddReminder() =>
        Unwrap<AddReminderResultDto>(taktos_add_reminder());

    public static (AppStateDto? Data, string? Error) DeleteReminder(uint id) =>
        Unwrap<AppStateDto>(taktos_delete_reminder(id));

    public static (AppStateDto? Data, string? Error) Snooze(uint id, uint minutes = 5) =>
        Unwrap<AppStateDto>(taktos_snooze(id, minutes));

    public static (AppStateDto? Data, string? Error) SetLanguage(string code) =>
        Unwrap<AppStateDto>(taktos_set_language(code));

    public static (AppStateDto? Data, string? Error) SetTrayIcon(string style) =>
        Unwrap<AppStateDto>(taktos_set_tray_icon(style));

    public static List<LanguageInfoDto> GetLanguages()
    {
        var (data, _) = Unwrap<List<LanguageInfoDto>>(taktos_get_languages());
        return data ?? new List<LanguageInfoDto>();
    }
}
