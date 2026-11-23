using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Workstream 6: always-visible per-bot live work view, collapsible step list, STOP ALL, and pop-out live output.
public partial class MainWindow
{
    private readonly Dictionary<string, LiveOutputWindow> _popOuts = new(StringComparer.OrdinalIgnoreCase);
    private string _liveWorkSignature = "";
    private bool _stoppingAll;

    internal IReadOnlyDictionary<string, LiveOutputWindow> OpenPopOuts => _popOuts;

    private void RenderLiveWork()
    {
        if (_crew is null || LiveWorkBar is null) return;
        var snaps = _crew.LiveSnapshots();
        var active = LiveWork.ActiveCount(snaps);
        var stuck = LiveWork.StuckCount(snaps);

        // Main-screen always-visible Live work strip
        LiveWorkBarDot.Fill = (Brush)FindResource(stuck > 0 ? "Bad" : active > 0 ? "Gold" : "TextFaint");
        if (active == 0)
        {
            LiveWorkBarSummary.Text = "Live work · all bots idle";
            LiveWorkBarSummary.Foreground = (Brush)FindResource("TextDim");
        }
        else
        {
            var stuckPart = stuck > 0 ? $" · {stuck} STUCK" : "";
            var names = string.Join("  ·  ", snaps.Where(s => s.State != LiveBotState.Idle)
                .Take(3)
                .Select(s => $"{s.BotName}: {(s.ElapsedText.Length > 0 ? s.ElapsedText : s.StateLabel)}"));
            LiveWorkBarSummary.Text = $"Live work · {active} active{stuckPart} — {names}";
            LiveWorkBarSummary.Foreground = (Brush)FindResource(stuck > 0 ? "Bad" : "Gold");
        }

        if (LiveWorkNavBadge is not null)
        {
            LiveWorkNavBadge.Visibility = active > 0 ? Visibility.Visible : Visibility.Collapsed;
            LiveWorkNavCount.Text = active.ToString();
            LiveWorkNavBadge.Background = (Brush)FindResource(stuck > 0 ? "BadSurface" : "GoldDim");
            LiveWorkNavCount.Foreground = (Brush)FindResource(stuck > 0 ? "Bad" : "Gold");
        }

        // Refresh open pop-out windows
        foreach (var w in _popOuts.Values.ToList()) w.RenderSnapshot();

        // Full Live work view
        if (_view != View.LiveWork) return;
        var idleCount = snaps.Count - active;
        LiveWorkSubtitle.Text = active == 0
            ? $"All {snaps.Count} bot(s) idle · polled via GET /api/v1/bots/<id>"
            : $"{active} active{(stuck > 0 ? $" ({stuck} STUCK)" : "")} · {idleCount} idle · polled via GET /api/v1/bots/<id>";

        var rows = snaps.Select(s =>
        {
            var bot = _crew.Bot(s.BotId);
            var avatar = bot is not null ? AvatarsFor.Bot(bot) : Avatars.Chief;
            return new LiveBotRow(s, avatar);
        }).ToList();

        // Only replace ItemsSource when data changes (so expanded step lists stay open across 1-second ticks)
        var sig = string.Join("||", rows.Select(r =>
            $"{r.BotId}:{r.State}:{r.TaskId}:{r.ElapsedText}:{r.LastActivityText}:{r.StepsHeader}:{r.ResultOrError.Length}"));
        if (sig != _liveWorkSignature)
        {
            _liveWorkSignature = sig;
            LiveWorkList.ItemsSource = rows;
        }
        LiveWorkEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>1-second tick for live elapsed counters ("Working · Ns") and STUCK detection.</summary>
    private void TickLiveWork()
    {
        if (_crew is null) return;
        var snaps = _crew.LiveSnapshots();
        var hasActive = LiveWork.ActiveCount(snaps) > 0;
        if (!hasActive && _popOuts.Count == 0) return;
        RenderLiveWork();
        if (hasActive) RenderSidebar();
    }

    internal LiveOutputWindow? OpenPopOutLiveOutput(string botId)
    {
        if (_crew is null) return null;
        if (_popOuts.TryGetValue(botId, out var existing))
        {
            existing.RenderSnapshot();
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Activate();
            return existing;
        }
        var win = new LiveOutputWindow(
            botId,
            () => _crew?.LiveSnapshotFor(botId),
            () =>
            {
                var b = _crew?.Bot(botId);
                return b is not null ? AvatarsFor.Bot(b) : Avatars.Chief;
            },
            async () =>
            {
                if (_crew is null) return;
                if (!string.Equals(botId, "chief", StringComparison.OrdinalIgnoreCase))
                    await _crew.RefreshBotTasksAsync(botId);
                else
                    await _crew.RefreshTeamAsync();
            },
            async () =>
            {
                if (_crew is null) return "Not connected.";
                var outcome = await _crew.StopBotAsync(botId);
                ShowToast(outcome.Summary);
                return outcome.Summary;
            });
        // Set Owner only when MainWindow is actually shown (headless tests may not show MainWindow on screen).
        if (IsLoaded && IsVisible) win.Owner = this;
        win.Closed += (_, _) => _popOuts.Remove(botId);
        _popOuts[botId] = win;
        win.Show();
        return win;
    }

    private void CloseAllPopOuts()
    {
        foreach (var win in _popOuts.Values.ToList())
        {
            try { win.Close(); } catch { }
        }
        _popOuts.Clear();
    }

    private async void OnOpenLiveWork(object sender, RoutedEventArgs e)
    {
        NavLiveWork.IsChecked = true;
        Go(View.LiveWork);
        if (_crew is not null) await _crew.RefreshLiveWorkAsync(extraBotIds: _popOuts.Keys, allBots: true);
        RenderLiveWork();
    }

    private async void OnRefreshLiveWork(object sender, RoutedEventArgs e)
    {
        if (_crew is null) return;
        ClearError();
        try
        {
            await _crew.RefreshTeamAsync();
            await _crew.RefreshLiveWorkAsync(extraBotIds: _popOuts.Keys, allBots: true);
            RenderLiveWork();
            RenderSidebar();
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    private async void OnStopAll(object sender, RoutedEventArgs e)
    {
        if (_crew is null || _stoppingAll) return;
        if (!await AskAsync("STOP ALL active work?",
                "Stops all running background jobs, denies pending approvals so waiting bots stop waiting, and cancels queued crew tasks where supported.",
                "STOP ALL", "Cancel"))
            return;
        _stoppingAll = true;
        StopAllButton.IsEnabled = false;
        if (LiveStopAllButton is not null) LiveStopAllButton.IsEnabled = false;
        try
        {
            var outcome = await _crew.StopAllAsync();
            ShowToast(outcome.Summary);
            Render();
        }
        catch (ApiException ex) { ShowError(ex); }
        finally
        {
            _stoppingAll = false;
            StopAllButton.IsEnabled = true;
            if (LiveStopAllButton is not null) LiveStopAllButton.IsEnabled = true;
        }
    }

    private async void OnStopBot(object sender, RoutedEventArgs e)
    {
        if (_crew is null || BotIdOf((sender as FrameworkElement)?.DataContext) is not { } id) return;
        try
        {
            var outcome = await _crew.StopBotAsync(id);
            ShowToast(outcome.Summary);
            Render();
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    private void OnPopOutBot(object sender, RoutedEventArgs e)
    {
        if (BotIdOf((sender as FrameworkElement)?.DataContext) is { } id) OpenPopOutLiveOutput(id);
    }

    private void OnMenuPopOutLiveOutput(object sender, RoutedEventArgs e)
    {
        if (BotIdOf(MenuTarget(sender).Data) is { } id) OpenPopOutLiveOutput(id);
    }

    private async void OnMenuStopBot(object sender, RoutedEventArgs e)
    {
        if (_crew is null || BotIdOf(MenuTarget(sender).Data) is not { } id) return;
        try
        {
            var outcome = await _crew.StopBotAsync(id);
            ShowToast(outcome.Summary);
            Render();
        }
        catch (ApiException ex) { ShowError(ex); }
    }
}
