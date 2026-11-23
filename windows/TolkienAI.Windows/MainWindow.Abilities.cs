using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Item 13 (UI half): Basic abilities one click away + first-run creation card.
// Settled decision (§4): all basic abilities start OFF by default; the creation card presents them as
// one-click toggles and explains where to change them anytime in settings.
public partial class MainWindow
{
    private List<AbilityRow> _newBotAbilities = new();
    private List<AbilityRow> _firstRunAbilities = new();

    private void ResetNewBotAbilities()
    {
        var knownIds = _crew?.Chief?.Abilities.Keys;
        _newBotAbilities = BasicAbilityCatalog.For(knownIds)
            .Select(a => new AbilityRow { Id = a.Id, Title = a.Title, Description = a.Description, On = false })
            .ToList();
        if (NewBotAbilitiesList is not null) NewBotAbilitiesList.ItemsSource = _newBotAbilities;
    }

    private List<string> SelectedNewBotAbilityIds() =>
        _newBotAbilities.Where(a => a.On).Select(a => a.Id).ToList();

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
        _firstRunAbilities = BasicAbilityCatalog.For(abilityKeys)
            .Select(a => new AbilityRow
            {
                Id = a.Id,
                Title = a.Title,
                Description = a.Description,
                On = bot.Abilities.TryGetValue(a.Id, out var enabled) ? enabled : bot.Tools.Contains(a.Id),
            })
            .ToList();
        FirstRunAbilitiesList.ItemsSource = _firstRunAbilities;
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
        var items = BasicAbilityCatalog.For(abilityKeys)
            .Select(a => new AbilityRow
            {
                Id = a.Id,
                Title = a.Title,
                Description = a.Description,
                On = bot.Abilities.TryGetValue(a.Id, out var enabled) ? enabled : bot.Tools.Contains(a.Id),
            })
            .ToList();
        PanelQuickAbilities.ItemsSource = items;
    }
}