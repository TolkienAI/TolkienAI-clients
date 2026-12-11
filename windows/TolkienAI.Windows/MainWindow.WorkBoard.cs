using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Work Board view: four-lane board (To do / Working / Review / Done) built from existing crew tasks
// (GET /api/v1/bots/{id}) and the review queue (GET /api/v1/review).
public sealed class WorkBoardCardVm
{
    public WorkBoardCard Model { get; }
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

    public WorkBoardCardVm(WorkBoardCard model, ResourceDictionary res)
    {
        Model = model;
        AccentBrush = model.Lane switch
        {
            WorkBoardLaneKind.Working => (Brush)res["Accent"],
            WorkBoardLaneKind.Review => (Brush)res["Gold"],
            WorkBoardLaneKind.Done when model.IsFailed => (Brush)res["Bad"],
            WorkBoardLaneKind.Done => (Brush)res["AccentDim"],
            _ => (Brush)res["Line"],
        };
        StatusBrush = model.Lane switch
        {
            WorkBoardLaneKind.Working => (Brush)res["Accent"],
            WorkBoardLaneKind.Review => (Brush)res["Gold"],
            WorkBoardLaneKind.Done when model.IsFailed => (Brush)res["Bad"],
            _ => (Brush)res["TextDim"],
        };
    }
}

public sealed class WorkBoardLaneVm
{
    public WorkBoardLaneKind Kind { get; }
    public string Title { get; }
    public string EmptyHint { get; }
    public string CountText { get; }
    public bool IsEmpty { get; }
    public List<WorkBoardCardVm> Cards { get; }

    public WorkBoardLaneVm(WorkBoardLane lane, ResourceDictionary res)
    {
        Kind = lane.Kind;
        Title = lane.Title;
        EmptyHint = lane.EmptyHint;
        CountText = lane.Count.ToString("N0");
        IsEmpty = lane.Count == 0;
        Cards = lane.Cards.Select(c => new WorkBoardCardVm(c, res)).ToList();
    }
}

public sealed class WorkBoardBotFilterItem
{
    public string? BotId { get; init; }
    public string Label { get; init; } = "";
    public override string ToString() => Label;
}

public partial class MainWindow
{
    private string? _workBoardFilterBotId;
    private string _workBoardSignature = "";
    private bool _workBoardSyncingFilter;

    private async void OnRefreshWorkBoard(object sender, RoutedEventArgs e)
    {
        await RefreshWorkBoardAsync();
    }

    private async Task RefreshWorkBoardAsync()
    {
        if (_crew is null) return;
        try
        {
            await _crew.RefreshTeamAsync(forceApprovals: true);
            await _crew.RefreshLiveWorkAsync(extraBotIds: _popOuts.Keys, allBots: true);
        }
        catch (ApiException ex)
        {
            ShowError(ex);
        }
        RenderWorkBoard(force: true);
    }

    private void OnWorkBoardBotFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_workBoardSyncingFilter) return;
        _workBoardFilterBotId = (WorkBoardBotFilter.SelectedItem as WorkBoardBotFilterItem)?.BotId;
        RenderWorkBoard(force: true);
    }

    private void RenderWorkBoard(bool force = false)
    {
        if (_crew is null || WorkBoardView is null || WorkBoardLanes is null) return;

        // Keep bot filter combo synced with current bots.
        var filterItems = new List<WorkBoardBotFilterItem> { new() { BotId = null, Label = "All bots" } };
        foreach (var b in _crew.Bots.Where(b => !b.IsChief))
            filterItems.Add(new WorkBoardBotFilterItem { BotId = b.Id, Label = b.Name });

        var filterSig = string.Join("|", filterItems.Select(f => $"{f.BotId}:{f.Label}"));
        if (WorkBoardBotFilter.Tag as string != filterSig)
        {
            _workBoardSyncingFilter = true;
            try
            {
                WorkBoardBotFilter.Tag = filterSig;
                WorkBoardBotFilter.ItemsSource = filterItems;
                var picked = filterItems.FirstOrDefault(f => string.Equals(f.BotId, _workBoardFilterBotId, StringComparison.OrdinalIgnoreCase))
                    ?? filterItems[0];
                WorkBoardBotFilter.SelectedItem = picked;
                _workBoardFilterBotId = picked.BotId;
            }
            finally { _workBoardSyncingFilter = false; }
        }

        var snapshot = _crew.BuildWorkBoard(_workBoardFilterBotId);
        var todoCount = snapshot.Lane(WorkBoardLaneKind.ToDo).Count;
        var workingCount = snapshot.Lane(WorkBoardLaneKind.Working).Count;
        var reviewCount = snapshot.Lane(WorkBoardLaneKind.Review).Count;
        var doneCount = snapshot.Lane(WorkBoardLaneKind.Done).Count;

        if (WorkBoardNavBadge is not null && WorkBoardNavCount is not null)
        {
            var openTotal = todoCount + workingCount + reviewCount;
            WorkBoardNavCount.Text = openTotal.ToString("N0");
            WorkBoardNavBadge.Visibility = openTotal > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_view != View.WorkBoard && !force) return;

        WorkBoardSubtitle.Text = $"{todoCount} to do · {workingCount} working · {reviewCount} in review · {doneCount} done";
        var sig = $"{_workBoardFilterBotId}|{string.Join("|", snapshot.Lanes.SelectMany(l => l.Cards).Select(c => $"{c.Id}:{c.Lane}:{c.StatusLabel}:{c.Subtitle.Length}"))}";
        if (!force && sig == _workBoardSignature) return;
        _workBoardSignature = sig;

        var res = Application.Current.Resources;
        WorkBoardLanes.ItemsSource = snapshot.Lanes.Select(l => new WorkBoardLaneVm(l, res)).ToList();
    }

    private async void OnWorkBoardOpenCard(object sender, RoutedEventArgs e)
    {
        if (_crew is null || sender is not FrameworkElement { DataContext: WorkBoardCardVm card }) return;
        if (string.IsNullOrWhiteSpace(card.Model.BotId)) return;
        try
        {
            if (string.Equals(card.Model.BotId, "chief", StringComparison.OrdinalIgnoreCase))
            {
                Go(View.Chief);
                return;
            }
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
        }
        catch (ApiException ex)
        {
            ShowError(ex);
        }
    }

    private async void OnWorkBoardApprove(object sender, RoutedEventArgs e)
    {
        if (_crew is null || sender is not FrameworkElement { DataContext: WorkBoardCardVm card }) return;
        if (string.IsNullOrWhiteSpace(card.Model.ApprovalId)) return;
        try
        {
            await _crew.DecideAsync(card.Model.ApprovalId, approve: true);
            await RefreshWorkBoardAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex);
        }
    }

    private async void OnWorkBoardDeny(object sender, RoutedEventArgs e)
    {
        if (_crew is null || sender is not FrameworkElement { DataContext: WorkBoardCardVm card }) return;
        if (string.IsNullOrWhiteSpace(card.Model.ApprovalId)) return;
        try
        {
            await _crew.DecideAsync(card.Model.ApprovalId, approve: false);
            await RefreshWorkBoardAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex);
        }
    }
}
