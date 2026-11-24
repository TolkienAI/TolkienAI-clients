using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public partial class MainWindow
{
    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;

    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint NifInfo = 0x00000010;

    private const uint NiifInfo = 0x00000001;
    private const uint NiifWarning = 0x00000002;
    private const uint NiifError = 0x00000003;
    private const uint NiifNoSound = 0x00000010;

    private const int WmAppNotifyIcon = 0x8000 + 0x42;
    private const int NinBalloonUserClick = 0x0405;
    private const int WmLButtonUp = 0x0202;
    private const uint TrayIconId = 0x5441;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconDataW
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

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NotifyIconDataW lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ExtractAssociatedIcon(IntPtr hInst, System.Text.StringBuilder lpIconPath, out ushort lpiIcon);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private bool _osNotifierRegistered;
    private IntPtr _osNotifierHwnd;
    private IntPtr _osNotifierIcon;
    private bool _osNotifierOwnsIcon;
    private OsNotification? _lastOsToast;

    /// <summary>Recorded in memory when running under headless SelfTest so tests can verify OS toast output without spawning banners.</summary>
    internal readonly List<OsNotification> RecordedOsToasts = new();

    private bool OsToastsOn => _prefs.OsToastsEnabled ?? true;

    private void InitOsNotifierHook()
    {
        if (LocalPrefs.InMemoryOnly) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        _osNotifierHwnd = hwnd;
        HwndSource.FromHwnd(hwnd)?.AddHook(OsNotifierWndProc);
    }

    private IntPtr OsNotifierWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmAppNotifyIcon)
        {
            var evt = lParam.ToInt32() & 0xFFFF;
            if (evt == NinBalloonUserClick || evt == WmLButtonUp)
            {
                BringWindowToFrontFromNotification();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void BringWindowToFrontFromNotification()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
        if (_lastOsToast?.Kind == OsNotificationKind.ApprovalNeeded && _crew is not null && _crew.Review.Count > 0)
            ReviewOverlay.Visibility = Visibility.Visible;
            FillReview();
    }

    private bool EnsureOsNotifierIcon()
    {
        if (_osNotifierRegistered) return true;
        var hwnd = _osNotifierHwnd != IntPtr.Zero ? _osNotifierHwnd : new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return false;
        _osNotifierHwnd = hwnd;

        if (_osNotifierIcon == IntPtr.Zero)
        {
            try
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath))
                {
                    var sb = new System.Text.StringBuilder(exePath, 260);
                    ushort idx = 0;
                    var extracted = ExtractAssociatedIcon(IntPtr.Zero, sb, out idx);
                    if (extracted != IntPtr.Zero)
                    {
                        _osNotifierIcon = extracted;
                        _osNotifierOwnsIcon = true;
                    }
                }
            }
            catch { }

            if (_osNotifierIcon == IntPtr.Zero)
            {
                _osNotifierIcon = LoadIcon(IntPtr.Zero, new IntPtr(32512)); // IDI_APPLICATION
                _osNotifierOwnsIcon = false;
            }
        }

        var data = new NotifyIconDataW
        {
            cbSize = (uint)Marshal.SizeOf<NotifyIconDataW>(),
            hWnd = _osNotifierHwnd,
            uID = TrayIconId,
            uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = WmAppNotifyIcon,
            hIcon = _osNotifierIcon,
            szTip = "TolkienAI",
            szInfo = "",
            szInfoTitle = "",
        };
        _osNotifierRegistered = Shell_NotifyIconW(NimAdd, ref data);
        return _osNotifierRegistered;
    }

    /// <summary>
    /// Displays a real Windows 10/11 OS Notification Center toast banner (via Shell_NotifyIconW NIF_INFO),
    /// respecting the user's Windows notification toggle and Focus Assist / Do Not Disturb settings.
    /// </summary>
    internal void ShowOsToast(OsNotification notification, bool force = false)
    {
        if (!OsToastsOn && !force) return;
        if (IsActive && !force) return;

        _lastOsToast = notification;
        if (LocalPrefs.InMemoryOnly)
        {
            RecordedOsToasts.Add(notification);
            return;
        }

        try
        {
            if (!EnsureOsNotifierIcon()) return;
            var severity = notification.Kind switch
            {
                OsNotificationKind.ApprovalNeeded => NiifWarning,
                OsNotificationKind.TaskFailed => NiifError,
                _ => NiifInfo,
            };
            var data = new NotifyIconDataW
            {
                cbSize = (uint)Marshal.SizeOf<NotifyIconDataW>(),
                hWnd = _osNotifierHwnd,
                uID = TrayIconId,
                uFlags = NifInfo,
                szTip = "TolkienAI",
                szInfoTitle = notification.Title,
                szInfo = notification.Body,
                // Avoid double sound when Alert() already plays the owner's chosen alert sound.
                dwInfoFlags = severity | NiifNoSound,
                uTimeoutOrVersion = 8000,
            };
            Shell_NotifyIconW(NimModify, ref data);
        }
        catch
        {
            // Never crash the app if the Windows shell tray is unavailable (e.g., headless session).
        }
    }

    private void DisposeOsNotifier()
    {
        if (_osNotifierRegistered && _osNotifierHwnd != IntPtr.Zero)
        {
            try
            {
                var data = new NotifyIconDataW
                {
                    cbSize = (uint)Marshal.SizeOf<NotifyIconDataW>(),
                    hWnd = _osNotifierHwnd,
                    uID = TrayIconId,
                    szTip = "",
                    szInfo = "",
                    szInfoTitle = "",
                };
                Shell_NotifyIconW(NimDelete, ref data);
            }
            catch { }
            _osNotifierRegistered = false;
        }
        if (_osNotifierOwnsIcon && _osNotifierIcon != IntPtr.Zero)
        {
            DestroyIcon(_osNotifierIcon);
            _osNotifierIcon = IntPtr.Zero;
            _osNotifierOwnsIcon = false;
        }
    }

    private void OnOsToastsToggled(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        _prefs.OsToastsEnabled = OsToastsToggle.IsChecked == true;
        _prefs.Save();
    }
}
