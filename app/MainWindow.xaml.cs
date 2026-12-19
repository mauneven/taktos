using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using WinRT.Interop;

namespace Taktos;

public sealed partial class MainWindow : Window
{
    private const string IconEdit = "\uE70F";
    private const string IconDone = "\uE73E";
    private const string IconDelete = "\uE74D";

    private static readonly (string Id, string LabelKey, string? Glyph)[] TrayIconChoices =
    {
        ("app", "tray_app", null),
        ("clock", "tray_clock", "\uE823"),
        ("timer", "tray_timer", "\uE916"),
        ("bell", "tray_bell", "\uEA8F"),
        ("pulse", "tray_pulse", "\uE9D2"),
        ("ring", "tray_ring", "\uEA3A"),
    };

    private sealed class ReminderRowRefs
    {
        public required uint Id { get; init; }
        public required Border Card { get; init; }
        public required Slider MinutesSlider { get; init; }
        public required TextBlock MinutesText { get; init; }
        public ToggleSwitch? EnabledSwitch { get; init; }
        public TextBlock? NameText { get; init; }
        public TextBlock? CountdownText { get; init; }
        public Border? CountdownPill { get; init; }
        public TextBox? NameBox { get; init; }
        public ProgressBar? IntervalProgress { get; init; }
        public bool? LastPillActive { get; set; }
    }

    private sealed class LanguageComboItem
    {
        public required string Code { get; init; }
        public required string Label { get; init; }
        public override string ToString() => Label;
    }

    private sealed class TrayPickerTileRef
    {
        public required string Id { get; init; }
        public required Button Button { get; init; }
        public FontIcon? Icon { get; init; }
        public required TextBlock Label { get; init; }
    }

    private IntPtr _hwnd;
    private AppWindow? _appWindow;
    private SystemTrayIcon? _tray;
    private ToastNotifier? _notifier;
    private DispatcherTimer? _tickTimer;
    private DispatcherTimer? _debounceTimer;
    private Timer? _bgPollTimer;
    private int _bgPollBusy;
    private bool _inBackgroundPollMode;
    private SettingsViewControl? _settingsView;
    private bool _settingsInitialized;
    private bool _startupToggleLoaded;
    private bool _startupEnabledCached;
    private bool _cleanedUp;
    private bool _needsUiSyncOnShow;
    private bool _initialUiPopulated;
    private bool _tooltipsInitialized;
    private long _lastTrayTooltipTickMs;
    private bool? _lastEditModeVisualState;
    private string? _lastAppliedTrayIcon;

    private AppStateDto _state;
    private readonly List<ReminderRowRefs> _rows = new();
    private readonly List<TrayPickerTileRef> _trayPickerTiles = new();
    private bool _editing;
    private bool _showingSettings;
    private int _cursor;
    private bool _isHiddenToTray;
    private bool _forceExit;
    private bool _suppressEvents;
    private string _lastStructureSignature = string.Empty;

    private readonly Dictionary<uint, uint> _pendingMinutes = new();
    private readonly Dictionary<uint, string> _pendingRenames = new();

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    private const int SW_RESTORE = 9;

    public MainWindow(bool startInBackground)
    {
        InitializeComponent();

        _hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);
        _appWindow = AppWindow.GetFromWindowId(windowId);

        // Configure window geometry & titlebar FIRST while the parallel startup prefetch
        // (Rust DLL load + config.toml + i18n + personalization.json) runs on a worker thread.
        ConfigureWindowChrome();

        StartupPrefetchResult prefetch;
        var prefetchTask = App.StartupPrefetchTask;
        if (prefetchTask is not null)
        {
            prefetch = prefetchTask.GetAwaiter().GetResult();
        }
        else
        {
            string systemLocale = CultureInfo.CurrentUICulture.Name;
            var (initial, err) = CoreBridge.Init(systemLocale);
            prefetch = new StartupPrefetchResult(initial, err, PersonalizationStore.Load());
        }

        _state = prefetch.State ?? throw new InvalidOperationException($"Failed to initialize Taktos core: {prefetch.Error}");

        if (startInBackground)
        {
            // Silent tray boot: defer visual tree rows and Mica backdrop until the user opens the window.
            InitPersonalization(prefetch.Personalization, deferVisuals: true);
            _needsUiSyncOnShow = true;
            StartTimers();
            EnsureTrayIconInitialized();
            HideToTray();
        }
        else
        {
            // Build Frame 1 in a single XAML/DWM pass so we allocate only one GPU surface
            // and keep @1s WorkingSet ultra-lean while still overlapping Rust init via StartupPrefetchTask.
            _initialUiPopulated = true;
            InitPersonalization(prefetch.Personalization, deferVisuals: false);
            ApplyState(_state, forceRebuild: true);
            StartTimers();
        }

        // Defer all non-critical COM/Shell/Store/Registry/Icon/Tooltip work until after the first frame paints
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, OnPostFirstFrameInit);
    }

    private void OnPostFirstFrameInit()
    {
        if (_isWindowClosed) return;

        if (_appWindow is not null)
        {
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Taktos.ico");
            if (File.Exists(iconPath))
                _appWindow.SetIcon(iconPath);
        }

        _tooltipsInitialized = true;
        ApplyHeaderTooltips(_state);

        EnsureTrayIconInitialized();
        EnsureToastNotifierInitialized();

        if (_state.IsFirstRun)
        {
            _ = EnableAutostartFirstRunAsync();
        }

        StartDeferredSupporterVerification();
        MemoryHelper.SchedulePostStartupTrim(() => _isWindowClosed);
    }

    private void ApplyHeaderTooltips(AppStateDto state)
    {
        string editLabel = _editing ? state.Labels.Done : state.Labels.Edit;
        ToolTipService.SetToolTip(EditModeButton, editLabel);
        AutomationProperties.SetName(EditModeButton, editLabel);
        ToolTipService.SetToolTip(MasterSwitch, state.Labels.Master);
        AutomationProperties.SetName(MasterSwitch, state.Labels.Master);
        ToolTipService.SetToolTip(SettingsButton, S("settings"));
    }

    private double GetDpiScale()
    {
        uint dpi = _hwnd != IntPtr.Zero ? GetDpiForWindow(_hwnd) : 96;
        return dpi > 0 ? dpi / 96.0 : 1.0;
    }

    private SizeInt32 DipToPx(int widthDip, int heightDip)
    {
        double scale = GetDpiScale();
        return new SizeInt32(
            (int)Math.Round(widthDip * scale),
            (int)Math.Round(heightDip * scale));
    }

    private void ConfigureWindowChrome()
    {
        if (_appWindow is null) return;

        _appWindow.Title = "Taktos";

        var target = DipToPx(500, 640);
        var minPx = DipToPx(400, 460);
        var display = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);
        if (display is not null)
        {
            var wa = display.WorkArea;
            int w = Math.Clamp(target.Width, Math.Min(minPx.Width, wa.Width - 32), (int)(wa.Width * 0.90));
            int h = Math.Clamp(target.Height, Math.Min(minPx.Height, wa.Height - 32), (int)(wa.Height * 0.90));
            int x = wa.X + (wa.Width - w) / 2;
            int y = wa.Y + (wa.Height - h) / 2;
            _appWindow.MoveAndResize(new RectInt32(x, y, w, h));
        }
        else
        {
            _appWindow.Resize(target);
        }

        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            var tb = _appWindow.TitleBar;
            tb.ExtendsContentIntoTitleBar = true;
            tb.ButtonBackgroundColor = Colors.Transparent;
            tb.ButtonInactiveBackgroundColor = Colors.Transparent;
            SetTitleBar(TitleBarDragRegion);
            UpdateTitleBarCaptionColors();
        }

        _lastSystemTheme = RootGrid.ActualTheme;

        RootGrid.ActualThemeChanged += (_, _) =>
        {
            if (_isUpdatingTheme || _isWindowClosed) return;
            if (RootGrid.RequestedTheme == ElementTheme.Default)
                _lastSystemTheme = RootGrid.ActualTheme;

            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, () =>
            {
                if (_isUpdatingTheme || _isWindowClosed) return;
                ApplyAllPersonalizationVisuals();
                _tray?.RefreshThemeIcon();
                RebuildRows(_state);
                UpdateTrayIconPickerVisuals();
                ScheduleRebuildSettingsAppearance();
            });
        };

        Closed += (_, _) => _isWindowClosed = true;

        _appWindow.Changed += (_, args) =>
        {
            if (_isWindowClosed) return;
            if (args.DidVisibilityChange || args.DidPresenterChange)
            {
                UpdateSchedulerTimerMode();
            }
        };

        _appWindow.Closing += (_, args) =>
        {
            if (!_forceExit)
            {
                args.Cancel = true;
                HideToTray();
            }
            else
            {
                CleanupBeforeExit();
            }
        };
    }

    private static void ApplyTitleBarCaptionColors(AppWindowTitleBar tb, bool dark)
    {
        tb.ButtonForegroundColor = dark ? Color.FromArgb(255, 240, 240, 240) : Color.FromArgb(255, 24, 24, 24);
        tb.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonPressedForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonInactiveForegroundColor = dark ? Color.FromArgb(160, 220, 220, 220) : Color.FromArgb(160, 60, 60, 60);
        tb.ButtonHoverBackgroundColor = dark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0);
        tb.ButtonPressedBackgroundColor = dark ? Color.FromArgb(38, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0);
    }

    private void UpdateTitleBarCaptionColors()
    {
        if (_appWindow is null || !AppWindowTitleBar.IsCustomizationSupported()) return;
        ApplyTitleBarCaptionColors(_appWindow.TitleBar, IsDarkTheme);
    }

    private void EnsureTrayIconInitialized()
    {
        if (_tray is not null || _isWindowClosed) return;

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Taktos.ico");
        _tray = new SystemTrayIcon(
            hwnd: _hwnd,
            iconPath: iconPath,
            initialIconStyle: _state.TrayIcon,
            getMenuState: () => new TrayMenuState(
                Enabled: _state.Enabled,
                OpenLabel: _state.Labels.TrayOpen,
                TurnOnLabel: _state.Labels.TrayTurnOn,
                TurnOffLabel: _state.Labels.TrayTurnOff,
                QuitLabel: _state.Labels.TrayQuit),
            onOpen: () => DispatcherQueue.TryEnqueue(ShowFromTray),
            onToggleWindow: () => DispatcherQueue.TryEnqueue(ToggleWindowVisibility),
            onSetMaster: on => DispatcherQueue.TryEnqueue(() => SetMaster(on)),
            onSnooze: id => DispatcherQueue.TryEnqueue(() => SnoozeReminder(id)),
            onQuit: () => DispatcherQueue.TryEnqueue(QuitApplication),
            minWidthDip: 400,
            minHeightDip: 460);
        _lastAppliedTrayIcon = _state.TrayIcon;
        _tray.UpdateTooltip(_state.TrayTooltip);
    }

    private void EnsureToastNotifierInitialized()
    {
        if (_notifier is not null || _isWindowClosed) return;

        _notifier = new ToastNotifier(
            onSnooze: id => DispatcherQueue.TryEnqueue(() => SnoozeReminder(id)),
            onOpen: () => DispatcherQueue.TryEnqueue(ShowFromTray),
            fallbackBalloon: (title, body) => DispatcherQueue.TryEnqueue(() =>
            {
                EnsureTrayIconInitialized();
                _tray?.ShowReminderBalloon(title, body);
            }));
    }

    private void PopulateLanguageCombo()
    {
        if (_settingsView is not { } sv) return;
        _suppressEvents = true;
        sv.LanguageComboBox.Items.Clear();
        sv.LanguageComboBox.Items.Add(new LanguageComboItem { Code = "auto", Label = S("language_auto") });
        foreach (var lang in CoreBridge.GetLanguages())
        {
            sv.LanguageComboBox.Items.Add(new LanguageComboItem { Code = lang.Code, Label = lang.NativeName });
        }
        SelectLanguageInCombo(_state.ConfiguredLanguage);
        _suppressEvents = false;
    }

    private void SelectLanguageInCombo(string configuredCode)
    {
        if (!_settingsInitialized || _settingsView is not { } sv || sv.LanguageComboBox.Items.Count == 0) return;

        string target = string.IsNullOrWhiteSpace(configuredCode) ? "auto" : configuredCode;
        for (int i = 0; i < sv.LanguageComboBox.Items.Count; i++)
        {
            if (sv.LanguageComboBox.Items[i] is LanguageComboItem item
                && string.Equals(item.Code, target, StringComparison.OrdinalIgnoreCase))
            {
                if (sv.LanguageComboBox.SelectedIndex != i)
                    sv.LanguageComboBox.SelectedIndex = i;
                return;
            }
        }
        if (sv.LanguageComboBox.SelectedIndex != 0)
            sv.LanguageComboBox.SelectedIndex = 0;
    }

    private async Task EnableAutostartFirstRunAsync()
    {
        var st = await StartupManager.SetEnabledAsync(true);
        _startupEnabledCached = st.IsEnabled;
        _startupToggleLoaded = true;
        if (_isWindowClosed || _settingsView is null) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_isWindowClosed || _settingsView is not { } sv) return;
            _suppressEvents = true;
            sv.StartAtLoginToggle.IsOn = st.IsEnabled;
            _suppressEvents = false;
        });
    }

    private async Task LoadStartupToggleAsync()
    {
        var st = await StartupManager.GetStatusAsync();
        _startupEnabledCached = st.IsEnabled;
        _startupToggleLoaded = true;
        if (_isWindowClosed || _settingsView is null) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_isWindowClosed || _settingsView is not { } sv) return;
            _suppressEvents = true;
            sv.StartAtLoginToggle.IsOn = st.IsEnabled;
            _suppressEvents = false;
        });
    }

    private void StartTimers()
    {
        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += (_, _) => OnTick();

        _bgPollTimer = new Timer(OnBackgroundPoll, null, Timeout.Infinite, Timeout.Infinite);

        _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _debounceTimer.Tick += (_, _) =>
        {
            _debounceTimer.Stop();
            FlushPendingEdits();
        };

        UpdateSchedulerTimerMode();
    }

    private bool IsWindowVisiblyActive()
    {
        if (_isWindowClosed || _isHiddenToTray || _appWindow is null) return false;
        if (!_appWindow.IsVisible) return false;
        if (_appWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Minimized)
            return false;
        return true;
    }

    private bool HasActiveReminders()
    {
        if (!_state.Enabled) return false;
        var list = _state.Reminders;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Enabled) return true;
        }
        return false;
    }

    private void SyncTimerActiveState()
    {
        if (_isWindowClosed || _tickTimer is null) return;

        if (_inBackgroundPollMode)
        {
            _tickTimer.Stop();
            ScheduleNextBackgroundPoll();
        }
        else if (IsWindowVisiblyActive() && HasActiveReminders())
        {
            if (!_tickTimer.IsEnabled)
                _tickTimer.Start();
        }
        else
        {
            _tickTimer.Stop();
        }
    }

    private void ScheduleNextBackgroundPoll()
    {
        if (_isWindowClosed || !_inBackgroundPollMode) return;
        long nextMs = CoreBridge.NextDueMs();
        if (nextMs < 0)
        {
            _bgPollTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        }
        else
        {
            _bgPollTimer?.Change(nextMs, Timeout.Infinite);
        }
    }

    private void UpdateSchedulerTimerMode()
    {
        if (_isWindowClosed) return;

        bool visible = IsWindowVisiblyActive();
        if (visible)
        {
            bool wasBackground = _inBackgroundPollMode;
            _inBackgroundPollMode = false;
            _bgPollTimer?.Change(Timeout.Infinite, Timeout.Infinite);

            if (wasBackground || _needsUiSyncOnShow)
            {
                _needsUiSyncOnShow = false;
                var (fresh, _) = CoreBridge.GetState();
                if (fresh is not null)
                {
                    ApplyState(fresh, forceRebuild: false);
                }
            }

            SyncTimerActiveState();
        }
        else
        {
            _tickTimer?.Stop();
            bool enteringBackground = !_inBackgroundPollMode;
            _inBackgroundPollMode = true;
            ScheduleNextBackgroundPoll();
            if (enteringBackground && !_isHiddenToTray)
            {
                MemoryHelper.TrimMemory(aggressive: true);
            }
        }
    }

    private void OnBackgroundPoll(object? _)
    {
        if (_isWindowClosed || !_inBackgroundPollMode) return;
        if (Interlocked.CompareExchange(ref _bgPollBusy, 1, 0) != 0) return;

        try
        {
            // Zero-allocation fast path when no reminders are due (returns null without parsing JSON)
            var due = CoreBridge.PollDue();
            if (due is not null && due.Count > 0 && !_isWindowClosed)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (_isWindowClosed) return;
                    EnsureToastNotifierInitialized();
                    for (int i = 0; i < due.Count; i++)
                    {
                        _notifier?.Send(due[i]);
                    }

                    var (fresh, _) = CoreBridge.GetState();
                    if (fresh is not null)
                    {
                        _state = fresh;
                        _tray?.UpdateTooltip(fresh.TrayTooltip);
                        _needsUiSyncOnShow = true;
                    }
                });
            }
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"OnBackgroundPoll error: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _bgPollBusy, 0);
            ScheduleNextBackgroundPoll();
        }
    }

    private void OnTick()
    {
        if (_isWindowClosed || !IsWindowVisiblyActive())
        {
            UpdateSchedulerTimerMode();
            return;
        }

        if (!HasActiveReminders())
        {
            _tickTimer?.Stop();
            return;
        }

        var (fast, _) = CoreBridge.TickFast();
        if (fast is null) return;

        if (fast.Due.Count > 0)
        {
            EnsureToastNotifierInitialized();
            for (int i = 0; i < fast.Due.Count; i++)
            {
                _notifier?.Send(fast.Due[i]);
            }
        }

        if (fast.NeedsFullSync || fast.Items.Count != _rows.Count)
        {
            var (fresh, _) = CoreBridge.GetState();
            if (fresh is not null)
                ApplyState(fresh, forceRebuild: false);
            return;
        }

        PatchCountdownFast(fast);
    }

    private void PatchCountdownFast(FastTickResultDto fast)
    {
        // Throttle Shell_NotifyIconW cross-process IPC to explorer.exe while window is visible
        // (tooltip is always refreshed immediately on state changes and on HideToTray).
        long nowMs = Environment.TickCount64;
        if (_tray is not null && nowMs - _lastTrayTooltipTickMs >= 15_000)
        {
            _lastTrayTooltipTickMs = nowMs;
            _tray.UpdateTooltip(fast.TrayTooltip);
        }

        if (StatusText.Text != fast.StatusText)
            StatusText.Text = fast.StatusText;

        var items = fast.Items;
        var reminders = _state.Reminders;
        bool masterEnabled = _state.Enabled;
        int count = Math.Min(_rows.Count, Math.Min(items.Count, reminders.Count));
        for (int i = 0; i < count; i++)
        {
            var row = _rows[i];
            var item = items[i];
            if (row.Id != item.Id) continue;

            if (row.CountdownText is not null && row.CountdownText.Text != item.CountdownText)
                row.CountdownText.Text = item.CountdownText;

            if (row.CountdownPill is not null)
            {
                var nextVis = string.IsNullOrEmpty(item.CountdownText) ? Visibility.Collapsed : Visibility.Visible;
                if (row.CountdownPill.Visibility != nextVis)
                    row.CountdownPill.Visibility = nextVis;
            }

            if (row.IntervalProgress is not null)
            {
                var r = reminders[i];
                row.IntervalProgress.Value = ComputeProgressFraction(r.Enabled, r.Minutes, item.RemainingSecs, masterEnabled);
            }
        }
    }

    // ------------------------------------------------------------ Navigation (Reminders <-> Settings)

    private void EnsureSettingsViewLoaded()
    {
        if (_settingsView is not null) return;
        var sv = new SettingsViewControl { Name = "SettingsView" };
        sv.SettingsBackButton.Click += SettingsBackButton_Click;
        sv.LanguageComboBox.SelectionChanged += LanguageComboBox_SelectionChanged;
        sv.StartAtLoginToggle.Toggled += StartAtLoginToggle_Toggled;
        sv.OpenConfigButton.Click += OpenConfigButton_Click;
        Grid.SetRow(sv, 1);
        MainContentGrid.Children.Add(sv);
        _settingsView = sv;
        ApplySettingsCardSurfaces();
        ApplyAccentToLiveControl(sv.StartAtLoginToggle);
    }

    private void EnsureSettingsInitialized()
    {
        EnsureSettingsViewLoaded();
        if (_settingsInitialized || _settingsView is not { } sv) return;
        _settingsInitialized = true;
        PopulateLanguageCombo();
        RefreshSettingsTextsAndPickers();
        if (_startupToggleLoaded)
        {
            _suppressEvents = true;
            sv.StartAtLoginToggle.IsOn = _startupEnabledCached;
            _suppressEvents = false;
        }
        else
        {
            _ = LoadStartupToggleAsync();
        }
    }

    private void OpenSettingsView()
    {
        FlushPendingEdits();
        _showingSettings = true;
        EnsureSettingsInitialized();
        RemindersView.Visibility = Visibility.Collapsed;
        if (_settingsView is not null)
            _settingsView.Visibility = Visibility.Visible;
        UpdateTrayIconPickerVisuals();
        SelectLanguageInCombo(_state.ConfiguredLanguage);
    }

    private void CloseSettingsView()
    {
        _showingSettings = false;
        if (_settingsView is not null)
            _settingsView.Visibility = Visibility.Collapsed;
        RemindersView.Visibility = Visibility.Visible;
    }

    private void RefreshSettingsTextsAndPickers()
    {
        if (!_settingsInitialized || _settingsView is not { } sv || _isWindowClosed) return;
        sv.SettingsTitleText.Text = S("settings");
        ToolTipService.SetToolTip(sv.SettingsBackButton, S("back"));
        AutomationProperties.SetName(sv.SettingsBackButton, S("back"));
        ToolTipService.SetToolTip(SettingsButton, S("settings"));
        AutomationProperties.SetName(SettingsButton, S("settings"));

        sv.SettingsGeneralHeader.Text = S("general_header");
        sv.SettingsLanguageLabel.Text = S("language");
        sv.SettingsLanguageDesc.Text = S("language_desc");
        sv.SettingsStartupLabel.Text = S("start_with_windows");
        sv.SettingsStartupDesc.Text = S("start_with_windows_desc");

        sv.SettingsTrayHeader.Text = S("tray_header");
        sv.SettingsTrayDesc.Text = S("tray_desc");

        sv.SettingsAppearanceHeader.Text = S("appearance_header");
        sv.SettingsAboutHeader.Text = S("about_header");
        sv.SettingsAboutDesc.Text = S("about_desc");
        sv.OpenConfigButton.Content = S("open_config");

        if (sv.LanguageComboBox.Items.Count > 0 && sv.LanguageComboBox.Items[0] is LanguageComboItem first)
        {
            if (first.Label != S("language_auto"))
            {
                PopulateLanguageCombo();
            }
        }

        BuildTrayIconPicker();
        BuildSettingsAppearanceSection();
    }

    private void BuildTrayIconPicker()
    {
        if (_isWindowClosed || _settingsView is not { } sv) return;

        var pickerGrid = sv.TrayIconPickerGrid;
        pickerGrid.Children.Clear();
        pickerGrid.ColumnDefinitions.Clear();
        _trayPickerTiles.Clear();

        for (int i = 0; i < TrayIconChoices.Length; i++)
        {
            pickerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (id, labelKey, glyph) = TrayIconChoices[i];

            var contentStack = new StackPanel
            {
                Spacing = 5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            FontIcon? icon = null;
            if (glyph is null)
            {
                contentStack.Children.Add(new Image
                {
                    Source = new BitmapImage(new Uri("ms-appx:///Assets/Store/Square44x44Logo.png")),
                    Width = 18,
                    Height = 18,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }
            else
            {
                icon = new FontIcon
                {
                    Glyph = glyph,
                    FontSize = 16,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                contentStack.Children.Add(icon);
            }

            var label = new TextBlock
            {
                Text = S(labelKey),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            contentStack.Children.Add(label);

            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 56,
                Padding = new Thickness(4, 6, 4, 6),
                CornerRadius = new CornerRadius(6),
                Content = contentStack,
                Tag = id
            };

            btn.Click += (sender, _) =>
            {
                if (sender is Button b && b.Tag is string chosen)
                {
                    var (next, _) = CoreBridge.SetTrayIcon(chosen);
                    if (next is not null)
                    {
                        _state = next;
                        _tray?.SetIconStyle(next.TrayIcon);
                        UpdateTrayIconPickerVisuals();
                    }
                }
            };

            Grid.SetColumn(btn, i);
            pickerGrid.Children.Add(btn);
            _trayPickerTiles.Add(new TrayPickerTileRef
            {
                Id = id,
                Button = btn,
                Icon = icon,
                Label = label
            });
        }

        UpdateTrayIconPickerVisuals();
    }

    private void UpdateTrayIconPickerVisuals()
    {
        if (_isWindowClosed || _trayPickerTiles.Count == 0) return;

        string activeStyle = string.IsNullOrWhiteSpace(_state.TrayIcon) ? "app" : _state.TrayIcon;
        var accentBrush = _cachedAccentBrush ?? GetAccentBrush();
        var accentBg = _cachedTrayAccentBgBrush ?? SubtleFillBrush;
        var ctrlFill = ControlFillBrush;
        var ctrlStroke = ControlStrokeBrush;
        var textPrimary = TextPrimaryBrush;
        var textSecondary = TextSecondaryBrush;

        foreach (var tile in _trayPickerTiles)
        {
            bool selected = string.Equals(tile.Id, activeStyle, StringComparison.OrdinalIgnoreCase);
            if (selected)
            {
                tile.Button.Background = accentBg;
                tile.Button.BorderBrush = accentBrush;
                tile.Button.BorderThickness = new Thickness(1.5);
                if (tile.Icon is not null) tile.Icon.Foreground = accentBrush;
                tile.Label.Foreground = textPrimary;
                tile.Label.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                tile.Button.Background = ctrlFill;
                tile.Button.BorderBrush = ctrlStroke;
                tile.Button.BorderThickness = new Thickness(1);
                if (tile.Icon is not null) tile.Icon.Foreground = textPrimary;
                tile.Label.Foreground = textSecondary;
                tile.Label.FontWeight = FontWeights.Normal;
            }
        }
    }

    // ------------------------------------------------------------ Tray & Window Lifecycle

    private void ShowFromTray()
    {
        _isHiddenToTray = false;
        if (!_initialUiPopulated)
        {
            _initialUiPopulated = true;
            ApplyAllPersonalizationVisuals();
            ApplyState(_state, forceRebuild: true);
        }
        _appWindow?.Show();
        if (_hwnd != IntPtr.Zero)
        {
            if (IsIconic(_hwnd))
                ShowWindow(_hwnd, SW_RESTORE);
            SetForegroundWindow(_hwnd);
        }
        Activate();
        _needsUiSyncOnShow = true;
        UpdateSchedulerTimerMode();
    }

    private void HideToTray()
    {
        FlushPendingEdits();
        EnsureTrayIconInitialized();
        if (_initialUiPopulated)
        {
            var (fresh, _) = CoreBridge.GetState();
            if (fresh is not null)
            {
                _state = fresh;
                _tray?.UpdateTooltip(fresh.TrayTooltip);
                _lastTrayTooltipTickMs = Environment.TickCount64;
            }
        }
        _isHiddenToTray = true;
        _appWindow?.Hide();
        UpdateSchedulerTimerMode();
        MemoryHelper.TrimMemory(aggressive: true);
    }

    private void ToggleWindowVisibility()
    {
        if (_isHiddenToTray) ShowFromTray();
        else HideToTray();
    }

    private void QuitApplication()
    {
        FlushPendingEdits();
        _forceExit = true;
        CleanupBeforeExit();
        Close();
        Application.Current.Exit();
    }

    private void CleanupBeforeExit()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;
        _isWindowClosed = true;
        _inBackgroundPollMode = false;

        _tickTimer?.Stop();
        _debounceTimer?.Stop();
        var bgTimer = Interlocked.Exchange(ref _bgPollTimer, null);
        bgTimer?.Dispose();

        FlushPendingEdits();
        _notifier?.Dispose();
        _notifier = null;
        _tray?.Dispose();
        _tray = null;

        if (Application.Current is App app)
            app.ReleaseSingleInstanceMutex();
    }

    // ------------------------------------------------------------ Pending Edit Flush

    private void ScheduleFlush()
    {
        _debounceTimer?.Stop();
        _debounceTimer?.Start();
    }

    private void FlushPendingEdits()
    {
        if (_pendingMinutes.Count == 0 && _pendingRenames.Count == 0)
            return;

        AppStateDto? latest = null;

        if (_pendingMinutes.Count > 0)
        {
            var mins = new List<KeyValuePair<uint, uint>>(_pendingMinutes);
            _pendingMinutes.Clear();
            foreach (var kv in mins)
            {
                var (next, _) = CoreBridge.SetReminderMinutes(kv.Key, kv.Value);
                if (next is not null) latest = next;
            }
        }

        if (_pendingRenames.Count > 0)
        {
            var names = new List<KeyValuePair<uint, string>>(_pendingRenames);
            _pendingRenames.Clear();
            foreach (var kv in names)
            {
                var (next, _) = CoreBridge.RenameReminder(kv.Key, kv.Value);
                if (next is not null) latest = next;
            }
        }

        if (latest is not null)
        {
            ApplyState(latest, forceRebuild: false);
        }
    }

    // ------------------------------------------------------------ Pure Windows 11 Fluent State & Rendering

    private string ComputeStructureSignature(AppStateDto state)
    {
        var sb = new System.Text.StringBuilder(96);
        sb.Append(_editing ? '1' : '0').Append('|')
          .Append(state.EffectiveLanguage).Append('|')
          .Append(_personalization.CardStyle).Append('|')
          .Append(_personalization.ShowProgressBar ? '1' : '0').Append('|')
          .Append(_personalization.ThemeMode).Append('|')
          .Append(_personalization.AccentPreset).Append('|')
          .Append(IsDarkTheme ? '1' : '0').Append('|');
        for (int i = 0; i < state.Reminders.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(state.Reminders[i].Id);
        }
        return sb.ToString();
    }

    private void UpdateEditModeButtonVisual()
    {
        if (_isWindowClosed) return;
        if (_lastEditModeVisualState == _editing) return;
        _lastEditModeVisualState = _editing;

        if (_editing)
        {
            var accentBrush = _cachedAccentBrush ?? GetAccentBrush();
            EditModeButton.Background = accentBrush;
            EditModeButton.BorderBrush = accentBrush;
            EditModeButton.BorderThickness = new Thickness(1);
            EditModeIcon.Foreground = _cachedAccentFgBrush ?? TextPrimaryBrush;
        }
        else
        {
            EditModeButton.Background = BrushTransparent;
            EditModeButton.BorderBrush = BrushTransparent;
            EditModeButton.BorderThickness = new Thickness(0);
            EditModeIcon.Foreground = TextPrimaryBrush;
        }
    }

    private void ApplyState(AppStateDto state, bool forceRebuild)
    {
        bool langChanged = !string.Equals(_state.EffectiveLanguage, state.EffectiveLanguage, StringComparison.OrdinalIgnoreCase);
        _state = state;
        if (_tray is not null)
        {
            _tray.UpdateTooltip(state.TrayTooltip);
            _lastTrayTooltipTickMs = Environment.TickCount64;
        }
        if (!string.Equals(_lastAppliedTrayIcon, state.TrayIcon, StringComparison.OrdinalIgnoreCase))
        {
            _lastAppliedTrayIcon = state.TrayIcon;
            _tray?.SetIconStyle(state.TrayIcon);
        }

        if (_isHiddenToTray && !forceRebuild)
        {
            _needsUiSyncOnShow = true;
            SyncTimerActiveState();
            return;
        }

        var targetFlow = state.IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        if (RootGrid.FlowDirection != targetFlow)
            RootGrid.FlowDirection = targetFlow;

        if (StatusText.Text != state.StatusText)
            StatusText.Text = state.StatusText;
        UpdateStatusDotBrush();

        string editGlyph = _editing ? IconDone : IconEdit;
        if (EditModeIcon.Glyph != editGlyph)
            EditModeIcon.Glyph = editGlyph;

        if (_tooltipsInitialized && (forceRebuild || langChanged || _lastEditModeVisualState != _editing))
        {
            ApplyHeaderTooltips(state);
        }

        UpdateEditModeButtonVisual();

        if (_editing)
        {
            if (AddReminderText.Text != state.Labels.NewReminder)
                AddReminderText.Text = state.Labels.NewReminder;
            AddReminderButton.Visibility = Visibility.Visible;
        }
        else
        {
            AddReminderButton.Visibility = Visibility.Collapsed;
        }

        bool showEmpty = !_editing && state.Reminders.Count == 0;
        if (showEmpty)
        {
            if (EmptyStateText.Text != state.Labels.Empty)
                EmptyStateText.Text = state.Labels.Empty;
            EmptyStateText.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyStateText.Visibility = Visibility.Collapsed;
        }

        _suppressEvents = true;
        if (MasterSwitch.IsOn != state.Enabled)
            MasterSwitch.IsOn = state.Enabled;
        if (_settingsInitialized)
            SelectLanguageInCombo(state.ConfiguredLanguage);
        _suppressEvents = false;

        ReminderListPanel.Opacity = state.Enabled ? 1.0 : (IsDarkTheme ? 0.50 : 0.58);

        if (langChanged && _settingsInitialized)
        {
            RefreshSettingsTextsAndPickers();
        }

        string sig = ComputeStructureSignature(state);
        if (forceRebuild || sig != _lastStructureSignature)
        {
            _lastStructureSignature = sig;
            RebuildRows(state);
        }
        else
        {
            PatchRowsInPlace(state);
        }

        SyncTimerActiveState();
    }

    private (Brush CardBg, Brush CardHoverBg, Brush CardBorder) GetRowSurfaceBrushes()
    {
        bool oled = IsOledTheme;
        bool dark = IsDarkTheme;
        string style = _personalization.CardStyle;

        if (style == "compact")
        {
            return (
                BrushTransparent,
                oled ? BrushOledCardHover : SubtleFillBrush,
                BrushTransparent);
        }

        if (style == "glass")
        {
            return dark
                ? (BrushDarkGlassCard, BrushDarkGlassHover, BrushDarkGlassBorder)
                : (BrushLightGlassCard, BrushLightGlassHover, BrushLightGlassBorder);
        }

        return (CardDefaultBrush, CardHoverBrush, CardBorderBrush);
    }

    private void ApplyCountdownPillStyle(Border pill, TextBlock text, bool isActive)
    {
        if (isActive)
        {
            text.Foreground = _cachedAccentBrush ?? GetAccentBrush();
            text.FontWeight = FontWeights.SemiBold;
            pill.Background = _cachedAccentPillBgBrush ?? SubtleFillBrush;
            pill.BorderBrush = _cachedAccentPillBorderBrush ?? BrushTransparent;
            pill.BorderThickness = new Thickness(1);
        }
        else
        {
            text.Foreground = TextSecondaryBrush;
            text.FontWeight = FontWeights.Normal;
            pill.Background = SubtleFillBrush;
            pill.BorderBrush = BrushTransparent;
            pill.BorderThickness = new Thickness(0);
        }
    }

    private void RebuildRows(AppStateDto state)
    {
        if (_isWindowClosed) return;

        ReminderListPanel.Children.Clear();
        _rows.Clear();

        bool compact = _personalization.CardStyle == "compact";

        if (compact && state.Reminders.Count > 0)
        {
            CompactGroupContainer.Background = CardDefaultBrush;
            CompactGroupContainer.BorderBrush = CardBorderBrush;
            CompactGroupContainer.BorderThickness = new Thickness(1);
            ReminderListPanel.Spacing = 0;
        }
        else
        {
            CompactGroupContainer.Background = BrushTransparent;
            CompactGroupContainer.BorderBrush = BrushTransparent;
            CompactGroupContainer.BorderThickness = new Thickness(0);
            ReminderListPanel.Spacing = 10;
        }

        var dividerBrush = DividerBrush;
        for (int i = 0; i < state.Reminders.Count; i++)
        {
            var r = state.Reminders[i];
            if (compact && i > 0)
            {
                ReminderListPanel.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(16, 0, 16, 0),
                    Background = dividerBrush
                });
            }

            var row = BuildRow(r, _editing, state.Labels);
            ReminderListPanel.Children.Add(row.Card);
            _rows.Add(row);
        }

        _cursor = _rows.Count == 0 ? 0 : Math.Clamp(_cursor, 0, _rows.Count - 1);
    }

    private static double ComputeProgressFraction(bool reminderEnabled, uint minutes, ulong? remainingSecs, bool masterEnabled)
    {
        if (!masterEnabled || !reminderEnabled || !remainingSecs.HasValue || minutes == 0)
            return 0.0;
        double total = minutes * 60.0;
        double elapsed = Math.Clamp(total - remainingSecs.Value, 0.0, total);
        return (elapsed / total) * 100.0;
    }

    private static double ComputeProgressFraction(ReminderStateDto r, bool masterEnabled) =>
        ComputeProgressFraction(r.Enabled, r.Minutes, r.RemainingSecs, masterEnabled);

    private void PatchRowsInPlace(AppStateDto state)
    {
        _suppressEvents = true;
        try
        {
            for (int i = 0; i < _rows.Count && i < state.Reminders.Count; i++)
            {
                var row = _rows[i];
                var r = state.Reminders[i];
                if (row.Id != r.Id) continue;

                row.Card.Opacity = r.Enabled ? 1.0 : (IsDarkTheme ? 0.56 : 0.64);

                if (row.EnabledSwitch is not null && row.EnabledSwitch.IsOn != r.Enabled)
                    row.EnabledSwitch.IsOn = r.Enabled;

                if (!_pendingMinutes.ContainsKey(r.Id))
                {
                    if ((uint)Math.Round(row.MinutesSlider.Value) != r.Minutes)
                        row.MinutesSlider.Value = r.Minutes;
                    row.MinutesText.Text = r.MinutesText;
                }

                if (row.NameText is not null && row.NameText.Text != r.DisplayName)
                    row.NameText.Text = r.DisplayName;

                if (row.CountdownText is not null && row.CountdownText.Text != r.CountdownText)
                    row.CountdownText.Text = r.CountdownText;

                if (row.CountdownPill is not null && row.CountdownText is not null)
                {
                    var nextVis = string.IsNullOrEmpty(r.CountdownText) ? Visibility.Collapsed : Visibility.Visible;
                    if (row.CountdownPill.Visibility != nextVis)
                        row.CountdownPill.Visibility = nextVis;

                    bool isActive = r.Enabled && state.Enabled;
                    if (row.LastPillActive != isActive)
                    {
                        row.LastPillActive = isActive;
                        ApplyCountdownPillStyle(row.CountdownPill, row.CountdownText, isActive);
                    }
                }

                if (row.IntervalProgress is not null)
                    row.IntervalProgress.Value = ComputeProgressFraction(r, state.Enabled);

                if (row.NameBox is not null
                    && !_pendingRenames.ContainsKey(r.Id)
                    && row.NameBox.FocusState == FocusState.Unfocused
                    && row.NameBox.Text != r.DisplayName)
                {
                    row.NameBox.Text = r.DisplayName;
                }
            }
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private ReminderRowRefs BuildRow(ReminderStateDto r, bool editing, UiLabelsDto labels)
    {
        uint id = r.Id;
        bool compact = _personalization.CardStyle == "compact";
        var (cardBg, cardHoverBg, cardBorder) = GetRowSurfaceBrushes();

        var card = new Border
        {
            Background = cardBg,
            BorderBrush = cardBorder,
            BorderThickness = new Thickness(compact ? 0 : 1),
            CornerRadius = new CornerRadius(compact ? 0 : 8),
            Padding = compact ? new Thickness(16, 10, 16, 8) : new Thickness(16, 12, 16, 10),
            Opacity = r.Enabled ? 1.0 : (IsDarkTheme ? 0.56 : 0.64)
        };

        // Pure Fluent hover: whisper-soft background tint ONLY — NEVER a colored border!
        card.PointerEntered += (_, _) =>
        {
            card.Background = cardHoverBg;
            int idx = _rows.FindIndex(x => x.Id == id);
            if (idx >= 0) _cursor = idx;
        };
        card.PointerExited += (_, _) => card.Background = cardBg;

        var rootStack = new StackPanel { Spacing = 6 };

        // Top row
        var topGrid = new Grid { ColumnSpacing = 10 };
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock? nameText = null;
        TextBlock? countdownText = null;
        Border? countdownPill = null;
        ToggleSwitch? enabledSwitch = null;
        TextBox? nameBox = null;

        if (editing)
        {
            nameBox = new TextBox
            {
                Text = r.DisplayName,
                PlaceholderText = labels.NamePlaceholder,
                FontSize = 14,
                CornerRadius = new CornerRadius(6)
            };
            nameBox.TextChanged += (s, _) =>
            {
                if (_suppressEvents) return;
                _pendingRenames[id] = ((TextBox)s).Text;
                ScheduleFlush();
            };
            Grid.SetColumn(nameBox, 0);
            Grid.SetColumnSpan(nameBox, 2);
            topGrid.Children.Add(nameBox);

            var deleteBtn = new Button
            {
                Width = 34,
                Height = 32,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                Background = BrushTransparent,
                BorderThickness = new Thickness(0),
                Content = new FontIcon
                {
                    Glyph = IconDelete,
                    FontSize = 14,
                    Foreground = CriticalBrush
                }
            };
            ToolTipService.SetToolTip(deleteBtn, labels.Delete);
            AutomationProperties.SetName(deleteBtn, labels.Delete);
            deleteBtn.Click += (_, _) =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_isWindowClosed)
                        DeleteReminder(id);
                });
            };
            Grid.SetColumn(deleteBtn, 2);
            topGrid.Children.Add(deleteBtn);
        }
        else
        {
            nameText = new TextBlock
            {
                Text = r.DisplayName,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextPrimaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 1,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(nameText, 0);
            topGrid.Children.Add(nameText);

            countdownText = new TextBlock
            {
                Text = r.CountdownText,
                FontSize = 12,
                MinWidth = 38,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Typography.SetNumeralAlignment(countdownText, FontNumeralAlignment.Tabular);

            countdownPill = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 2, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = string.IsNullOrEmpty(r.CountdownText) ? Visibility.Collapsed : Visibility.Visible,
                Child = countdownText
            };
            ApplyCountdownPillStyle(countdownPill, countdownText, r.Enabled && _state.Enabled);
            Grid.SetColumn(countdownPill, 1);
            topGrid.Children.Add(countdownPill);

            enabledSwitch = new ToggleSwitch
            {
                IsOn = r.Enabled,
                OnContent = "",
                OffContent = "",
                MinWidth = 0,
                Padding = new Thickness(0),
                Margin = new Thickness(2, 0, -8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(enabledSwitch, r.DisplayName);
            ApplyAccentToLiveControl(enabledSwitch);
            enabledSwitch.Toggled += (s, _) =>
            {
                if (_suppressEvents) return;
                SetReminderEnabled(id, ((ToggleSwitch)s).IsOn);
            };
            Grid.SetColumn(enabledSwitch, 2);
            topGrid.Children.Add(enabledSwitch);
        }

        // Bottom row: Clean full-width Fluent Slider + tabular minutes label
        var bottomGrid = new Grid { ColumnSpacing = 12 };
        bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var slider = new Slider
        {
            Minimum = 1,
            Maximum = 120,
            StepFrequency = 1,
            TickPlacement = TickPlacement.None,
            IsThumbToolTipEnabled = false,
            Value = r.Minutes,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, -4)
        };
        AutomationProperties.SetName(slider, r.DisplayName);
        ApplyAccentToLiveControl(slider);
        Grid.SetColumn(slider, 0);
        bottomGrid.Children.Add(slider);

        var minutesText = new TextBlock
        {
            Text = r.MinutesText,
            FontSize = 12.5,
            MinWidth = 52,
            TextAlignment = TextAlignment.End,
            Foreground = TextSecondaryBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        Typography.SetNumeralAlignment(minutesText, FontNumeralAlignment.Tabular);
        Grid.SetColumn(minutesText, 1);
        bottomGrid.Children.Add(minutesText);

        slider.ValueChanged += (s, e) =>
        {
            if (_suppressEvents) return;
            uint mins = (uint)Math.Clamp(Math.Round(e.NewValue), 1, 120);
            minutesText.Text = FormatMinutesLocally(mins);
            _pendingMinutes[id] = mins;
            ScheduleFlush();
        };

        rootStack.Children.Add(topGrid);
        rootStack.Children.Add(bottomGrid);

        // Optional Supporter Live Progress Bar
        ProgressBar? progressBar = null;
        if (_personalization.ShowProgressBar && !editing)
        {
            progressBar = new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = ComputeProgressFraction(r, _state.Enabled),
                Height = 2.5,
                CornerRadius = new CornerRadius(1.5),
                Margin = new Thickness(0, 2, 0, 0),
                Foreground = GetAccentBrush(),
                Background = SubtleFillBrush
            };
            rootStack.Children.Add(progressBar);
        }

        card.Child = rootStack;

        return new ReminderRowRefs
        {
            Id = id,
            Card = card,
            MinutesSlider = slider,
            MinutesText = minutesText,
            EnabledSwitch = enabledSwitch,
            NameText = nameText,
            CountdownText = countdownText,
            CountdownPill = countdownPill,
            NameBox = nameBox,
            IntervalProgress = progressBar,
            LastPillActive = r.Enabled && _state.Enabled
        };
    }

    private string FormatMinutesLocally(uint mins)
    {
        if (_state.Reminders.Count > 0)
        {
            var sample = _state.Reminders[0];
            string num = sample.Minutes.ToString(CultureInfo.InvariantCulture);
            if (sample.MinutesText.Contains(num, StringComparison.Ordinal))
                return sample.MinutesText.Replace(num, mins.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }
        return $"{mins} min";
    }

    // ------------------------------------------------------------ Actions

    private void SetMaster(bool on)
    {
        FlushPendingEdits();
        var (next, _) = CoreBridge.SetMaster(on);
        if (next is not null)
            ApplyState(next, forceRebuild: false);
    }

    private void SetReminderEnabled(uint id, bool on)
    {
        FlushPendingEdits();
        var (next, _) = CoreBridge.SetReminderEnabled(id, on);
        if (next is not null)
            ApplyState(next, forceRebuild: false);
    }

    private void AddReminder()
    {
        FlushPendingEdits();
        var (res, _) = CoreBridge.AddReminder();
        if (res is null) return;

        _editing = true;
        ApplyState(res.State, forceRebuild: true);
        int idx = _rows.FindIndex(r => r.Id == res.CreatedId);
        if (idx >= 0)
        {
            _cursor = idx;
            FocusCursorNameBox();
        }
    }

    private void DeleteReminder(uint id)
    {
        _pendingMinutes.Remove(id);
        _pendingRenames.Remove(id);
        FlushPendingEdits();

        var (next, _) = CoreBridge.DeleteReminder(id);
        if (next is not null)
        {
            ApplyState(next, forceRebuild: true);
        }
    }

    private void SnoozeReminder(uint id)
    {
        var (next, _) = CoreBridge.Snooze(id, 5);
        if (next is not null)
            ApplyState(next, forceRebuild: false);
    }

    private void SetEditing(bool on)
    {
        if (_editing == on) return;
        FlushPendingEdits();
        _editing = on;
        ApplyState(_state, forceRebuild: true);
    }

    private void FocusCursorNameBox()
    {
        if (_cursor < 0 || _cursor >= _rows.Count) return;
        var box = _rows[_cursor].NameBox;
        if (box is not null)
        {
            box.Focus(FocusState.Keyboard);
            box.SelectAll();
            _rows[_cursor].Card.StartBringIntoView();
        }
    }

    private void MoveCursor(int delta)
    {
        if (_rows.Count == 0) return;
        _cursor = Math.Clamp(_cursor + delta, 0, _rows.Count - 1);
        _rows[_cursor].MinutesSlider.Focus(FocusState.Keyboard);
        _rows[_cursor].Card.StartBringIntoView();
    }

    private void ToggleCursorRow()
    {
        if (_cursor < 0 || _cursor >= _rows.Count) return;
        var row = _rows[_cursor];
        var list = _state.Reminders;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Id == row.Id)
            {
                SetReminderEnabled(row.Id, !list[i].Enabled);
                return;
            }
        }
    }

    private void AdjustCursorRow(int delta)
    {
        if (_cursor < 0 || _cursor >= _rows.Count) return;
        var row = _rows[_cursor];
        row.MinutesSlider.Value = Math.Clamp(row.MinutesSlider.Value + delta, 1, 120);
    }

    // ------------------------------------------------------------ XAML Event Handlers

    private void MasterSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents) return;
        SetMaster(MasterSwitch.IsOn);
    }

    private void EditModeButton_Click(object sender, RoutedEventArgs e) => SetEditing(!_editing);

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettingsView();

    private void SettingsBackButton_Click(object sender, RoutedEventArgs e) => CloseSettingsView();

    private void AddReminderButton_Click(object sender, RoutedEventArgs e) => AddReminder();

    private async void StartAtLoginToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents || _settingsView is not { } sv) return;
        bool want = sv.StartAtLoginToggle.IsOn;
        var st = await StartupManager.SetEnabledAsync(want);
        _startupEnabledCached = st.IsEnabled;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_isWindowClosed || _settingsView is not { } live) return;
            _suppressEvents = true;
            live.StartAtLoginToggle.IsOn = st.IsEnabled;
            _suppressEvents = false;
        });
    }

    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || _settingsView is not { } sv) return;
        if (sv.LanguageComboBox.SelectedItem is not LanguageComboItem item) return;
        FlushPendingEdits();
        var (next, _) = CoreBridge.SetLanguage(item.Code);
        if (next is not null)
        {
            ApplyState(next, forceRebuild: true);
            RefreshSettingsTextsAndPickers();
        }
    }

    private void OpenConfigButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (File.Exists(_state.ConfigPath))
            {
                Process.Start(new ProcessStartInfo(_state.ConfigPath) { UseShellExecute = true });
            }
        }
        catch { }
    }

    // ------------------------------------------------------------ Silent Power-User Keyboard Shortcuts

    private static bool IsKeyDown(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;

    private void RootGrid_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool ctrl = IsKeyDown(VirtualKey.Control);
        bool shift = IsKeyDown(VirtualKey.Shift);
        bool alt = IsKeyDown(VirtualKey.Menu);

        if (ctrl && e.Key == VirtualKey.W)
        {
            e.Handled = true;
            HideToTray();
            return;
        }

        if (_showingSettings)
        {
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                CloseSettingsView();
            }
            return;
        }

        var focused = RootGrid.XamlRoot is not null
            ? FocusManager.GetFocusedElement(RootGrid.XamlRoot)
            : null;
        bool inText = focused is TextBox;
        bool onControl = focused is ButtonBase or ToggleSwitch or ComboBox;

        if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            if (inText)
            {
                FlushPendingEdits();
                if (_cursor >= 0 && _cursor < _rows.Count)
                    _rows[_cursor].MinutesSlider.Focus(FocusState.Keyboard);
            }
            else if (_editing)
            {
                SetEditing(false);
            }
            else
            {
                HideToTray();
            }
            return;
        }

        if (inText)
        {
            if (e.Key is VirtualKey.Enter or VirtualKey.Down or VirtualKey.Up)
            {
                e.Handled = true;
                FlushPendingEdits();
                if (e.Key == VirtualKey.Down) MoveCursor(1);
                else if (e.Key == VirtualKey.Up) MoveCursor(-1);
                else if (_cursor >= 0 && _cursor < _rows.Count)
                    _rows[_cursor].MinutesSlider.Focus(FocusState.Keyboard);
            }
            return;
        }

        if (ctrl || alt) return;

        int step = shift ? 5 : 1;
        switch (e.Key)
        {
            case VirtualKey.J:
            case VirtualKey.Down:
                e.Handled = true;
                MoveCursor(1);
                break;
            case VirtualKey.K:
            case VirtualKey.Up:
                e.Handled = true;
                MoveCursor(-1);
                break;
            case VirtualKey.H:
            case VirtualKey.Left:
                e.Handled = true;
                AdjustCursorRow(-step);
                break;
            case VirtualKey.L:
            case VirtualKey.Right:
                e.Handled = true;
                AdjustCursorRow(step);
                break;
            case VirtualKey.Space:
            case VirtualKey.Enter:
                if (!onControl)
                {
                    e.Handled = true;
                    ToggleCursorRow();
                }
                break;
            case VirtualKey.E:
                e.Handled = true;
                SetEditing(!_editing);
                break;
            case VirtualKey.N:
                e.Handled = true;
                AddReminder();
                break;
            case VirtualKey.T:
                e.Handled = true;
                SetMaster(!_state.Enabled);
                break;
            case VirtualKey.R:
            case VirtualKey.F2:
                if (_editing)
                {
                    e.Handled = true;
                    FocusCursorNameBox();
                }
                break;
            case VirtualKey.X:
            case VirtualKey.Delete:
                if (_editing && _cursor >= 0 && _cursor < _rows.Count)
                {
                    e.Handled = true;
                    DeleteReminder(_rows[_cursor].Id);
                }
                break;
        }
    }
}
