using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace Taktos;

public sealed partial class MainWindow
{
    private readonly SupporterStore _supporterStore = new();
    private PersonalizationState _personalizationRaw = PersonalizationState.Default;
    private PersonalizationState _personalization = PersonalizationState.Default;
    private ResourceDictionary? _customAccentDict;
    private SolidColorBrush? _activeAccentBrush;
    private SolidColorBrush? _activeAccentHoverBrush;
    private SolidColorBrush? _activeAccentPressedBrush;
    private SolidColorBrush? _activeAccentFgBrush;
    private SolidColorBrush? _cachedAccentBrush;
    private SolidColorBrush? _cachedAccentFgBrush;
    private SolidColorBrush? _cachedAccentPillBgBrush;
    private SolidColorBrush? _cachedAccentPillBorderBrush;
    private SolidColorBrush? _cachedTrayAccentBgBrush;
    private SolidColorBrush? _cachedBannerBgBrush;
    private SolidColorBrush? _cachedBannerBorderBrush;
    private Color _cachedAccentColor = Color.FromArgb(255, 0, 120, 212);

    private string _appliedBackdropKey = "none";
    private string? _pendingBackdropKey;
    private bool _backdropInitialized;
    private bool _isUpdatingTheme;
    private bool _isWindowClosed;
    private bool _settingsAppearanceRebuildPending;
    private ElementTheme _lastSystemTheme = ElementTheme.Dark;
    private bool _hasAppliedCustomAccent;
    private bool _personalizationPreviewActive;
    private bool _dialogOpen;

    // Lazy-allocated theme brushes: only the ~6-8 brushes used by the active theme are ever instantiated.
    private SolidColorBrush? _brushTransparent;
    private SolidColorBrush? _brushOledBlack;
    private SolidColorBrush? _brushOledCard;
    private SolidColorBrush? _brushOledCardHover;
    private SolidColorBrush? _brushOledBorder;
    private SolidColorBrush? _brushOledControlFill;
    private SolidColorBrush? _brushOledControlStroke;
    private SolidColorBrush? _brushOledDivider;

    private SolidColorBrush? _brushDarkCard;
    private SolidColorBrush? _brushDarkCardHover;
    private SolidColorBrush? _brushDarkBorder;
    private SolidColorBrush? _brushDarkControlFill;
    private SolidColorBrush? _brushDarkControlStroke;
    private SolidColorBrush? _brushDarkDivider;
    private SolidColorBrush? _brushDarkSubtleFill;
    private SolidColorBrush? _brushDarkGlassCard;
    private SolidColorBrush? _brushDarkGlassHover;
    private SolidColorBrush? _brushDarkGlassBorder;

    private SolidColorBrush? _brushLightCard;
    private SolidColorBrush? _brushLightCardHover;
    private SolidColorBrush? _brushLightBorder;
    private SolidColorBrush? _brushLightControlFill;
    private SolidColorBrush? _brushLightControlStroke;
    private SolidColorBrush? _brushLightDivider;
    private SolidColorBrush? _brushLightSubtleFill;
    private SolidColorBrush? _brushLightGlassCard;
    private SolidColorBrush? _brushLightGlassHover;
    private SolidColorBrush? _brushLightGlassBorder;

    private SolidColorBrush? _brushSolidDark;
    private SolidColorBrush? _brushSolidLight;

    private SolidColorBrush? _brushTextPrimaryDark;
    private SolidColorBrush? _brushTextSecondaryDark;
    private SolidColorBrush? _brushTextTertiaryDark;
    private SolidColorBrush? _brushTextDisabledDark;

    private SolidColorBrush? _brushTextPrimaryLight;
    private SolidColorBrush? _brushTextSecondaryLight;
    private SolidColorBrush? _brushTextTertiaryLight;
    private SolidColorBrush? _brushTextDisabledLight;

    private SolidColorBrush? _brushSuccessDark;
    private SolidColorBrush? _brushSuccessLight;
    private SolidColorBrush? _brushWarningDark;
    private SolidColorBrush? _brushWarningLight;
    private SolidColorBrush? _brushCriticalDark;
    private SolidColorBrush? _brushCriticalLight;

    private SolidColorBrush BrushTransparent => _brushTransparent ??= new(Colors.Transparent);
    private SolidColorBrush BrushOledBlack => _brushOledBlack ??= new(Colors.Black);
    private SolidColorBrush BrushOledCardHover => _brushOledCardHover ??= new(Color.FromArgb(255, 22, 24, 30));
    private SolidColorBrush BrushDarkGlassCard => _brushDarkGlassCard ??= new(Color.FromArgb(24, 255, 255, 255));
    private SolidColorBrush BrushDarkGlassHover => _brushDarkGlassHover ??= new(Color.FromArgb(38, 255, 255, 255));
    private SolidColorBrush BrushDarkGlassBorder => _brushDarkGlassBorder ??= new(Color.FromArgb(40, 255, 255, 255));
    private SolidColorBrush BrushLightGlassCard => _brushLightGlassCard ??= new(Color.FromArgb(184, 255, 255, 255));
    private SolidColorBrush BrushLightGlassHover => _brushLightGlassHover ??= new(Color.FromArgb(224, 255, 255, 255));
    private SolidColorBrush BrushLightGlassBorder => _brushLightGlassBorder ??= new(Color.FromArgb(30, 0, 0, 0));

    private bool IsOledTheme => _personalization.ThemeMode == "oled";

    private bool IsDarkTheme => IsOledTheme
        || (RootGrid.RequestedTheme == ElementTheme.Default
            ? RootGrid.ActualTheme == ElementTheme.Dark
            : _lastSystemTheme == ElementTheme.Dark);

    private SolidColorBrush TextPrimaryBrush => IsDarkTheme
        ? (_brushTextPrimaryDark ??= new(Color.FromArgb(245, 255, 255, 255)))
        : (_brushTextPrimaryLight ??= new(Color.FromArgb(228, 0, 0, 0)));

    private SolidColorBrush TextSecondaryBrush => IsDarkTheme
        ? (_brushTextSecondaryDark ??= new(Color.FromArgb(197, 255, 255, 255)))
        : (_brushTextSecondaryLight ??= new(Color.FromArgb(158, 0, 0, 0)));

    private SolidColorBrush TextTertiaryBrush => IsDarkTheme
        ? (_brushTextTertiaryDark ??= new(Color.FromArgb(139, 255, 255, 255)))
        : (_brushTextTertiaryLight ??= new(Color.FromArgb(114, 0, 0, 0)));

    private SolidColorBrush TextDisabledBrush => IsDarkTheme
        ? (_brushTextDisabledDark ??= new(Color.FromArgb(93, 255, 255, 255)))
        : (_brushTextDisabledLight ??= new(Color.FromArgb(92, 0, 0, 0)));

    private SolidColorBrush CardDefaultBrush => IsOledTheme
        ? (_brushOledCard ??= new(Color.FromArgb(255, 14, 15, 19)))
        : (IsDarkTheme
            ? (_brushDarkCard ??= new(Color.FromArgb(18, 255, 255, 255)))
            : (_brushLightCard ??= new(Color.FromArgb(235, 255, 255, 255))));

    private SolidColorBrush CardHoverBrush => IsOledTheme
        ? BrushOledCardHover
        : (IsDarkTheme
            ? (_brushDarkCardHover ??= new(Color.FromArgb(28, 255, 255, 255)))
            : (_brushLightCardHover ??= new(Color.FromArgb(248, 255, 255, 255))));

    private SolidColorBrush CardBorderBrush => IsOledTheme
        ? (_brushOledBorder ??= new(Color.FromArgb(34, 255, 255, 255)))
        : (IsDarkTheme
            ? (_brushDarkBorder ??= new(Color.FromArgb(24, 255, 255, 255)))
            : (_brushLightBorder ??= new(Color.FromArgb(20, 0, 0, 0))));

    private SolidColorBrush ControlFillBrush => IsOledTheme
        ? (_brushOledControlFill ??= new(Color.FromArgb(255, 21, 23, 29)))
        : (IsDarkTheme
            ? (_brushDarkControlFill ??= new(Color.FromArgb(18, 255, 255, 255)))
            : (_brushLightControlFill ??= new(Color.FromArgb(224, 247, 247, 251))));

    private SolidColorBrush ControlStrokeBrush => IsOledTheme
        ? (_brushOledControlStroke ??= new(Color.FromArgb(36, 255, 255, 255)))
        : (IsDarkTheme
            ? (_brushDarkControlStroke ??= new(Color.FromArgb(27, 255, 255, 255)))
            : (_brushLightControlStroke ??= new(Color.FromArgb(24, 0, 0, 0))));

    private SolidColorBrush DividerBrush => IsOledTheme
        ? (_brushOledDivider ??= new(Color.FromArgb(30, 255, 255, 255)))
        : (IsDarkTheme
            ? (_brushDarkDivider ??= new(Color.FromArgb(24, 255, 255, 255)))
            : (_brushLightDivider ??= new(Color.FromArgb(20, 0, 0, 0))));

    private SolidColorBrush SubtleFillBrush => IsDarkTheme
        ? (_brushDarkSubtleFill ??= new(Color.FromArgb(18, 255, 255, 255)))
        : (_brushLightSubtleFill ??= new(Color.FromArgb(12, 0, 0, 0)));

    private SolidColorBrush SolidCanvasBrush => IsDarkTheme
        ? (_brushSolidDark ??= new(Color.FromArgb(255, 24, 25, 30)))
        : (_brushSolidLight ??= new(Color.FromArgb(255, 244, 243, 248)));

    private SolidColorBrush SuccessBrush => IsDarkTheme
        ? (_brushSuccessDark ??= new(Color.FromArgb(255, 52, 211, 153)))
        : (_brushSuccessLight ??= new(Color.FromArgb(255, 15, 123, 70)));

    private SolidColorBrush WarningBrush => IsDarkTheme
        ? (_brushWarningDark ??= new(Color.FromArgb(255, 245, 158, 11)))
        : (_brushWarningLight ??= new(Color.FromArgb(255, 180, 83, 9)));

    private SolidColorBrush CriticalBrush => IsDarkTheme
        ? (_brushCriticalDark ??= new(Color.FromArgb(255, 255, 153, 164)))
        : (_brushCriticalLight ??= new(Color.FromArgb(255, 196, 43, 28)));

    private string S(string key) => SettingsStrings.Get(_state.EffectiveLanguage, key);

    private void InitPersonalization(PersonalizationState loaded, bool deferVisuals = false)
    {
        _personalizationRaw = loaded;
        _personalization = PersonalizationStore.Effective(_personalizationRaw, _supporterStore.IsSupporter);

        _supporterStore.EntitlementChanged += isSupporter =>
        {
            if (_isWindowClosed) return;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_isWindowClosed) return;
                _personalization = PersonalizationStore.Effective(_personalizationRaw, isSupporter);
                ApplyAllPersonalizationVisuals();
                RebuildRows(_state);
                UpdateTrayIconPickerVisuals();
                ScheduleRebuildSettingsAppearance();
            });
        };

        if (deferVisuals)
        {
            // Set theme & canvas color synchronously so frame 0 has zero white/dark flash.
            bool isOled = IsOledTheme;
            ElementTheme targetTheme = isOled ? ElementTheme.Dark : ElementTheme.Default;
            if (RootGrid.RequestedTheme != targetTheme)
            {
                _isUpdatingTheme = true;
                try { RootGrid.RequestedTheme = targetTheme; }
                finally { _isUpdatingTheme = false; }
            }
            RootGrid.Background = isOled
                ? BrushOledBlack
                : (_personalization.BackdropMaterial == "solid" ? SolidCanvasBrush : BrushTransparent);
            UpdateTitleBarCaptionColors();
            return;
        }

        ApplyAllPersonalizationVisuals();
    }

    private void StartDeferredSupporterVerification()
    {
        if (_isWindowClosed || !StartupManager.IsPackaged()) return;
        IntPtr hwnd = _hwnd;
        _ = Task.Run(async () =>
        {
            if (_isWindowClosed) return;
            await _supporterStore.RefreshEntitlementAsync(hwnd);
        });
    }

    private void SavePersonalizationAndApply(PersonalizationState next)
    {
        if (_isWindowClosed) return;
        _personalizationRaw = next.Normalize();
        PersonalizationStore.Save(_personalizationRaw);
        _personalization = PersonalizationStore.Effective(_personalizationRaw, _supporterStore.IsSupporter);
        ApplyAllPersonalizationVisuals();
        RebuildRows(_state);
        UpdateTrayIconPickerVisuals();
        ScheduleRebuildSettingsAppearance();
    }

    private void ScheduleRebuildSettingsAppearance()
    {
        if (_isWindowClosed || !_settingsInitialized || _settingsAppearanceRebuildPending) return;
        _settingsAppearanceRebuildPending = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, () =>
        {
            _settingsAppearanceRebuildPending = false;
            if (_isWindowClosed || !_settingsInitialized) return;
            BuildSettingsAppearanceSection();
        });
    }

    /// Applies immediately if Supporter; otherwise shows an instant LIVE PREVIEW
    /// behind the Taktos Supporter modal and smoothly reverts if closed without unlocking.
    private async Task ApplyOrPreviewPersonalizationAsync(PersonalizationState candidate)
    {
        if (_isWindowClosed) return;
        var normalized = candidate.Normalize();
        if (_supporterStore.IsSupporter)
        {
            SavePersonalizationAndApply(normalized);
            return;
        }

        if (_personalizationPreviewActive || _dialogOpen) return;
        _personalizationPreviewActive = true;

        var previous = _personalization;
        try
        {
            _personalization = normalized;
            ApplyAllPersonalizationVisuals();
            RebuildRows(_state);
            UpdateTrayIconPickerVisuals();
            ScheduleRebuildSettingsAppearance();

            await Task.Delay(260);
            if (_isWindowClosed) return;

            bool unlocked = await ShowSupporterModalAsync();
            if (_isWindowClosed) return;

            if (unlocked && _supporterStore.IsSupporter)
            {
                SavePersonalizationAndApply(normalized);
            }
            else
            {
                _personalization = previous;
                ApplyAllPersonalizationVisuals();
                RebuildRows(_state);
                UpdateTrayIconPickerVisuals();
            }
        }
        finally
        {
            _personalizationPreviewActive = false;
            ScheduleRebuildSettingsAppearance();
        }
    }

    private void ApplyAllPersonalizationVisuals()
    {
        if (_isWindowClosed) return;
        ApplyPersonalizationBackdrop();
        ApplyPersonalizationAccent();
        RefreshAccentBrushCache();
        ApplyAmbientGlow();
        ApplySettingsCardSurfaces();
        UpdateTitleBarCaptionColors();
        UpdateStatusDotBrush();
        _lastEditModeVisualState = null;
        UpdateEditModeButtonVisual();
    }

    private void RefreshAccentBrushCache()
    {
        bool isDark = IsDarkTheme;
        var accent = GetReadableAccentColor(forDarkTheme: isDark);
        _cachedAccentColor = accent;
        _cachedAccentBrush = _activeAccentBrush ?? new SolidColorBrush(accent);
        _cachedAccentFgBrush = _activeAccentFgBrush ?? new SolidColorBrush(GetContrastForegroundColor(accent));
        _cachedAccentPillBgBrush = new SolidColorBrush(Color.FromArgb(isDark ? (byte)28 : (byte)20, accent.R, accent.G, accent.B));
        _cachedAccentPillBorderBrush = new SolidColorBrush(Color.FromArgb(isDark ? (byte)48 : (byte)36, accent.R, accent.G, accent.B));
        _cachedTrayAccentBgBrush = new SolidColorBrush(Color.FromArgb(isDark ? (byte)36 : (byte)22, accent.R, accent.G, accent.B));
        _cachedBannerBgBrush = new SolidColorBrush(Color.FromArgb(isDark ? (byte)22 : (byte)16, accent.R, accent.G, accent.B));
        _cachedBannerBorderBrush = new SolidColorBrush(Color.FromArgb(isDark ? (byte)64 : (byte)48, accent.R, accent.G, accent.B));
    }

    private static Color MixColor(Color a, Color b, double t) => Color.FromArgb(
        255,
        (byte)Math.Clamp((int)Math.Round(a.R + (b.R - a.R) * t), 0, 255),
        (byte)Math.Clamp((int)Math.Round(a.G + (b.G - a.G) * t), 0, 255),
        (byte)Math.Clamp((int)Math.Round(a.B + (b.B - a.B) * t), 0, 255));

    private static Color GetContrastForegroundColor(Color bg)
    {
        double luma = (0.2126 * bg.R + 0.7152 * bg.G + 0.0722 * bg.B) / 255.0;
        return luma > 0.56 ? Color.FromArgb(255, 16, 16, 20) : Colors.White;
    }

    private Color GetReadableAccentColor(bool forDarkTheme)
    {
        var preset = AccentPalettes.GetPreset(_personalization.AccentPreset);
        if (preset is not null && preset.Id != "system")
        {
            if (!forDarkTheme)
            {
                return preset.Id switch
                {
                    "azure" => Color.FromArgb(255, 2, 132, 199),
                    "emerald" => Color.FromArgb(255, 5, 150, 105),
                    "coral" => Color.FromArgb(255, 225, 29, 72),
                    "violet" => Color.FromArgb(255, 109, 40, 217),
                    "amber" => Color.FromArgb(255, 180, 83, 9),
                    "monochrome" => Color.FromArgb(255, 39, 39, 42),
                    _ => Color.FromArgb(255, preset.R, preset.G, preset.B)
                };
            }
            return Color.FromArgb(255, preset.R, preset.G, preset.B);
        }

        Color sys = Color.FromArgb(255, 0, 120, 212);
        if (Application.Current.Resources.TryGetValue("SystemAccentColor", out var raw) && raw is Color c)
            sys = c;

        double luma = (0.2126 * sys.R + 0.7152 * sys.G + 0.0722 * sys.B) / 255.0;
        if (forDarkTheme && luma < 0.36)
            return MixColor(sys, Colors.White, 0.38);
        if (!forDarkTheme && luma > 0.50)
            return MixColor(sys, Colors.Black, 0.32);
        return sys;
    }

    private Brush GetAccentBrush()
    {
        if (_cachedAccentBrush is not null) return _cachedAccentBrush;
        if (_activeAccentBrush is not null) return _activeAccentBrush;
        return new SolidColorBrush(GetReadableAccentColor(forDarkTheme: IsDarkTheme));
    }

    private Color GetAccentBaseColor()
    {
        var preset = AccentPalettes.GetPreset(_personalization.AccentPreset);
        if (preset is not null && preset.Id != "system")
            return Color.FromArgb(255, preset.R, preset.G, preset.B);
        if (Application.Current.Resources.TryGetValue("SystemAccentColor", out var raw) && raw is Color c)
            return c;
        return Color.FromArgb(255, 56, 189, 248);
    }

    private void ApplyPersonalizationBackdrop()
    {
        if (_isWindowClosed) return;

        bool isOled = IsOledTheme;
        ElementTheme targetTheme = isOled ? ElementTheme.Dark : ElementTheme.Default;
        bool themeChanged = RootGrid.RequestedTheme != targetTheme;

        if (themeChanged)
        {
            _isUpdatingTheme = true;
            try
            {
                RootGrid.RequestedTheme = targetTheme;
            }
            finally
            {
                _isUpdatingTheme = false;
            }
        }

        string mat = _personalization.BackdropMaterial;
        RootGrid.Background = isOled
            ? BrushOledBlack
            : (mat == "solid" ? SolidCanvasBrush : BrushTransparent);

        string targetBackdropKey = isOled
            ? "none"
            : mat switch
            {
                "mica_alt" when MicaController.IsSupported() => "mica_alt",
                "acrylic" when DesktopAcrylicController.IsSupported() => "acrylic",
                "solid" => "none",
                _ => MicaController.IsSupported()
                    ? "mica"
                    : (DesktopAcrylicController.IsSupported() ? "acrylic" : "none")
            };

        if (targetBackdropKey == _appliedBackdropKey)
        {
            _pendingBackdropKey = null;
            _backdropInitialized = true;
            return;
        }

        if (!_backdropInitialized && !themeChanged)
        {
            _backdropInitialized = true;
            _pendingBackdropKey = null;
            SetWindowBackdropByKey(targetBackdropKey);
            return;
        }

        _backdropInitialized = true;
        _pendingBackdropKey = targetBackdropKey;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, ApplyPendingBackdrop);
    }

    private void ApplyPendingBackdrop()
    {
        if (_isWindowClosed || _pendingBackdropKey is null) return;
        string key = _pendingBackdropKey;
        _pendingBackdropKey = null;
        if (key == _appliedBackdropKey) return;
        SetWindowBackdropByKey(key);
    }

    private void SetWindowBackdropByKey(string key)
    {
        if (_isWindowClosed) return;
        _appliedBackdropKey = key;
        try
        {
            SystemBackdrop = key switch
            {
                "mica" when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.Base },
                "mica_alt" when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.BaseAlt },
                "acrylic" when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
                _ => null
            };
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"SetWindowBackdropByKey({key}) failed: {ex.Message}");
        }
    }

    private void ApplyPersonalizationAccent()
    {
        if (_customAccentDict is not null)
        {
            RootGrid.Resources.MergedDictionaries.Remove(_customAccentDict);
            _customAccentDict = null;
        }

        var preset = AccentPalettes.GetPreset(_personalization.AccentPreset);
        bool useCustom = preset is not null && preset.Id != "system";

        if (!useCustom)
        {
            _activeAccentBrush = null;
            _activeAccentHoverBrush = null;
            _activeAccentPressedBrush = null;
            _activeAccentFgBrush = null;
            if (!_hasAppliedCustomAccent) return;
            _hasAppliedCustomAccent = false;

            ClearCustomControlAccent(MasterSwitch);
            if (_settingsViewLoaded && StartAtLoginToggle is not null)
                ClearCustomControlAccent(StartAtLoginToggle);
            return;
        }

        _hasAppliedCustomAccent = true;
        bool isDark = IsDarkTheme;
        var baseColor = GetReadableAccentColor(forDarkTheme: isDark);
        var hoverColor = isDark ? MixColor(baseColor, Colors.White, 0.14) : MixColor(baseColor, Colors.Black, 0.08);
        var pressedColor = MixColor(baseColor, Colors.Black, 0.16);
        var fgColor = GetContrastForegroundColor(baseColor);

        var baseBrush = new SolidColorBrush(baseColor);
        var hoverBrush = new SolidColorBrush(hoverColor);
        var pressedBrush = new SolidColorBrush(pressedColor);
        var fgBrush = new SolidColorBrush(fgColor);

        _activeAccentBrush = baseBrush;
        _activeAccentHoverBrush = hoverBrush;
        _activeAccentPressedBrush = pressedBrush;
        _activeAccentFgBrush = fgBrush;

        var dict = new ResourceDictionary
        {
            ["SystemAccentColor"] = baseColor,
            ["AccentFillColorDefaultBrush"] = baseBrush,
            ["AccentFillColorSecondaryBrush"] = hoverBrush,
            ["AccentFillColorTertiaryBrush"] = pressedBrush,
            ["AccentTextFillColorPrimaryBrush"] = baseBrush,
            ["TextOnAccentFillColorPrimaryBrush"] = fgBrush,
            ["SliderTrackValueFill"] = baseBrush,
            ["SliderTrackValueFillPointerOver"] = hoverBrush,
            ["SliderTrackValueFillPressed"] = pressedBrush,
            ["SliderThumbBackground"] = baseBrush,
            ["SliderThumbBackgroundPointerOver"] = hoverBrush,
            ["SliderThumbBackgroundPressed"] = pressedBrush,
            ["ToggleSwitchFillOn"] = baseBrush,
            ["ToggleSwitchFillOnPointerOver"] = hoverBrush,
            ["ToggleSwitchFillOnPressed"] = pressedBrush,
            ["ToggleSwitchKnobFillOn"] = fgBrush,
            ["ToggleSwitchKnobFillOnPointerOver"] = fgBrush,
            ["ToggleSwitchKnobFillOnPressed"] = fgBrush,
            ["AccentButtonBackground"] = baseBrush,
            ["AccentButtonBackgroundPointerOver"] = hoverBrush,
            ["AccentButtonBackgroundPressed"] = pressedBrush,
            ["AccentButtonForeground"] = fgBrush,
            ["AccentButtonForegroundPointerOver"] = fgBrush,
            ["AccentButtonForegroundPressed"] = fgBrush,
            ["TextControlBorderBrushFocused"] = baseBrush,
        };
        _customAccentDict = dict;
        RootGrid.Resources.MergedDictionaries.Add(dict);

        ApplyToggleSwitchAccent(MasterSwitch, baseBrush, hoverBrush, pressedBrush, fgBrush);
        if (_settingsViewLoaded && StartAtLoginToggle is not null)
            ApplyToggleSwitchAccent(StartAtLoginToggle, baseBrush, hoverBrush, pressedBrush, fgBrush);
    }

    private static void ApplyToggleSwitchAccent(ToggleSwitch sw, Brush baseBrush, Brush hoverBrush, Brush pressedBrush, Brush fgBrush)
    {
        sw.Resources["ToggleSwitchFillOn"] = baseBrush;
        sw.Resources["ToggleSwitchFillOnPointerOver"] = hoverBrush;
        sw.Resources["ToggleSwitchFillOnPressed"] = pressedBrush;
        sw.Resources["ToggleSwitchKnobFillOn"] = fgBrush;
        sw.Resources["ToggleSwitchKnobFillOnPointerOver"] = fgBrush;
        sw.Resources["ToggleSwitchKnobFillOnPressed"] = fgBrush;
    }

    private static void ApplySliderAccent(Slider slider, Brush baseBrush, Brush hoverBrush, Brush pressedBrush)
    {
        slider.Resources["SliderTrackValueFill"] = baseBrush;
        slider.Resources["SliderTrackValueFillPointerOver"] = hoverBrush;
        slider.Resources["SliderTrackValueFillPressed"] = pressedBrush;
        slider.Resources["SliderThumbBackground"] = baseBrush;
        slider.Resources["SliderThumbBackgroundPointerOver"] = hoverBrush;
        slider.Resources["SliderThumbBackgroundPressed"] = pressedBrush;
    }

    private static void ClearCustomControlAccent(Control control)
    {
        control.Resources.Clear();
    }

    private void ApplyAccentToLiveControl(Control control)
    {
        if (!_hasAppliedCustomAccent
            || _activeAccentBrush is null
            || _activeAccentHoverBrush is null
            || _activeAccentPressedBrush is null
            || _activeAccentFgBrush is null)
        {
            return;
        }

        if (control is ToggleSwitch sw)
            ApplyToggleSwitchAccent(sw, _activeAccentBrush, _activeAccentHoverBrush, _activeAccentPressedBrush, _activeAccentFgBrush);
        else if (control is Slider sl)
            ApplySliderAccent(sl, _activeAccentBrush, _activeAccentHoverBrush, _activeAccentPressedBrush);
    }

    private void ApplyAmbientGlow()
    {
        if (!_personalization.AmbientGlow)
        {
            if (AmbientGlowLayer is not null)
            {
                AmbientGlowLayer.Visibility = Visibility.Collapsed;
                AmbientGlowLayer.Background = null;
            }
            return;
        }

        if (AmbientGlowLayer is null)
            RootGrid.FindName(nameof(AmbientGlowLayer));
        if (AmbientGlowLayer is null)
            return;

        bool isDark = IsDarkTheme;
        Color c = GetAccentBaseColor();
        byte peakAlpha;

        if (!isDark)
        {
            if (string.Equals(_personalization.AccentPreset, "monochrome", StringComparison.OrdinalIgnoreCase))
            {
                // Soft airy cool-slate sheen in Light Mode (never a dark smudge)
                c = Color.FromArgb(255, 148, 163, 184);
                peakAlpha = 28;
            }
            else
            {
                double luma = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
                if (luma < 0.38)
                    c = MixColor(c, Colors.White, 0.30);
                peakAlpha = 28;
            }
        }
        else
        {
            peakAlpha = IsOledTheme ? (byte)52 : (byte)44;
        }

        AmbientGlowLayer.Background = new LinearGradientBrush
        {
            StartPoint = new Point(0.15, 0.0),
            EndPoint = new Point(0.85, 0.68),
            GradientStops =
            {
                new GradientStop { Color = Color.FromArgb(peakAlpha, c.R, c.G, c.B), Offset = 0.0 },
                new GradientStop { Color = Color.FromArgb((byte)(peakAlpha / 3), c.R, c.G, c.B), Offset = 0.42 },
                new GradientStop { Color = Color.FromArgb(0, c.R, c.G, c.B), Offset = 0.92 }
            }
        };
        AmbientGlowLayer.Visibility = Visibility.Visible;
    }

    private void ApplySettingsCardSurfaces()
    {
        if (!_settingsViewLoaded || SettingsGeneralCard is null) return;

        var bg = CardDefaultBrush;
        var stroke = CardBorderBrush;

        SettingsGeneralCard.Background = bg;
        SettingsGeneralCard.BorderBrush = stroke;
        SettingsTrayCard.Background = bg;
        SettingsTrayCard.BorderBrush = stroke;
        SettingsAppearanceCard.Background = bg;
        SettingsAppearanceCard.BorderBrush = stroke;
        SettingsAboutCard.Background = bg;
        SettingsAboutCard.BorderBrush = stroke;
        SettingsGeneralDivider.Background = DividerBrush;
    }

    private void UpdateStatusDotBrush()
    {
        if (!_state.Enabled)
        {
            StatusDot.Fill = TextDisabledBrush;
        }
        else if (HasActiveReminders())
        {
            StatusDot.Fill = GetAccentBrush();
        }
        else
        {
            StatusDot.Fill = TextTertiaryBrush;
        }
    }

    private void BuildSettingsAppearanceSection()
    {
        if (_isWindowClosed || !_settingsInitialized || !_settingsViewLoaded || SettingsAppearanceHost is null) return;

        SettingsAppearanceHost.Children.Clear();
        bool unlocked = _supporterStore.IsSupporter;
        bool isDark = IsDarkTheme;
        var active = _personalization;
        var accentColor = GetReadableAccentColor(forDarkTheme: isDark);

        // 1. Taktos Supporter Banner
        var banner = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12, 14, 12),
            Background = _cachedBannerBgBrush ?? SubtleFillBrush,
            BorderBrush = _cachedBannerBorderBrush ?? CardBorderBrush,
            BorderThickness = new Thickness(1)
        };

        var bStack = new StackPanel { Spacing = 10 };
        var bText = new StackPanel { Spacing = 4 };
        bText.Children.Add(new TextBlock
        {
            Text = unlocked ? S("pers_unlocked_status") : S("pers_supporter_badge"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = unlocked ? SuccessBrush : TextPrimaryBrush
        });
        bText.Children.Add(new TextBlock
        {
            Text = S("pers_supporter_desc"),
            FontSize = 12,
            Foreground = TextSecondaryBrush,
            TextWrapping = TextWrapping.Wrap
        });
        bStack.Children.Add(bText);

        if (!unlocked)
        {
            var actionRow = new Grid { ColumnSpacing = 10 };
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tip = new TextBlock
            {
                Text = S("pers_preview_tip"),
                FontSize = 11.5,
                Foreground = TextTertiaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(tip, 0);
            actionRow.Children.Add(tip);

            var unlockBtn = new Button
            {
                Content = $"{S("pers_unlock_btn")} ({_supporterStore.FormattedPrice})",
                Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                VerticalAlignment = VerticalAlignment.Center
            };
            unlockBtn.Click += (_, _) =>
            {
                DispatcherQueue.TryEnqueue(async () =>
                {
                    if (_isWindowClosed) return;
                    if (await ShowSupporterModalAsync() && !_isWindowClosed && _supporterStore.IsSupporter)
                    {
                        _personalization = PersonalizationStore.Effective(_personalizationRaw, true);
                        ApplyAllPersonalizationVisuals();
                        RebuildRows(_state);
                        UpdateTrayIconPickerVisuals();
                        ScheduleRebuildSettingsAppearance();
                    }
                });
            };
            Grid.SetColumn(unlockBtn, 1);
            actionRow.Children.Add(unlockBtn);
            bStack.Children.Add(actionRow);
        }

        banner.Child = bStack;
        SettingsAppearanceHost.Children.Add(banner);

        // 2. Theme Mode — Visual Theme Preview Tiles
        var themeGrid = new Grid { ColumnSpacing = 8 };
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sysThemePreview = BuildThemePreviewThumbnail(isOled: false, isDark: isDark);
        var oledThemePreview = BuildThemePreviewThumbnail(isOled: true, isDark: isDark);

        var sysBtn = MakeVisualChoiceTile(
            preview: sysThemePreview,
            label: S("pers_theme_default"),
            selected: active.ThemeMode != "oled",
            accentColor: accentColor,
            isDark: isDark,
            onClick: () =>
            {
                if (_personalization.ThemeMode != "default")
                    return ApplyOrPreviewPersonalizationAsync(_personalization with { ThemeMode = "default" });
                return Task.CompletedTask;
            });
        var oledBtn = MakeVisualChoiceTile(
            preview: oledThemePreview,
            label: S("pers_theme_oled"),
            selected: active.ThemeMode == "oled",
            accentColor: accentColor,
            isDark: isDark,
            onClick: () =>
            {
                if (_personalization.ThemeMode != "oled")
                    return ApplyOrPreviewPersonalizationAsync(_personalization with { ThemeMode = "oled" });
                return Task.CompletedTask;
            });
        Grid.SetColumn(sysBtn, 0);
        Grid.SetColumn(oledBtn, 1);
        themeGrid.Children.Add(sysBtn);
        themeGrid.Children.Add(oledBtn);
        SettingsAppearanceHost.Children.Add(MakeAppearanceSection(S("pers_theme_mode"), themeGrid));

        // 3. Window Material — 4 Tactile Material Preview Tiles
        var matGrid = new Grid { ColumnSpacing = 8 };
        (string Id, string LabelKey)[] materials =
        {
            ("mica", "pers_backdrop_mica"),
            ("mica_alt", "pers_backdrop_mica_alt"),
            ("acrylic", "pers_backdrop_acrylic"),
            ("solid", "pers_backdrop_solid"),
        };
        for (int i = 0; i < materials.Length; i++)
        {
            matGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (id, labelKey) = materials[i];
            var tile = MakeVisualChoiceTile(
                preview: BuildMaterialPreviewSwatch(id, accentColor, isDark),
                label: S(labelKey),
                selected: active.BackdropMaterial == id,
                accentColor: accentColor,
                isDark: isDark,
                onClick: () =>
                {
                    if (_personalization.BackdropMaterial != id)
                        return ApplyOrPreviewPersonalizationAsync(_personalization with { BackdropMaterial = id });
                    return Task.CompletedTask;
                });
            Grid.SetColumn(tile, i);
            matGrid.Children.Add(tile);
        }
        SettingsAppearanceHost.Children.Add(MakeAppearanceSection(S("pers_backdrop"), matGrid));

        // 4. Accent Swatches — Circular Color Pills with Selection Ring & Checkmark
        var swatchBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var selectedRingColor = isDark ? Colors.White : Color.FromArgb(255, 24, 24, 27);
        var unselectedRingColor = isDark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(36, 0, 0, 0);
        var innerDotBorderColor = isDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0);

        foreach (var preset in AccentPalettes.All)
        {
            bool selected = preset.Id == active.AccentPreset;
            var fill = (!isDark && preset.Id == "monochrome")
                ? Color.FromArgb(255, 39, 39, 42)
                : Color.FromArgb(255, preset.R, preset.G, preset.B);
            var checkFg = GetContrastForegroundColor(fill);

            var innerDot = new Grid
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(fill),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(innerDotBorderColor)
            };
            if (selected)
            {
                innerDot.Children.Add(new FontIcon
                {
                    Glyph = "\uE73E",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(checkFg),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var swBtn = new Button
            {
                Width = 30,
                Height = 30,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(15),
                Background = BrushTransparent,
                BorderThickness = new Thickness(selected ? 2 : 1),
                BorderBrush = new SolidColorBrush(selected ? selectedRingColor : unselectedRingColor),
                Content = innerDot,
                Tag = preset.Id
            };
            ToolTipService.SetToolTip(swBtn, S(preset.LabelKey));
            swBtn.Click += (sender, _e) =>
            {
                if (sender is Button b && b.Tag is string id && id != _personalization.AccentPreset)
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (!_isWindowClosed)
                            _ = ApplyOrPreviewPersonalizationAsync(_personalization with { AccentPreset = id });
                    });
                }
            };
            swatchBar.Children.Add(swBtn);
        }
        SettingsAppearanceHost.Children.Add(MakeAppearanceRow(S("pers_accent"), swatchBar));

        // 5. Card Style — 3 Mini Layout Preview Tiles
        var styleGrid = new Grid { ColumnSpacing = 8 };
        (string Id, string LabelKey)[] cardStyles =
        {
            ("cards", "pers_card_cards"),
            ("compact", "pers_card_compact"),
            ("glass", "pers_card_glass"),
        };
        for (int i = 0; i < cardStyles.Length; i++)
        {
            styleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (id, labelKey) = cardStyles[i];
            var tile = MakeVisualChoiceTile(
                preview: BuildCardStylePreview(id, isDark),
                label: S(labelKey),
                selected: active.CardStyle == id,
                accentColor: accentColor,
                isDark: isDark,
                onClick: () =>
                {
                    if (_personalization.CardStyle != id)
                        return ApplyOrPreviewPersonalizationAsync(_personalization with { CardStyle = id });
                    return Task.CompletedTask;
                });
            Grid.SetColumn(tile, i);
            styleGrid.Children.Add(tile);
        }
        SettingsAppearanceHost.Children.Add(MakeAppearanceSection(S("pers_card_style"), styleGrid));

        // 6. Live Progress Bar
        var progToggle = new ToggleSwitch
        {
            IsOn = active.ShowProgressBar,
            OnContent = "",
            OffContent = "",
            MinWidth = 0
        };
        ApplyAccentToLiveControl(progToggle);
        progToggle.Toggled += (_, _) =>
        {
            bool nextVal = progToggle.IsOn;
            if (nextVal != _personalization.ShowProgressBar)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_isWindowClosed)
                        _ = ApplyOrPreviewPersonalizationAsync(_personalization with { ShowProgressBar = nextVal });
                });
            }
        };
        SettingsAppearanceHost.Children.Add(MakeAppearanceRow(S("pers_progress_bar"), progToggle));

        // 7. Ambient Accent Glow
        var glowToggle = new ToggleSwitch
        {
            IsOn = active.AmbientGlow,
            OnContent = "",
            OffContent = "",
            MinWidth = 0
        };
        ApplyAccentToLiveControl(glowToggle);
        glowToggle.Toggled += (_, _) =>
        {
            bool nextVal = glowToggle.IsOn;
            if (nextVal != _personalization.AmbientGlow)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_isWindowClosed)
                        _ = ApplyOrPreviewPersonalizationAsync(_personalization with { AmbientGlow = nextVal });
                });
            }
        };
        SettingsAppearanceHost.Children.Add(MakeAppearanceRow(S("pers_ambient_glow"), glowToggle));
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool EnableWindow(IntPtr hWnd, bool bEnable);

    private const int GWLP_HWNDPARENT = -8;

    private async Task<bool> ShowSupporterModalAsync()
    {
        if (_dialogOpen || _isWindowClosed) return false;
        _dialogOpen = true;
        bool unlockedInDialog = false;

        try
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var modal = new Window { Title = S("pers_supporter_badge") };

            IntPtr modalHwnd = WindowNative.GetWindowHandle(modal);
            var modalWindowId = Win32Interop.GetWindowIdFromWindow(modalHwnd);
            var modalAppWin = AppWindow.GetFromWindowId(modalWindowId);

            var presenter = OverlappedPresenter.CreateForDialog();
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            modalAppWin.SetPresenter(presenter);

            string iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Taktos.ico");
            if (System.IO.File.Exists(iconPath))
                modalAppWin.SetIcon(iconPath);

            var modalSize = DipToPx(600, 410);
            int mx = 100, my = 100;
            if (_appWindow is not null)
            {
                var pPos = _appWindow.Position;
                var pSz = _appWindow.Size;
                mx = pPos.X + (pSz.Width - modalSize.Width) / 2;
                my = pPos.Y + (pSz.Height - modalSize.Height) / 2;
            }
            var display = DisplayArea.GetFromWindowId(_appWindow?.Id ?? modalWindowId, DisplayAreaFallback.Primary);
            if (display is not null)
            {
                var wa = display.WorkArea;
                mx = Math.Clamp(mx, wa.X + 16, Math.Max(wa.X + 16, wa.X + wa.Width - modalSize.Width - 16));
                my = Math.Clamp(my, wa.Y + 16, Math.Max(wa.Y + 16, wa.Y + wa.Height - modalSize.Height - 16));
            }
            modalAppWin.MoveAndResize(new RectInt32(mx, my, modalSize.Width, modalSize.Height));

            bool isOled = IsOledTheme;
            bool dark = IsDarkTheme;
            bool hasBackdrop = false;

            if (!isOled)
            {
                if (MicaController.IsSupported())
                {
                    modal.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                    hasBackdrop = true;
                }
                else if (DesktopAcrylicController.IsSupported())
                {
                    modal.SystemBackdrop = new DesktopAcrylicBackdrop();
                    hasBackdrop = true;
                }
            }

            if (AppWindowTitleBar.IsCustomizationSupported())
            {
                var tb = modalAppWin.TitleBar;
                tb.ExtendsContentIntoTitleBar = true;
                tb.ButtonBackgroundColor = Colors.Transparent;
                tb.ButtonInactiveBackgroundColor = Colors.Transparent;
            }

            var primary = TextPrimaryBrush;
            var secondary = TextSecondaryBrush;
            var dividerBrush = DividerBrush;
            var successBrush = SuccessBrush;
            var warningBrush = WarningBrush;

            var leftPanel = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            leftPanel.Children.Add(new Image
            {
                Source = new BitmapImage(new Uri("ms-appx:///Assets/Store/Square44x44Logo.png")),
                Width = 42,
                Height = 42,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            leftPanel.Children.Add(new TextBlock
            {
                Text = S("pers_supporter_badge"),
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                Foreground = primary
            });
            leftPanel.Children.Add(new TextBlock
            {
                Text = S("pers_supporter_desc"),
                FontSize = 12.5,
                Foreground = secondary,
                TextWrapping = TextWrapping.Wrap
            });

            var statusText = new TextBlock
            {
                FontSize = 12,
                Foreground = warningBrush,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };
            leftPanel.Children.Add(statusText);

            var buyBtn = new Button
            {
                Content = $"{S("pers_unlock_btn")} ({_supporterStore.FormattedPrice})",
                Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var restoreBtn = new Button
            {
                Content = S("pers_restore_btn"),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            leftPanel.Children.Add(buyBtn);
            leftPanel.Children.Add(restoreBtn);

            var rightPanel = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            string[] perks =
            {
                S("pers_theme_oled"),
                $"{S("pers_backdrop")}: {S("pers_backdrop_mica_alt")} / {S("pers_backdrop_acrylic")} / {S("pers_backdrop_solid")}",
                S("pers_accent"),
                $"{S("pers_card_style")}: {S("pers_card_compact")} / {S("pers_card_glass")}",
                S("pers_progress_bar"),
                S("pers_ambient_glow")
            };
            foreach (var p in perks)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
                row.Children.Add(new FontIcon { Glyph = "\uE73E", FontSize = 13, Foreground = successBrush, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new TextBlock { Text = p, FontSize = 13, Foreground = primary, TextWrapping = TextWrapping.Wrap });
                rightPanel.Children.Add(row);
            }

            var twoCol = new Grid { ColumnSpacing = 22 };
            twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var divider = new Border
            {
                Width = 1,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = dividerBrush
            };

            Grid.SetColumn(leftPanel, 0);
            Grid.SetColumn(divider, 1);
            Grid.SetColumn(rightPanel, 2);
            twoCol.Children.Add(leftPanel);
            twoCol.Children.Add(divider);
            twoCol.Children.Add(rightPanel);

            var closeBtn = new Button
            {
                Content = S("close"),
                MinWidth = 96,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            closeBtn.Click += (_, _) => modal.Close();

            var modalRoot = new Grid
            {
                RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light,
                FlowDirection = _state.IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                Background = isOled
                    ? BrushOledBlack
                    : (hasBackdrop ? BrushTransparent : SolidCanvasBrush)
            };
            modalRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            modalRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            modalRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var dragArea = new Grid { Background = BrushTransparent };
            Grid.SetRow(dragArea, 0);
            modalRoot.Children.Add(dragArea);

            var bodyPad = new Grid { Padding = new Thickness(24, 4, 24, 14) };
            bodyPad.Children.Add(twoCol);
            Grid.SetRow(bodyPad, 1);
            modalRoot.Children.Add(bodyPad);

            var footerBar = new Border
            {
                Padding = new Thickness(24, 10, 24, 14),
                BorderThickness = new Thickness(0, 1, 0, 0),
                BorderBrush = dividerBrush,
                Child = closeBtn
            };
            Grid.SetRow(footerBar, 2);
            modalRoot.Children.Add(footerBar);

            modalRoot.KeyDown += (_, ke) =>
            {
                if (ke.Key == VirtualKey.Escape)
                {
                    ke.Handled = true;
                    modal.Close();
                }
            };

            modal.Content = modalRoot;
            if (AppWindowTitleBar.IsCustomizationSupported())
            {
                modal.SetTitleBar(dragArea);
                ApplyTitleBarCaptionColors(modalAppWin.TitleBar, dark);
            }

            buyBtn.Click += async (_, _) =>
            {
                buyBtn.IsEnabled = false;
                restoreBtn.IsEnabled = false;
                statusText.Visibility = Visibility.Collapsed;

                var res = await _supporterStore.PurchaseAsync(modalHwnd);
                if (res.Outcome is SupporterPurchaseOutcome.Purchased or SupporterPurchaseOutcome.AlreadyPurchased)
                {
                    unlockedInDialog = true;
                    modal.Close();
                }
                else if (res.Outcome == SupporterPurchaseOutcome.NotPackaged)
                {
                    statusText.Text = S("pers_store_notice");
                    statusText.Visibility = Visibility.Visible;
                    buyBtn.IsEnabled = true;
                    restoreBtn.IsEnabled = true;
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(res.Message))
                    {
                        statusText.Text = res.Message;
                        statusText.Visibility = Visibility.Visible;
                    }
                    buyBtn.IsEnabled = true;
                    restoreBtn.IsEnabled = true;
                }
            };

            restoreBtn.Click += async (_, _) =>
            {
                buyBtn.IsEnabled = false;
                restoreBtn.IsEnabled = false;
                statusText.Visibility = Visibility.Collapsed;
                if (await _supporterStore.RefreshEntitlementAsync(modalHwnd))
                {
                    unlockedInDialog = true;
                    modal.Close();
                }
                else
                {
                    statusText.Text = S("pers_store_notice");
                    statusText.Visibility = Visibility.Visible;
                    buyBtn.IsEnabled = true;
                    restoreBtn.IsEnabled = true;
                }
            };

            modal.Closed += (_, _) =>
            {
                if (_hwnd != IntPtr.Zero)
                {
                    EnableWindow(_hwnd, true);
                    SetForegroundWindow(_hwnd);
                }
                tcs.TrySetResult(unlockedInDialog);
            };

            if (_hwnd != IntPtr.Zero && modalHwnd != IntPtr.Zero)
            {
                SetWindowLongPtrW(modalHwnd, GWLP_HWNDPARENT, _hwnd);
                EnableWindow(_hwnd, false);
            }

            modal.Activate();
            await tcs.Task;
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"ShowSupporterModalAsync error: {ex.Message}");
            if (_hwnd != IntPtr.Zero) EnableWindow(_hwnd, true);
        }
        finally
        {
            _dialogOpen = false;
        }

        return unlockedInDialog;
    }

    private Grid MakeAppearanceRow(string label, FrameworkElement control)
    {
        var g = new Grid { ColumnSpacing = 12 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tb = new TextBlock
        {
            Text = label,
            FontSize = 13.5,
            Foreground = TextPrimaryBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(tb, 0);
        Grid.SetColumn(control, 1);
        g.Children.Add(tb);
        g.Children.Add(control);
        return g;
    }

    private StackPanel MakeAppearanceSection(string label, FrameworkElement content)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            Foreground = TextSecondaryBrush
        });
        panel.Children.Add(content);
        return panel;
    }

    private Button MakeVisualChoiceTile(
        UIElement preview,
        string label,
        bool selected,
        Color accentColor,
        bool isDark,
        Func<Task> onClick)
    {
        var stack = new StackPanel
        {
            Spacing = 7,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        stack.Children.Add(preview);
        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = TextPrimaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var btn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 9, 8, 8),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(selected ? 1.5 : 1),
            BorderBrush = selected
                ? (_cachedAccentBrush ?? GetAccentBrush())
                : ControlStrokeBrush,
            Background = selected
                ? (_cachedAccentPillBgBrush ?? SubtleFillBrush)
                : ControlFillBrush,
            Content = stack
        };

        btn.Click += (_, _) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!_isWindowClosed)
                    _ = onClick();
            });
        };
        return btn;
    }

    private static UIElement BuildThemePreviewThumbnail(bool isOled, bool isDark)
    {
        var container = new Border
        {
            Height = 32,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(44, 255, 255, 255) : Color.FromArgb(38, 0, 0, 0)),
            Padding = new Thickness(6, 5, 6, 5)
        };

        if (isOled)
        {
            container.Background = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0));
            var bars = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            bars.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(255, 36, 39, 48)) });
            bars.Children.Add(new Border { Height = 6, Width = 54, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(255, 24, 26, 33)) });
            container.Child = bars;
        }
        else
        {
            container.Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(255, 248, 249, 252), Offset = 0.0 },
                    new GradientStop { Color = Color.FromArgb(255, 226, 231, 240), Offset = 0.49 },
                    new GradientStop { Color = Color.FromArgb(255, 42, 45, 52), Offset = 0.51 },
                    new GradientStop { Color = Color.FromArgb(255, 26, 28, 34), Offset = 1.0 }
                }
            };
            var pill = new Border
            {
                Height = 6,
                Width = 42,
                CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)),
                BorderThickness = new Thickness(0.5),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 0, 0, 0))
            };
            container.Child = pill;
        }

        return container;
    }

    private static UIElement BuildMaterialPreviewSwatch(string materialId, Color accentColor, bool isDark)
    {
        var swatch = new Border
        {
            Height = 28,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0))
        };

        if (!isDark)
        {
            swatch.Background = materialId switch
            {
                "mica_alt" => new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop { Color = Color.FromArgb(255, 236, 240, 248), Offset = 0.0 },
                        new GradientStop { Color = Color.FromArgb(255, 215, 222, 236), Offset = 1.0 }
                    }
                },
                "acrylic" => new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop { Color = Color.FromArgb(88, accentColor.R, accentColor.G, accentColor.B), Offset = 0.0 },
                        new GradientStop { Color = Color.FromArgb(230, 255, 255, 255), Offset = 0.52 },
                        new GradientStop { Color = Color.FromArgb(255, 224, 231, 243), Offset = 1.0 }
                    }
                },
                "solid" => new SolidColorBrush(Color.FromArgb(255, 244, 243, 248)),
                _ => new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop { Color = Color.FromArgb(255, 250, 251, 255), Offset = 0.0 },
                        new GradientStop { Color = Color.FromArgb(255, 232, 236, 244), Offset = 1.0 }
                    }
                }
            };
            return swatch;
        }

        swatch.Background = materialId switch
        {
            "mica_alt" => new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(255, 46, 52, 66), Offset = 0.0 },
                    new GradientStop { Color = Color.FromArgb(255, 26, 29, 36), Offset = 1.0 }
                }
            },
            "acrylic" => new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(190, accentColor.R, accentColor.G, accentColor.B), Offset = 0.0 },
                    new GradientStop { Color = Color.FromArgb(110, 255, 255, 255), Offset = 0.48 },
                    new GradientStop { Color = Color.FromArgb(150, 32, 36, 44), Offset = 1.0 }
                }
            },
            "solid" => new SolidColorBrush(Color.FromArgb(255, 34, 36, 42)),
            _ => new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(180, 62, 66, 78), Offset = 0.0 },
                    new GradientStop { Color = Color.FromArgb(190, 36, 38, 44), Offset = 1.0 }
                }
            }
        };

        return swatch;
    }

    private static UIElement BuildCardStylePreview(string cardStyle, bool isDark)
    {
        var box = new Grid { Height = 28, VerticalAlignment = VerticalAlignment.Center };

        if (cardStyle == "compact")
        {
            var group = new Border
            {
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(55, 160, 165, 175) : Color.FromArgb(36, 0, 0, 0)),
                Background = new SolidColorBrush(isDark ? Color.FromArgb(24, 160, 165, 175) : Color.FromArgb(255, 255, 255, 255)),
                Padding = new Thickness(6, 4, 6, 4)
            };
            var stack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new Border
            {
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                Background = new SolidColorBrush(isDark ? Color.FromArgb(130, 180, 185, 195) : Color.FromArgb(64, 0, 0, 0))
            });
            stack.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(isDark ? Color.FromArgb(50, 160, 165, 175) : Color.FromArgb(24, 0, 0, 0))
            });
            stack.Children.Add(new Border
            {
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                Background = new SolidColorBrush(isDark ? Color.FromArgb(110, 180, 185, 195) : Color.FromArgb(48, 0, 0, 0))
            });
            group.Child = stack;
            box.Children.Add(group);
        }
        else
        {
            bool glass = cardStyle == "glass";
            var stack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 2; i++)
            {
                Color borderCol = isDark
                    ? (glass ? Color.FromArgb(110, 255, 255, 255) : Color.FromArgb(55, 160, 165, 175))
                    : (glass ? Color.FromArgb(48, 30, 41, 59) : Color.FromArgb(34, 0, 0, 0));
                Color bgCol = isDark
                    ? (glass ? Color.FromArgb(38, 255, 255, 255) : Color.FromArgb(28, 160, 165, 175))
                    : (glass ? Color.FromArgb(165, 226, 234, 248) : Color.FromArgb(255, 255, 255, 255));

                stack.Children.Add(new Border
                {
                    Height = 11,
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(borderCol),
                    Background = new SolidColorBrush(bgCol)
                });
            }
            box.Children.Add(stack);
        }

        return box;
    }
}
