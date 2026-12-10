using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace Taktos;

/// Native Windows 11 Toast Notifications using Windows App SDK AppNotificationManager,
/// complete with a native "Snooze 5 min" action button and graceful fallback to Tray Balloon.
public sealed class ToastNotifier : IDisposable
{
    private readonly Action<uint> _onSnooze;
    private readonly Action _onOpen;
    private readonly Action<string, string> _fallbackBalloon;
    private bool _registered;
    private bool _disposed;

    public ToastNotifier(Action<uint> onSnooze, Action onOpen, Action<string, string> fallbackBalloon)
    {
        _onSnooze = onSnooze;
        _onOpen = onOpen;
        _fallbackBalloon = fallbackBalloon;

        try
        {
            var manager = AppNotificationManager.Default;
            manager.NotificationInvoked += OnNotificationInvoked;
            manager.Register();
            _registered = true;
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"AppNotificationManager.Register fallback: {ex.Message}");
            _registered = false;
        }
    }

    private void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        try
        {
            var map = args.Arguments;
            if (map.TryGetValue("action", out var action)
                && string.Equals(action, "snooze", StringComparison.OrdinalIgnoreCase)
                && map.TryGetValue("id", out var rawId)
                && uint.TryParse(rawId, out uint id))
            {
                _onSnooze(id);
                return;
            }

            _onOpen();
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"NotificationInvoked error: {ex.Message}");
        }
    }

    public void Send(DueNotificationDto due)
    {
        if (_disposed) return;

        if (_registered)
        {
            try
            {
                var builder = new AppNotificationBuilder()
                    .AddArgument("action", "open")
                    .AddArgument("id", due.Id.ToString())
                    .AddText(due.Title)
                    .AddText(due.Body)
                    .AddButton(new AppNotificationButton(due.SnoozeLabel)
                        .AddArgument("action", "snooze")
                        .AddArgument("id", due.Id.ToString()));

                var notification = builder.BuildNotification();
                notification.Tag = $"reminder-{due.Id}";
                notification.Group = "taktos-reminders";
                AppNotificationManager.Default.Show(notification);
                return;
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"AppNotification Show failed, falling back to balloon: {ex.Message}");
            }
        }

        _fallbackBalloon(due.Title, due.Body);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_registered)
        {
            try
            {
                var manager = AppNotificationManager.Default;
                manager.NotificationInvoked -= OnNotificationInvoked;
                manager.Unregister();
            }
            catch { }
            _registered = false;
        }
    }
}
