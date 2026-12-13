using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Inbox view (working label; final name is Errin's pick): four sections built straight from the
// server-aggregated GET /api/v1/inbox contract (needs_you, working, to_review, routines) — unlike
// Work Board, nothing is re-derived client-side.
public sealed class InboxCardVm
{
    public InboxCard Model { get; }
    public string Title => Model.Title;
    public string Subtitle => Model.Subtitle;
    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Model.Subtitle);
    public string BotName => Model.BotName;
    public string StatusLabel => Model.StatusLabel;
    public string TimeLabel => Model.TimeLabel;
    public bool HasTime => !string.IsNullOrWhiteSpace(Model.TimeLabel);
    public bool IsApproval => Model.IsApproval;
    public bool CanOpenThread => !string.IsNullOrWhiteSpace(Model.BotId) && (!string.IsNullOrWhiteSpace(Model.ThreadId) || !Model.IsApproval);
    public Brush AccentBrush { get; }
    public Brush StatusBrush { get; }
    public string OpenName => $"Open {Model.Title} with {Model.BotName}";
    public string ApproveName => $"Approve {Model.Title}";
    public string DenyName => $"Deny {Model.Title}";

    public InboxCardVm(InboxCard model, ResourceDictionary res)
    {
        Model = model;
        AccentBrush = model switch
        {
            { IsApproval: true } => (Brush)res["Gold"],
            { IsFailed: true } => (Brush)res["Bad"],
            _ => (Brush)res["Accent"],
        };
        StatusBrush = model switch
        {
            { IsApproval: true } => (Brush)res["Gold"],
            { IsFailed: true } => (Brush)res["Bad"],
            _ => (Brush)res["TextDim"],
        };
    }
}

public sealed class InboxRoutineRowVm
{
    public InboxRoutineRow Model { get; }
    public string Title => Model.Title;
    public string ScheduleText => Model.ScheduleText;
    public string NextRunText => Model.NextRunText;
    public bool HasNextRun => !string.IsNullOrWhiteSpace(Model.NextRunText);
    public string LastRunText => Model.LastRunText;
    public string StateLabel => Model.Enabled ? "On" : "Paused";
    public Brush StateBrush { get; }

    public InboxRoutineRowVm(InboxRoutineRow model, ResourceDictionary res)
    {
        Model = model;
        StateBrush = model.Enabled ? (Brush)res["Accent"] : (Brush)res["TextDim"];
    }
}

public sealed class InboxSectionVm
{
    public string Title { get; }
    public string EmptyHint { get; }
    public string CountText { get; }
    public bool IsEmpty { get; }
    public List<InboxCardVm> Cards { get; }

    public InboxSectionVm(InboxSection section, ResourceDictionary res)
    {
        Title = section.Title;
        EmptyHint = section.EmptyHint;
        CountText = section.Count.ToString("N0");
        IsEmpty = section.IsEmpty;
        Cards = section.Cards.Select(c => new InboxCardVm(c, res)).ToList();
    }
}

public partial class MainWindow
{
    private string _inboxSignature = "";

    private async void OnRefreshInbox(object sender, RoutedEventArgs e)
    {
        await RefreshInboxAsync();
    }

    private async Task RefreshInboxAsync()
    {
        if (_crew is null) return;
        try
        {
            await _crew.RefreshInboxAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex);
        }
        RenderInbox(force: true);
    }

    private void RenderInbox(bool force = false)
    {
        if (_crew is null || InboxView is null || InboxSections is null) return;

        var snapshot = _crew.Inbox;

        if (InboxNavBadge is not null && InboxNavCount is not null)
        {
            var unseen = snapshot?.UnseenCount ?? 0;
            InboxNavCount.Text = unseen.ToString("N0");
            InboxNavBadge.Visibility = unseen > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_view != View.CrewInbox && !force) return;

        if (snapshot is null)
        {
            InboxSubtitle.Text = "Not available from this service yet.";
            InboxSections.ItemsSource = null;
            InboxRoutines.ItemsSource = null;
            _inboxSignature = "";
            return;
        }

        InboxSubtitle.Text = $"{snapshot.NeedsYou.Count} need you · {snapshot.Working.Count} working · "
            + $"{snapshot.ToReview.Count} to review · {snapshot.Routines.Count} routines";

        var sig = string.Join("|",
            new[] { snapshot.NeedsYou, snapshot.Working, snapshot.ToReview }
                .SelectMany(s => s.Cards)
                .Select(c => $"{c.Id}:{c.StatusLabel}:{c.Subtitle.Length}")
            .Concat(snapshot.Routines.Select(r => $"{r.Id}:{r.Enabled}:{r.LastRunText}")));
        if (!force && sig == _inboxSignature) return;
        _inboxSignature = sig;

        var res = Application.Current.Resources;
        InboxSections.ItemsSource = new List<InboxSectionVm>
        {
            new(snapshot.NeedsYou, res),
            new(snapshot.Working, res),
            new(snapshot.ToReview, res),
        };
        InboxRoutines.ItemsSource = snapshot.Routines.Select(r => new InboxRoutineRowVm(r, res)).ToList();
        InboxRoutinesEmpty.Visibility = snapshot.Routines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnInboxOpenCard(object sender, RoutedEventArgs e)
    {
        if (_crew is null || sender is not FrameworkElement { DataContext: InboxCardVm card }) return;
        if (string.IsNullOrWhiteSpace(card.Model.BotId)) return;
        try
        {
            if (string.Equals(card.Model.BotId, "chief", StringComparison.OrdinalIgnoreCase))
            {
                Go(View.Chief);
                return;
            }
            // Opening the bot (and its thread) is also what flips seen_at server-side for a "to review" task —
            // no separate mark-seen call. See lin-contracts-dec11.md section 2.
            await _crew.OpenBotAsync(card.Model.BotId);
            if (!string.IsNullOrWhiteSpace(card.Model.ThreadId))
            {
                await _crew.OpenThreadAsync(card.Model.ThreadId);
                Go(View.Thread);
            }
            else
            {
                Go(View.Threads);
            }
            await RefreshInboxAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex);
        }
    }

    private async void OnInboxApprove(object sender, RoutedEventArgs e)
    {
        if (_crew is null || sender is not FrameworkElement { DataContext: InboxCardVm card }) return;
        if (string.IsNullOrWhiteSpace(card.Model.ApprovalId)) return;
        try
        {
            await _crew.DecideAsync(card.Model.ApprovalId, approve: true);
            await RefreshInboxAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex);
        }
    }

    private async void OnInboxDeny(object sender, RoutedEventArgs e)
    {
        if (_crew is null || sender is not FrameworkElement { DataContext: InboxCardVm card }) return;
        if (string.IsNullOrWhiteSpace(card.Model.ApprovalId)) return;
        try
        {
            await _crew.DecideAsync(card.Model.ApprovalId, approve: false);
            await RefreshInboxAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex);
        }
    }
}
