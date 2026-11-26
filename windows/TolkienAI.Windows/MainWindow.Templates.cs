using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// The Templates page: ready-made bots and team templates. Explore, Import (a folder or GitHub), Share.
// Everything it shows comes from the service (GET /api/v1/templates …); against a service that has no templates
// yet it says so, and shows nothing rather than something made up. The wire shapes are
// docs/TEMPLATES-API-ASSUMED.md, confirmed against the service's §10.11 (2026-11-17). This WPF page itself is not built yet.
public partial class MainWindow
{
    private enum TemplateTab { Explore, Import, Share }

    private List<TemplateCard>? _templates;
    private string? _templatesProblem;           // why the list is not there (an older service, or the service's own words)
    private TemplateTab _templateTab = TemplateTab.Explore;
    private string _templateCategory = TemplateRules.All;
    private TemplateCard? _confirming;

    private async void OnRefreshTemplates(object sender, RoutedEventArgs e) => await RefreshTemplatesAsync();

    private async Task RefreshTemplatesAsync()
    {
        if (_client is null || _pairing is null) return;
        ClearError();
        ImportLimits.Text = $"Up to {TemplateRules.MaxFiles} files, {TemplateRules.MaxFileBytes / 1024} KB each. Imported templates show up under Explore, marked “imported”, and are only loaded when you choose.";
        try
        {
            _templates = await _client.TemplatesAsync(Token);
            _templatesProblem = null;
        }
        catch (ApiException ex) when (ex.IsMissingEndpoint())
        {
            _templates = null;
            _templatesProblem = "Templates are not on your TolkienAI service yet — it has no GET /api/v1/templates. Nothing is shown rather than something made up. It fills in once the service is updated to the version with templates.";
        }
        catch (ApiException ex)
        {
            _templates = null;
            _templatesProblem = ex.Message;
        }
        RenderTemplates();
    }

    private void RenderTemplates()
    {
        if (TemplatesView is null) return;
        TabExplore.IsChecked = _templateTab == TemplateTab.Explore;
        TabImport.IsChecked = _templateTab == TemplateTab.Import;
        TabShare.IsChecked = _templateTab == TemplateTab.Share;
        ExplorePane.Visibility = _templateTab == TemplateTab.Explore ? Visibility.Visible : Visibility.Collapsed;
        ImportPane.Visibility = _templateTab == TemplateTab.Import ? Visibility.Visible : Visibility.Collapsed;
        SharePane.Visibility = _templateTab == TemplateTab.Share ? Visibility.Visible : Visibility.Collapsed;
        TemplateConfirm.Visibility = _confirming is null ? Visibility.Collapsed : Visibility.Visible;

        if (_templateTab == TemplateTab.Share) RenderShare();
        if (_templateTab != TemplateTab.Explore) return;

        var all = _templates ?? new List<TemplateCard>();
        TemplatesEmpty.Text = _templatesProblem ?? "";
        TemplatesEmpty.Visibility = _templatesProblem is null ? Visibility.Collapsed : Visibility.Visible;

        // The category chips: what the list holds, the standard ones first.
        var cats = TemplateRules.Categories(all);
        if (!cats.Contains(_templateCategory)) _templateCategory = TemplateRules.All;
        TemplateCats.Children.Clear();
        foreach (var c in cats)
        {
            var chip = new System.Windows.Controls.Primitives.ToggleButton
            {
                Content = c, Style = (Style)FindResource("TabPill"), Margin = new Thickness(0, 0, 6, 6), Tag = c,
                IsChecked = c == _templateCategory,
            };
            System.Windows.Automation.AutomationProperties.SetName(chip, "Category " + c);
            chip.Click += OnTemplateCategory;
            TemplateCats.Children.Add(chip);
        }
        TemplateCats.Visibility = _templatesProblem is null ? Visibility.Visible : Visibility.Collapsed;

        var query = TemplateSearch.Text;
        var bots = TemplateRules.Filter(all, team: false, _templateCategory, query);
        var teams = TemplateRules.Filter(all, team: true, _templateCategory, query);
        BotTemplates.ItemsSource = bots.Select(c => new TemplateRow(c)).ToList();
        TeamTemplates.ItemsSource = teams.Select(c => new TemplateRow(c)).ToList();
        var have = _templatesProblem is null;
        BotTemplatesEmpty.Text = !have ? "" : all.Any(c => c.IsBot) ? "No bot matches." : "No ready-made bots on the service yet.";
        TeamTemplatesEmpty.Text = !have ? "" : all.Any(c => c.IsTeam) ? "No team matches." : "No team templates on the service yet.";
        BotTemplatesEmpty.Visibility = have && bots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TeamTemplatesEmpty.Visibility = have && teams.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnTemplateTab(object sender, RoutedEventArgs e)
    {
        var previous = _templateTab;
        _templateTab = sender == TabImport ? TemplateTab.Import : sender == TabShare ? TemplateTab.Share : TemplateTab.Explore;
        Note(TemplatesNote, "");
        RenderTemplates();
        if (previous == _templateTab) return;

        AnimateViewIn(_templateTab switch
        {
            TemplateTab.Import => ImportPane,
            TemplateTab.Share => SharePane,
            _ => ExplorePane,
        }, _templateTab > previous ? 5 : -5);
    }

    private void OnTemplateCategory(object sender, RoutedEventArgs e)
    {
        _templateCategory = (string)((FrameworkElement)sender).Tag;
        RenderTemplates();
    }

    private void OnTemplateSearch(object sender, TextChangedEventArgs e) => RenderTemplates();

    // ----- From the "+ New" dialog's own picker: a starting point, not a load -----
    // This never calls LoadTemplateAsync — that's the Explore tab's own job and skips local review.
    // Here a template only pre-fills NewBotForm's fields; OnCreateBot (MainWindow.Team.cs) still
    // makes the bot, the ordinary way, only once the owner reviews and confirms.

    private async void OnNewTemplateChoice(object sender, RoutedEventArgs e)
    {
        ShowNew("New bot — from a template", NewFromTemplateForm);
        NewFromTemplateList.ItemsSource = null;
        NewFromTemplateEmpty.Text = "Loading…";
        NewFromTemplateEmpty.Visibility = Visibility.Visible;
        await RefreshTemplatesAsync();
        RenderNewFromTemplateList();
    }

    private void RenderNewFromTemplateList()
    {
        if (NewFromTemplateList is null) return;
        if (_templatesProblem is { } problem)
        {
            NewFromTemplateList.ItemsSource = null;
            NewFromTemplateEmpty.Text = problem;
            NewFromTemplateEmpty.Visibility = Visibility.Visible;
            return;
        }
        var bots = (_templates ?? new List<TemplateCard>()).Where(c => c.IsBot).ToList();
        NewFromTemplateList.ItemsSource = bots.Select(c => new TemplateRow(c)).ToList();
        NewFromTemplateEmpty.Text = "No ready-made bots on the service yet.";
        NewFromTemplateEmpty.Visibility = bots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Pre-fills the ordinary new-bot form — name, role, personality, avatar — then hands back to it for review.
    /// Connectors are named in a note, not auto-granted: a template's connector list and a bot's actual tool grants
    /// are different vocabularies, and guessing the mapping could silently request the wrong permissions.</summary>
    private async void OnPickTemplate(object sender, RoutedEventArgs e)
    {
        if (_client is null || _crew is null || ((FrameworkElement)sender).Tag is not TemplateRow row) return;
        var c = row.Card;
        try { c = c.With(await _client.TemplateAsync(Token, c.Id)); }
        catch (ApiException) { /* the list card alone still pre-fills fairly */ }

        OpenNewBot("");
        var existingNames = _crew.Bots.Select(b => b.Name).ToList();
        var suggestedName = BotNameSuggester.NextAvailable(c.Name, existingNames);
        NewBotName.Text = suggestedName;
        NewBotRole.Text = c.Blurb;
        var extraNotes = string.Join(Environment.NewLine + Environment.NewLine, new[] { c.Description }.Concat(c.Notes).Where(s => s.Length > 0));
        NewBotSoul.Text = extraNotes.Length > 0
            ? DefaultSoul.Text + Environment.NewLine + Environment.NewLine + $"--- Template specialization ({c.Name}) ---" + Environment.NewLine + extraNotes
            : DefaultSoul.Text;
        NewBotGlyph.Text = c.Avatar?.Glyph ?? "";
        var renamedNote = !string.Equals(suggestedName, c.Name, StringComparison.OrdinalIgnoreCase)
            ? $" A bot named “{c.Name}” is already on your team, so we suggested “{suggestedName}” (you can edit it)."
            : "";
        NewFromTemplateNote.Text = $"Starting from the “{c.Name}” template — change anything before you create it." + renamedNote
            + (c.Connectors.Count > 0 ? $" It's built to work with {string.Join(", ", c.Connectors)} — switch on matching tools in its panel afterward." : "");
        NewFromTemplateNote.Visibility = Visibility.Visible;
        RenderNewBot();
        ShowNew("New bot — from " + c.Name, NewBotForm);
        NewBotName.Focus();
    }

    // ----- Add / Load: read it in full, show what it will make, and only then make it -----

    private async void OnTemplateAction(object sender, RoutedEventArgs e)
    {
        if (_client is null || ((FrameworkElement)sender).Tag is not TemplateRow row || _working) return;
        Note(TemplatesNote, "");
        _confirming = row.Card;                  // the card is enough to show; the full read adds the members
        ShowConfirm(row.Card);
        try { _confirming = row.Card.With(await _client.TemplateAsync(Token, row.Card.Id)); ShowConfirm(_confirming); }
        catch (ApiException) { /* the card alone is still a fair confirm */ }
    }

    private void ShowConfirm(TemplateCard c, bool forceDuplicate = false)
    {
        var existingNames = _crew?.Bots.Select(b => b.Name).ToList() ?? new List<string>();
        var isDuplicate = !c.IsTeam && (forceDuplicate || BotNameSuggester.Exists(c.Name, existingNames));
        ConfirmTitle.Text = isDuplicate
            ? $"{c.Name} is already on your team"
            : c.IsTeam ? $"Load {c.Name}?" : $"Add {c.Name}?";
        var lines = new List<string>();
        if (c.IsTeam)
        {
            lines.Add($"This adds {(c.BotCount == 1 ? "1 bot" : c.BotCount + " bots")} and {(c.PlaybookCount == 1 ? "1 playbook" : c.PlaybookCount + " playbooks")} to your team.");
            lines.AddRange(c.Members.Select(m => "• " + m.Name + (m.Blurb.Length > 0 ? " — " + m.Blurb : "")));
            lines.AddRange(c.PlaybookList.Select(p => "Playbook: " + p.Title));
        }
        else if (isDuplicate)
        {
            lines.Add($"You already have a bot named {c.Name}. You can add another copy under a fresh name below, or jump straight to your existing {c.Name}.");
        }
        else lines.Add($"This adds one bot to your team: {c.Name}{(c.Blurb.Length > 0 ? ", " + c.Blurb : "")}.");
        if (c.Connectors.Count > 0) lines.Add("Works with " + string.Join(", ", c.Connectors) + ".");
        lines.AddRange(c.Notes);
        ConfirmBody.Text = string.Join(Environment.NewLine, lines);

        if (ConfirmDuplicateBox is not null && ConfirmRenameBox is not null)
        {
            ConfirmDuplicateBox.Visibility = isDuplicate ? Visibility.Visible : Visibility.Collapsed;
            if (isDuplicate)
            {
                var suggested = BotNameSuggester.NextAvailable(c.Name, existingNames);
                ConfirmRenameBox.Text = suggested;
                ConfirmGo.Content = $"Add as \"{suggested}\"";
            }
            else
            {
                ConfirmRenameBox.Clear();
                ConfirmGo.Content = c.IsTeam ? "Load team" : "Add bot";
            }
        }
        else
        {
            ConfirmGo.Content = c.IsTeam ? "Load team" : "Add bot";
        }
        ConfirmGo.IsEnabled = true;
        TemplateConfirm.Visibility = Visibility.Visible;
    }

    private void OnConfirmRenameChanged(object sender, TextChangedEventArgs e)
    {
        if (_confirming is null || ConfirmRenameBox is null || ConfirmDuplicateBox?.Visibility != Visibility.Visible) return;
        var typed = ConfirmRenameBox.Text.Trim();
        var existing = _crew?.Bots.Select(b => b.Name).ToList() ?? new List<string>();
        if (typed.Length == 0)
        {
            ConfirmGo.Content = "Enter a name";
            ConfirmGo.IsEnabled = false;
            return;
        }
        if (BotNameSuggester.Exists(typed, existing))
        {
            var next = BotNameSuggester.NextAvailable(typed, existing);
            ConfirmGo.Content = $"Add as \"{next}\"";
            ConfirmGo.IsEnabled = true;
            return;
        }
        ConfirmGo.Content = $"Add as \"{typed}\"";
        ConfirmGo.IsEnabled = !_working;
    }

    private async void OnOpenExistingStarterBot(object sender, RoutedEventArgs e)
    {
        if (_crew is null || _confirming is not { } c) return;
        var existing = _crew.Bots.FirstOrDefault(b => string.Equals(b.Name, c.Name, StringComparison.OrdinalIgnoreCase));
        _confirming = null;
        TemplateConfirm.Visibility = Visibility.Collapsed;
        if (existing is not null) await OpenBotAsync(existing.Id);
    }

    private void OnCancelTemplate(object sender, RoutedEventArgs e)
    {
        _confirming = null;
        TemplateConfirm.Visibility = Visibility.Collapsed;
    }

    private async void OnConfirmTemplate(object sender, RoutedEventArgs e)
    {
        if (_client is null || _crew is null || _confirming is not { } c || _working) return;
        _working = true;
        ConfirmGo.IsEnabled = false;
        ConfirmGo.Content = "Adding…";
        ClearError();
        try
        {
            var renameMode = !c.IsTeam && ConfirmDuplicateBox?.Visibility == Visibility.Visible;
            if (renameMode)
            {
                var existing = _crew.Bots.Select(b => b.Name).ToList();
                var raw = (ConfirmRenameBox?.Text ?? "").Trim();
                var targetName = raw.Length == 0 || BotNameSuggester.Exists(raw, existing)
                    ? BotNameSuggester.NextAvailable(raw.Length == 0 ? c.Name : raw, existing)
                    : raw;
                var extraNotes = string.Join(Environment.NewLine + Environment.NewLine, new[] { c.Description }.Concat(c.Notes).Where(s => s.Length > 0));
                var soul = extraNotes.Length > 0
                    ? DefaultSoul.Text + Environment.NewLine + Environment.NewLine + $"--- Template specialization ({c.Name}) ---" + Environment.NewLine + extraNotes
                    : DefaultSoul.Text;
                var created = await _crew.CreateBotAsync(new BotFields(
                    Name: targetName,
                    Role: Given(c.Blurb),
                    AvatarColor: Departments.FreeColor(_crew.Bots.Select(b => b.Avatar.Color)),
                    AvatarGlyph: Given(c.Avatar?.Glyph ?? ""),
                    Personality: soul));
                RememberPick(created.Id, AvatarDraw.Letter, AvatarTemplates.Letter);
                _confirming = null;
                TemplateConfirm.Visibility = Visibility.Collapsed;
                await _crew.RefreshTeamAsync();
                RenderSidebar();
                Note(TemplatesNote, $"{created.Name} is on your team — it is in the sidebar now; choose it to say hello.");
                return;
            }

            var done = await _client.LoadTemplateAsync(Token, c.Id);
            _confirming = null;
            TemplateConfirm.Visibility = Visibility.Collapsed;
            await _crew.RefreshTeamAsync();       // the new bot(s) are in the sidebar before the owner looks
            RenderSidebar();
            var names = done.BotNames.Count > 0 ? done.BotNames : new List<string> { c.Name };
            Note(TemplatesNote, c.IsTeam
                ? $"{c.Name} is on your team: {string.Join(", ", names)}. They are in the sidebar now."
                : $"{names[0]} is on your team — it is in the sidebar now; choose it to say hello.");
        }
        catch (ApiException ex)
        {
            var msg = ex.Message ?? "";
            var looksDuplicate = !c.IsTeam && (ex.HttpCode == 409
                || msg.Contains("already", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("exists", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("taken", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("duplicate", StringComparison.OrdinalIgnoreCase));
            ConfirmGo.IsEnabled = true;
            ShowConfirm(c, forceDuplicate: looksDuplicate);
            Note(TemplatesNote, looksDuplicate
                ? $"{c.Name} is already on your team — pick a new name below or open your existing bot."
                : Describe(ex), bad: !looksDuplicate);
        }
        finally { _working = false; }
    }

    // ----- Import -----

    private void OnTemplateRepoKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        OnImportRepo(sender, e);
    }

    private async void OnImportRepo(object sender, RoutedEventArgs e)
    {
        var repo = TemplateRepo.Text.Trim();
        if (TemplateRules.RepoProblem(repo) is { } problem) { Note(TemplatesNote, problem, bad: true); return; }
        Note(TemplatesNote, $"Reading {repo} on GitHub…");
        if (await ImportAsync(repo, null)) TemplateRepo.Clear();
    }

    private async void OnImportFolder(object sender, RoutedEventArgs e)
    {
        var pick = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder of template files" };
        if (pick.ShowDialog(this) != true) return;
        List<TemplateFile> files;
        try { files = ReadTemplateFolder(pick.FolderName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Note(TemplatesNote, "Could not read that folder.", bad: true); return; }
        if (files.Count == 0) { Note(TemplatesNote, "That folder has no .json or .yaml template files.", bad: true); return; }
        Note(TemplatesNote, $"Sending {files.Count} file{(files.Count == 1 ? "" : "s")}…");
        await ImportAsync(null, files);
    }

    /// <summary>The template files in a folder: top level and one level down, at most the limits.</summary>
    private static List<TemplateFile> ReadTemplateFolder(string folder)
    {
        var found = new List<TemplateFile>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, IgnoreInaccessible = true };
        foreach (var path in Directory.EnumerateFiles(folder, "*", options))
        {
            if (found.Count >= TemplateRules.MaxFiles) break;
            var relative = Path.GetRelativePath(folder, path).Replace('\\', '/');
            if (TemplateRules.Importable(new[] { relative }).Count == 0) continue;
            if (new FileInfo(path).Length > TemplateRules.MaxFileBytes) continue;
            found.Add(new TemplateFile(relative, File.ReadAllText(path)));
        }
        return found;
    }

    private async Task<bool> ImportAsync(string? repo, List<TemplateFile>? files)
    {
        if (_client is null || _working) return false;
        _working = true;
        ImportRepoGo.IsEnabled = false;
        ImportFolderGo.IsEnabled = false;
        try
        {
            var got = await _client.ImportTemplatesAsync(Token, repo, files);
            await RefreshTemplatesAsync();
            Note(TemplatesNote, got.Count == 0
                ? "Nothing new there."
                : $"Imported: {string.Join(", ", got.Select(g => g.Name.Length > 0 ? g.Name : g.Id))}. Find it under Explore.");
            return true;
        }
        catch (ApiException ex) { Note(TemplatesNote, ex.Message, bad: true); return false; }
        finally { _working = false; ImportRepoGo.IsEnabled = true; ImportFolderGo.IsEnabled = true; }
    }

    // ----- Share -----

    private void RenderShare()
    {
        var bots = _crew?.Bots.Where(b => !b.IsChief).ToList() ?? new List<Bot>();
        ShareList.ItemsSource = bots.Select(b => new ShareRow(b)).ToList();
        ShareEmpty.Visibility = bots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ExportTeam.IsEnabled = bots.Count > 0;
        ShareTeamLine.Text = $"{bots.Count} bot{(bots.Count == 1 ? "" : "s")} + the chief's playbooks";
    }

    private async void OnExportTeam(object sender, RoutedEventArgs e) => await ExportAsync("team", "team", "my-team");

    private async void OnExportBot(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is ShareRow row) await ExportAsync(row.Bot.Id, "bot", row.Bot.Name);
    }

    /// <summary>Ask where to save first, then fetch: the file is only written where the owner chose.</summary>
    private async Task ExportAsync(string id, string from, string name)
    {
        if (_client is null || _working) return;
        var save = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save the template file", FileName = TemplateRules.FileName(name), Filter = "Template file (*.json)|*.json",
        };
        if (save.ShowDialog(this) != true) return;
        _working = true;
        try
        {
            var bytes = await _client.ExportTemplateAsync(Token, id, from);
            await File.WriteAllBytesAsync(save.FileName, bytes);
            Note(TemplatesNote, $"Saved {Path.GetFileName(save.FileName)}. Anyone can import it from the Import tab.");
        }
        catch (ApiException ex) { Note(TemplatesNote, ex.Message, bad: true); }
        catch (IOException ex) { Note(TemplatesNote, "Could not write that file: " + ex.Message, bad: true); }
        finally { _working = false; }
    }
}
