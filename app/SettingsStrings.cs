namespace Taktos;

/// Localized UI strings for Settings, Tray Icon Picker, and Taktos Supporter visual personalization.
/// Complements the 50 embedded reminder catalogs from taktos_core.dll.
/// Uses lazy per-language factory methods so only the active language (+ English fallback when needed)
/// is ever allocated or JIT-compiled into RAM.
public static class SettingsStrings
{
    private static readonly object CacheLock = new();
    private static string? _activeLang;
    private static Dictionary<string, string>? _activeMap;
    private static Dictionary<string, string>? _englishMap;

    private static string ExtractBaseLang(string? langCode)
    {
        if (string.IsNullOrWhiteSpace(langCode))
            return "en";

        ReadOnlySpan<char> span = langCode.AsSpan().Trim();
        int dash = span.IndexOf('-');
        if (dash > 0) span = span[..dash];
        int under = span.IndexOf('_');
        if (under > 0) span = span[..under];

        if (span.Equals("en", StringComparison.OrdinalIgnoreCase)) return "en";
        if (span.Equals("es", StringComparison.OrdinalIgnoreCase)) return "es";
        if (span.Equals("pt", StringComparison.OrdinalIgnoreCase)) return "pt";
        if (span.Equals("fr", StringComparison.OrdinalIgnoreCase)) return "fr";
        if (span.Equals("de", StringComparison.OrdinalIgnoreCase)) return "de";
        return "en";
    }

    private static Dictionary<string, string> GetEnglish()
    {
        var en = _englishMap;
        if (en is not null) return en;
        lock (CacheLock)
        {
            return _englishMap ??= BuildEn();
        }
    }

    private static Dictionary<string, string> GetLanguageMap(string baseLang)
    {
        if (baseLang == "en")
            return GetEnglish();

        if (string.Equals(_activeLang, baseLang, StringComparison.Ordinal) && _activeMap is not null)
            return _activeMap;

        lock (CacheLock)
        {
            if (string.Equals(_activeLang, baseLang, StringComparison.Ordinal) && _activeMap is not null)
                return _activeMap;

            var built = baseLang switch
            {
                "es" => BuildEs(),
                "pt" => BuildPt(),
                "fr" => BuildFr(),
                "de" => BuildDe(),
                _ => GetEnglish()
            };
            _activeLang = baseLang;
            _activeMap = built;
            return built;
        }
    }

    public static string Get(string langCode, string key)
    {
        string baseLang = ExtractBaseLang(langCode);
        var map = GetLanguageMap(baseLang);
        if (map.TryGetValue(key, out var val))
            return val;

        if (baseLang != "en" && GetEnglish().TryGetValue(key, out var fallback))
            return fallback;

        return key;
    }

    private static Dictionary<string, string> BuildEn() => new(48, StringComparer.Ordinal)
    {
        ["settings"] = "Settings",
        ["back"] = "Back",
        ["general_header"] = "General",
        ["language"] = "Language",
        ["language_desc"] = "Built-in reminders automatically follow your language until renamed",
        ["language_auto"] = "System default",
        ["start_with_windows"] = "Start with Windows",
        ["start_with_windows_desc"] = "Launch silently in the system tray at sign-in",
        ["tray_header"] = "System tray icon",
        ["tray_desc"] = "Choose the icon displayed in the Windows taskbar tray",
        ["tray_app"] = "Taktos",
        ["tray_clock"] = "Clock",
        ["tray_timer"] = "Timer",
        ["tray_bell"] = "Bell",
        ["tray_pulse"] = "Pulse",
        ["tray_ring"] = "Minimal",
        ["appearance_header"] = "Appearance & Taktos Supporter",
        ["pers_supporter_badge"] = "Taktos Supporter",
        ["pers_unlocked_status"] = "Taktos Supporter unlocked — thank you!",
        ["pers_supporter_desc"] = "Every reminder feature is free forever. Support independent development with a one-time upgrade to unlock Pure OLED Black, Acrylic & Solid materials, custom Accent Palettes, Card Styles, Live Progress Bars, and Ambient Glow.",
        ["pers_unlock_btn"] = "Support Taktos",
        ["pers_restore_btn"] = "Restore Purchase",
        ["pers_preview_tip"] = "Click any style below for a live preview.",
        ["pers_store_notice"] = "To unlock Taktos Supporter, install Taktos from the Microsoft Store.",
        ["pers_theme_mode"] = "Theme mode",
        ["pers_theme_default"] = "System default",
        ["pers_theme_oled"] = "Pure OLED Black",
        ["pers_backdrop"] = "Window material",
        ["pers_backdrop_mica"] = "Mica",
        ["pers_backdrop_mica_alt"] = "Mica Alt",
        ["pers_backdrop_acrylic"] = "Desktop Acrylic",
        ["pers_backdrop_solid"] = "Solid",
        ["pers_accent"] = "Accent color",
        ["pers_accent_system"] = "Windows Accent",
        ["pers_accent_azure"] = "Azure",
        ["pers_accent_emerald"] = "Emerald",
        ["pers_accent_coral"] = "Coral",
        ["pers_accent_violet"] = "Violet",
        ["pers_accent_amber"] = "Amber",
        ["pers_accent_monochrome"] = "Monochrome",
        ["pers_card_style"] = "Card style",
        ["pers_card_cards"] = "Fluent Cards",
        ["pers_card_compact"] = "Compact List",
        ["pers_card_glass"] = "Frosted Glass",
        ["pers_progress_bar"] = "Live interval progress bar",
        ["pers_ambient_glow"] = "Ambient accent glow",
        ["about_header"] = "About Taktos",
        ["about_desc"] = "MIT Licensed · Native Windows 11 WinUI 3 + Rust Core · Zero telemetry · Runs silently in the background.",
        ["open_config"] = "Open config.toml",
        ["close"] = "Close",
    };

    private static Dictionary<string, string> BuildEs() => new(48, StringComparer.Ordinal)
    {
        ["settings"] = "Configuración",
        ["back"] = "Volver",
        ["general_header"] = "General",
        ["language"] = "Idioma",
        ["language_desc"] = "Los recordatorios predeterminados siguen tu idioma hasta que los renombres",
        ["language_auto"] = "Idioma del sistema",
        ["start_with_windows"] = "Iniciar con Windows",
        ["start_with_windows_desc"] = "Se inicia en silencio en la bandeja del sistema al iniciar sesión",
        ["tray_header"] = "Icono de la bandeja del sistema",
        ["tray_desc"] = "Elige el icono que aparece en la barra de tareas de Windows",
        ["tray_app"] = "Taktos",
        ["tray_clock"] = "Reloj",
        ["tray_timer"] = "Temporizador",
        ["tray_bell"] = "Campana",
        ["tray_pulse"] = "Pulso",
        ["tray_ring"] = "Minimal",
        ["appearance_header"] = "Apariencia y Taktos Supporter",
        ["pers_supporter_badge"] = "Taktos Supporter",
        ["pers_unlocked_status"] = "Taktos Supporter desbloqueado — ¡gracias!",
        ["pers_supporter_desc"] = "Todas las funciones de recordatorios son gratis para siempre. Apoya el desarrollo independiente con un pago único para desbloquear Negro OLED puro, materiales Acrylic y Sólido, paletas de acento, estilos de tarjetas, barra de progreso en vivo y brillo ambiental.",
        ["pers_unlock_btn"] = "Apoyar a Taktos",
        ["pers_restore_btn"] = "Restaurar compra",
        ["pers_preview_tip"] = "Haz clic en cualquier estilo para ver una vista previa en vivo.",
        ["pers_store_notice"] = "Para desbloquear Taktos Supporter, instala Taktos desde Microsoft Store.",
        ["pers_theme_mode"] = "Modo de tema",
        ["pers_theme_default"] = "Predeterminado del sistema",
        ["pers_theme_oled"] = "Negro OLED puro",
        ["pers_backdrop"] = "Material de ventana",
        ["pers_backdrop_mica"] = "Mica",
        ["pers_backdrop_mica_alt"] = "Mica Alt",
        ["pers_backdrop_acrylic"] = "Acrílico",
        ["pers_backdrop_solid"] = "Sólido",
        ["pers_accent"] = "Color de acento",
        ["pers_accent_system"] = "Acento de Windows",
        ["pers_accent_azure"] = "Azul cielo",
        ["pers_accent_emerald"] = "Esmeralda",
        ["pers_accent_coral"] = "Coral",
        ["pers_accent_violet"] = "Violeta",
        ["pers_accent_amber"] = "Ámbar",
        ["pers_accent_monochrome"] = "Monocromo",
        ["pers_card_style"] = "Estilo de tarjetas",
        ["pers_card_cards"] = "Tarjetas Fluent",
        ["pers_card_compact"] = "Lista compacta",
        ["pers_card_glass"] = "Cristal esmerilado",
        ["pers_progress_bar"] = "Barra de progreso en vivo",
        ["pers_ambient_glow"] = "Brillo ambiental de acento",
        ["about_header"] = "Acerca de Taktos",
        ["about_desc"] = "Licencia MIT · Windows 11 WinUI 3 nativo + Core en Rust · Cero telemetría · Se ejecuta en silencio en segundo plano.",
        ["open_config"] = "Abrir config.toml",
        ["close"] = "Cerrar",
    };

    private static Dictionary<string, string> BuildPt() => new(40, StringComparer.Ordinal)
    {
        ["settings"] = "Configurações",
        ["back"] = "Voltar",
        ["general_header"] = "Geral",
        ["language"] = "Idioma",
        ["language_desc"] = "Os lembretes padrão seguem o idioma até serem renomeados",
        ["language_auto"] = "Padrão do sistema",
        ["start_with_windows"] = "Iniciar com o Windows",
        ["start_with_windows_desc"] = "Inicia silenciosamente na bandeja do sistema ao entrar",
        ["tray_header"] = "Ícone da bandeja do sistema",
        ["tray_desc"] = "Escolha o ícone exibido na barra de tarefas do Windows",
        ["tray_app"] = "Taktos",
        ["tray_clock"] = "Relógio",
        ["tray_timer"] = "Timer",
        ["tray_bell"] = "Sino",
        ["tray_pulse"] = "Pulso",
        ["tray_ring"] = "Minimal",
        ["appearance_header"] = "Aparência e Taktos Supporter",
        ["pers_supporter_badge"] = "Taktos Supporter",
        ["pers_unlocked_status"] = "Taktos Supporter desbloqueado — obrigado!",
        ["pers_supporter_desc"] = "Todos os recursos de lembrete são gratuitos para sempre. Apoie o desenvolvimento independente com um pagamento único para desbloquear Preto OLED, Acrílico, paletas de destaque, estilos de cartão, barra de progresso e brilho ambiente.",
        ["pers_unlock_btn"] = "Apoiar Taktos",
        ["pers_restore_btn"] = "Restaurar compra",
        ["pers_preview_tip"] = "Clique em qualquer estilo para ver uma prévia ao vivo.",
        ["pers_store_notice"] = "Para desbloquear o Taktos Supporter, instale o Taktos pela Microsoft Store.",
        ["pers_theme_mode"] = "Tema",
        ["pers_theme_default"] = "Padrão do sistema",
        ["pers_theme_oled"] = "Preto OLED puro",
        ["pers_backdrop"] = "Material da janela",
        ["pers_backdrop_mica"] = "Mica",
        ["pers_backdrop_mica_alt"] = "Mica Alt",
        ["pers_backdrop_acrylic"] = "Acrílico",
        ["pers_backdrop_solid"] = "Sólido",
        ["pers_accent"] = "Cor de destaque",
        ["pers_accent_system"] = "Destaque do Windows",
        ["pers_card_style"] = "Estilo dos cartões",
        ["pers_card_cards"] = "Cartões Fluent",
        ["pers_card_compact"] = "Lista compacta",
        ["pers_card_glass"] = "Vidro fosco",
        ["pers_progress_bar"] = "Barra de progresso ao vivo",
        ["pers_ambient_glow"] = "Brilho ambiente",
        ["about_header"] = "Sobre o Taktos",
        ["about_desc"] = "Licença MIT · Windows 11 WinUI 3 nativo + Rust Core · Zero telemetria.",
        ["open_config"] = "Abrir config.toml",
        ["close"] = "Fechar",
    };

    private static Dictionary<string, string> BuildFr() => new(16, StringComparer.Ordinal)
    {
        ["settings"] = "Paramètres",
        ["back"] = "Retour",
        ["general_header"] = "Général",
        ["language"] = "Langue",
        ["language_auto"] = "Langue du système",
        ["start_with_windows"] = "Démarrer avec Windows",
        ["tray_header"] = "Icône de la barre d'état",
        ["appearance_header"] = "Apparence et Taktos Supporter",
        ["pers_unlock_btn"] = "Soutenir Taktos",
        ["pers_restore_btn"] = "Restaurer l'achat",
        ["about_header"] = "À propos de Taktos",
        ["close"] = "Fermer",
    };

    private static Dictionary<string, string> BuildDe() => new(16, StringComparer.Ordinal)
    {
        ["settings"] = "Einstellungen",
        ["back"] = "Zurück",
        ["general_header"] = "Allgemein",
        ["language"] = "Sprache",
        ["language_auto"] = "Systemstandard",
        ["start_with_windows"] = "Mit Windows starten",
        ["tray_header"] = "Taskleistensymbol",
        ["appearance_header"] = "Darstellung & Taktos Supporter",
        ["pers_unlock_btn"] = "Taktos unterstützen",
        ["pers_restore_btn"] = "Kauf wiederherstellen",
        ["about_header"] = "Über Taktos",
        ["close"] = "Schließen",
    };
}
