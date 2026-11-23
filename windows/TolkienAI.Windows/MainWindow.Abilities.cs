using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Item 13 (fix pass) + #53 (next pass): Interactive tool defaults & walkthrough-gated creation-card defaults.
// Settled decision (§4): all basic & interactive abilities start OFF by default; the creation card presents
// one-click toggles (including network tools) and gates the one-click interactive preset on walkthrough completion.
public partial class MainWindow
{
    private List<AbilityRow> _newBotAbilities = new();
    private List<AbilityRow> _firstRunAbilities = new();

    private void ResetNewBotAbilities()
    {
        var knownIds = _crew?.Chief?.Abilities.Keys;
        _newBotAbilities = BasicAbilityCatalog.InteractiveCreationCatalog(knownIds)
            .Select(a => new AbilityRow
            {
                Id = a.Id,
                Title = a.Title,
                Description = a.Description,
                Category = a.Category,
                NeedsApproval = a.NeedsApproval,
                On = false, // Always OFF by default (§4 settled decision)
            })
            .ToList();
        if (NewBotAbilitiesList is not null) NewBotAbilitiesList.ItemsSource = _newBotAbilities;
        RenderCreationWalkthroughGates();
    }

    private List<string> SelectedNewBotAbilityIds() =>
        _newBotAbilities.Where(a => a.On).Select(a => a.Id).ToList();

    private void RenderCreationWalkthroughGates()
    {
        var unlocked = WalkthroughToolsUnlocked;
        if (NewBotWalkthroughBadge is not null)
        {
            NewBotWalkthroughBadge.Text = unlocked ? "✓ Tour complete · Interactive defaults ready" : "▲ Chat-only until Getting Started tour finishes";
            NewBotWalkthroughBadge.Foreground = (Brush)FindResource(unlocked ? "Good" : "Gold");
        }
        if (NewBotWalkthroughNote is not null)
        {
            NewBotWalkthroughNote.Text = unlocked
                ? "All abilities start OFF. Apply interactive defaults (web, files, network tools, commands) in one click, or pick individually below."
                : "All abilities start OFF. Finish the Getting Started tour to unlock the one-click interactive & network preset, or toggle individual tools below.";
        }
        if (NewBotApplyDefaultsButton is not null)
            NewBotApplyDefaultsButton.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;
        if (NewBotRunTourButton is not null)
            NewBotRunTourButton.Visibility = unlocked ? Visibility.Collapsed : Visibility.Visible;

        if (FirstRunWalkthroughBadge is not null)
        {
            FirstRunWalkthroughBadge.Text = unlocked ? "✓ Tour complete · Interactive preset ready" : "▲ Run Getting Started tour for interactive preset";
            FirstRunWalkthroughBadge.Foreground = (Brush)FindResource(unlocked ? "Good" : "Gold");
        }
        if (FirstRunApplyDefaultsButton is not null)
            FirstRunApplyDefaultsButton.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;
        if (FirstRunRunTourButton is not null)
            FirstRunRunTourButton.Visibility = unlocked ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnApplyNewBotInteractiveDefaults(object sender, RoutedEventArgs e)
    {
        var preset = new HashSet<string>(
            BasicAbilityCatalog.WalkthroughDefaultToolIds(_walkthroughState),
            StringComparer.OrdinalIgnoreCase);
        if (preset.Count == 0) preset = new HashSet<string>(BasicAbilityCatalog.RecommendedInteractiveIds, StringComparer.OrdinalIgnoreCase);
        foreach (var row in _newBotAbilities) row.On = preset.Contains(row.Id);
        ShowToast("Interactive & network defaults selected (review or toggle any item before creating).");
    }

    private void OnResetNewBotAbilitiesOff(object sender, RoutedEventArgs e)
    {
        foreach (var row in _newBotAbilities) row.On = false;
    }

    private void OnOpenWalkthroughFromCreation(object sender, RoutedEventArgs e)
    {
        BeginWalkthrough();
    }

    private async void OnApplyFirstRunInteractiveDefaults(object sender, RoutedEventArgs e)
    {
        if (_crew?.OpenBot?.Bot is not { } bot || _working) return;
        var preset = BasicAbilityCatalog.WalkthroughDefaultToolIds(_walkthroughState);
        if (preset.Count == 0) preset = BasicAbilityCatalog.RecommendedInteractiveIds;
        _working = true;
        ClearError();
        try
        {
            var next = new HashSet<string>(bot.Tools, StringComparer.OrdinalIgnoreCase);
            foreach (var id in preset) next.Add(id);
            await _crew.EditBotAsync(bot.Id, new BotFields(Tools: next.OrderBy(t => t).ToList()));
            await _crew.RefreshTeamAsync();
            if (_crew.OpenBot?.Bot.Id == bot.Id) await _crew.OpenBotAsync(bot.Id);
            if (DetailPanel.Visibility == Visibility.Visible && _panelBotId == bot.Id) RenderPanel(refill: true);
            RenderChat();
            ShowToast($"Applied interactive & network defaults to {bot.Name}.");
        }
        catch (Exception ex) { ShowError(ex); }
        finally { _working = false; }
    }

    private void RenderFirstRunCard(Bot? bot)
    {
        if (FirstRunCard is null || FirstRunAbilitiesList is null) return;
        if (bot is null || bot.IsChief || !bot.FirstRun || _prefs.DismissedFirstRun.Contains(bot.Id))
        {
            FirstRunCard.Visibility = Visibility.Collapsed;
            return;
        }
        FirstRunTitle.Text = $"Set up {bot.Name} before its first run";
        var abilityKeys = bot.Abilities.Count > 0 ? bot.Abilities.Keys : _crew?.Chief?.Abilities.Keys;
        _firstRunAbilities = BasicAbilityCatalog.InteractiveCreationCatalog(abilityKeys)
            .Select(a => new AbilityRow
            {
                Id = a.Id,
                Title = a.Title,
                Description = a.Description,
                Category = a.Category,
                NeedsApproval = a.NeedsApproval,
                On = bot.Abilities.TryGetValue(a.Id, out var enabled) ? enabled : bot.Tools.Contains(a.Id),
            })
            .ToList();
        FirstRunAbilitiesList.ItemsSource = _firstRunAbilities;
        RenderCreationWalkthroughGates();
        FirstRunCard.Visibility = Visibility.Visible;
    }

    private async void OnFirstRunAbilityToggled(object sender, RoutedEventArgs e)
    {
        if (_crew?.OpenBot?.Bot is not { } bot || sender is not FrameworkElement { DataContext: AbilityRow row } || _working) return;
        await ToggleBasicAbilityAsync(bot, row.Id, row.On);
    }

    private async void OnPanelQuickAbilityToggled(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || sender is not FrameworkElement { DataContext: AbilityRow row } || _working) return;
        await ToggleBasicAbilityAsync(bot, row.Id, row.On);
    }

    private async Task ToggleBasicAbilityAsync(Bot bot, string abilityId, bool enable)
    {
        if (_crew is null) return;
        _working = true;
        ClearError();
        try
        {
            var next = new HashSet<string>(bot.Tools, StringComparer.OrdinalIgnoreCase);
            if (enable) next.Add(abilityId);
            else next.Remove(abilityId);
            await _crew.EditBotAsync(bot.Id, new BotFields(Tools: next.OrderBy(t => t).ToList()));
            await _crew.RefreshTeamAsync();
            if (_crew.OpenBot?.Bot.Id == bot.Id) await _crew.OpenBotAsync(bot.Id);
            if (DetailPanel.Visibility == Visibility.Visible && _panelBotId == bot.Id) RenderPanel(refill: true);
            RenderChat();
            ShowToast(enable ? $"Switched {abilityId.Replace('_', ' ')} ON for {bot.Name}." : $"Switched {abilityId.Replace('_', ' ')} OFF for {bot.Name}.");
        }
        catch (Exception ex) { ShowError(ex); }
        finally { _working = false; }
    }

    private void OnDismissFirstRun(object sender, RoutedEventArgs e)
    {
        if (_crew?.OpenBot?.Bot is { } bot && !_prefs.DismissedFirstRun.Contains(bot.Id))
        {
            _prefs.DismissedFirstRun.Add(bot.Id);
            _prefs.Save();
        }
        if (FirstRunCard is not null) FirstRunCard.Visibility = Visibility.Collapsed;
    }

    private async void OnFirstRunOpenSettings(object sender, RoutedEventArgs e)
    {
        if (_crew?.OpenBot?.Bot is { } bot) await OpenCustomizationAsync(bot.Id);
    }

    private void FillQuickAbilities(BotDetail detail)
    {
        if (PanelQuickAbilities is null) return;
        var bot = detail.Bot;
        var abilityKeys = bot.Abilities.Count > 0 ? bot.Abilities.Keys : _crew?.Chief?.Abilities.Keys;
        var items = BasicAbilityCatalog.InteractiveCreationCatalog(abilityKeys)
            .Select(a => new AbilityRow
            {
                Id = a.Id,
                Title = a.Title,
                Description = a.Description,
                Category = a.Category,
                NeedsApproval = a.NeedsApproval,
                On = bot.Abilities.TryGetValue(a.Id, out var enabled) ? enabled : bot.Tools.Contains(a.Id),
            })
            .ToList();
        PanelQuickAbilities.ItemsSource = items;
    }
}
