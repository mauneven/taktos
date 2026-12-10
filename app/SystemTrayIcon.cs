using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;

namespace Taktos;

public readonly record struct TrayMenuState(
    bool Enabled,
    string OpenLabel,
    string TurnOnLabel,
    string TurnOffLabel,
    string QuitLabel);

/// Native zero-dependency Win32 Windows 11 system tray icon controller for Taktos.
/// Supports 6 selectable icon styles (app, clock, timer, bell, pulse, ring) that adapt
/// cleanly to Windows 11 Light/Dark taskbar themes with zero GDI leaks.
public sealed class SystemTrayIcon : IDisposable
{
    public const string SingleInstanceShowMessageName = "Taktos_ActivateExistingInstance_Msg";
    public const string SingleInstanceToggleMessageName = "Taktos_ToggleExistingInstance_Msg";
    public const string SingleInstanceSnoozeMessageName = "Taktos_SnoozeReminder_Msg";

    private const uint WM_NULL = 0x0000;
    private const uint WM_ENDSESSION = 0x0016;
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint WM_GETMINMAXINFO = 0x0024;
    private const uint WM_NCDESTROY = 0x0082;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_CONTEXTMENU = 0x007B;
    private const uint WM_APP = 0x8000;
    private const uint WM_TRAYICON = WM_APP + 0x104;

    private const nuint SubclassId = 0x54414B54; // TAKT
    private const uint TrayIconId = 1;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;

    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;
    private const uint NIF_INFO = 0x00000010;
    private const uint NIIF_INFO = 0x00000001;

    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x00000010;
    private const int SM_CXSMICON = 49;
    private const int SM_CYSMICON = 50;
    private static readonly IntPtr IDI_APPLICATION = new(32512);
    private static readonly IntPtr HWND_BROADCAST = new(0xFFFF);

    private const uint MF_STRING = 0x00000000;
    private const uint MF_SEPARATOR = 0x00000800;

    private const uint TPM_RIGHTBUTTON = 0x0002;
    private const uint TPM_NONOTIFY = 0x0080;
    private const uint TPM_RETURNCMD = 0x0100;

    private const uint CmdOpen = 1001;
    private const uint CmdToggleMaster = 1002;
    private const uint CmdQuit = 1003;

    private const uint DT_CENTER = 0x00000001;
    private const uint DT_VCENTER = 0x00000004;
    private const uint DT_SINGLELINE = 0x00000020;
    private const uint DT_NOPREFIX = 0x00000800;
    private const int TRANSPARENT = 1;

    private delegate IntPtr SubclassProc(
        IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam,
        nuint uIdSubclass, nuint dwRefData);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateBitmap(int nWidth, int nHeight, uint nPlanes, uint nBitCount, IntPtr lpBits);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr ho);
    [DllImport("gdi32.dll")]
    private static extern int SetBkMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")]
    private static extern uint SetTextColor(IntPtr hdc, uint color);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFontW(int cHeight, int cWidth, int cEscapement, int cOrientation, int cWeight, uint bItalic, uint bUnderline, uint bStrikeOut, uint iCharSet, uint iOutPrecision, uint iClipPrecision, uint iQuality, uint iPitchAndFamily, string pszFaceName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int DrawTextW(IntPtr hdc, string lpchText, int cchText, ref RECT lprc, uint format);
    [DllImport("user32.dll")]
    private static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);
    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass, nuint dwRefData);
    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass);
    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string lpString);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, nuint uIDNewItem, string? lpNewItem);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetMenuDefaultItem(IntPtr hMenu, uint uItem, uint fByPos);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyMenu(IntPtr hMenu);
    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);
    [DllImport("uxtheme.dll", EntryPoint = "#135", SetLastError = true)]
    private static extern int SetPreferredAppMode(int preferredAppMode);
    [DllImport("uxtheme.dll", EntryPoint = "#136", SetLastError = true)]
    private static extern void FlushMenuThemes();

    private readonly IntPtr _hwnd;
    private readonly string? _defaultIconPath;
    private readonly Func<TrayMenuState> _getMenuState;
    private readonly Action _onOpen;
    private readonly Action _onToggleWindow;
    private readonly Action<bool> _onSetMaster;
    private readonly Action<uint> _onSnooze;
    private readonly Action _onQuit;
    private readonly SubclassProc _proc;
    private readonly uint _wmTaskbarCreated;
    private readonly uint _wmSingleInstanceShow;
    private readonly uint _wmSingleInstanceToggle;
    private readonly uint _wmSingleInstanceSnooze;
    private readonly int _minWidthDip;
    private readonly int _minHeightDip;

    private string _iconStyle = string.Empty;
    private bool _lastLightTaskbar;
    private IntPtr _hIcon;
    private bool _ownsIcon;
    private string _tooltip = "Taktos";
    private bool _iconAdded;
    private bool _subclassed;
    private bool _menuOpen;
    private bool _disposed;

    public SystemTrayIcon(
        IntPtr hwnd,
        string? iconPath,
        string initialIconStyle,
        Func<TrayMenuState> getMenuState,
        Action onOpen,
        Action onToggleWindow,
        Action<bool> onSetMaster,
        Action<uint> onSnooze,
        Action onQuit,
        int minWidthDip = 400,
        int minHeightDip = 460)
    {
        _hwnd = hwnd;
        _defaultIconPath = iconPath;
        _getMenuState = getMenuState;
        _onOpen = onOpen;
        _onToggleWindow = onToggleWindow;
        _onSetMaster = onSetMaster;
        _onSnooze = onSnooze;
        _onQuit = onQuit;
        _minWidthDip = minWidthDip;
        _minHeightDip = minHeightDip;
        _proc = OnWndProc;

        _wmTaskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        _wmSingleInstanceShow = RegisterWindowMessageW(SingleInstanceShowMessageName);
        _wmSingleInstanceToggle = RegisterWindowMessageW(SingleInstanceToggleMessageName);
        _wmSingleInstanceSnooze = RegisterWindowMessageW(SingleInstanceSnoozeMessageName);

        try { SetPreferredAppMode(1); FlushMenuThemes(); } catch { }
        SetIconStyle(initialIconStyle, force: true);

        if (_hwnd != IntPtr.Zero)
        {
            _subclassed = SetWindowSubclass(_hwnd, _proc, SubclassId, 0);
            AddIcon();
        }
    }

    public static void NotifyExistingInstanceShow()
    {
        try
        {
            uint msg = RegisterWindowMessageW(SingleInstanceShowMessageName);
            if (msg != 0) PostMessageW(HWND_BROADCAST, msg, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
    }

    public static void NotifyExistingInstanceToggle()
    {
        try
        {
            uint msg = RegisterWindowMessageW(SingleInstanceToggleMessageName);
            if (msg != 0) PostMessageW(HWND_BROADCAST, msg, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
    }

    public static void NotifyExistingInstanceSnooze(uint reminderId)
    {
        try
        {
            uint msg = RegisterWindowMessageW(SingleInstanceSnoozeMessageName);
            if (msg != 0) PostMessageW(HWND_BROADCAST, msg, new IntPtr(reminderId), IntPtr.Zero);
        }
        catch { }
    }

    public void RefreshThemeIcon()
    {
        if (_disposed || _iconStyle == "app") return;
        bool light = IsLightTaskbar();
        if (light != _lastLightTaskbar)
            SetIconStyle(_iconStyle, force: true);
    }

    public void SetIconStyle(string style, bool force = false)
    {
        if (_disposed) return;
        string normalized = string.IsNullOrWhiteSpace(style) ? "app" : style.Trim().ToLowerInvariant();
        if (!force && normalized == _iconStyle && _hIcon != IntPtr.Zero)
            return;

        bool lightBar = IsLightTaskbar();
        if (!force && normalized == _iconStyle && lightBar == _lastLightTaskbar && _hIcon != IntPtr.Zero)
            return;

        _iconStyle = normalized;
        _lastLightTaskbar = lightBar;

        IntPtr nextIcon = IntPtr.Zero;
        bool nextOwns = false;

        string? glyph = normalized switch
        {
            "clock" => "\uE823",
            "timer" => "\uE916",
            "bell" => "\uEA8F",
            "pulse" => "\uE9D2",
            "ring" => "\uEA3A",
            _ => null
        };

        if (glyph is not null)
        {
            byte ink = lightBar ? (byte)24 : (byte)245;
            nextIcon = RenderGlyphTrayIcon(glyph, ink, ink, ink);
            nextOwns = nextIcon != IntPtr.Zero;
        }

        if (nextIcon == IntPtr.Zero)
        {
            if (!string.IsNullOrEmpty(_defaultIconPath) && File.Exists(_defaultIconPath))
            {
                int cx = Math.Max(16, GetSystemMetrics(SM_CXSMICON));
                int cy = Math.Max(16, GetSystemMetrics(SM_CYSMICON));
                nextIcon = LoadImageW(IntPtr.Zero, _defaultIconPath, IMAGE_ICON, cx, cy, LR_LOADFROMFILE);
                nextOwns = nextIcon != IntPtr.Zero;
            }
            if (nextIcon == IntPtr.Zero)
            {
                nextIcon = LoadIconW(IntPtr.Zero, IDI_APPLICATION);
                nextOwns = false;
            }
        }

        IntPtr oldIcon = _hIcon;
        bool oldOwns = _ownsIcon;
        _hIcon = nextIcon;
        _ownsIcon = nextOwns;

        if (_iconAdded && _hwnd != IntPtr.Zero)
        {
            var nid = CreateBaseNotifyIconData();
            nid.uFlags = NIF_ICON;
            nid.hIcon = _hIcon;
            Shell_NotifyIconW(NIM_MODIFY, ref nid);
        }

        if (oldOwns && oldIcon != IntPtr.Zero && oldIcon != _hIcon)
        {
            try { DestroyIcon(oldIcon); } catch { }
        }
    }

    private static bool IsLightTaskbar()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("SystemUsesLightTheme") is int v)
                return v == 1;
        }
        catch { }
        return false;
    }

    private static unsafe IntPtr RenderGlyphTrayIcon(string glyph, byte r, byte g, byte b)
    {
        const int size = 32;
        IntPtr hdc = CreateCompatibleDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero) return IntPtr.Zero;

        IntPtr hColorBmp = IntPtr.Zero;
        IntPtr hMaskBmp = IntPtr.Zero;
        IntPtr hFont = IntPtr.Zero;
        IntPtr oldBmp = IntPtr.Zero;
        IntPtr oldFont = IntPtr.Zero;

        try
        {
            var bmi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = size,
                biHeight = -size,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0
            };

            hColorBmp = CreateDIBSection(hdc, ref bmi, 0, out IntPtr bitsPtr, IntPtr.Zero, 0);
            if (hColorBmp == IntPtr.Zero || bitsPtr == IntPtr.Zero)
                return IntPtr.Zero;

            oldBmp = SelectObject(hdc, hColorBmp);
            new Span<byte>((void*)bitsPtr, size * size * 4).Clear();

            hFont = CreateFontW(
                cHeight: -22,
                cWidth: 0,
                cEscapement: 0,
                cOrientation: 0,
                cWeight: 400,
                bItalic: 0,
                bUnderline: 0,
                bStrikeOut: 0,
                iCharSet: 1,
                iOutPrecision: 0,
                iClipPrecision: 0,
                iQuality: 4,
                iPitchAndFamily: 0,
                pszFaceName: "Segoe Fluent Icons");

            if (hFont != IntPtr.Zero)
                oldFont = SelectObject(hdc, hFont);

            SetBkMode(hdc, TRANSPARENT);
            SetTextColor(hdc, 0x00FFFFFF);

            var rect = new RECT { Left = 0, Top = 0, Right = size, Bottom = size };
            DrawTextW(hdc, glyph, glyph.Length, ref rect, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);

            byte* px = (byte*)bitsPtr;
            int totalPixels = size * size;
            for (int i = 0; i < totalPixels; i++)
            {
                int off = i * 4;
                byte lum = px[off];
                if (lum == 0)
                {
                    px[off + 3] = 0;
                    continue;
                }
                int boosted = (lum * 285) >> 8;
                byte alpha = boosted > 255 ? (byte)255 : (byte)boosted;
                px[off + 0] = (byte)((b * alpha) / 255);
                px[off + 1] = (byte)((g * alpha) / 255);
                px[off + 2] = (byte)((r * alpha) / 255);
                px[off + 3] = alpha;
            }

            hMaskBmp = CreateBitmap(size, size, 1, 1, IntPtr.Zero);
            var ii = new ICONINFO
            {
                fIcon = true,
                xHotspot = 0,
                yHotspot = 0,
                hbmMask = hMaskBmp,
                hbmColor = hColorBmp
            };
            return CreateIconIndirect(ref ii);
        }
        finally
        {
            if (oldFont != IntPtr.Zero) SelectObject(hdc, oldFont);
            if (oldBmp != IntPtr.Zero) SelectObject(hdc, oldBmp);
            if (hFont != IntPtr.Zero) DeleteObject(hFont);
            if (hColorBmp != IntPtr.Zero) DeleteObject(hColorBmp);
            if (hMaskBmp != IntPtr.Zero) DeleteObject(hMaskBmp);
            DeleteDC(hdc);
        }
    }

    public void UpdateTooltip(string tooltip)
    {
        if (_disposed) return;
        string trimmed = tooltip.Length > 127 ? tooltip[..127] : tooltip;
        if (trimmed == _tooltip) return;
        _tooltip = trimmed;
        if (!_iconAdded || _hwnd == IntPtr.Zero) return;

        var nid = CreateBaseNotifyIconData();
        nid.uFlags = NIF_TIP;
        nid.szTip = _tooltip;
        Shell_NotifyIconW(NIM_MODIFY, ref nid);
    }

    public void ShowReminderBalloon(string title, string body)
    {
        if (_disposed || !_iconAdded || _hwnd == IntPtr.Zero) return;
        var nid = CreateBaseNotifyIconData();
        nid.uFlags = NIF_INFO;
        nid.szInfoTitle = title.Length > 63 ? title[..63] : title;
        nid.szInfo = body.Length > 255 ? body[..255] : body;
        nid.dwInfoFlags = NIIF_INFO;
        Shell_NotifyIconW(NIM_MODIFY, ref nid);
    }

    private NOTIFYICONDATAW CreateBaseNotifyIconData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = TrayIconId,
        szTip = string.Empty,
        szInfo = string.Empty,
        szInfoTitle = string.Empty
    };

    private void AddIcon()
    {
        if (_hwnd == IntPtr.Zero) return;
        var nid = CreateBaseNotifyIconData();
        nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
        nid.uCallbackMessage = WM_TRAYICON;
        nid.hIcon = _hIcon;
        nid.szTip = _tooltip;
        _iconAdded = Shell_NotifyIconW(NIM_ADD, ref nid);
    }

    private void RemoveIcon()
    {
        if (!_iconAdded || _hwnd == IntPtr.Zero) return;
        var nid = CreateBaseNotifyIconData();
        Shell_NotifyIconW(NIM_DELETE, ref nid);
        _iconAdded = false;
    }

    private IntPtr OnWndProc(
        IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam,
        nuint uIdSubclass, nuint dwRefData)
    {
        if (uMsg == WM_GETMINMAXINFO && lParam != IntPtr.Zero)
        {
            IntPtr res = DefSubclassProc(hWnd, uMsg, wParam, lParam);
            uint dpi = GetDpiForWindow(hWnd);
            double scale = dpi > 0 ? dpi / 96.0 : 1.0;
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            if (_minWidthDip > 0)
                mmi.ptMinTrackSize.X = Math.Max(mmi.ptMinTrackSize.X, (int)Math.Round(_minWidthDip * scale));
            if (_minHeightDip > 0)
                mmi.ptMinTrackSize.Y = Math.Max(mmi.ptMinTrackSize.Y, (int)Math.Round(_minHeightDip * scale));
            Marshal.StructureToPtr(mmi, lParam, false);
            return res;
        }

        if (uMsg == WM_SETTINGCHANGE)
        {
            RefreshThemeIcon();
        }

        if (uMsg == WM_ENDSESSION && wParam != IntPtr.Zero)
        {
            RemoveIcon();
            _onQuit();
            return IntPtr.Zero;
        }

        if (uMsg == _wmTaskbarCreated && _wmTaskbarCreated != 0)
        {
            AddIcon();
            return IntPtr.Zero;
        }

        if (uMsg == _wmSingleInstanceShow && _wmSingleInstanceShow != 0)
        {
            _onOpen();
            return IntPtr.Zero;
        }

        if (uMsg == _wmSingleInstanceToggle && _wmSingleInstanceToggle != 0)
        {
            _onToggleWindow();
            return IntPtr.Zero;
        }

        if (uMsg == _wmSingleInstanceSnooze && _wmSingleInstanceSnooze != 0)
        {
            uint id = (uint)wParam.ToInt64();
            if (id > 0) _onSnooze(id);
            return IntPtr.Zero;
        }

        if (uMsg == WM_TRAYICON)
        {
            uint evt = (uint)(lParam.ToInt64() & 0xFFFF);
            if (evt == WM_LBUTTONUP || evt == WM_LBUTTONDBLCLK)
            {
                _onOpen();
                return IntPtr.Zero;
            }
            if (evt == WM_RBUTTONUP || evt == WM_CONTEXTMENU)
            {
                ShowContextMenu();
                return IntPtr.Zero;
            }
        }

        if (uMsg == WM_NCDESTROY)
        {
            RemoveIcon();
        }

        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        if (_menuOpen || _disposed) return;
        _menuOpen = true;
        IntPtr hMenu = IntPtr.Zero;
        try
        {
            try { SetPreferredAppMode(1); FlushMenuThemes(); } catch { }
            var state = _getMenuState();
            hMenu = CreatePopupMenu();
            if (hMenu == IntPtr.Zero) return;

            AppendMenuW(hMenu, MF_STRING, CmdOpen, state.OpenLabel);
            AppendMenuW(hMenu, MF_STRING, CmdToggleMaster, state.Enabled ? state.TurnOffLabel : state.TurnOnLabel);
            AppendMenuW(hMenu, MF_SEPARATOR, 0, null);
            AppendMenuW(hMenu, MF_STRING, CmdQuit, state.QuitLabel);
            SetMenuDefaultItem(hMenu, CmdOpen, 0);

            GetCursorPos(out POINT pt);
            SetForegroundWindow(_hwnd);
            uint cmd = TrackPopupMenuEx(hMenu, TPM_RIGHTBUTTON | TPM_NONOTIFY | TPM_RETURNCMD, pt.X, pt.Y, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);

            switch (cmd)
            {
                case CmdOpen:
                    _onOpen();
                    break;
                case CmdToggleMaster:
                    _onSetMaster(!state.Enabled);
                    break;
                case CmdQuit:
                    _onQuit();
                    break;
            }
        }
        finally
        {
            if (hMenu != IntPtr.Zero) DestroyMenu(hMenu);
            _menuOpen = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        RemoveIcon();
        if (_subclassed && _hwnd != IntPtr.Zero)
        {
            RemoveWindowSubclass(_hwnd, _proc, SubclassId);
            _subclassed = false;
        }
        if (_ownsIcon && _hIcon != IntPtr.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
            _ownsIcon = false;
        }
    }
}
