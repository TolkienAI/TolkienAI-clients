using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Item 0 (parity build): Reasoning levels — per-bot default (in Bot Settings -> LLM (brain))
// and per-chat override + Fast mode toggle (in the chat header on Chief, Private, and Bot threads).
// Every level explains in plain words what it is, when to use it, and when NOT to use it.
public partial class MainWindow
{
    private readonly Dictionary<string, (string Level, bool FastMode)> _botReasoningCache = new(StringComparer.OrdinalIgnoreCase);

    private string ResolveBotReasoning(string botId, BotDetail? detail = null)
    {
        if (detail?.Model is { HasReasoningFromService: true } ms && !string.IsNullOrWhiteSpace(ms.ReasoningLevel ?? ms.ReasoningEffortAlias ?? ms.EffortAlias))
            return ms.EffectiveReasoningLevel;
        if (detail?.Bot is { } b && !string.IsNullOrWhiteSpace(b.ReasoningLevel ?? b.ReasoningEffortAlias))
            return b.EffectiveReasoningLevel;
        if (_crew?.Bot(botId) is { } crewBot && !string.IsNullOrWhiteSpace(crewBot.ReasoningLevel ?? crewBot.ReasoningEffortAlias))
            return crewBot.EffectiveReasoningLevel;
        if (_botReasoningCache.TryGetValue(botId, out var cached))
            return ReasoningLevels.NormalizeOrDefault(cached.Level);
        if (_prefs.BotReasoningDefaults.TryGetValue(botId, out var saved))
            return ReasoningLevels.NormalizeOrDefault(saved);
        return ReasoningLevels.DefaultId;
    }

    private bool ResolveBotFastMode(string botId, BotDetail? detail = null)
    {
        if (detail?.Model?.FastMode is { } fm) return fm;
        if (detail?.Bot?.FastMode is { } bfm) return bfm;
        if (_crew?.Bot(botId)?.FastMode is { } cfm) return cfm;
        if (_botReasoningCache.TryGetValue(botId, out var cached)) return cached.FastMode;
        if (_prefs.BotFastModeDefaults.TryGetValue(botId, out var saved)) return saved;
        return false;
    }

    private void CacheBotReasoning(BotDetail detail)
    {
        var botId = detail.Bot.Id;
        if (string.IsNullOrEmpty(botId)) return;
        if (detail.Model?.HasReasoningFromService == true)
        {
            _botReasoningCache[botId] = (detail.Model.EffectiveReasoningLevel, detail.Model.FastMode ?? false);
        }
    }

    private void RestoreReasoningPrefs()
    {
        if (_crew is null) return;
        if (_prefs.ChatReasoningOverrides.TryGetValue("chief", out var chiefOver))
            _crew.ChiefReasoningOverride = ReasoningLevels.Normalize(chiefOver);
        if (_prefs.ChatFastModeOverrides.TryGetValue("chief", out var chiefFast))
            _crew.ChiefFastModeOverride = chiefFast;
        foreach (var kv in _prefs.ChatReasoningOverrides)
            if (kv.Key != "chief") _crew.ThreadReasoningOverrides[kv.Key] = ReasoningLevels.Normalize(kv.Value);
        foreach (var kv in _prefs.ChatFastModeOverrides)
            if (kv.Key != "chief") _crew.ThreadFastModeOverrides[kv.Key] = kv.Value;
    }

    // ---- Bot Settings: per-bot default reasoning level + Fast mode ----

    private void FillReasoningSection(BotDetail detail)
    {
        if (PanelReasoningLevels is null || PanelFastMode is null) return;
        CacheBotReasoning(detail);
        var currentLevel = ResolveBotReasoning(detail.Bot.Id, detail);
        var currentFast = ResolveBotFastMode(detail.Bot.Id, detail);
        PanelReasoningLevels.ItemsSource = ReasoningLevels.All.Select(l => new ReasoningChoiceRow
        {
            Id = l.Id,
            Title = l.Title,
            WhatItIs = l.WhatItIs,
            WhenToUse = "Use for: " + l.WhenToUse,
            WhenNotToUse = "Not for: " + l.WhenNotToUse,
            On = l.Id == currentLevel,
            Enabled = true,
        }).ToList();
        PanelFastMode.IsChecked = currentFast;
        PanelFastMode.IsEnabled = true;
        if (PanelFastModeNote is not null)
            PanelFastModeNote.Text = ReasoningLevels.FastModeDescription;
        // Always show SaveModel when reasoning/fast mode can be saved (even for the chief).
        if (PanelModelSave is not null) PanelModelSave.Visibility = Visibility.Visible;
    }

    private string PickedReasoningLevel =>
        (PanelReasoningLevels?.ItemsSource as IEnumerable<ReasoningChoiceRow>)?.FirstOrDefault(r => r.On)?.Id
        ?? ReasoningLevels.DefaultId;

    private bool PickedFastMode => PanelFastMode?.IsChecked == true;

    private bool HasReasoningChanged(BotDetail detail)
    {
        if (PanelReasoningLevels?.ItemsSource is null) return false;
        var savedLevel = ResolveBotReasoning(detail.Bot.Id, detail);
        var savedFast = ResolveBotFastMode(detail.Bot.Id, detail);
        return PickedReasoningLevel != savedLevel || PickedFastMode != savedFast;
    }

    private void OnReasoningLevelPicked(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        UpdateModelSave();
        if (SaveModel.IsEnabled) SavedModel.Visibility = Visibility.Collapsed;
    }

    private void OnPanelFastModeChanged(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        UpdateModelSave();
        if (SaveModel.IsEnabled) SavedModel.Visibility = Visibility.Collapsed;
    }

    private async Task SaveBotReasoningAsync(BotDetail detail, string level, bool fastMode)
    {
        var botId = detail.Bot.Id;
        var norm = ReasoningLevels.NormalizeOrDefault(level);
        _botReasoningCache[botId] = (norm, fastMode);
        _prefs.BotReasoningDefaults[botId] = norm;
        _prefs.BotFastModeDefaults[botId] = fastMode;
        _prefs.Save();

        if (_client is null) return;
        if (detail.HasSettings)
        {
            try
            {
                await _client.SaveSettingsAsync(Token, botId, new SettingsChange
                {
                    ReasoningLevel = norm,
                    FastMode = fastMode,
                });
            }
            catch (ApiException ex) when (ex.HttpCode is 404 or 405 or 501)
            {
                // Older service without PUT /api/v1/bots/{id}: local fallback already saved above.
            }
        }
        UpdateReasoningChip();
    }

    // ---- Chat Header: per-chat override + Fast mode ----

    private (string ScopeKey, string BotId, BotDetail? Detail, string? ChatOverride, bool? ChatFastOverride, string? SessionId) ActiveReasoningContext()
    {
        if (_view == View.Thread && _crew?.OpenBot is { } open)
        {
            var tid = _crew.OpenThreadId ?? CrewSession.NewThread;
            _crew.ThreadReasoningOverrides.TryGetValue(tid, out var over);
            _crew.ThreadFastModeOverrides.TryGetValue(tid, out var fastOver);
            var sessionId = tid == CrewSession.NewThread ? null : tid;
            return (tid, open.Bot.Id, open, over, fastOver, sessionId);
        }
        var chiefId = _crew?.Chief?.Id ?? "chief";
        return ("chief", chiefId, _chiefDetail, _crew?.ChiefReasoningOverride, _crew?.ChiefFastModeOverride, _crew?.ChiefSession);
    }

    private void UpdateReasoningChip()
    {
        if (ReasoningChip is null || ReasoningChipBox is null || _crew is null) return;
        var show = (_view is View.Chief or View.Private or View.Thread) && DetailPanel.Visibility != Visibility.Visible;
        ReasoningChipBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        var (_, botId, detail, chatOver, chatFastOver, _) = ActiveReasoningContext();
        var botDef = ResolveBotReasoning(botId, detail);
        var effectiveFast = chatFastOver ?? ResolveBotFastMode(botId, detail);
        ReasoningChip.Text = ReasoningLevels.FormatChip(chatOver, botDef, effectiveFast);
    }

    private void OnReasoningButton(object sender, RoutedEventArgs e)
    {
        if (_crew is null || ReasoningMenu is null) return;
        var (_, botId, detail, chatOver, chatFastOver, _) = ActiveReasoningContext();
        var botDef = ResolveBotReasoning(botId, detail);
        var botDefInfo = ReasoningLevels.Info(botDef);
        var botFast = ResolveBotFastMode(botId, detail);
        var effectiveFast = chatFastOver ?? botFast;
        var (effectiveLevel, isOverride) = ReasoningLevels.Effective(chatOver, botDef);

        if (ReasoningMenuDefaultHint is not null)
            ReasoningMenuDefaultHint.Text = $"Bot default: {botDefInfo.Title}. Pick a level below to override for this chat only.";
        if (ReasoningInheritLabel is not null)
            ReasoningInheritLabel.Text = $"Use bot default ({botDefInfo.ShortLabel})";
        if (ReasoningInheritCheck is not null)
            ReasoningInheritCheck.Visibility = isOverride ? Visibility.Collapsed : Visibility.Visible;

        ReasoningOptions.ItemsSource = ReasoningLevels.All.Select(l => new ReasoningChoiceRow
        {
            Id = l.Id,
            Title = l.Title,
            WhatItIs = l.WhatItIs,
            WhenToUse = "Use for: " + l.WhenToUse,
            WhenNotToUse = "Not for: " + l.WhenNotToUse,
            On = isOverride && l.Id == effectiveLevel,
            Enabled = true,
        }).ToList();

        _filling = true;
        try
        {
            if (ChatFastModeToggle is not null) ChatFastModeToggle.IsChecked = effectiveFast;
        }
        finally { _filling = false; }

        if (ReasoningOverrideNote is not null)
            ReasoningOverrideNote.Text = isOverride
                ? $"Chat override active ({ReasoningLevels.Info(effectiveLevel).ShortLabel}) — bot default stays {botDefInfo.ShortLabel}."
                : $"Following this bot's default ({botDefInfo.ShortLabel}).";

        ReasoningMenu.IsOpen = true;
    }

    private async void OnReasoningInherit(object sender, RoutedEventArgs e)
    {
        if (_crew is null) return;
        ReasoningMenu.IsOpen = false;
        await ApplyChatReasoningAsync(null, keepFast: true);
    }

    private async void OnReasoningOption(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ReasoningChoiceRow row } || _crew is null) return;
        ReasoningMenu.IsOpen = false;
        await ApplyChatReasoningAsync(row.Id, keepFast: true);
    }

    private async void OnChatFastModeToggled(object sender, RoutedEventArgs e)
    {
        if (_filling || _crew is null) return;
        var isOn = ChatFastModeToggle?.IsChecked == true;
        await ApplyChatReasoningAsync(null, keepFast: false, fastOverride: isOn);
    }

    private async Task ApplyChatReasoningAsync(string? levelOverride, bool keepFast, bool? fastOverride = null)
    {
        if (_crew is null) return;
        var (scopeKey, _, _, curLevel, curFast, sessionId) = ActiveReasoningContext();
        var nextLevel = keepFast ? ReasoningLevels.Normalize(levelOverride) : curLevel;
        var nextFast = keepFast ? curFast : fastOverride;

        if (scopeKey == "chief")
        {
            _crew.ChiefReasoningOverride = nextLevel;
            _crew.ChiefFastModeOverride = nextFast;
        }
        else
        {
            _crew.ThreadReasoningOverrides[scopeKey] = nextLevel;
            _crew.ThreadFastModeOverrides[scopeKey] = nextFast;
        }

        if (nextLevel is null) _prefs.ChatReasoningOverrides.Remove(scopeKey);
        else _prefs.ChatReasoningOverrides[scopeKey] = nextLevel;
        if (nextFast is null) _prefs.ChatFastModeOverrides.Remove(scopeKey);
        else _prefs.ChatFastModeOverrides[scopeKey] = nextFast;
        _prefs.Save();

        UpdateReasoningChip();
        if (_client is not null && !string.IsNullOrEmpty(Token) && !string.IsNullOrEmpty(sessionId))
        {
            try { await _client.SetSessionReasoningAsync(Token, sessionId, nextLevel, nextFast); }
            catch (ApiException) { /* per-request override still sent on POST /api/v1/chat */ }
        }
    }
}
