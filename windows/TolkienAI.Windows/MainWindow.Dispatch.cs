using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public sealed class DispatchPresetVm
{
    public string Id { get; init; } = "single";
    public string Label { get; init; } = "";
    public string Description { get; init; } = "";
    public string WorkerBadge { get; init; } = "";
    public string ShortHint { get; init; } = "";
    public bool Selected { get; init; }
    public Brush CardBack { get; init; } = Brushes.Transparent;
    public Brush CardBorder { get; init; } = Brushes.Transparent;
    public Thickness BorderThickness => Selected ? new Thickness(1.5) : new Thickness(1);
    public Brush TitleBrush { get; init; } = Brushes.White;
    public Brush AccentBrush { get; init; } = Brushes.Gold;
    public string AutomationName => $"Preset: {Label}";
}

public sealed class DispatchMachineVm
{
    private const double MeterTrackWidth = 126.0;

    public string Key { get; init; } = "auto";
    public string Label { get; init; } = "";
    public string SafetyBadge { get; init; } = "";
    public bool Selected { get; init; }
    public bool Selectable { get; init; } = true;
    public bool IsAutoCard { get; init; }
    public bool ShowMeters => !IsAutoCard;
    public string AutoSummary { get; init; } = "";
    public double CpuPct { get; init; }
    public double RamPct { get; init; }
    public string CpuText { get; init; } = "";
    public string RamShortText { get; init; } = "";
    public string RamFullText { get; init; } = "";
    public Brush DotBrush { get; init; } = Brushes.Gray;
    public Brush SafetyBrush { get; init; } = Brushes.White;
    public Brush SafetyBack { get; init; } = Brushes.Transparent;
    public Brush CardBack { get; init; } = Brushes.Transparent;
    public Brush CardBorder { get; init; } = Brushes.Transparent;
    public Brush TitleBrush { get; init; } = Brushes.White;
    public Brush CpuBarBrush { get; init; } = Brushes.Gold;
    public Brush RamBarBrush { get; init; } = Brushes.Gold;
    public Thickness BorderThickness => Selected ? new Thickness(1.5) : new Thickness(1);
    public double CpuBarWidth => Math.Max(4.0, Math.Round(MeterTrackWidth * Math.Clamp(CpuPct, 0.0, 100.0) / 100.0, 1));
    public double RamBarWidth => Math.Max(4.0, Math.Round(MeterTrackWidth * Math.Clamp(RamPct, 0.0, 100.0) / 100.0, 1));
    public string AutomationName => $"Computer: {Label}";
}

public sealed class DispatchProjectChipVm
{
    public string Slug { get; init; } = "";
    public string Label { get; init; } = "";
    public bool Selected { get; init; }
    public Brush Back { get; init; } = Brushes.Transparent;
    public Brush Border { get; init; } = Brushes.Transparent;
    public Brush TextBrush { get; init; } = Brushes.White;
    public string AutomationName => $"Project: {Label}";
}

public sealed class DispatchDeployStepVm
{
    public string Glyph { get; init; } = "✓";
    public string Label { get; init; } = "";
    public Brush Brush { get; init; } = Brushes.Gold;
    public Brush TextBrush { get; init; } = Brushes.White;
}

public sealed class DispatchQueueItemVm : Observable
{
    private bool _confirmingStop;
    private string _elapsedText = "";

    public string Key { get; init; } = "";
    public string? JobId { get; init; }
    public bool IsExternal { get; init; }
    public string ExternalMachine { get; init; } = "";
    public int ExternalPid { get; init; }
    public string? FallbackApprovalId { get; init; }
    public string? FallbackBotId { get; init; }

    public string Title { get; init; } = "";
    public string MachineBadge { get; init; } = "";
    public string ModeBadge { get; init; } = "Visible window";
    public string StatePill { get; init; } = "";
    public string Summary { get; init; } = "";
    public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
    public string TokenCostText { get; init; } = "";
    public bool HasTokenCost => !string.IsNullOrWhiteSpace(TokenCostText);
    public string MetaTail => HasTokenCost ? $"  ·  {TokenCostText}" : (HasElapsed ? $"  ·  {ElapsedText}" : "");

    public double BaseElapsedSeconds { get; init; }
    public DateTimeOffset SnapshotCapturedAt { get; init; } = DateTimeOffset.UtcNow;
    public bool IsRunningClock { get; init; }

    public string ElapsedText
    {
        get => _elapsedText;
        set
        {
            if (_elapsedText == value) return;
            _elapsedText = value;
            Changed();
            Changed(nameof(HasElapsed));
            Changed(nameof(MetaTail));
        }
    }

    public bool HasElapsed => !string.IsNullOrWhiteSpace(_elapsedText);

    public bool CanApprove { get; init; }
    public bool CanUnblock { get; init; }
    public bool CanMove { get; init; }
    public bool CanPauseResume { get; init; }
    public bool IsPaused { get; init; }
    public string PauseResumeLabel => IsPaused ? "Resume" : "Pause";
    public bool CanStopOrCancel { get; init; }

    public bool ConfirmingStop
    {
        get => _confirmingStop;
        set
        {
            if (_confirmingStop == value) return;
            _confirmingStop = value;
            Changed();
            Changed(nameof(ShowStopPrimary));
        }
    }

    public bool ShowStopPrimary => CanStopOrCancel && !_confirmingStop;

    public Brush CardBack { get; init; } = Brushes.Transparent;
    public Brush CardBorder { get; init; } = Brushes.Transparent;
    public Brush StateBack { get; init; } = Brushes.Transparent;
    public Brush StateBrush { get; init; } = Brushes.White;

    public string ApproveAutomationName => $"Approve {Title}";
    public string UnblockAutomationName => $"Unblock {Title}";
    public string MoveUpAutomationName => $"Move up {Title}";
    public string MoveDownAutomationName => $"Move down {Title}";
    public string PauseAutomationName => $"{PauseResumeLabel} {Title}";
    public string StopAutomationName => $"Stop {Title}";
    public string OutputAutomationName => $"View output for {Title}";
    public string SummaryAutomationName => $"View summary for {Title}";
}

public sealed class DispatchCircleMemberVm
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string RoleAndMachine { get; init; } = "";
    public string StateLabel { get; init; } = "";
    public string Summary { get; init; } = "";
    public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
    public ImageSource Avatar { get; init; } = Avatars.Chief;
    public Brush CardBorder { get; init; } = Brushes.Transparent;
    public Brush StateBack { get; init; } = Brushes.Transparent;
    public Brush StateBrush { get; init; } = Brushes.White;
}

public sealed class DispatchCircleBoardVm
{
    public string Speaker { get; init; } = "";
    public string RoleBadge { get; init; } = "";
    public string Text { get; init; } = "";
    public string WhenText { get; init; } = "";
    public Brush RuleBrush { get; init; } = Brushes.Gold;
}

public partial class MainWindow
{
    private readonly DispatcherTimer _dispatchOutputPoll = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _dispatchOutputTimerHooked;
    private bool _dispatchRefreshing;
    private bool _dispatchDeploying;
    private CancellationTokenSource? _dispatchOutputRequest;
    private DateTimeOffset _dispatchNextStreamAttempt;
    private bool _dispatchStreamUnsupported;

    private DispatchStatus? _dispatchStatus;
    private DateTimeOffset _dispatchLoadedAt = DateTimeOffset.UtcNow;

    private string _dispatchSelectedPreset = "single";
    private string _dispatchSelectedMachine = "auto";
    private string _dispatchSelectedProject = "";
    private HashSet<string> _dispatchConfirmingStopKeys = new(StringComparer.OrdinalIgnoreCase);

    // Selected output drawer target: either a job ("job:<id>") or an external session ("ext:<machine>:<pid>")
    private string? _dispatchSelectedOutputKey;
    private string? _dispatchSelectedJobId;
    private string? _dispatchSelectedExtMachine;
    private int _dispatchSelectedExtPid;
    private bool _dispatchShowReportTab;
    private string _dispatchLastLogText = "";
    private string _dispatchLastReportText = "";
    private bool _dispatchLastHasReport;

    private string _dispatchQueuesSignature = "";
    private string _dispatchCircleSignature = "";
    private List<DispatchQueueItemVm> _dispatchRunningVms = new();

    internal DispatchStatus? CurrentDispatchStatus => _dispatchStatus;

    private void EnsureDispatchTimerHooked()
    {
        if (_dispatchOutputTimerHooked) return;
        _dispatchOutputTimerHooked = true;
        _dispatchOutputPoll.Tick += async (_, _) => await UpdateSelectedDispatchOutputAsync();
    }

    private void StopDispatchTimers()
    {
        _dispatchOutputPoll.Stop();
        CancelDispatchOutputRequest();
    }

    private void CancelDispatchOutputRequest()
    {
        var request = _dispatchOutputRequest;
        _dispatchOutputRequest = null;
        request?.Cancel();
    }

    private void UpdateDispatchDrawerPollState()
    {
        EnsureDispatchTimerHooked();
        var shouldPoll = !LocalPrefs.InMemoryOnly
                         && _view == View.Dispatch
                         && DispatchOutputPane?.Visibility == Visibility.Visible
                         && !string.IsNullOrEmpty(_dispatchSelectedOutputKey);
        if (shouldPoll) _dispatchOutputPoll.Start();
        else StopDispatchTimers();
    }

    private async Task RefreshDispatchBadgeQuietAsync()
    {
        if (_client is null || _pairing is null) return;
        try
        {
            _dispatchStatus = await _client.DispatchStatusAsync(_pairing.Token);
            _dispatchLoadedAt = DateTimeOffset.UtcNow;
            UpdateDispatchNavBadge();
        }
        catch (ApiException) { /* quiet background badge poll */ }
    }

    private async void OnRefreshDispatch(object sender, RoutedEventArgs e)
    {
        await RefreshDispatchAsync(quiet: false);
    }

    internal async Task RefreshDispatchAsync(bool quiet = false)
    {
        if (_client is null || _pairing is null || _dispatchRefreshing) return;
        _dispatchRefreshing = true;
        try
        {
            var snap = await _client.DispatchStatusAsync(_pairing.Token);
            _dispatchStatus = snap;
            _dispatchLoadedAt = DateTimeOffset.UtcNow;
            UpdateDispatchNavBadge();
            RenderDispatch(force: !quiet);
            if (DispatchOutputPane?.Visibility == Visibility.Visible && !string.IsNullOrEmpty(_dispatchSelectedOutputKey))
                await PollSelectedDispatchOutputAsync();
        }
        catch (Exception ex)
        {
            if (!quiet && DispatchGuidanceBar is not null && DispatchGuidanceText is not null)
            {
                DispatchGuidanceText.Text = DispatchTextSanitizer.FriendlyProblem(ex, "refresh Dispatch");
                DispatchGuidanceBar.Visibility = Visibility.Visible;
            }
            if (_dispatchStatus is null && _crew is not null)
            {
                _dispatchStatus = DispatchFallbackBuilder.FromBots(
                    new BotList { Bots = _crew.Bots.ToList(), CrewAvailable = _crew.CrewAvailable },
                    _crew.Review);
                RenderDispatch(force: true);
            }
        }
        finally
        {
            _dispatchRefreshing = false;
        }
    }

    private void UpdateDispatchNavBadge()
    {
        if (DispatchNavBadge is null || DispatchNavCount is null) return;
        if (_dispatchStatus is null)
        {
            DispatchNavBadge.Visibility = Visibility.Collapsed;
            return;
        }
        var needsYou = _dispatchStatus.Attention.Count;
        var count = _dispatchStatus.BadgeCount;
        DispatchNavBadge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DispatchNavCount.Text = count.ToString();
        DispatchNavBadge.Background = (Brush)FindResource(needsYou > 0 ? "BadSurface" : "GoldDim");
        DispatchNavCount.Foreground = (Brush)FindResource(needsYou > 0 ? "Warn" : "Gold");
    }

    private void TickDispatch()
    {
        if (_view != View.Dispatch || _dispatchRunningVms.Count == 0) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var vm in _dispatchRunningVms)
        {
            if (!vm.IsRunningClock) continue;
            var delta = Math.Max(0, (now - vm.SnapshotCapturedAt).TotalSeconds);
            vm.ElapsedText = DispatchTextSanitizer.FormatDuration(vm.BaseElapsedSeconds + delta);
        }
        if (DispatchOutputPane?.Visibility == Visibility.Visible
            && !string.IsNullOrEmpty(_dispatchSelectedOutputKey))
        {
            var match = _dispatchRunningVms.FirstOrDefault(r => r.Key == _dispatchSelectedOutputKey);
            if (match is not null && DispatchOutElapsed is not null)
                DispatchOutElapsed.Text = match.ElapsedText;
        }
    }

    private void OnDispatchSubMode(object sender, RoutedEventArgs e)
    {
        if (DispatchQueuesScroll is null || DispatchCircleScroll is null) return;
        var circleOn = DispatchModeCircle?.IsChecked == true;
        DispatchQueuesScroll.Visibility = circleOn ? Visibility.Collapsed : Visibility.Visible;
        DispatchCircleScroll.Visibility = circleOn ? Visibility.Visible : Visibility.Collapsed;
        RenderDispatch(force: true);
    }

    private async void OnDispatchOpenStatus(object sender, RoutedEventArgs e)
    {
        ApplyMode(advanced: true, save: false);
        NavStatus.IsChecked = true;
        Go(View.Status);
        await RefreshStatusAsync();
    }

    // ===== RENDERING DISPATCH =====

    private void RenderDispatch(bool force = false)
    {
        if (DispatchView is null) return;
        var snap = _dispatchStatus ?? (_crew is not null
            ? DispatchFallbackBuilder.FromBots(new BotList { Bots = _crew.Bots.ToList(), CrewAvailable = _crew.CrewAvailable }, _crew.Review)
            : new DispatchStatus
            {
                Connected = false,
                StatusText = "Ready to deploy tasks across your computers and Kin.",
                Presets = DispatchPreset.Defaults.ToList(),
                Circle = KindredCircleSnapshot.DefaultEmpty(),
            });

        UpdateDispatchNavBadge();
        RenderDispatchHeader(snap);
        RenderDispatchDeployControls(snap);
        RenderDispatchQueues(snap, force);
        RenderKindredCircle(snap.EffectiveCircle, force);
    }

    private void RenderDispatchHeader(DispatchStatus snap)
    {
        var needsYou = snap.Attention.Count;
        var active = snap.Running.Count + snap.TotalExternalRuns;
        var chipKey = !snap.ServiceSupported ? "Gold"
            : !snap.Connected ? "Warn"
            : needsYou > 0 ? "Warn"
            : active > 0 ? "Gold"
            : "Sage";

        var chipBrush = (Brush)FindResource(chipKey);
        DispatchStatusDot.Fill = chipBrush;
        DispatchStateChipText.Foreground = chipBrush;
        DispatchStateChipText.Text = !snap.ServiceSupported ? "Kin Preview"
            : !snap.Connected ? "Setup Ready"
            : needsYou > 0 ? $"{needsYou} Needs You"
            : active > 0 ? $"{active} Working"
            : "Connected";

        var statusLine = DispatchTextSanitizer.Clean(snap.StatusText);
        DispatchStatusLine.Text = string.IsNullOrWhiteSpace(statusLine)
            ? (snap.Connected ? "Connected to Dispatch — ready for your next goal." : "Ready to deploy when your service connects.")
            : statusLine;

        var guidance = DispatchTextSanitizer.Clean(snap.NextStep);
        if (!string.IsNullOrWhiteSpace(guidance))
        {
            DispatchGuidanceText.Text = guidance;
            DispatchGuidanceBar.Visibility = Visibility.Visible;
        }
        else
        {
            DispatchGuidanceBar.Visibility = Visibility.Collapsed;
        }

        var circleNodes = snap.EffectiveCircle.Nodes.Count(n => !n.IsCoordinator);
        DispatchCircleTabBadge.Visibility = circleNodes > 0 ? Visibility.Visible : Visibility.Collapsed;
        DispatchCircleTabCount.Text = circleNodes.ToString();
    }

    private void RenderDispatchDeployControls(DispatchStatus snap)
    {
        var res = Application.Current.Resources;
        var presets = snap.EffectivePresets;
        if (!presets.Any(p => string.Equals(p.Id, _dispatchSelectedPreset, StringComparison.OrdinalIgnoreCase)))
            _dispatchSelectedPreset = presets[0].Id;

        var presetVms = presets.Select(p =>
        {
            var sel = string.Equals(p.Id, _dispatchSelectedPreset, StringComparison.OrdinalIgnoreCase);
            var hint = p.Id.ToLowerInvariant() switch
            {
                "sprint" => "Builder + Verifier",
                "circle" => "Chief + Kin circle",
                _ => "Focused visible run",
            };
            return new DispatchPresetVm
            {
                Id = p.Id,
                Label = DispatchTextSanitizer.Clean(p.Label),
                Description = DispatchTextSanitizer.Clean(p.Description),
                WorkerBadge = p.WorkerCount <= 1 ? "1 Kin" : $"{p.WorkerCount} Kin",
                ShortHint = hint,
                Selected = sel,
                CardBack = (Brush)res[sel ? "GoldDim" : "Bg"],
                CardBorder = (Brush)res[sel ? "Gold" : "Line"],
                TitleBrush = (Brush)res[sel ? "Gold" : "Text"],
                AccentBrush = (Brush)res[sel ? "Gold" : "TextDim"],
            };
        }).ToList();
        DispatchPresetList.ItemsSource = presetVms;

        var activePreset = presets.FirstOrDefault(p => string.Equals(p.Id, _dispatchSelectedPreset, StringComparison.OrdinalIgnoreCase)) ?? presets[0];
        DispatchPresetSummary.Text = DispatchTextSanitizer.Clean(activePreset.Description);

        // Build Computer cards: "Best available" + live machines
        var machineVms = new List<DispatchMachineVm>();
        var onlineCount = snap.Machines.Count(m => m.Online);
        var validMachineSelection = _dispatchSelectedMachine == "auto"
                                    || snap.Machines.Any(m => string.Equals(m.EffectiveKey, _dispatchSelectedMachine, StringComparison.OrdinalIgnoreCase));
        if (!validMachineSelection) _dispatchSelectedMachine = "auto";

        var autoSelected = _dispatchSelectedMachine == "auto";
        machineVms.Add(new DispatchMachineVm
        {
            Key = "auto",
            Label = "Best available",
            SafetyBadge = onlineCount > 0 ? "Smart pick" : "Ready",
            Selected = autoSelected,
            Selectable = true,
            IsAutoCard = true,
            AutoSummary = onlineCount > 0
                ? $"Picks the calmest online computer ({onlineCount} ready)"
                : "Queues cleanly for the first available computer",
            DotBrush = (Brush)res[onlineCount > 0 ? "Sage" : "Gold"],
            SafetyBrush = (Brush)res[onlineCount > 0 ? "Sage" : "Gold"],
            SafetyBack = (Brush)res[onlineCount > 0 ? "SurfaceHi" : "GoldDim"],
            CardBack = (Brush)res[autoSelected ? "GoldDim" : "Bg"],
            CardBorder = (Brush)res[autoSelected ? "Gold" : "Line"],
            TitleBrush = (Brush)res[autoSelected ? "Gold" : "Text"],
        });

        foreach (var m in snap.Machines.Where(m => !string.Equals(m.EffectiveKey, "auto", StringComparison.OrdinalIgnoreCase)))
        {
            var sel = string.Equals(m.EffectiveKey, _dispatchSelectedMachine, StringComparison.OrdinalIgnoreCase);
            var safe = m.IsSafeForParallel;
            var badge = m.SafetyBadge;
            var safetyBrushKey = !m.Online ? "TextFaint" : safe ? "Sage" : "Warn";
            var safetyBackKey = !m.Online ? "SurfaceHi" : safe ? "SurfaceHi" : "GoldDim";

            Brush MeterBrush(double pct) =>
                (Brush)res[pct >= 82 ? "Warn" : pct >= 62 ? "Gold" : "Sage"];

            var ramShort = !m.Online ? "Offline"
                : m.RamTotalGb > 0 ? $"{m.RamUsedGb:0}/{m.RamTotalGb:0} GB"
                : $"{m.ClampedRamPct:0}% RAM";

            machineVms.Add(new DispatchMachineVm
            {
                Key = m.EffectiveKey,
                Label = m.DisplayLabel,
                SafetyBadge = badge,
                Selected = sel,
                Selectable = true,
                IsAutoCard = false,
                CpuPct = m.Online ? m.ClampedCpuPct : 0,
                RamPct = m.Online ? m.ClampedRamPct : 0,
                CpuText = m.CpuSummary,
                RamShortText = ramShort,
                RamFullText = m.RamSummary,
                DotBrush = (Brush)res[m.Online ? (safe ? "Sage" : "Gold") : "TextFaint"],
                SafetyBrush = (Brush)res[safetyBrushKey],
                SafetyBack = (Brush)res[safetyBackKey],
                CardBack = (Brush)res[sel ? "GoldDim" : "Bg"],
                CardBorder = (Brush)res[sel ? "Gold" : "Line"],
                TitleBrush = (Brush)res[sel ? "Gold" : (m.Online ? "Text" : "TextDim")],
                CpuBarBrush = MeterBrush(m.ClampedCpuPct),
                RamBarBrush = MeterBrush(m.ClampedRamPct),
            });
        }
        DispatchMachineList.ItemsSource = machineVms;

        // Project chips
        var projectChips = new List<DispatchProjectChipVm>();
        bool genSel = string.IsNullOrEmpty(_dispatchSelectedProject);
        projectChips.Add(new DispatchProjectChipVm
        {
            Slug = "",
            Label = "General",
            Selected = genSel,
            Back = (Brush)res[genSel ? "GoldDim" : "Bg"],
            Border = (Brush)res[genSel ? "Gold" : "Line"],
            TextBrush = (Brush)res[genSel ? "Gold" : "TextDim"],
        });
        foreach (var proj in snap.Projects.Take(6))
        {
            var pSel = string.Equals(proj.Slug, _dispatchSelectedProject, StringComparison.OrdinalIgnoreCase);
            projectChips.Add(new DispatchProjectChipVm
            {
                Slug = proj.Slug,
                Label = DispatchTextSanitizer.Clean(string.IsNullOrWhiteSpace(proj.Name) ? proj.Slug : proj.Name),
                Selected = pSel,
                Back = (Brush)res[pSel ? "GoldDim" : "Bg"],
                Border = (Brush)res[pSel ? "Gold" : "Line"],
                TextBrush = (Brush)res[pSel ? "Gold" : "TextDim"],
            });
        }
        DispatchProjectList.ItemsSource = projectChips;

        UpdateDeployButtonState();
    }

    private void UpdateDeployButtonState()
    {
        if (DispatchDeployBtn is null || DispatchGoalBox is null) return;
        var hasGoal = !string.IsNullOrWhiteSpace(DispatchGoalBox.Text);
        DispatchDeployBtn.IsEnabled = hasGoal && !_dispatchDeploying;
        if (DispatchDeployBtnText is not null)
        {
            DispatchDeployBtnText.Text = _dispatchDeploying
                ? "Deploying…"
                : _dispatchSelectedPreset switch
                {
                    "sprint" => "Deploy Sprint",
                    "circle" => "Deploy Kindred Circle",
                    _ => "Deploy",
                };
        }
    }

    private void RenderDispatchQueues(DispatchStatus snap, bool force)
    {
        var res = Application.Current.Resources;

        var attentionVms = snap.Attention.Select(j => BuildJobVm(j, res, lane: "attention")).ToList();
        var runningVms = snap.Running.Select(j => BuildJobVm(j, res, lane: "running")).ToList();
        foreach (var m in snap.Machines.Where(m => m.Online))
        {
            foreach (var ext in m.ExternalRuns)
                runningVms.Add(BuildExternalVm(ext, m, res));
        }

        var upNextVms = snap.EffectiveUpNext.Select(j => BuildJobVm(j, res, lane: "up_next")).ToList();
        var doneVms = snap.Done.Take(12).Select(j => BuildJobVm(j, res, lane: "done")).ToList();

        var sig = string.Join("||",
            attentionVms.Concat(runningVms).Concat(upNextVms).Concat(doneVms)
                .Select(v => $"{v.Key}:{v.StatePill}:{v.MachineBadge}:{v.Summary}:{v.TokenCostText}:{v.ConfirmingStop}:{(_dispatchSelectedOutputKey == v.Key)}"));

        if (!force && sig == _dispatchQueuesSignature) return;
        _dispatchQueuesSignature = sig;
        _dispatchRunningVms = runningVms;

        // Needs You
        var hasAttention = attentionVms.Count > 0;
        DispatchAttentionCount.Text = attentionVms.Count.ToString();
        DispatchAttentionBadge.Background = (Brush)res[hasAttention ? "GoldDim" : "Bg"];
        DispatchAttentionBadge.BorderBrush = (Brush)res[hasAttention ? "Warn" : "Line"];
        DispatchAttentionCount.Foreground = (Brush)res[hasAttention ? "Warn" : "TextDim"];
        DispatchAttentionCard.BorderBrush = (Brush)res[hasAttention ? "Warn" : "Line"];
        DispatchAttentionCalmText.Visibility = hasAttention ? Visibility.Collapsed : Visibility.Visible;
        DispatchAttentionList.Visibility = hasAttention ? Visibility.Visible : Visibility.Collapsed;
        DispatchAttentionList.ItemsSource = attentionVms;

        // Running Now
        DispatchRunningCount.Text = runningVms.Count.ToString();
        DispatchRunningEmpty.Visibility = runningVms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DispatchRunningList.ItemsSource = runningVms;

        // Up Next
        DispatchUpNextCount.Text = upNextVms.Count.ToString();
        DispatchUpNextEmpty.Visibility = upNextVms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DispatchUpNextList.ItemsSource = upNextVms;

        // Completed
        DispatchDoneCount.Text = snap.Done.Count.ToString();
        DispatchDoneEmpty.Visibility = doneVms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DispatchDoneList.ItemsSource = doneVms;
    }

    private DispatchQueueItemVm BuildJobVm(DispatchJob job, ResourceDictionary res, string lane)
    {
        var key = $"job:{job.Id}";
        var selected = _dispatchSelectedOutputKey == key;
        var st = job.Status.ToLowerInvariant();
        var isRunning = lane == "running" || st == "running";

        var stateBrushKey = st switch
        {
            "running" => "Gold",
            "blocked" or "failed" or "draft" => "Warn",
            "done" => "Sage",
            _ => "TextDim",
        };
        var stateBackKey = st switch
        {
            "running" => "GoldDim",
            "blocked" or "failed" or "draft" => "GoldDim",
            _ => "SurfaceHi",
        };
        var borderKey = selected ? "Gold"
            : lane == "running" ? "Accent"
            : st is "draft" or "blocked" or "failed" ? "Warn"
            : "Line";

        var elapsed = job.ElapsedSeconds > 0
            ? DispatchTextSanitizer.FormatDuration(job.ElapsedSeconds)
            : (isRunning ? "just started" : "");

        return new DispatchQueueItemVm
        {
            Key = key,
            JobId = job.Id,
            FallbackApprovalId = job.FallbackApprovalId,
            FallbackBotId = job.FallbackBotId,
            Title = job.DisplayTitle,
            MachineBadge = job.DisplayMachine,
            ModeBadge = job.DisplayModeLabel,
            StatePill = job.DisplayStateLabel,
            Summary = job.DisplaySummary,
            TokenCostText = job.TokenCostSummary,
            BaseElapsedSeconds = Math.Max(0, job.ElapsedSeconds),
            SnapshotCapturedAt = _dispatchLoadedAt,
            IsRunningClock = isRunning,
            ElapsedText = elapsed,
            CanApprove = job.SupportsAction("approve") || !string.IsNullOrEmpty(job.FallbackApprovalId),
            CanUnblock = job.SupportsAction("unblock"),
            CanMove = lane == "up_next" && (job.SupportsAction("move_up") || job.SupportsAction("move_down") || job.SupportsAction("move")),
            CanPauseResume = lane == "up_next" && (job.SupportsAction("pause") || job.SupportsAction("resume")),
            IsPaused = st == "paused",
            CanStopOrCancel = lane != "done" && (job.SupportsAction("stop") || job.SupportsAction("cancel") || isRunning),
            ConfirmingStop = _dispatchConfirmingStopKeys.Contains(key),
            CardBack = (Brush)res[selected ? "SurfaceHi" : "Bg"],
            CardBorder = (Brush)res[borderKey],
            StateBack = (Brush)res[stateBackKey],
            StateBrush = (Brush)res[stateBrushKey],
        };
    }

    private DispatchQueueItemVm BuildExternalVm(DispatchExternalRun ext, DispatchMachine machine, ResourceDictionary res)
    {
        var machineKey = !string.IsNullOrWhiteSpace(ext.Machine) ? ext.Machine : machine.EffectiveKey;
        var key = $"ext:{machineKey}:{ext.Pid}";
        var selected = _dispatchSelectedOutputKey == key;
        var tokenPart = ext.TotalTokens > 0 ? $"{ext.TotalTokens:N0} tokens" : "";
        var modeLabel = !string.IsNullOrWhiteSpace(ext.ModeLabel)
            ? DispatchTextSanitizer.Clean(ext.ModeLabel)
            : (ext.IsHeadless ? "Background" : "Visible window");

        return new DispatchQueueItemVm
        {
            Key = key,
            IsExternal = true,
            ExternalMachine = machineKey,
            ExternalPid = ext.Pid,
            Title = ext.DisplayTitle,
            MachineBadge = ext.DisplayMachine,
            ModeBadge = modeLabel,
            StatePill = ext.StopRequested ? "Stopping" : (string.IsNullOrWhiteSpace(ext.StatusLabel) ? "Active session" : DispatchTextSanitizer.Clean(ext.StatusLabel)),
            Summary = ext.DisplayActivity,
            TokenCostText = tokenPart,
            BaseElapsedSeconds = Math.Max(0, ext.ElapsedSeconds),
            SnapshotCapturedAt = _dispatchLoadedAt,
            IsRunningClock = !ext.StopRequested,
            ElapsedText = DispatchTextSanitizer.FormatDuration(ext.ElapsedSeconds),
            CanStopOrCancel = !ext.StopRequested,
            ConfirmingStop = _dispatchConfirmingStopKeys.Contains(key),
            CardBack = (Brush)res[selected ? "SurfaceHi" : "Bg"],
            CardBorder = (Brush)res[selected ? "Gold" : "Rule"],
            StateBack = (Brush)res["GoldDim"],
            StateBrush = (Brush)res[ext.StopRequested ? "Warn" : "Gold"],
        };
    }

    // ===== SIGNATURE KINDRED CIRCLE VIEW + VISUAL GRAPH =====

    private void RenderKindredCircle(KindredCircleSnapshot circle, bool force)
    {
        if (DispatchCircleScroll is null) return;
        var res = Application.Current.Resources;

        DispatchCircleTitle.Text = string.IsNullOrWhiteSpace(circle.Title)
            ? "Kindred Circle"
            : DispatchTextSanitizer.Clean(circle.Title);
        DispatchCircleReassurance.Text = circle.EffectiveReassurance;

        var workingCount = circle.Nodes.Count(n => !n.IsCoordinator && KindredCircleNode.NormalizeCircleState(n.State) == "working");
        var needsYouCount = Math.Max(circle.NeedsYouCount, circle.Nodes.Count(n => KindredCircleNode.NormalizeCircleState(n.State) == "needs_you"));
        var totalKin = Math.Max(1, circle.Members.Count > 0 ? circle.Members.Count : circle.Nodes.Count);
        DispatchCircleStatsPill.Text = needsYouCount > 0
            ? $"{needsYouCount} waiting on you · {workingCount} working"
            : workingCount > 0
                ? $"{workingCount} working · {totalKin} in circle"
                : $"{totalKin} in circle · standing by";
        DispatchCircleStatsPill.Foreground = (Brush)res[needsYouCount > 0 ? "Warn" : workingCount > 0 ? "Gold" : "Sage"];

        // Members list
        var rawMembers = circle.Members.Count > 0
            ? circle.Members
            : circle.Nodes.Select(n => new KindredCircleMember
            {
                Id = n.Id,
                Name = n.Name,
                Role = n.Role,
                State = n.State,
                StateLabel = n.DisplayStateLabel,
                AvatarColor = n.IsCoordinator ? "#6fb39f" : "#f0c060",
                AvatarGlyph = n.Name.Length > 0 ? n.Name[..1].ToUpperInvariant() : "K",
                MachineLabel = n.MachineLabel,
                Summary = n.Summary,
            }).ToList();

        var memberVms = rawMembers.Select(m =>
        {
            var norm = KindredCircleNode.NormalizeCircleState(m.State);
            var stateBrushKey = norm switch
            {
                "working" => "Gold",
                "needs_you" => "Warn",
                "done" => "Sage",
                _ => "TextDim",
            };
            var stateBackKey = norm is "working" or "needs_you" ? "GoldDim" : "SurfaceHi";
            var roleClean = DispatchTextSanitizer.Clean(m.Role);
            var machClean = DispatchTextSanitizer.Clean(m.MachineLabel);
            var roleLine = !string.IsNullOrWhiteSpace(machClean) && !roleClean.Contains(machClean, StringComparison.OrdinalIgnoreCase)
                ? $"{roleClean} · {machClean}"
                : roleClean;

            var botMatch = _crew?.Bot(m.Id);
            var avatar = botMatch is not null
                ? AvatarsFor.Bot(botMatch)
                : string.Equals(m.Id, "chief", StringComparison.OrdinalIgnoreCase)
                    ? Avatars.Chief
                    : Avatars.For(m.AvatarColor, string.IsNullOrWhiteSpace(m.AvatarGlyph) ? m.Name : m.AvatarGlyph);

            return new DispatchCircleMemberVm
            {
                Id = m.Id,
                Name = DispatchTextSanitizer.Clean(m.Name),
                RoleAndMachine = roleLine,
                StateLabel = !string.IsNullOrWhiteSpace(m.StateLabel)
                    ? DispatchTextSanitizer.Clean(m.StateLabel)
                    : (norm == "needs_you" ? "Needs You" : char.ToUpperInvariant(norm[0]) + norm[1..]),
                Summary = DispatchTextSanitizer.Clean(m.Summary),
                Avatar = avatar,
                CardBorder = (Brush)res[norm == "needs_you" ? "Warn" : norm == "working" ? "Rule" : "Line"],
                StateBack = (Brush)res[stateBackKey],
                StateBrush = (Brush)res[stateBrushKey],
            };
        }).ToList();

        DispatchCircleMembersCount.Text = memberVms.Count.ToString();
        DispatchCircleMembersList.ItemsSource = memberVms;

        // Circle Board
        var boardVms = circle.Board.Select(b =>
        {
            var norm = KindredCircleNode.NormalizeCircleState(b.State);
            var ruleKey = norm switch
            {
                "needs_you" => "Warn",
                "done" => "Sage",
                "working" => "Gold",
                _ => "Rule",
            };
            return new DispatchCircleBoardVm
            {
                Speaker = DispatchTextSanitizer.Clean(string.IsNullOrWhiteSpace(b.Speaker) ? "Kin" : b.Speaker),
                RoleBadge = string.IsNullOrWhiteSpace(b.Role) ? "" : "· " + DispatchTextSanitizer.Clean(b.Role),
                Text = DispatchTextSanitizer.Clean(b.Text),
                WhenText = string.IsNullOrWhiteSpace(b.At) ? "" : Times.Short(b.At),
                RuleBrush = (Brush)res[ruleKey],
            };
        }).ToList();

        DispatchCircleBoardEmpty.Visibility = boardVms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DispatchCircleBoardList.ItemsSource = boardVms;

        var sig = $"{DispatchGraphViewport?.ActualWidth:0}|"
                  + string.Join("|", circle.Nodes.Select(n => $"{n.Id}:{n.State}:{n.StateLabel}:{n.Summary}"))
                  + "#" + string.Join(",", circle.Edges.Select(e => $"{e.From}->{e.To}"));
        if (force || sig != _dispatchCircleSignature)
        {
            _dispatchCircleSignature = sig;
            DrawKindredCircleGraph(circle);
        }
    }

    private void OnDispatchGraphSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) < 2) return;
        if (_dispatchStatus is not null)
            DrawKindredCircleGraph(_dispatchStatus.EffectiveCircle);
    }

    private void DrawKindredCircleGraph(KindredCircleSnapshot circle)
    {
        if (DispatchGraphNodesCanvas is null || DispatchGraphEdgesCanvas is null || DispatchGraphViewport is null)
            return;

        DispatchGraphNodesCanvas.Children.Clear();
        DispatchGraphEdgesCanvas.Children.Clear();

        var res = Application.Current.Resources;
        var nodes = circle.Nodes.Count > 0 ? circle.Nodes : KindredCircleSnapshot.DefaultEmpty().Nodes;

        var viewportWidth = DispatchGraphViewport.ActualWidth > 120
            ? DispatchGraphViewport.ActualWidth
            : Math.Max(780.0, (ActualWidth > 400 ? ActualWidth : 1220.0) - 96.0);

        var coordinator = nodes.FirstOrDefault(n => n.IsCoordinator) ?? nodes[0];
        var workers = nodes.Where(n => !ReferenceEquals(n, coordinator)).ToList();

        const double coordW = 296.0;
        const double coordH = 88.0;
        const double workerW = 236.0;
        const double workerH = 98.0;
        const double hGap = 18.0;
        const double topPad = 22.0;
        const double tierGap = 54.0;
        const double rowGap = 28.0;

        var rects = new Dictionary<string, Rect>(StringComparer.OrdinalIgnoreCase);

        // Place Chief / Coordinator centered at top
        var coordX = Math.Max(16.0, (viewportWidth - coordW) / 2.0);
        var coordRect = new Rect(coordX, topPad, coordW, coordH);
        rects[coordinator.Id] = coordRect;

        var coordCard = CreateCircleNodeElement(coordinator, isCoordinator: true, coordW, coordH, res);
        Canvas.SetLeft(coordCard, coordRect.X);
        Canvas.SetTop(coordCard, coordRect.Y);
        DispatchGraphNodesCanvas.Children.Add(coordCard);

        double totalHeight;
        if (workers.Count == 0)
        {
            // Calm placeholder satellite showing where Kin appear when deployed
            var calmHint = new Border
            {
                Width = 340,
                Height = 58,
                Background = (Brush)res["Surface"],
                BorderBrush = (Brush)res["Line"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(14, 10, 14, 10),
                Child = new TextBlock
                {
                    Text = "Deploy a Single Task, Feature Sprint, or Kindred Circle to watch your Kin connect live below.",
                    Foreground = (Brush)res["TextDim"],
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var hintX = Math.Max(16.0, (viewportWidth - 340) / 2.0);
            var hintY = coordRect.Bottom + 44.0;
            Canvas.SetLeft(calmHint, hintX);
            Canvas.SetTop(calmHint, hintY);
            DispatchGraphNodesCanvas.Children.Add(calmHint);

            DrawBezierConnector(
                new Point(coordRect.X + coordRect.Width / 2.0, coordRect.Bottom),
                new Point(hintX + 170.0, hintY),
                (Brush)res["Line"],
                dashed: true);

            totalHeight = hintY + 58.0 + 24.0;
        }
        else
        {
            var maxCols = Math.Max(1, (int)Math.Floor((viewportWidth - 32.0 + hGap) / (workerW + hGap)));
            var rowsCount = (int)Math.Ceiling(workers.Count / (double)maxCols);
            var startY = coordRect.Bottom + tierGap;

            for (var r = 0; r < rowsCount; r++)
            {
                var slice = workers.Skip(r * maxCols).Take(maxCols).ToList();
                var rowWidth = slice.Count * workerW + (slice.Count - 1) * hGap;
                var startX = Math.Max(16.0, (viewportWidth - rowWidth) / 2.0);
                var y = startY + r * (workerH + rowGap);

                for (var i = 0; i < slice.Count; i++)
                {
                    var wNode = slice[i];
                    var x = startX + i * (workerW + hGap);
                    var wRect = new Rect(x, y, workerW, workerH);
                    rects[wNode.Id] = wRect;

                    var card = CreateCircleNodeElement(wNode, isCoordinator: false, workerW, workerH, res);
                    Canvas.SetLeft(card, wRect.X);
                    Canvas.SetTop(card, wRect.Y);
                    DispatchGraphNodesCanvas.Children.Add(card);
                }
            }

            // Draw edges from circle.Edges (or default coordinator -> each worker)
            var edgesToDraw = circle.Edges.Count > 0
                ? circle.Edges
                : workers.Select(w => new KindredCircleEdge { From = coordinator.Id, To = w.Id }).ToList();

            var connectedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var edge in edgesToDraw)
            {
                if (!rects.TryGetValue(edge.From, out var fromRect) || !rects.TryGetValue(edge.To, out var toRect))
                    continue;
                connectedTargets.Add(edge.To);
                var targetNode = nodes.FirstOrDefault(n => string.Equals(n.Id, edge.To, StringComparison.OrdinalIgnoreCase));
                var edgeBrush = EdgeBrushFor(targetNode, res);
                var p1 = new Point(fromRect.X + fromRect.Width / 2.0, fromRect.Bottom);
                var p2 = new Point(toRect.X + toRect.Width / 2.0, toRect.Top);
                DrawBezierConnector(p1, p2, edgeBrush, dashed: false);
            }

            // Ensure every worker has a visible spoke to the Chief even if Edges omitted one
            foreach (var w in workers)
            {
                if (connectedTargets.Contains(w.Id) || !rects.TryGetValue(w.Id, out var wRect)) continue;
                var p1 = new Point(coordRect.X + coordRect.Width / 2.0, coordRect.Bottom);
                var p2 = new Point(wRect.X + wRect.Width / 2.0, wRect.Top);
                DrawBezierConnector(p1, p2, EdgeBrushFor(w, res), dashed: false);
            }

            totalHeight = startY + rowsCount * workerH + (rowsCount - 1) * rowGap + 24.0;
        }

        DispatchGraphViewport.Height = Math.Max(270.0, totalHeight);
    }

    private static Brush EdgeBrushFor(KindredCircleNode? node, ResourceDictionary res)
    {
        var norm = KindredCircleNode.NormalizeCircleState(node?.State);
        return norm switch
        {
            "working" => (Brush)res["Gold"],
            "needs_you" => (Brush)res["Warn"],
            "done" => (Brush)res["Sage"],
            _ => (Brush)res["Rule"],
        };
    }

    private void DrawBezierConnector(Point from, Point to, Brush stroke, bool dashed)
    {
        var midY = from.Y + (to.Y - from.Y) * 0.52;
        var figure = new PathFigure { StartPoint = from, IsClosed = false };
        figure.Segments.Add(new BezierSegment(
            new Point(from.X, midY),
            new Point(to.X, midY),
            to,
            isStroked: true));
        var geom = new PathGeometry(new[] { figure });

        if (!dashed)
        {
            var glow = new Path
            {
                Data = geom,
                Stroke = stroke,
                StrokeThickness = 5.0,
                Opacity = 0.14,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            DispatchGraphEdgesCanvas.Children.Add(glow);
        }

        var line = new Path
        {
            Data = geom,
            Stroke = stroke,
            StrokeThickness = 1.9,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        if (dashed) line.StrokeDashArray = new DoubleCollection { 3, 3 };
        DispatchGraphEdgesCanvas.Children.Add(line);

        foreach (var pt in new[] { from, to })
        {
            var dot = new Ellipse
            {
                Width = 6.5,
                Height = 6.5,
                Fill = stroke,
            };
            Canvas.SetLeft(dot, pt.X - 3.25);
            Canvas.SetTop(dot, pt.Y - 3.25);
            DispatchGraphEdgesCanvas.Children.Add(dot);
        }
    }

    private FrameworkElement CreateCircleNodeElement(
        KindredCircleNode node, bool isCoordinator, double width, double height, ResourceDictionary res)
    {
        var norm = KindredCircleNode.NormalizeCircleState(node.State);
        var stateBrush = (Brush)res[norm switch
        {
            "working" => "Gold",
            "needs_you" => "Warn",
            "done" => "Sage",
            _ => "TextDim",
        }];
        var stateBack = (Brush)res[norm is "working" or "needs_you" ? "GoldDim" : "SurfaceHi"];
        var edgeBrush = isCoordinator
            ? (Brush)res["Gold"]
            : (Brush)res[norm switch
            {
                "working" => "Gold",
                "needs_you" => "Warn",
                "done" => "Sage",
                _ => "Line",
            }];

        var botMatch = _crew?.Bot(node.Id);
        var defaultColor = norm == "done" ? "#6fb39f" : "#f0c060";
        var avatarImg = isCoordinator
            ? Avatars.Chief
            : botMatch is not null
                ? AvatarsFor.Bot(botMatch)
                : Avatars.For(
                    string.IsNullOrWhiteSpace(node.AvatarColor) ? defaultColor : node.AvatarColor,
                    string.IsNullOrWhiteSpace(node.AvatarGlyph)
                        ? (node.Name.Length > 0 ? node.Name[..1].ToUpperInvariant() : "K")
                        : node.AvatarGlyph);

        var topDock = new DockPanel();
        var avatarImage = new Image
        {
            Source = avatarImg,
            Width = isCoordinator ? 36 : 30,
            Height = isCoordinator ? 36 : 30,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        DockPanel.SetDock(avatarImage, Dock.Left);
        topDock.Children.Add(avatarImage);

        var pill = new Border
        {
            Background = stateBack,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 1.5, 7, 1.5),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(6, 0, 0, 0),
            Child = new TextBlock
            {
                Text = node.DisplayStateLabel,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = stateBrush,
            },
        };
        DockPanel.SetDock(pill, Dock.Right);
        topDock.Children.Add(pill);

        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock
        {
            Text = DispatchTextSanitizer.Clean(string.IsNullOrWhiteSpace(node.Name) ? "Kin Worker" : node.Name),
            FontWeight = FontWeights.SemiBold,
            FontSize = isCoordinator ? 14.5 : 13,
            Foreground = (Brush)res["Text"],
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var roleClean = DispatchTextSanitizer.Clean(string.IsNullOrWhiteSpace(node.Role)
            ? (isCoordinator ? "Chief Coordinator" : "Kin Worker")
            : node.Role);
        titleStack.Children.Add(new TextBlock
        {
            Text = roleClean,
            FontSize = 11,
            Foreground = (Brush)res["TextFaint"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0),
        });
        topDock.Children.Add(titleStack);

        var bodyStack = new StackPanel();
        bodyStack.Children.Add(topDock);
        var summaryClean = DispatchTextSanitizer.Clean(node.Summary);
        if (!string.IsNullOrWhiteSpace(summaryClean))
        {
            bodyStack.Children.Add(new TextBlock
            {
                Text = summaryClean,
                FontSize = 11.5,
                Foreground = (Brush)res["TextDim"],
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 34,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 6, 0, 0),
            });
        }

        var card = new Border
        {
            Width = width,
            Height = height,
            Background = (Brush)res[isCoordinator ? "SurfaceHi" : "Surface"],
            BorderBrush = edgeBrush,
            BorderThickness = isCoordinator ? new Thickness(1.5) : new Thickness(3, 1, 1, 1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10, 12, 10),
            Child = bodyStack,
        };
        AutomationProperties.SetName(card, $"Kindred Circle node: {node.Name}");

        if (node.JobId is { } jid)
        {
            card.Cursor = Cursors.Hand;
            card.ToolTip = "Click to view live output";
            card.MouseLeftButtonUp += async (_, _) => await SelectDispatchJobOutputAsync(jid.ToString());
        }
        return card;
    }

    // ===== ONE-CLICK DEPLOY INTERACTIONS =====

    private void OnDispatchGoalChanged(object sender, TextChangedEventArgs e) => UpdateDeployButtonState();

    private void OnDispatchGoalKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && DispatchDeployBtn.IsEnabled)
        {
            e.Handled = true;
            OnDeployDispatch(sender, e);
        }
    }

    private void OnDispatchPickPreset(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchPresetVm vm }) return;
        _dispatchSelectedPreset = vm.Id;
        if (_dispatchStatus is not null) RenderDispatchDeployControls(_dispatchStatus);
        else RenderDispatch(force: true);
    }

    private void OnDispatchPickMachine(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchMachineVm vm }) return;
        _dispatchSelectedMachine = vm.Key;
        if (_dispatchStatus is not null) RenderDispatchDeployControls(_dispatchStatus);
        else RenderDispatch(force: true);
    }

    private void OnDispatchPickProject(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchProjectChipVm vm }) return;
        _dispatchSelectedProject = vm.Slug;
        if (_dispatchStatus is not null) RenderDispatchDeployControls(_dispatchStatus);
        else RenderDispatch(force: true);
    }

    private async void OnDeployDispatch(object sender, RoutedEventArgs e)
    {
        if (_client is null || _pairing is null || _dispatchDeploying) return;
        var goal = DispatchGoalBox.Text.Trim();
        if (goal.Length == 0) return;

        _dispatchDeploying = true;
        UpdateDeployButtonState();

        var res = Application.Current.Resources;
        DispatchDeployProgressBox.Visibility = Visibility.Visible;
        DispatchDeployStepsList.ItemsSource = new List<DispatchDeployStepVm>
        {
            new() { Glyph = "✓", Label = "Preparing instructions", Brush = (Brush)res["Sage"], TextBrush = (Brush)res["Text"] },
            new() { Glyph = "●", Label = "Sending to Dispatch…", Brush = (Brush)res["Gold"], TextBrush = (Brush)res["Gold"] },
            new() { Glyph = "○", Label = "Opening visible window", Brush = (Brush)res["TextFaint"], TextBrush = (Brush)res["TextDim"] },
        };
        DispatchDeployStatusText.Text = "Starting your Kin in a visible window…";

        try
        {
            var req = new DispatchDeployRequest
            {
                Goal = goal,
                Preset = _dispatchSelectedPreset,
                TargetMachine = string.IsNullOrEmpty(_dispatchSelectedMachine) ? "auto" : _dispatchSelectedMachine,
                Project = string.IsNullOrEmpty(_dispatchSelectedProject) ? null : _dispatchSelectedProject,
                ApproveNow = true,
                ExecutionMode = "interactive",
            };

            var deployed = await _client.DeployDispatchAsync(_pairing.Token, req);
            var stepVms = deployed.Steps.Count > 0
                ? deployed.Steps.Select(s => new DispatchDeployStepVm
                {
                    Glyph = s.Done ? "✓" : "●",
                    Label = DispatchTextSanitizer.Clean(s.Label),
                    Brush = (Brush)res[s.Done ? "Sage" : "Gold"],
                    TextBrush = (Brush)res[s.Done ? "Text" : "Gold"],
                }).ToList()
                : new List<DispatchDeployStepVm>
                {
                    new() { Glyph = "✓", Label = "Prepared goal", Brush = (Brush)res["Sage"], TextBrush = (Brush)res["Text"] },
                    new() { Glyph = "✓", Label = "Queued in visible mode", Brush = (Brush)res["Sage"], TextBrush = (Brush)res["Text"] },
                };

            DispatchDeployStepsList.ItemsSource = stepVms;
            DispatchDeployStatusText.Text = !string.IsNullOrWhiteSpace(deployed.StatusText)
                ? deployed.StatusText
                : "Deployed in a visible window.";

            if (deployed.Deployed)
            {
                DispatchGoalBox.Clear();
                ShowToast(DispatchDeployStatusText.Text);
            }

            await RefreshDispatchAsync(quiet: true);

            if (deployed.Job is { Id.Length: > 0 } createdJob && !deployed.UsedChiefFallback)
                await SelectDispatchJobOutputAsync(createdJob.Id);
        }
        catch (Exception ex)
        {
            DispatchDeployStatusText.Text = DispatchTextSanitizer.FriendlyProblem(ex, "deploy your task");
        }
        finally
        {
            _dispatchDeploying = false;
            UpdateDeployButtonState();
        }
    }

    // ===== QUEUE & JOB ACTIONS (1-CLICK + TWO-STEP INLINE STOP) =====

    private async void OnDispatchItemApprove(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchQueueItemVm vm }) return;
        if (!string.IsNullOrEmpty(vm.FallbackApprovalId) && _crew is not null)
        {
            try
            {
                await _crew.DecideAsync(vm.FallbackApprovalId, approve: true);
                ShowToast("Approved.");
                await RefreshDispatchAsync(quiet: true);
            }
            catch (Exception ex) { ShowFriendlyDispatchInlineNotice(ex, "approve that request"); }
            return;
        }
        if (!string.IsNullOrEmpty(vm.JobId))
            await RunDispatchJobActionAsync(vm.JobId!, new DispatchJobActionRequest { Action = "approve" });
    }

    private async void OnDispatchItemUnblock(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DispatchQueueItemVm { JobId.Length: > 0 } vm })
            await RunDispatchJobActionAsync(vm.JobId!, new DispatchJobActionRequest { Action = "unblock" });
    }

    private async void OnDispatchItemMoveUp(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DispatchQueueItemVm { JobId.Length: > 0 } vm })
            await RunDispatchJobActionAsync(vm.JobId!, new DispatchJobActionRequest { Action = "move_up", Direction = "up" });
    }

    private async void OnDispatchItemMoveDown(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DispatchQueueItemVm { JobId.Length: > 0 } vm })
            await RunDispatchJobActionAsync(vm.JobId!, new DispatchJobActionRequest { Action = "move_down", Direction = "down" });
    }

    private async void OnDispatchItemPauseResume(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchQueueItemVm vm }) return;
        if (!string.IsNullOrEmpty(vm.FallbackBotId) && _crew is not null && _dispatchStatus?.ServiceSupported == false)
        {
            try
            {
                var r = await _crew.SetBotPausedAsync(vm.FallbackBotId!, !vm.IsPaused);
                ShowToast(r.Message);
                await RefreshDispatchAsync(quiet: true);
            }
            catch (Exception ex) { ShowFriendlyDispatchInlineNotice(ex, "update pause state"); }
            return;
        }
        if (!string.IsNullOrEmpty(vm.JobId))
            await RunDispatchJobActionAsync(vm.JobId!, new DispatchJobActionRequest { Action = vm.IsPaused ? "resume" : "pause" });
    }

    private void OnDispatchItemAskStop(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchQueueItemVm vm }) return;
        _dispatchConfirmingStopKeys.Add(vm.Key);
        vm.ConfirmingStop = true;
    }

    private void OnDispatchItemCancelStop(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchQueueItemVm vm }) return;
        _dispatchConfirmingStopKeys.Remove(vm.Key);
        vm.ConfirmingStop = false;
    }

    private async void OnDispatchItemConfirmStop(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchQueueItemVm vm }) return;
        _dispatchConfirmingStopKeys.Remove(vm.Key);
        vm.ConfirmingStop = false;
        await StopDispatchItemAsync(vm);
    }

    private async Task StopDispatchItemAsync(DispatchQueueItemVm vm)
    {
        if (_client is null || _pairing is null) return;
        try
        {
            if (vm.IsExternal)
            {
                var stopped = await _client.StopDispatchExternalAsync(_pairing.Token, vm.ExternalMachine, vm.ExternalPid);
                ShowToast(!string.IsNullOrWhiteSpace(stopped.StatusText) ? stopped.StatusText : "Asked the session to stop cleanly.");
            }
            else if (!string.IsNullOrEmpty(vm.FallbackApprovalId) && _crew is not null && _dispatchStatus?.ServiceSupported == false)
            {
                await _crew.DecideAsync(vm.FallbackApprovalId, approve: false);
                ShowToast("Stopped.");
            }
            else if (!string.IsNullOrEmpty(vm.FallbackBotId) && _crew is not null && _dispatchStatus?.ServiceSupported == false)
            {
                var res = await _crew.StopBotAsync(vm.FallbackBotId);
                ShowToast(res.Summary);
            }
            else if (!string.IsNullOrEmpty(vm.JobId))
            {
                var action = vm.IsRunningClock ? "stop" : "cancel";
                var res = await _client.DispatchJobActionAsync(_pairing.Token, vm.JobId!, action);
                ShowToast(!string.IsNullOrWhiteSpace(res.StatusText) ? res.StatusText : "Task stopped.");
            }
            await RefreshDispatchAsync(quiet: true);
        }
        catch (Exception ex)
        {
            ShowFriendlyDispatchInlineNotice(ex, "stop that task");
        }
    }

    private async Task RunDispatchJobActionAsync(string jobId, DispatchJobActionRequest action)
    {
        if (_client is null || _pairing is null) return;
        try
        {
            var res = await _client.DispatchJobActionAsync(_pairing.Token, jobId, action);
            if (!string.IsNullOrWhiteSpace(res.StatusText))
                ShowToast(res.StatusText);
            await RefreshDispatchAsync(quiet: true);
        }
        catch (Exception ex)
        {
            ShowFriendlyDispatchInlineNotice(ex, "update the queue");
        }
    }

    private void ShowFriendlyDispatchInlineNotice(Exception ex, string context)
    {
        var friendly = DispatchTextSanitizer.FriendlyProblem(ex, context);
        if (DispatchGuidanceBar is not null && DispatchGuidanceText is not null)
        {
            DispatchGuidanceText.Text = friendly;
            DispatchGuidanceBar.Visibility = Visibility.Visible;
        }
        ShowToast(friendly);
    }

    // ===== LIVE OUTPUT SPLIT PANE / DRAWER =====

    private async void OnToggleDispatchDrawer(object sender, RoutedEventArgs e)
    {
        if (DispatchOutputPane is null) return;
        if (DispatchOutputPane.Visibility == Visibility.Visible)
        {
            CloseDispatchDrawer();
            return;
        }

        if (string.IsNullOrEmpty(_dispatchSelectedOutputKey) && _dispatchStatus is not null)
        {
            if (_dispatchStatus.Running.FirstOrDefault() is { } firstJob)
            {
                await SelectDispatchJobOutputAsync(firstJob.Id);
                return;
            }
            var firstExt = _dispatchStatus.Machines.Where(m => m.Online)
                .SelectMany(m => m.ExternalRuns.Select(ext => (m, ext)))
                .FirstOrDefault();
            if (firstExt.ext is not null)
            {
                await SelectDispatchExternalOutputAsync(
                    string.IsNullOrWhiteSpace(firstExt.ext.Machine) ? firstExt.m.EffectiveKey : firstExt.ext.Machine,
                    firstExt.ext.Pid,
                    firstExt.ext.DisplayTitle,
                    firstExt.ext.DisplayMachine);
                return;
            }
            if (_dispatchStatus.Done.FirstOrDefault() is { } doneJob)
            {
                await SelectDispatchJobOutputAsync(doneJob.Id, preferReport: true);
                return;
            }
        }

        DispatchOutputPane.Visibility = Visibility.Visible;
        UpdateDispatchDrawerPollState();
        await PollSelectedDispatchOutputAsync();
    }

    private void OnCloseDispatchDrawer(object sender, RoutedEventArgs e) => CloseDispatchDrawer();

    private void CloseDispatchDrawer()
    {
        if (DispatchOutputPane is null) return;
        DispatchOutputPane.Visibility = Visibility.Collapsed;
        DispatchOutConfirmBar.Visibility = Visibility.Collapsed;
        UpdateDispatchDrawerPollState();
    }

    private async void OnDispatchItemOpenOutput(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchQueueItemVm vm }) return;
        if (vm.IsExternal)
            await SelectDispatchExternalOutputAsync(vm.ExternalMachine, vm.ExternalPid, vm.Title, vm.MachineBadge);
        else if (!string.IsNullOrEmpty(vm.JobId))
            await SelectDispatchJobOutputAsync(vm.JobId!, preferReport: false);
    }

    private async void OnDispatchItemViewSummary(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DispatchQueueItemVm { JobId.Length: > 0 } vm }) return;
        await SelectDispatchJobOutputAsync(vm.JobId!, preferReport: true);
    }

    internal async Task SelectDispatchJobOutputAsync(string jobId, bool preferReport = false)
    {
        ResetDispatchOutputDrawer();
        _dispatchSelectedOutputKey = $"job:{jobId}";
        _dispatchSelectedJobId = jobId;
        _dispatchSelectedExtMachine = null;
        _dispatchSelectedExtPid = 0;
        _dispatchShowReportTab = preferReport;

        DispatchOutTitle.Text = $"Task #{jobId}";
        DispatchOutputPane.Visibility = Visibility.Visible;
        RenderDispatch(force: true);
        UpdateDispatchDrawerPollState();
        await PollSelectedDispatchOutputAsync();
    }

    internal async Task SelectDispatchExternalOutputAsync(string machine, int pid, string title, string machineLabel)
    {
        ResetDispatchOutputDrawer();
        _dispatchSelectedOutputKey = $"ext:{machine}:{pid}";
        _dispatchSelectedJobId = null;
        _dispatchSelectedExtMachine = machine;
        _dispatchSelectedExtPid = pid;
        _dispatchShowReportTab = false;

        DispatchOutTitle.Text = title;
        DispatchOutMachine.Text = machineLabel;
        DispatchOutputPane.Visibility = Visibility.Visible;
        RenderDispatch(force: true);
        UpdateDispatchDrawerPollState();
        await PollSelectedDispatchOutputAsync();
    }

    private void ResetDispatchOutputDrawer()
    {
        CancelDispatchOutputRequest();
        _dispatchNextStreamAttempt = default;
        _dispatchStreamUnsupported = false;
        _dispatchLastLogText = "";
        _dispatchLastReportText = "";
        _dispatchLastHasReport = false;
        _dispatchShowReportTab = false;
        DispatchOutText.Text = "";
        DispatchOutMachine.Text = "";
        DispatchOutElapsed.Text = "";
        SetDispatchOutputActivity("Loading task output…");
        DispatchOutStateText.Text = "Loading";
        DispatchOutStateText.Foreground = (Brush)FindResource("TextDim");
        DispatchOutStatePill.Background = (Brush)FindResource("SurfaceHi");
        DispatchOutTabBar.Visibility = Visibility.Collapsed;
        DispatchOutAskStopBtn.Visibility = Visibility.Collapsed;
        DispatchOutConfirmBar.Visibility = Visibility.Collapsed;
    }

    private async void OnDispatchOutRefresh(object sender, RoutedEventArgs e)
    {
        CancelDispatchOutputRequest();
        await PollSelectedDispatchOutputAsync();
    }

    private void OnDispatchOutTab(object sender, RoutedEventArgs e)
    {
        if (DispatchOutText is null) return;
        _dispatchShowReportTab = DispatchOutTabReport?.IsChecked == true && _dispatchLastHasReport;
        ApplySelectedOutputBuffer();
    }

    private void ApplySelectedOutputBuffer()
    {
        if (DispatchOutText is null) return;
        var text = _dispatchShowReportTab && !string.IsNullOrWhiteSpace(_dispatchLastReportText)
            ? _dispatchLastReportText
            : _dispatchLastLogText;
        DispatchOutText.Text = string.IsNullOrWhiteSpace(text)
            ? "Waiting for live output lines…"
            : text;
        if (!_dispatchShowReportTab)
            Dispatcher.BeginInvoke(DispatchOutScroll.ScrollToEnd, DispatcherPriority.Background);
        else
            DispatchOutScroll.ScrollToTop();
    }

    private void SetDispatchOutputActivity(string message)
    {
        if (DispatchOutActivityLine.Text == message) return;
        DispatchOutActivityLine.Text = message;
        UIElementAutomationPeer.CreatePeerForElement(DispatchOutActivityLine)?
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    internal async Task UpdateSelectedDispatchOutputAsync()
    {
        if (_dispatchOutputRequest is not null || DispatchOutputPane.Visibility != Visibility.Visible) return;
        if (_client is null || _pairing is null || _dispatchSelectedJobId is not { Length: > 0 } jobId
            || _dispatchStreamUnsupported || DateTimeOffset.UtcNow < _dispatchNextStreamAttempt)
        {
            await PollSelectedDispatchOutputAsync();
            return;
        }

        using var request = new CancellationTokenSource();
        _dispatchOutputRequest = request;
        TaskProgressStreamOutcome outcome;
        try
        {
            outcome = await _client.StreamDispatchJobOutputAsync(_pairing.Token, jobId, snapshot =>
                Dispatcher.InvokeAsync(() =>
                {
                    if (ReferenceEquals(_dispatchOutputRequest, request) && !request.IsCancellationRequested)
                        ApplyDispatchJobOutput(snapshot);
                }, DispatcherPriority.Background, request.Token).Task, request.Token);
        }
        finally
        {
            if (ReferenceEquals(_dispatchOutputRequest, request))
                _dispatchOutputRequest = null;
        }

        if (request.IsCancellationRequested) return;
        _dispatchStreamUnsupported = outcome == TaskProgressStreamOutcome.UnsupportedEndpoint;
        if (outcome == TaskProgressStreamOutcome.Disconnected)
            _dispatchNextStreamAttempt = DateTimeOffset.UtcNow.AddSeconds(15);
        if (outcome != TaskProgressStreamOutcome.Completed)
            await PollSelectedDispatchOutputAsync();
    }

    private void ApplyDispatchJobOutput(DispatchJobOutput outRes)
    {
        var res = Application.Current.Resources;
        var title = DispatchTextSanitizer.Clean(outRes.Title);
        if (!string.IsNullOrWhiteSpace(title)) DispatchOutTitle.Text = title;
        DispatchOutMachine.Text = DispatchTextSanitizer.FriendlyMachineLabel(outRes.Machine, outRes.MachineLabel);
        SetDispatchOutputActivity(!string.IsNullOrWhiteSpace(outRes.StatusText)
            ? outRes.StatusText
            : "Reading task output…");

        var st = (outRes.Status ?? "").ToLowerInvariant();
        var isRunning = st == "running" || string.Equals(outRes.State, "working", StringComparison.OrdinalIgnoreCase);
        DispatchOutStateText.Text = isRunning ? "Working" : st == "done" ? "Done" : string.IsNullOrWhiteSpace(st) ? "Ready" : char.ToUpperInvariant(st[0]) + st[1..];
        DispatchOutStateText.Foreground = (Brush)res[isRunning ? "Gold" : st == "done" ? "Sage" : "TextDim"];
        DispatchOutStatePill.Background = (Brush)res[isRunning ? "GoldDim" : "SurfaceHi"];
        if (!isRunning) DispatchOutElapsed.Text = "";

        _dispatchLastLogText = outRes.CleanOutputText;
        _dispatchLastReportText = outRes.CleanReportText;
        _dispatchLastHasReport = outRes.HasReport || !string.IsNullOrWhiteSpace(_dispatchLastReportText);

        DispatchOutTabBar.Visibility = _dispatchLastHasReport ? Visibility.Visible : Visibility.Collapsed;
        if (_dispatchShowReportTab && _dispatchLastHasReport)
            DispatchOutTabReport.IsChecked = true;
        else
        {
            _dispatchShowReportTab = false;
            DispatchOutTabLog.IsChecked = true;
        }

        if (string.IsNullOrWhiteSpace(_dispatchLastLogText) && _dispatchLastHasReport)
        {
            _dispatchShowReportTab = true;
            if (DispatchOutTabReport is not null) DispatchOutTabReport.IsChecked = true;
        }

        DispatchOutAskStopBtn.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
        if (!isRunning) DispatchOutConfirmBar.Visibility = Visibility.Collapsed;
        ApplySelectedOutputBuffer();
    }

    private async Task PollSelectedDispatchOutputAsync()
    {
        if (_client is null || _pairing is null || _dispatchOutputRequest is not null
            || DispatchOutputPane.Visibility != Visibility.Visible || string.IsNullOrEmpty(_dispatchSelectedOutputKey))
            return;

        using var request = new CancellationTokenSource();
        _dispatchOutputRequest = request;
        var res = Application.Current.Resources;
        try
        {
            if (!string.IsNullOrEmpty(_dispatchSelectedJobId))
            {
                var outRes = await _client.DispatchJobOutputAsync(_pairing.Token, _dispatchSelectedJobId!, request.Token);
                if (request.IsCancellationRequested) return;
                ApplyDispatchJobOutput(outRes);
            }
            else if (!string.IsNullOrEmpty(_dispatchSelectedExtMachine) && _dispatchSelectedExtPid > 0)
            {
                var extOut = await _client.DispatchExternalOutputAsync(_pairing.Token, _dispatchSelectedExtMachine!, _dispatchSelectedExtPid, request.Token);
                if (request.IsCancellationRequested) return;
                if (!string.IsNullOrWhiteSpace(extOut.Title))
                    DispatchOutTitle.Text = DispatchTextSanitizer.Clean(extOut.Title);
                DispatchOutMachine.Text = DispatchTextSanitizer.FriendlyMachineLabel(extOut.Machine, extOut.MachineLabel);
                SetDispatchOutputActivity(!string.IsNullOrWhiteSpace(extOut.StatusText)
                    ? extOut.StatusText
                    : "Streaming active session output");
                DispatchOutStateText.Text = extOut.StopRequested ? "Stopping" : "Active session";
                DispatchOutStateText.Foreground = (Brush)res[extOut.StopRequested ? "Warn" : "Gold"];
                DispatchOutStatePill.Background = (Brush)res["GoldDim"];
                DispatchOutElapsed.Text = DispatchTextSanitizer.FormatDuration(extOut.ElapsedSeconds);

                _dispatchLastLogText = extOut.CleanOutputText;
                _dispatchLastReportText = "";
                _dispatchLastHasReport = false;
                DispatchOutTabBar.Visibility = Visibility.Collapsed;
                DispatchOutAskStopBtn.Visibility = extOut.StopRequested ? Visibility.Collapsed : Visibility.Visible;
                ApplySelectedOutputBuffer();
            }
        }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested)
                SetDispatchOutputActivity(DispatchTextSanitizer.FriendlyProblem(ex, "read live output"));
        }
        finally
        {
            if (ReferenceEquals(_dispatchOutputRequest, request))
                _dispatchOutputRequest = null;
        }
    }

    private void OnDispatchOutExpand(object sender, RoutedEventArgs e)
    {
        var body = _dispatchShowReportTab && !string.IsNullOrWhiteSpace(_dispatchLastReportText)
            ? _dispatchLastReportText
            : _dispatchLastLogText;
        ShowViewer(
            DispatchOutTitle.Text,
            $"{DispatchOutMachine.Text} · {DispatchOutActivityLine.Text}",
            string.IsNullOrWhiteSpace(body) ? "(no output recorded yet)" : body);
    }

    private void OnDispatchOutAskStop(object sender, RoutedEventArgs e)
    {
        DispatchOutConfirmBar.Visibility = Visibility.Visible;
    }

    private void OnDispatchOutCancelStop(object sender, RoutedEventArgs e)
    {
        DispatchOutConfirmBar.Visibility = Visibility.Collapsed;
    }

    private async void OnDispatchOutConfirmStop(object sender, RoutedEventArgs e)
    {
        if (_client is null || _pairing is null) return;
        DispatchOutConfirmBar.Visibility = Visibility.Collapsed;
        try
        {
            if (!string.IsNullOrEmpty(_dispatchSelectedJobId))
            {
                var res = await _client.DispatchJobActionAsync(_pairing.Token, _dispatchSelectedJobId!, "stop");
                ShowToast(!string.IsNullOrWhiteSpace(res.StatusText) ? res.StatusText : "Asked task to stop cleanly.");
            }
            else if (!string.IsNullOrEmpty(_dispatchSelectedExtMachine) && _dispatchSelectedExtPid > 0)
            {
                var res = await _client.StopDispatchExternalAsync(_pairing.Token, _dispatchSelectedExtMachine!, _dispatchSelectedExtPid);
                ShowToast(!string.IsNullOrWhiteSpace(res.StatusText) ? res.StatusText : "Asked session to stop cleanly.");
            }
            await RefreshDispatchAsync(quiet: true);
            await PollSelectedDispatchOutputAsync();
        }
        catch (Exception ex)
        {
            ShowFriendlyDispatchInlineNotice(ex, "stop that session");
        }
    }
}
