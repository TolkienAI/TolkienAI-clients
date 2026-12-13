using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.CSharp.RuntimeBinder;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// The bot panel's settings sections: Identity (its avatar template, letter or picture), Soul, Skills,
// Memory (MEMORY.md, topic files, daily logs, changes with undo), Library, Routines, Access, Model,
// Permissions, Voice & alerts, History, Usage and Custom commands. Each one reads from the service and
// saves through it (section 10 of the served contract); nothing here is invented. Against a service
// without section 10 only what PATCH can do is offered, and the panel says why the rest is missing.
public partial class MainWindow
{
    private int _panelLoad;                          // drops the answers of an older panel load
    private string _memoryLoaded = "";
    private string _memoryBot = "";                  // whose MEMORY.md the editor holds: a save goes to that bot only
    private string _topicBot = "";
    private bool _addingRoutine;
    private string? _topicOpen;
    private string _topicLoaded = "";
    private List<DailyLog> _logs = new();
    private List<MemoryChange> _changes = new();
    private List<NodeInfo>? _nodes;
    private string _nodesProblem = "";
    private string _voiceLoaded = "";
    private (string BotId, string Label, Func<Task> Undo)? _settingsUndo;

    private string Token => _pairing?.Token ?? "";
    private Bot? PanelBot => _crew?.OpenBot?.Bot;
    private BotDetail? PanelDetail => _crew?.OpenBot;
    private bool HasSettings => PanelDetail?.HasSettings == true;

    /// <summary>Sections that need section 10 of the contract: hidden (with a note) against an older service.</summary>
    private IEnumerable<Border> NewSections => new[] { CardSkills, CardMemory, CardLibrary, CardRoutines, CardAccess, CardVoice, CardCommands };

    // ================================================================== filling the forms from the bot

    private void FillSettings(BotDetail detail)
    {
        var bot = detail.Bot;
        var chief = bot.IsChief;
        if (chief) _chiefDetail = detail;
        if (_settingsUndo is not { } u || u.BotId != bot.Id) ClearUndo();
        _filling = true;
        try
        {
            PanelOlder.Visibility = detail.HasSettings ? Visibility.Collapsed : Visibility.Visible;
            if (PanelDeleteBot is not null) PanelDeleteBot.Visibility = chief ? Visibility.Collapsed : Visibility.Visible;
        ApplyPanelSearch();

            FillIdentity(detail);
            FillSoul(detail);
            FillModel(detail);
            FillPermissions(detail);
            FillAccess(detail);
            FillVoice(detail);
            FillCommands();
            ConversationsBlock.Visibility = chief ? Visibility.Visible : Visibility.Collapsed;
            SkillsNote.Visibility = Visibility.Collapsed;
            TopicEditor.Visibility = Visibility.Collapsed;
            _topicOpen = null;
            foreach (var saved in new[] { SavedIdentity, SavedSoul, SavedModel, SavedAccess, SavedPermissions, SavedVoice, SavedCommand })
                saved.Visibility = Visibility.Collapsed;
        }
        finally { _filling = false; }
        RenderIdentity();
        UpdateSoulSave();
        UpdateModelSave();
        UpdatePermissionsSave();
        UpdateAccessSave();
        UpdateVoiceSave();
        UpdateCommandSave();
        UpdateRoutineForm();
    }

    /// <summary>Everything the sections read besides the bot itself, in parallel. Each fills its own section when it lands.</summary>
    private async Task LoadPanelDataAsync(string botId)
    {
        if (_client is null || _crew is null || PanelDetail is not { } detail || detail.Bot.Id != botId) return;
        var gen = ++_panelLoad;
        bool Current() => gen == _panelLoad && PanelBot?.Id == botId;
        var work = new List<Task> { LoadCommandsAsync() };
        if (detail.HasSettings)
        {
            work.Add(Load(() => _client.MemoryAsync(Token, botId), m => { if (Current()) FillMemory(m, botId); }, e => MemoryCount.Text = "Could not read MEMORY.md: " + e.Message));
            work.Add(Load(() => _client.TopicsAsync(Token, botId), t => { if (Current()) FillTopics(t); }));
            work.Add(Load(() => _client.LogsAsync(Token, botId), l => { if (Current()) FillLogs(l); }));
            work.Add(Load(() => _client.ChangesAsync(Token, botId), c => { if (Current()) FillChanges(c); }));
            work.Add(Load(() => _client.SkillsAsync(Token, botId), s => { if (Current()) FillSkills(s); }, e => Note(SkillsNote, "Could not read the skills: " + e.Message, bad: true)));
            work.Add(Load(() => _client.RoutinesAsync(Token, botId), r => { if (Current()) FillRoutines(r); }, e => RoutineEngine.Text = "Could not read the routines: " + e.Message));
            work.Add(Load(() => _client.BotUsageAsync(Token, botId), u => { if (Current()) FillUsage(u); }));
            work.Add(Load(() => _client.LibraryAsync(Token), l => { if (Current()) FillLibrary(l); }, e => LibraryHow.Text = "Could not read the library: " + e.Message));
            if (detail.Bot.IsChief)
                work.Add(Load(() => _client.BotHistoryAsync(Token, botId), h => { if (Current()) FillConversations(h); }));
            if (_nodes is null && !detail.Bot.IsChief)
                work.Add(Load(() => _client.NodesAsync(Token), n => { _nodes = n; if (Current()) { _filling = true; try { FillAccess(PanelDetail!); } finally { _filling = false; } UpdateAccessSave(); } },
                    e => { _nodesProblem = e.HttpCode == 403 ? "This PC was not given the status capability, so it cannot list the paired devices." : e.Message; if (Current()) FillAccess(PanelDetail!); }));
        }
        await Task.WhenAll(work);
    }

    private static async Task Load<T>(Func<Task<T>> get, Action<T> fill, Action<ApiException>? failed = null)
    {
        try { fill(await get()); }
        catch (ApiException e) { failed?.Invoke(e); }
    }

    private static void Note(TextBlock line, string text, bool bad = false)
    {
        line.Text = text;
        line.Foreground = (Brush)Application.Current.Resources[bad ? "Bad" : "Ok"];
        line.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// One-tap undo for a bot-settings save: the service has no undo of its own (checked
    /// docs/API-CONTRACT.md -- only per-field PATCH/PUT exist), so each save method captures what the
    /// field(s) held a moment ago and offers putting them straight back in one more save. Only the most
    /// recent save can be undone, and only for as long as the panel stays on the same bot.
    /// </summary>
    private void OfferUndo(string botId, string label, Func<Task> undo)
    {
        _settingsUndo = (botId, label, undo);
        SettingsUndoText.Text = $"Saved {label}.";
        SettingsUndoBar.Visibility = Visibility.Visible;
    }

    private void ClearUndo()
    {
        _settingsUndo = null;
        if (SettingsUndoBar is not null) SettingsUndoBar.Visibility = Visibility.Collapsed;
    }

    private async void OnUndoSettings(object sender, RoutedEventArgs e)
    {
        if (_settingsUndo is not { } u || PanelBot?.Id != u.BotId) { ClearUndo(); return; }
        ClearUndo();
        await u.Undo();
    }

    /// <summary>
    /// A save: the server's own words on failure; on success only the saved section is filled again from the
    /// server's answer, so what is being typed in the other sections is left alone.
    /// </summary>
    private async Task<bool> SaveStepAsync(Func<Task> work, TextBlock? saved, Action<BotDetail> fill, Action update)
    {
        if (_crew is null || _working) return false;
        _working = true;
        ClearError();
        try
        {
            await work();
            await _crew.RefreshTeamAsync();
            await _crew.RefreshOpenBotAsync();
            _working = false;
            RenderPanel(refill: false);
            if (PanelDetail is { } detail)
            {
                _filling = true;
                try { fill(detail); }
                finally { _filling = false; }
            }
            update();
            if (saved is not null) saved.Visibility = Visibility.Visible;
            return true;
        }
        catch (Exception ex) { ShowError(ex); return false; }
        finally { _working = false; }
    }

    /// <summary>A bot's lists and editors are emptied when the panel moves to another bot, until that bot's are read.</summary>
    private void ClearPanelData()
    {
        _memoryBot = _topicBot = "";
        _memoryLoaded = "";
        _filling = true;
        try { MemoryText.Text = ""; TopicText.Text = ""; }
        finally { _filling = false; }
        SaveMemory.IsEnabled = false;
        MemoryCount.Text = "reading…";
        _topicOpen = null;
        TopicEditor.Visibility = Visibility.Collapsed;
        foreach (var list in new ItemsControl[] { TopicList, LogList, ChangeList, SkillList, RoutineList, LibraryList, PanelConversations, UsageByBrain, UsageRecent })
            list.ItemsSource = null;
        foreach (var empty in new UIElement[] { TopicsEmpty, LogsEmpty, ChangesEmpty, SkillsEmpty, RoutinesEmpty, LibraryEmpty })
            empty.Visibility = Visibility.Collapsed;
        RoutineEngine.Text = LibraryHow.Text = LibraryNote.Text = ConversationsLine.Text = "";
    }

    // ================================================================== search

    private void OnPanelSearch(object sender, TextChangedEventArgs e) => ApplyPanelSearch();

    private void ApplyPanelSearch()
    {
        if (PanelSections is null || PanelSearch is null) return;
        var q = PanelSearch.Text.Trim();
        var any = false;
        var inAdvanced = false;                      // Simple hides a section the search would have found
        foreach (var card in PanelSections.Children.OfType<Border>().Where(b => b != PanelModeNote))
        {
            var needsNew = NewSections.Contains(card);
            var advancedOnly = !_advanced && AdvancedSections.Contains(card);
            var allowed = (!needsNew || HasSettings) && !advancedOnly;
            var head = card.Child is StackPanel { Children.Count: > 0 } sp && sp.Children[0] is ToggleButton t ? HeadName(t) : "";
            var match = q.Length == 0 || head.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || (card.Tag as string ?? "").Contains(q, StringComparison.OrdinalIgnoreCase);
            card.Visibility = allowed && match ? Visibility.Visible : Visibility.Collapsed;
            if (allowed && match) any = true;
            if (advancedOnly && q.Length > 0 && match && (!needsNew || HasSettings)) inAdvanced = true;
            // a search opens what it found
            if (q.Length > 0 && allowed && match && card.Child is StackPanel { Children.Count: > 0 } open && open.Children[0] is ToggleButton toggle)
                toggle.IsChecked = true;
        }
        PanelNoMatch.Text = inAdvanced ? "That setting is in Advanced: \"Show every setting\" below brings it up." : "No setting matches that search.";
        PanelNoMatch.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string HeadName(ToggleButton t) => System.Windows.Automation.AutomationProperties.GetName(t).Replace(" section", "");

    // ================================================================== Identity

    // What the owner may change is what the service says it may (each section's `editable`); an older service
    // that does not say defaults to editable for every bot, chief included — only the service's own contract
    // may restrict the chief, never a default this client invents.
    private static bool CanEditNameBlurb(BotDetail d) => d.Identity is { } i ? i.Editable.Contains("name") : true;
    private static bool CanEditModel(BotDetail d) => d.Model?.Editable ?? true;
    private static bool CanEditPermissions(BotDetail d) => d.Permissions?.Editable ?? true;

    // How the bot is drawn, as chosen in the card (kept by Identity's Save) and as it was when the card was filled.
    // Only Picture lives on the service, so every PC and the phone show it; the template or the letter is this PC's
    // own choice, kept in its local settings.
    private AvatarDraw _drawn, _savedDrawn;
    private string _pick = "", _savedPick = "", _previewFor = "";

    /// <summary>
    /// Asks the owner for a picture file (null when they cancel). The self-test puts its own in: the Open dialog
    /// cannot be driven headless.
    /// </summary>
    internal static Func<Window, string, string?> PickPicture = (owner, botName) =>
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"A picture for {botName}",
            Filter = "Pictures (*.png;*.jpg;*.jpeg;*.gif;*.webp)|*.png;*.jpg;*.jpeg;*.gif;*.webp",
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    };

    private void FillIdentity(BotDetail detail)
    {
        var bot = detail.Bot;
        var nameEditable = CanEditNameBlurb(detail);
        PanelName.Text = bot.Name;
        PanelRole.Text = bot.Role;
        PanelGlyph.Text = bot.Avatar.Glyph;
        PanelGroup.Text = bot.Group;
        PanelNameRole.Visibility = nameEditable ? Visibility.Visible : Visibility.Collapsed;
        PanelChiefIdentity.Visibility = nameEditable ? Visibility.Collapsed : Visibility.Visible;
        PanelNameHint.Text = bot.IsChief
            ? "The chief answers to this name, here and on every door. Its blurb is shown in the team list and on the map."
            : "Shown in the team list and on the map, and the chief matches tasks against it when you let it pick the bot. Standing instructions belong in Soul.";
        PanelGroups.ItemsSource = Departments.GroupNames(_crew!.Bots);
        var image = detail.Identity?.Avatar.Image;
        var picked = AvatarsFor.Picks.GetValueOrDefault(bot.Id);
        // the picture counts as chosen once the service says so, before its bytes have reached this PC
        _pick = _savedPick = AvatarTemplates.For(bot.IsChief, picked).Id;
        _drawn = _savedDrawn = AvatarTemplates.Resolve(detail.Identity?.Avatar.Style ?? bot.Look.Style, image is not null, _pick);
        // Picture can always be picked: with nothing uploaded yet, picking it asks for the file.
        StyleImage.IsEnabled = UploadPicture.IsEnabled = detail.HasSettings;
        StyleImage.ToolTip = detail.HasSettings ? null : "Pictures need the updated service (see the note at the top).";
        RemovePicture.IsEnabled = image is not null;
        PictureNote.Text = !detail.HasSettings ? "Pictures need the updated service (see the note at the top)."
            : image is not null ? $"Uploaded: {Words.Bytes(image.Bytes)}, {Words.Ago(image.UpdatedAt)}. Kept in the bot's own folder on the machine running the service."
            : "PNG, JPEG, GIF or WebP. This PC shrinks it to 256 px before it is sent; it is kept in the bot's own folder on the machine running the service.";
        if (image is not null && Pictures.Picture(bot.Id, image.UpdatedAt) is null) _ = FetchPictureAsync(bot.Id, image.UpdatedAt);
    }

    private void RenderIdentity()
    {
        if (PanelBot is not { } bot || TemplateGrid is null || SaveIdentity is null) return;
        _filling = true;
        try
        {
            StyleTemplate.IsChecked = _drawn != AvatarDraw.Picture;
            StyleImage.IsChecked = _drawn == AvatarDraw.Picture;
        }
        finally { _filling = false; }
        TemplateBlock.Visibility = _drawn != AvatarDraw.Picture ? Visibility.Visible : Visibility.Collapsed;
        StatePreviewBlock.Visibility = _pick == AvatarTemplates.Robot ? Visibility.Visible : Visibility.Collapsed;
        GlyphRow.Visibility = _drawn == AvatarDraw.Letter ? Visibility.Visible : Visibility.Collapsed;

        // The tiles are made once; a pick only moves the gold ring, so the tile under the keyboard keeps its focus.
        if (TemplateGrid.ItemsSource is not List<TemplateTile> tiles)
            TemplateGrid.ItemsSource = tiles = AvatarTemplates.All
                .Select(t => new TemplateTile { Id = t.Id, Name = t.Name, Blurb = t.Blurb, Image = AvatarArt.Face(t.Id, AvatarState.Idle) })
                .ToList();
        foreach (var tile in tiles) tile.Selected = tile.Id == _pick;
        if (_previewFor != _pick)
        {
            _previewFor = _pick;
            StatePreview.ItemsSource = AvatarTemplates.States
                .Select(s => new StateFace { Word = AvatarTemplates.Word(s), Image = AvatarArt.Face(_pick, s) })
                .ToList();
        }

        var glyph = PanelGlyph.Text.Trim();
        var letter = Avatars.For(bot.Avatar.Color, glyph.Length > 0 ? glyph : bot.Avatar.Glyph);
        var face = AvatarArt.Face(_pick, AvatarsFor.State(bot)) ?? letter; // the face it wears right now
        PanelAvatarPreview.Source = _drawn switch
        {
            AvatarDraw.Picture => Pictures.Picture(bot.Id, PanelDetail?.Identity?.Avatar.Image?.UpdatedAt) ?? face,
            _ => face,
        };
        SaveIdentity.IsEnabled = !_working && (!IdentityChanges(bot).IsEmpty || LookChanged());
    }

    /// <summary>Has how the bot is drawn changed since the card was filled?</summary>
    private bool LookChanged() => _drawn != _savedDrawn || (_drawn == AvatarDraw.Template && _pick != _savedPick);

    private BotFields IdentityChanges(Bot bot)
    {
        var nameEditable = PanelDetail is not { } d || CanEditNameBlurb(d);
        var name = PanelName.Text.Trim();
        var role = PanelRole.Text.Trim();
        var glyph = PanelGlyph.Text.Trim();
        var group = PanelGroup.Text.Trim();
        return new BotFields(
            Name: nameEditable && name.Length > 0 && name != bot.Name ? name : null,
            Role: nameEditable && role != bot.Role ? role : null,
            AvatarGlyph: glyph.Length > 0 && glyph != bot.Avatar.Glyph ? glyph : null,
            Group: group != bot.Group ? group : null);
    }

    private void IdentityEdited()
    {
        if (_filling) return;
        SavedIdentity.Visibility = Visibility.Collapsed;
        RenderIdentity();
    }

    private void OnIdentityChanged(object sender, TextChangedEventArgs e) => IdentityEdited();

    private async void OnStylePicked(object sender, RoutedEventArgs e)
    {
        if (_filling || sender is not RadioButton { IsChecked: true } r || PanelBot is not { } bot) return;
        var before = _drawn;
        _drawn = AvatarTemplates.Resolve(r == StyleImage ? "image" : null, r == StyleImage, _pick);
        IdentityEdited();
        // Nothing uploaded yet: picking Picture is picking the file. Cancelled or refused, the choice goes back.
        if (_drawn == AvatarDraw.Picture && PanelDetail?.Identity?.Avatar.Image is null && !await UploadPictureAsync(bot))
        {
            _drawn = before;
            IdentityEdited();
        }
    }

    private void OnTemplateTile(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: TemplateTile tile }) return;
        _pick = tile.Id;
        _drawn = AvatarTemplates.Resolve(null, false, _pick);
        IdentityEdited();
    }

    private void OnPanelGroupPick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: string group }) PanelGroup.Text = group;
    }

    private async void OnSaveIdentity(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null || _crew is null) return;
        var fields = IdentityChanges(bot);
        var (drawn, pick) = (_drawn, _pick);
        var (priorDrawn, priorPick) = (_savedDrawn, _savedPick);
        // The service hears only when the picture goes on or off; the template or the letter is this PC's own.
        Look? look = null, priorLook = null;
        if (HasSettings && PanelDetail?.Identity?.Avatar is { } avatar && (drawn == AvatarDraw.Picture) != (avatar.Style == "image"))
        {
            priorLook = avatar.ToLook();
            look = avatar.ToLook();
            look.Style = drawn == AvatarDraw.Picture ? "image" : "glyph";
        }
        var undoFields = new BotFields(
            Name: fields.Name is not null ? bot.Name : null,
            Role: fields.Role is not null ? bot.Role : null,
            AvatarGlyph: fields.AvatarGlyph is not null ? bot.Avatar.Glyph : null,
            Group: fields.Group is not null ? bot.Group : null);
        var saved = await SaveStepAsync(async () =>
        {
            if (!fields.IsEmpty) await _crew.EditBotAsync(bot.Id, fields);
            if (look is not null) await _client.SaveSettingsAsync(Token, bot.Id, new SettingsChange { Look = look });
            RememberPick(bot.Id, drawn, pick); // before the card is filled again, so it reads the new choice
        }, SavedIdentity, FillIdentity, RenderIdentity);
        if (saved)
        {
            Redraw();
            OfferUndo(bot.Id, "the name, role or picture change", async () =>
            {
                var back = await SaveStepAsync(async () =>
                {
                    if (!undoFields.IsEmpty) await _crew.EditBotAsync(bot.Id, undoFields);
                    if (priorLook is not null) await _client.SaveSettingsAsync(Token, bot.Id, new SettingsChange { Look = priorLook });
                    RememberPick(bot.Id, priorDrawn, priorPick);
                }, SavedIdentity, FillIdentity, RenderIdentity);
                if (back) Redraw();
            });
        }
    }

    /// <summary>Keeps this PC's choice for the bot: its template, or its letter. Choosing Picture leaves it as it was.</summary>
    private void RememberPick(string botId, AvatarDraw drawn, string pick)
    {
        if (drawn == AvatarDraw.Picture) return;
        _prefs.AvatarPicks[botId] = drawn == AvatarDraw.Letter ? AvatarTemplates.Letter : pick;
        _prefs.Save();
        AvatarsFor.Picks = _prefs.AvatarPicks;
    }

    /// <summary>Every list draws its bots again (a face, a picture or a letter changed).</summary>
    private void Redraw()
    {
        _chatSignature = "";
        Render();
    }

    /// <summary>
    /// Asks for a picture, shrinks it on this PC (256 px at most, and small enough for the service) and uploads it.
    /// The service draws the bot with it from then on, everywhere. False when nothing was uploaded.
    /// </summary>
    private async Task<bool> UploadPictureAsync(Bot bot)
    {
        if (_client is null || !HasSettings || _working) return false;
        if (PickPicture(this, bot.Name) is not { } path) return false;
        var max = PanelDetail?.Identity?.Options.ImageMaxBytes is > 0 and var m ? m : 196_608;
        var (data, why) = Pictures.Shrink(path, max);
        if (data is null) { await AskAsync("Not uploaded", why, "OK"); return false; }
        var uploaded = await SaveStepAsync(async () =>
        {
            var detail = await _client.UploadAvatarAsync(Token, bot.Id, data);
            Pictures.Remember(bot.Id, detail.Identity?.Avatar.Image?.UpdatedAt, data);
        }, null, FillIdentity, RenderIdentity);
        if (uploaded) Redraw();
        return uploaded;
    }

    private async void OnUploadPicture(object sender, RoutedEventArgs e)
    {
        if (PanelBot is { } bot) await UploadPictureAsync(bot);
    }

    private async void OnGenerateFreeAvatar(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null || _working) return;
        var prompt = FreeAvatarPrompt.Text;
        GenerateFreeAvatar.IsEnabled = false;
        FreeAvatarStatus.Text = "Asking Pollinations…";
        try
        {
            using var generator = new PollinationsImageGenerator();
            var (picture, generateWhy) = await generator.GenerateAsync(prompt);
            if (picture is null) { FreeAvatarStatus.Text = generateWhy; return; }
            var max = PanelDetail?.Identity?.Options.ImageMaxBytes is > 0 and var m ? m : 196_608;
            var (data, shrinkWhy) = Pictures.Shrink(picture, max);
            if (data is null) { FreeAvatarStatus.Text = shrinkWhy; return; }
            var ok = await SaveStepAsync(async () =>
            {
                var detail = await _client.UploadAvatarAsync(Token, bot.Id, data);
                Pictures.Remember(bot.Id, detail.Identity?.Avatar.Image?.UpdatedAt, data);
            }, null, FillIdentity, RenderIdentity);
            if (ok) Redraw();
            FreeAvatarStatus.Text = ok ? "Done — that's the new avatar." : "";
        }
        finally { GenerateFreeAvatar.IsEnabled = true; }
    }

    private async void OnRemovePicture(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null) return;
        if (!await AskAsync($"Remove {bot.Name}'s picture?", "It is deleted from the bot's folder on the machine running the service; on this PC the bot goes back to its template (or its letter).", "Remove", "Keep it")) return;
        if (await SaveStepAsync(() => _client.DeleteAvatarAsync(Token, bot.Id), null, FillIdentity, RenderIdentity)) Redraw();
    }

    // ================================================================== pictures in every list

    private readonly HashSet<string> _picturesInFlight = new();

    /// <summary>Fetches each uploaded picture once per version, then redraws.</summary>
    private void EnsurePictures()
    {
        if (_crew is null) return;
        foreach (var bot in _crew.Bots.Where(b => b.Look.Style == "image" && b.Look.HasImage && Pictures.Picture(b.Id, b.Look.ImageUpdatedAt) is null))
            _ = FetchPictureAsync(bot.Id, bot.Look.ImageUpdatedAt);
    }

    private async Task FetchPictureAsync(string botId, string? version)
    {
        if (_client is null || !_picturesInFlight.Add($"{botId}|{version}")) return;
        try
        {
            if (await _client.AvatarImageAsync(Token, botId) is { } data && Pictures.Remember(botId, version, data) is not null)
            {
                Redraw();
                if (PanelBot?.Id == botId) RenderIdentity();
            }
        }
        catch (ApiException) { /* the template stays; the next poll tries again */ }
        finally { _picturesInFlight.Remove($"{botId}|{version}"); }
    }

    // ================================================================== Soul

    private void FillSoul(BotDetail detail)
    {
        var chief = detail.Bot.IsChief;
        var existing = (detail.Soul?.Text ?? detail.Bot.Personality ?? "").Trim();
        var soulText = existing.Length > 0
            ? existing
            : (detail.Soul?.DefaultText is { Length: > 0 } def ? def : (chief ? DefaultSoul.ChiefText : ""));
        PanelSoul.Text = soulText;
        PanelSoul.MaxLength = detail.Soul?.MaxChars ?? (chief ? 20000 : 2000);
        PanelSoul.IsReadOnly = chief && !detail.HasSettings;
        PanelSoulWhere.Text = chief && !detail.HasSettings
            ? "The chief's soul needs the updated service (see the note at the top)."
            : "Standing instructions in your own words: how it should sound and work — "
              + (detail.Soul?.Where is { Length: > 0 } where ? where : "added to this bot's prompt on every task") + ". They never override its rules.";
        UpdateSoulSave();
    }

    private void UpdateSoulSave()
    {
        if (PanelBot is not { } bot || SaveSoul is null) return;
        var max = PanelSoul.MaxLength > 0 ? PanelSoul.MaxLength : 20000;
        PanelSoulCount.Text = $"{PanelSoul.Text.Length:N0} / {max:N0} characters";
        SaveSoul.IsEnabled = !_working && !PanelSoul.IsReadOnly && PanelSoul.Text.Trim() != ((PanelDetail?.Soul?.Text ?? bot.Personality) ?? "").Trim();
    }

    private void OnSoulChanged(object sender, TextChangedEventArgs e)
    {
        if (_filling) return;
        SavedSoul.Visibility = Visibility.Collapsed;
        UpdateSoulSave();
    }

    private async void OnSaveSoul(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _crew is null) return;
        var prior = (PanelDetail?.Soul?.Text ?? bot.Personality) ?? "";
        var saved = await SaveStepAsync(() => _crew.EditBotAsync(bot.Id, new BotFields(Personality: PanelSoul.Text.Trim())), SavedSoul, FillSoul, UpdateSoulSave);
        if (saved)
            OfferUndo(bot.Id, "the standing instructions", () =>
                SaveStepAsync(() => _crew.EditBotAsync(bot.Id, new BotFields(Personality: prior)), SavedSoul, FillSoul, UpdateSoulSave));
    }

    // "Restore default" only fills the box with the approved text — it still needs Save to persist,
    // same as typing it by hand, so there's no separate undo path to build or explain.
    private void OnRestoreDefaultSoul(object sender, RoutedEventArgs e)
    {
        if (PanelSoul.IsReadOnly) return;
        var chief = PanelBot?.IsChief == true;
        var def = PanelDetail?.Soul?.DefaultText;
        PanelSoul.Text = !string.IsNullOrWhiteSpace(def)
            ? def
            : (chief ? DefaultSoul.ChiefText : DefaultSoul.Text);
        PanelSoul.CaretIndex = PanelSoul.Text.Length;
        UpdateSoulSave();
    }

    // ================================================================== Skills

    private void FillSkills(List<Skill> skills)
    {
        SkillList.ItemsSource = skills.Select(s => new SkillRow
        {
            Name = s.Name, Description = s.Description.Length > 0 ? s.Description : "(no description)",
            Source = "Source: " + (s.Source.Length > 0 ? s.Source : "added by hand") + $" · {Words.Bytes(s.Bytes)}", Enabled = s.Enabled,
        }).ToList();
        SkillsEmpty.Visibility = skills.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSkillRepoKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        OnImportSkills(sender, e);
    }

    private async void OnImportSkills(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null || _working) return;
        var repo = SkillRepo.Text.Trim();
        if (repo.Length == 0) { Note(SkillsNote, "Say which repository: owner/repo, or its github.com address.", bad: true); return; }
        _working = true;
        ImportSkill.IsEnabled = false;
        Note(SkillsNote, $"Reading {repo} on GitHub…");
        try
        {
            var done = await _client.ImportSkillsAsync(Token, bot.Id, repo);
            FillSkills(done.Skills);
            var parts = new List<string>();
            if (done.Imported.Count > 0) parts.Add($"imported {done.Imported.Count}: {string.Join(", ", done.Imported.Select(s => s.Name))}");
            if (done.Updated.Count > 0) parts.Add($"updated {done.Updated.Count}: {string.Join(", ", done.Updated.Select(s => s.Name))}");
            Note(SkillsNote, $"From {done.Repo} — {string.Join("; ", parts)}.");
            SkillRepo.Clear();
        }
        catch (ApiException ex) { Note(SkillsNote, ex.Message, bad: true); }
        finally { _working = false; ImportSkill.IsEnabled = true; }
    }

    private async void OnSkillToggled(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: SkillRow row } || PanelBot is not { } bot || _client is null) return;
        try
        {
            var skill = await _client.SetSkillAsync(Token, bot.Id, row.Name, row.Enabled);
            row.Enabled = skill.Enabled;
            Note(SkillsNote, $"{row.Name} is {(skill.Enabled ? "on" : "off")}.");
        }
        catch (ApiException ex) { row.Enabled = !row.Enabled; Note(SkillsNote, ex.Message, bad: true); }
    }

    private async void OnDeleteSkill(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: SkillRow row } || PanelBot is not { } bot || _client is null) return;
        if (!await AskAsync($"Delete the skill {row.Name}?", $"Its SKILL.md is removed from {bot.Name}'s folder. Import it again to get it back.", "Delete", "Keep it")) return;
        try { FillSkills(await _client.DeleteSkillAsync(Token, bot.Id, row.Name)); Note(SkillsNote, $"{row.Name} deleted."); }
        catch (ApiException ex) { Note(SkillsNote, ex.Message, bad: true); }
    }

    private async void OnViewSkill(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: SkillRow row } || PanelBot is not { } bot || _client is null) return;
        try
        {
            var skill = await _client.SkillAsync(Token, bot.Id, row.Name);
            ShowViewer($"{row.Name} — SKILL.md", $"{skill.Source} · {(skill.Enabled ? "on" : "off")} · {Words.Bytes(skill.Bytes)}", skill.Text ?? "");
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    // ================================================================== Memory

    private void FillMemory(MemoryFile m, string botId)
    {
        _memoryBot = botId;
        _memoryLoaded = m.Text;
        _filling = true;
        try { MemoryText.Text = m.Text; MemoryText.MaxLength = m.MaxChars; }
        finally { _filling = false; }
        UpdateMemorySave(m.UpdatedAt);
    }

    private void UpdateMemorySave(string? updatedAt = null)
    {
        SaveMemory.IsEnabled = !_working && _memoryBot.Length > 0 && _memoryBot == PanelBot?.Id && MemoryText.Text != _memoryLoaded;
        MemoryCount.Text = $"{MemoryText.Text.Length:N0} / {MemoryText.MaxLength:N0}" + (SaveMemory.IsEnabled ? " · not saved" : updatedAt is null ? "" : " · saved " + Words.Ago(updatedAt));
    }

    private void OnMemoryChanged(object sender, TextChangedEventArgs e)
    {
        if (!_filling) UpdateMemorySave();
    }

    private async void OnSaveMemory(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null || _working || _memoryBot != bot.Id) return;
        _working = true;
        try
        {
            var saved = await _client.SaveMemoryAsync(Token, bot.Id, MemoryText.Text);
            _working = false;
            FillMemory(saved, bot.Id);
            MemoryCount.Text += saved.Change is { } c ? $" · {Words.Counts(c)}" : " · nothing changed";
            FillChanges(await _client.ChangesAsync(Token, bot.Id));
        }
        catch (ApiException ex) { ShowError(ex); }
        finally { _working = false; }
    }

    private void FillTopics(List<TopicInfo> topics)
    {
        TopicList.ItemsSource = topics.Select(t => new FileRow { Key = t.Name, Name = t.Name + ".md", Line = $"{Words.Bytes(t.Bytes)} · {Words.Ago(t.UpdatedAt)}" }).ToList();
        TopicsEmpty.Visibility = topics.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (PanelBot is { } bot) FillNeverRelearn(bot.Id);
    }

    /// <summary>
    /// Topics marked "don't relearn" on this PC (LocalPrefs, device-only — the service has no relearn-prevention
    /// flag, so this is never enforced server-side).
    /// </summary>
    private void FillNeverRelearn(string botId)
    {
        var names = _prefs.NeverRelearnTopics.TryGetValue(botId, out var list) ? list : new List<string>();
        NeverRelearnList.ItemsSource = names.Select(n => new FileRow { Key = n, Name = n }).ToList();
        NeverRelearnEmpty.Visibility = names.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NeverRelearnSection.Visibility = names.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnAllowRelearn(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FileRow row } || PanelBot is not { } bot) return;
        _prefs.SetNeverRelearn(bot.Id, row.Key, false);
        FillNeverRelearn(bot.Id);
    }

    private async Task RefreshMemoryListsAsync(string botId)
    {
        if (_client is null) return;
        try { FillTopics(await _client.TopicsAsync(Token, botId)); } catch (ApiException) { }
        try { FillChanges(await _client.ChangesAsync(Token, botId)); } catch (ApiException) { }
    }

    private async void OnOpenTopic(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FileRow row } || PanelBot is not { } bot) return;
        await OpenTopicAsync(bot.Id, row.Key);
    }

    private async Task OpenTopicAsync(string botId, string name)
    {
        if (_client is null) return;
        try
        {
            var topic = await _client.TopicAsync(Token, botId, name);
            if (PanelBot?.Id != botId) return;
            _topicBot = botId;
            _topicOpen = topic.Name;
            _topicLoaded = topic.Text;
            _filling = true;
            try { TopicText.Text = topic.Text; TopicText.MaxLength = topic.MaxChars; }
            finally { _filling = false; }
            TopicTitle.Text = topic.File;
            TopicEditor.Visibility = Visibility.Visible;
            UpdateTopicSave();
            TopicText.Focus();
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    private void UpdateTopicSave()
    {
        SaveTopic.IsEnabled = !_working && _topicOpen is not null && TopicText.Text != _topicLoaded;
        TopicCount.Text = $"{TopicText.Text.Length:N0} / {TopicText.MaxLength:N0}" + (SaveTopic.IsEnabled ? " · not saved" : "");
    }

    private void OnTopicChanged(object sender, TextChangedEventArgs e)
    {
        if (!_filling) UpdateTopicSave();
    }

    private void OnCloseTopic(object sender, RoutedEventArgs e)
    {
        TopicEditor.Visibility = Visibility.Collapsed;
        _topicOpen = null;
    }

    private async void OnSaveTopic(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null || _topicOpen is null || _working || _topicBot != bot.Id) return;
        _working = true;
        try
        {
            var (topic, change) = await _client.SaveTopicAsync(Token, bot.Id, _topicOpen, TopicText.Text);
            _topicLoaded = topic.Text;
            _working = false;
            UpdateTopicSave();
            TopicCount.Text += change is { } c ? $" · saved, {Words.Counts(c)}" : " · nothing changed";
            await RefreshMemoryListsAsync(bot.Id);
        }
        catch (ApiException ex) { ShowError(ex); }
        finally { _working = false; }
    }

    private async void OnDeleteTopic(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FileRow row } || PanelBot is not { } bot || _client is null) return;
        if (!await AskAsync($"Delete {row.Name}?", "The change is recorded under Changes, where Undo puts it back.", "Delete", "Keep it",
                checkbox: "Also don't relearn this topic")) return;
        if (DialogCheckbox.IsChecked == true) _prefs.SetNeverRelearn(bot.Id, row.Key, true);
        try
        {
            FillTopics(await _client.DeleteTopicAsync(Token, bot.Id, row.Key));
            if (_topicOpen == row.Key) OnCloseTopic(sender, e);
            FillChanges(await _client.ChangesAsync(Token, bot.Id));
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    private void OnNewTopicChanged(object sender, TextChangedEventArgs e)
    {
        var name = TopicNames.Normalize(NewTopicName.Text);
        NewTopic.IsEnabled = name.Length > 0;
        NewTopic.ToolTip = name.Length > 0 ? $"Creates {name}.md" : null;
    }

    private void OnNewTopicKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !NewTopic.IsEnabled) return;
        e.Handled = true;
        OnNewTopic(sender, e);
    }

    private async void OnNewTopic(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null) return;
        try
        {
            var topic = await _client.CreateTopicAsync(Token, bot.Id, NewTopicName.Text.Trim());
            NewTopicName.Clear();
            await RefreshMemoryListsAsync(bot.Id);
            await OpenTopicAsync(bot.Id, topic.Name);
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    private void FillLogs(List<DailyLog> logs)
    {
        _logs = logs;
        LogList.ItemsSource = logs.Select(l => new FileRow
        {
            Key = l.Date, Name = l.Date + ".md", Text = l.Text,
            Line = $"{l.Lines} line{(l.Lines == 1 ? "" : "s")} · {Words.Bytes(l.Bytes)} · {Words.Ago(l.UpdatedAt)}",
        }).ToList();
        LogsEmpty.Visibility = logs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnOpenLog(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FileRow row }) return;
        var log = _logs.FirstOrDefault(l => l.Date == row.Key);
        ShowViewer($"{PanelBot?.Name} — {row.Name}", row.Line + (log?.Truncated == true ? " · showing the first 64 KB" : "") + " · written by the service, never added to a conversation",
            row.Text.Length == 0 ? "(empty)" : row.Text);
    }

    private void FillChanges(List<MemoryChange> changes)
    {
        _changes = changes;
        var name = PanelBot?.Name ?? "the bot";
        ChangeList.ItemsSource = changes.Select(c => new ChangeRow
        {
            Id = c.Id, Text = Words.Change(c, name), Counts = Words.Counts(c), Diff = c.Diff, File = c.File,
            CanUndo = c.UndoneBy is null, Undone = c.UndoneBy is null ? "" : $"· undone by {c.UndoneBy}",
        }).ToList();
        ChangesEmpty.Visibility = changes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnShowChange(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ChangeRow row })
            ShowViewer($"{row.File} — {row.Id}", row.Text + " · " + row.Counts, row.Diff);
    }

    private async void OnUndoChange(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChangeRow row } || PanelBot is not { } bot || _client is null) return;
        try
        {
            (MemoryChange? Undo, List<MemoryChange> Changes) done;
            try { done = await _client.UndoAsync(Token, bot.Id, row.Id); }
            catch (ApiException ex) when (ex.HttpCode == 409 && ex.Message.Contains("has changed since", StringComparison.Ordinal))
            {
                // Undoing an older change also throws away the later ones to that file: only on the owner's word.
                var later = _changes.TakeWhile(c => c.Id != row.Id).Where(c => c.File == row.File).ToList();
                var what = later.Count == 0 ? "it was changed again since" : $"it was changed {later.Count} more time(s) since ({string.Join(", ", later.Select(c => c.Id))})";
                if (!await AskAsync($"Undo {row.Id} too?",
                        $"{row.File}: {what}. Undoing this change puts the file back as it was before it, so those later changes are lost as well. Each one stays in the list and can be brought back with its own Undo.",
                        "Undo anyway", "Cancel"))
                    return;
                done = await _client.UndoAsync(Token, bot.Id, row.Id, force: true);
            }
            var open = _topicOpen;
            FillChanges(done.Changes);
            try { FillMemory(await _client.MemoryAsync(Token, bot.Id), bot.Id); } catch (ApiException) { }
            try { FillTopics(await _client.TopicsAsync(Token, bot.Id)); } catch (ApiException) { }
            if (open is not null && done.Undo?.File == $"topics/{open}.md")
            {
                OnCloseTopic(sender, e);
                if (TopicList.ItemsSource is IEnumerable<FileRow> rows && rows.Any(r => r.Key == open)) await OpenTopicAsync(bot.Id, open);
            }
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    // ================================================================== Library

    private void FillLibrary(LibraryListing listing)
    {
        LibraryHow.Text = listing.How;
        LibraryNote.Text = $"{listing.Files.Count} file(s) in {listing.Folders.Count + 1} folder(s)" + (listing.Truncated ? " — more than shown; the list stops at 500" : "") + ". Click one to read it.";
        LibraryList.ItemsSource = listing.Files.Select(f => new FileRow { Key = f.Path, Name = f.Path, Line = $"{Words.Bytes(f.Bytes)} · {Words.Ago(f.UpdatedAt)}" }).ToList();
        LibraryEmpty.Visibility = listing.Files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_crew is not null) _crew.LibraryPaths = listing.Files.Select(f => f.Path).ToList();
    }

    private async void OnRefreshLibrary(object sender, RoutedEventArgs e)
    {
        if (_client is null) return;
        try { FillLibrary(await _client.LibraryAsync(Token)); }
        catch (ApiException ex) { LibraryHow.Text = "Could not read the library: " + ex.Message; }
    }

    private async void OnOpenLibraryFile(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FileRow row } || _client is null) return;
        try
        {
            var file = await _client.LibraryFileAsync(Token, row.Key);
            ShowViewer(file.Path, $"{Words.Bytes(file.Bytes)} · workspace" + (file.Truncated ? " · showing the first part only" : ""),
                file.Readable ? file.Text ?? "" : (file.Note.Length > 0 ? file.Note : "This file is not plain text, so it is not shown."));
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    /// <summary>The same open-and-read mechanism as the Library panel, reached from a deliverable card in chat.</summary>
    private async void OnOpenDeliverable(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DeliverableCard d } || _client is null) return;
        try
        {
            var file = await _client.LibraryFileAsync(Token, d.Path);
            ShowViewer(file.Path, $"{Words.Bytes(file.Bytes)} · workspace" + (file.Truncated ? " · showing the first part only" : ""),
                file.Readable ? file.Text ?? "" : (file.Note.Length > 0 ? file.Note : "This file is not plain text, so it is not shown."));
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    // ================================================================== Routines

    private static readonly string[] DayKeys = { "mon", "tue", "wed", "thu", "fri", "sat", "sun" };

    private void FillRoutines(RoutineList list)
    {
        RoutineEngine.Text = list.Engine.How;
        RoutineList.ItemsSource = list.Routines.Select(r => new RoutineRow
        {
            Id = r.Id, BotId = r.Bot, Text = r.Text, Title = r.Title,
            When = !string.IsNullOrWhiteSpace(r.When) ? r.When : (r.Schedule.Kind == "cron" ? CronSchedule.Describe(r.Schedule.Cron) : ""),
            Enabled = r.Enabled,
            Next = Words.NextStatus(r),
            Last = Words.LastRun(r), LastIsError = !string.IsNullOrEmpty(r.LastError),
        }).ToList();
        RoutinesEmpty.Visibility = list.Routines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (RoutineDays.ItemsSource is null)
            RoutineDays.ItemsSource = DayKeys.Select(d => new Choice { Name = d, Title = char.ToUpperInvariant(d[0]) + d[1..], On = d is "mon" or "wed" or "fri" }).ToList();
    }

    private async Task ReloadRoutinesAsync()
    {
        if (PanelBot is not { } bot || _client is null) return;
        try { FillRoutines(await _client.RoutinesAsync(Token, bot.Id)); }
        catch (ApiException ex) { RoutineEngine.Text = "Could not read the routines: " + ex.Message; }
    }

    private void OnRoutineKind(object sender, RoutedEventArgs e) => UpdateRoutineForm();

    private void OnRoutineDay(object sender, RoutedEventArgs e) => UpdateRoutineForm();

    private void OnRoutineFormChanged(object sender, TextChangedEventArgs e) => UpdateRoutineForm();

    private void OnCronPreset(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string expr } || RoutineCronInput is null) return;
        RoutineCron.IsChecked = true;
        RoutineCronInput.Text = expr;
        UpdateRoutineForm();
    }

    private static readonly Regex OnceAtPattern = new(@"^\d{4}-\d{2}-\d{2}[T ]([01]?\d|2[0-3]):[0-5]\d$");

    private Schedule? RoutineSchedule(out string problem)
    {
        problem = "";
        if (RoutineCron?.IsChecked == true)
        {
            var expr = RoutineCronInput?.Text ?? "";
            var err = CronSchedule.Validate(expr);
            if (err is not null) { problem = err; return null; }
            return new Schedule { Kind = "cron", Cron = CronSchedule.Normalize(expr) };
        }
        if (RoutineHourly?.IsChecked == true)
        {
            if (int.TryParse(RoutineHours.Text.Trim(), out var hours) && hours is >= 1 and <= 24) return new Schedule { Kind = "hourly", Hours = hours };
            problem = "Every 1 to 24 hours.";
            return null;
        }
        if (RoutineOnce?.IsChecked == true)
        {
            var onceAt = RoutineOnceAt?.Text.Trim() ?? "";
            if (!OnceAtPattern.IsMatch(onceAt)) { problem = "Give the date and time as YYYY-MM-DD HH:MM."; return null; }
            return new Schedule { Kind = "once", At = onceAt };
        }
        if (RoutineLimitReset?.IsChecked == true)
        {
            var brain = RoutineLimitBrain?.Text.Trim() ?? "";
            return new Schedule { Kind = "limit_reset", Brain = brain.Length > 0 ? brain : null };
        }
        if (RoutineUntil?.IsChecked == true)
        {
            var condition = RoutineUntilCondition?.Text.Trim() ?? "";
            if (condition.Length == 0) { problem = "Say what the bot should check for."; return null; }
            if (!int.TryParse(RoutineUntilMinutes?.Text.Trim(), out var minutes) || minutes is < 5 or > 1440)
            { problem = "Check every 5 to 1440 minutes."; return null; }
            return new Schedule { Kind = "until", Condition = condition, Minutes = minutes };
        }
        var at = RoutineAt?.Text.Trim() ?? "";
        if (!Regex.IsMatch(at, @"^([01]?\d|2[0-3]):[0-5]\d$")) { problem = "Give the time as HH:MM, e.g. 08:30."; return null; }
        if (RoutineWeekly?.IsChecked == true)
        {
            var days = (RoutineDays.ItemsSource as IEnumerable<Choice>)?.Where(c => c.On).Select(c => c.Name).ToList() ?? new List<string>();
            if (days.Count == 0) { problem = "Pick at least one day."; return null; }
            return new Schedule { Kind = "weekly", At = at, Days = days };
        }
        return new Schedule { Kind = "daily", At = at };
    }

    private void UpdateRoutineForm()
    {
        if (AddRoutine is null || RoutineDays is null) return;
        var hourly = RoutineHourly.IsChecked == true;
        var cron = RoutineCron?.IsChecked == true;
        var once = RoutineOnce?.IsChecked == true;
        var limitReset = RoutineLimitReset?.IsChecked == true;
        var until = RoutineUntil?.IsChecked == true;
        RoutineDays.Visibility = RoutineWeekly.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (RoutineCronPanel is not null) RoutineCronPanel.Visibility = cron ? Visibility.Visible : Visibility.Collapsed;
        if (RoutineOncePanel is not null) RoutineOncePanel.Visibility = once ? Visibility.Visible : Visibility.Collapsed;
        if (RoutineLimitResetPanel is not null) RoutineLimitResetPanel.Visibility = limitReset ? Visibility.Visible : Visibility.Collapsed;
        if (RoutineUntilPanel is not null) RoutineUntilPanel.Visibility = until ? Visibility.Visible : Visibility.Collapsed;
        foreach (var el in new FrameworkElement[] { RoutineAtLabel, RoutineAt }) el.Visibility = (hourly || cron || once || limitReset || until) ? Visibility.Collapsed : Visibility.Visible;
        foreach (var el in new FrameworkElement[] { RoutineHoursLabel, RoutineHours, RoutineHoursUnit }) el.Visibility = hourly ? Visibility.Visible : Visibility.Collapsed;
        if (cron && RoutineCronPreview is not null)
        {
            var expr = RoutineCronInput?.Text ?? "";
            var cronErr = CronSchedule.Validate(expr);
            RoutineCronPreview.Text = cronErr is null ? CronSchedule.Describe(expr) : cronErr;
        }
        var ok = RoutineSchedule(out var problem) is not null && RoutineText.Text.Trim().Length > 0;
        AddRoutine.IsEnabled = ok && !_working;
        var showKindError = cron || once || until;
        RoutineError.Visibility = problem.Length > 0 && (RoutineText.Text.Trim().Length > 0 || showKindError) ? Visibility.Visible : Visibility.Collapsed;
        RoutineError.Text = problem;
    }

    private async void OnRunRoutineNow(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RoutineRow row } || _client is null) return;
        try
        {
            var res = await _client.RunRoutineAsync(Token, row.Id);
            if (res.Started)
            {
                ShowNotice(string.IsNullOrWhiteSpace(res.Message) ? $"Started routine ?{row.Title}?." : res.Message);
            }
            else if (res.UnsupportedEndpoint && !string.IsNullOrWhiteSpace(row.Text))
            {
                var targetBot = !string.IsNullOrWhiteSpace(row.BotId) ? row.BotId : (PanelBot?.Id ?? "chief");
                var assigned = await _client.AssignTaskAsync(Token, targetBot, row.Text, sessionId: _crew?.ChiefSession);
                ShowNotice(string.IsNullOrWhiteSpace(assigned.Chief)
                    ? $"Started ?{row.Title}? as a one-off task."
                    : assigned.Chief);
            }
            else
            {
                ShowNotice(res.Message);
            }
            await ReloadRoutinesAsync();
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    private async void OnAddRoutine(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null || _crew is null || _addingRoutine || RoutineSchedule(out _) is not { } schedule) return;
        _addingRoutine = true;
        AddRoutine.IsEnabled = false;
        try
        {
            await _client.AddRoutineAsync(Token, bot.Id, RoutineText.Text.Trim(), schedule,
                sessionId: RoutineReportHere.IsChecked == true ? _crew.ChiefSession : null);
            RoutineText.Clear();
            await ReloadRoutinesAsync();
        }
        catch (ApiException ex) { RoutineError.Text = ex.Message; RoutineError.Visibility = Visibility.Visible; }
        finally
        {
            _addingRoutine = false;
            UpdateRoutineForm();
        }
    }

    private async void OnRoutineToggled(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RoutineRow row } || _client is null) return;
        try { await _client.SetRoutineAsync(Token, row.Id, row.Enabled); }
        catch (ApiException ex) { ShowError(ex); }
        await ReloadRoutinesAsync();
    }

    private async void OnDeleteRoutine(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RoutineRow row } || _client is null) return;
        if (!await AskAsync($"Delete the routine “{row.Title}”?", $"{row.When}. Tasks it already handed out are not affected.", "Delete", "Keep it")) return;
        try { await _client.DeleteRoutineAsync(Token, row.Id); }
        catch (ApiException ex) { ShowError(ex); }
        await ReloadRoutinesAsync();
    }

    // ================================================================== Access

    private void FillAccess(BotDetail detail)
    {
        var chief = detail.Bot.IsChief;
        var access = detail.Access;
        var editable = access?.Editable == true;
        DoorApp.IsChecked = access is null || !access.Doors.TryGetValue("app", out var app) || app;
        DoorWeb.IsChecked = access is null || !access.Doors.TryGetValue("web", out var web) || web;
        DoorApp.IsEnabled = DoorWeb.IsEnabled = editable;
        DoorTelegram.IsChecked = chief && access?.ServiceDoors.TryGetValue("telegram", out var tg) == true && tg;
        TelegramWhy.Text = access?.Telegram.Why ?? "";
        DevicesAll.IsChecked = access?.Devices is null;
        DevicesSome.IsChecked = access?.Devices is not null;
        DevicesAll.IsEnabled = DevicesSome.IsEnabled = editable;
        DeviceList.ItemsSource = DeviceRows(access?.Devices ?? new List<string>(), access?.Devices is not null, editable);
        PanelAccessSave.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        AccessNote.Text = chief
            ? "The chief is reached through every door switched on in the service's settings: "
              + string.Join(", ", (access?.ServiceDoors ?? _lastStatus?.Doors ?? new Dictionary<string, bool>()).Select(d => $"{d.Key} {(d.Value ? "on" : "off")}"))
              + ". Doors are changed on the machine running the service, not from here."
            : _nodesProblem.Length > 0 ? _nodesProblem
            : "The terminal on the machine running the service can always give it work.";
    }

    private void OnAccessChanged(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        SavedAccess.Visibility = Visibility.Collapsed;
        if (sender == DevicesAll || sender == DevicesSome) RebuildDevices();
        UpdateAccessSave();
    }

    /// <summary>The device ticks follow "only these devices"; switching to it ticks this PC to start with.</summary>
    private void RebuildDevices()
    {
        var some = DevicesSome.IsChecked == true;
        var editable = PanelDetail?.Access?.Editable == true;
        var ticked = (DeviceList.ItemsSource as IEnumerable<Choice>)?.Where(c => c.On).Select(c => c.Name).ToHashSet() ?? new HashSet<string>();
        var me = _pairing?.NodeId ?? "";
        if (some && ticked.Count == 0 && me.Length > 0) ticked.Add(me);
        DeviceList.ItemsSource = DeviceRows(ticked, some, editable);
    }

    /// <summary>
    /// The paired devices to tick, plus any device id the bot's list names that the device list does not (no longer
    /// paired, or the list could not be read) — kept ticked, so saving never drops a device nobody unticked.
    /// </summary>
    private List<Choice> DeviceRows(IEnumerable<string> ticked, bool some, bool editable)
    {
        var me = _pairing?.NodeId ?? "";
        var on = ticked.ToHashSet();
        var known = _nodes ?? new List<NodeInfo>();
        var rows = known.Select(n => new Choice
        {
            Name = n.Id, Title = n.Name + (n.Id == me ? " (this PC)" : ""), Detail = $"{n.Platform} · {n.Id}",
            On = some && on.Contains(n.Id), Enabled = editable && some,
        }).ToList();
        foreach (var id in on.Where(id => known.All(n => n.Id != id)))
            rows.Add(new Choice
            {
                Name = id, Title = id == me ? $"{id} (this PC)" : id, On = some, Enabled = editable && some,
                Detail = _nodes is null ? "the device list could not be read; kept as it is" : "not paired any more",
            });
        return rows;
    }

    /// <summary>The access settings as the form has them now.</summary>
    private AccessSection PendingAccess()
    {
        var current = PanelDetail?.Access ?? new AccessSection();
        var ticked = (DeviceList.ItemsSource as IEnumerable<Choice>)?.Where(c => c.On).Select(c => c.Name).ToList() ?? new List<string>();
        return new AccessSection
        {
            Doors = new Dictionary<string, bool> { ["app"] = DoorApp.IsChecked == true, ["web"] = DoorWeb.IsChecked == true },
            Devices = DevicesSome.IsChecked == true ? ticked : null,
            Editable = current.Editable, ServiceDoors = current.ServiceDoors, Telegram = current.Telegram,
        };
    }

    private void UpdateAccessSave()
    {
        if (SaveAccess is null || PanelDetail?.Access is not { } now) return;
        var next = PendingAccess();
        var changed = next.Doors.Any(d => !now.Doors.TryGetValue(d.Key, out var v) || v != d.Value)
                      || (next.Devices is null) != (now.Devices is null)
                      || (next.Devices is not null && now.Devices is not null && !next.Devices.ToHashSet().SetEquals(now.Devices));
        SaveAccess.IsEnabled = now.Editable && changed && !_working;
        var me = _pairing?.NodeId ?? "";
        if (now.Editable && next.Devices is not null)
            AccessNote.Text = next.Devices.Count == 0 ? "No device ticked: no app could give it work (the terminal still can)."
                : !next.Devices.Contains(me) ? "This PC is not ticked: once saved, this PC cannot give it work."
                : "Only the ticked devices can give it work. The terminal on the machine running the service always can.";
        else if (now.Editable && !next.Doors.Values.Any(v => v))
            AccessNote.Text = "Both doors off: no app or browser can give it work (the terminal and its routines still can).";
    }

    private async void OnSaveAccess(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null) return;
        var next = PendingAccess();
        // What access actually held before this save -- never a fabricated AccessSection(), which reads as
        // Devices = null (every paired device allowed). Offering an "undo" built from that could re-open
        // access wider than it really was. If we never read the real prior section, there is nothing safe
        // to revert to, so undo is refused rather than guessed.
        var priorKnown = PanelDetail?.Access;
        var saved = await SaveStepAsync(() => _client.SaveSettingsAsync(Token, bot.Id, new SettingsChange
        {
            Doors = next.Doors, Devices = next.Devices, SetDevices = true,
        }), SavedAccess, FillAccess, UpdateAccessSave);
        if (saved && priorKnown is { } prior)
            OfferUndo(bot.Id, "the access change", () => SaveStepAsync(() => _client.SaveSettingsAsync(Token, bot.Id, new SettingsChange
            {
                Doors = prior.Doors, Devices = prior.Devices, SetDevices = true,
            }), SavedAccess, FillAccess, UpdateAccessSave));
        else if (saved)
            ClearUndo();
    }

    // ================================================================== Model

    private void FillModel(BotDetail detail)
    {
        var bot = detail.Bot;
        var chief = bot.IsChief;
        var editable = CanEditModel(detail);
        var stored = !chief || editable;        // the brain is this bot's own pick (none = the default), not only what the service runs
        var status = _lastStatus;
        var choices = new List<Choice>();
        if (stored)
            choices.Add(new Choice
            {
                Name = "", On = bot.Brain is null,
                Title = "The chief's default" + (string.IsNullOrEmpty(status?.DefaultBrain) ? "" : $" ({status!.DefaultBrain})"),
                Detail = "Follows the service's default LLM (brain), whatever it is that day.",
            });
        if (detail.Model is { } model)
        {
            foreach (var c in model.Choices)
                choices.Add(new Choice
                {
                    Name = c.Name, On = stored ? bot.Brain == c.Name : c.Name == bot.BrainEffective,
                    Title = c.Label.Length > 0 && c.Label != c.Name ? $"{c.Name} — {c.Label}" : c.Name,
                    Detail = string.Join(" · ", new[] { c.Model, c.Kind == "standard" ? "" : c.Kind, c.Available ? "ready" : "" }.Where(x => x.Length > 0)),
                    Warn = c.Available ? "" : (c.Configured ? "Not ready: " : "Unavailable: ") + BrainStatusSanitizer.Sanitize(c.Missing),
                    Enabled = editable && (c.Available || bot.Brain == c.Name),
                });
        }
        else
        {
            foreach (var (name, b) in status?.Brains ?? new Dictionary<string, BrainStatus>())
                choices.Add(new Choice
                {
                    Name = name, Title = name, On = stored && bot.Brain == name, Enabled = editable,
                    Detail = string.Join(" · ", new[] { b.Label, b.Model, b.Kind == "standard" ? "" : b.Kind }.Where(x => !string.IsNullOrEmpty(x))),
                    Warn = b.State == "ready" ? "" : $"Not ready: {BrainStatusSanitizer.Sanitize(b.OwnerAction ?? b.Detail ?? b.State)}",
                });
        }
        PanelBrains.ItemsSource = choices;
        PanelModelNote.Text = chief
            ? (detail.Model?.Note is { Length: > 0 } note ? note : "The chief runs on the default LLM (brain) set in the service's settings.")
              + (editable ? " The chat's own LLM (brain) picker (in its header) still picks another one for your messages on this PC." : " The chat's own LLM (brain) picker (in its header) can pick another for your messages.")
            : "Which LLM (brain) this bot's tasks run on. One that cannot answer now is shown with what it needs.";
        PanelModelSave.Visibility = Visibility.Visible;
        FillReasoningSection(detail);
    }

    private string PickedBrain => (PanelBrains.ItemsSource as IEnumerable<Choice>)?.FirstOrDefault(c => c.On)?.Name ?? "";

    private void UpdateModelSave()
    {
        if (PanelBot is not { } bot || SaveModel is null || PanelBrains.ItemsSource is null) return;
        var picked = PickedBrain;
        var brainChanged = PanelDetail is { } md && CanEditModel(md) && picked != (bot.Brain ?? "");
        var reasoningChanged = PanelDetail is { } rd && HasReasoningChanged(rd);
        SaveModel.IsEnabled = (brainChanged || reasoningChanged) && !_working;
        var abliterated = picked.Length > 0 && (PanelDetail?.Model?.Choices.FirstOrDefault(c => c.Name == picked)?.Kind == "abliterated"
                                                || _lastStatus?.Brains.TryGetValue(picked, out var b) == true && b.Kind == "abliterated");
        PanelBrainWarning.Text = abliterated
            ? $"An abliterated LLM (brain): every task for {bot.Name} will show the warning and ask you to confirm first, and routines cannot run it. Short jobs only."
            : "";
        PanelBrainWarning.Visibility = abliterated ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnBrainPicked(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        UpdateModelSave();
        if (SaveModel.IsEnabled) SavedModel.Visibility = Visibility.Collapsed;
    }

    private async void OnSaveModel(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || PanelDetail is not { } detail || _crew is null) return;
        var pickedBrain = PickedBrain;
        var brainChanged = CanEditModel(detail) && pickedBrain != (bot.Brain ?? "");
        var pickedLevel = PickedReasoningLevel;
        var pickedFast = PickedFastMode;
        var reasoningChanged = HasReasoningChanged(detail);
        var priorBrain = bot.Brain ?? "";
        var priorLevel = ResolveBotReasoning(bot.Id, detail);
        var priorFast = ResolveBotFastMode(bot.Id, detail);
        var saved = await SaveStepAsync(async () =>
        {
            if (brainChanged && reasoningChanged && detail.HasSettings && _client is not null)
            {
                await SaveBotReasoningAsync(detail, pickedLevel, pickedFast);
                await _crew.EditBotAsync(bot.Id, new BotFields(Brain: pickedBrain));
            }
            else
            {
                if (brainChanged) await _crew.EditBotAsync(bot.Id, new BotFields(Brain: pickedBrain));
                if (reasoningChanged) await SaveBotReasoningAsync(detail, pickedLevel, pickedFast);
            }
        }, SavedModel, FillModel, UpdateModelSave);
        UpdateReasoningChip();
        if (saved)
            OfferUndo(bot.Id, "the model change", async () =>
            {
                if (PanelDetail is not { } nowDetail) return;
                await SaveStepAsync(async () =>
                {
                    if (brainChanged) await _crew.EditBotAsync(bot.Id, new BotFields(Brain: priorBrain));
                    if (reasoningChanged) await SaveBotReasoningAsync(nowDetail, priorLevel, priorFast);
                }, SavedModel, FillModel, UpdateModelSave);
                UpdateReasoningChip();
            });
    }

    // ================================================================== Permissions

    private void FillPermissions(BotDetail detail)
    {
        var bot = detail.Bot;
        var chief = bot.IsChief;
        var perms = detail.Permissions;
        var editable = CanEditPermissions(detail);
        IEnumerable<ToolInfo> tools = perms?.Available is { Count: > 0 } offered ? offered
            : (_lastStatus?.Tools.Select(ToolName).Where(n => n.Length > 0) ?? bot.Tools).Select(n => new ToolInfo { Name = n });
        var ask = perms?.AskFirst ?? new List<string>();
        PanelTools.ItemsSource = tools.Select(t => new PermRow
        {
            Name = t.Name, Description = t.Description, Policy = t.Policy, Editable = editable,
            On = chief && !editable || bot.Tools.Contains(t.Name), AskFirst = ask.Contains(t.Name),
        }).ToList();
        ToolsLine.Text = chief && editable
            ? "The tools the chief may use, in the chat, on Telegram and in tasks it works itself. Switch one off and the chief is not offered it. \"Ask me before every use\" puts each use in front of you as an approval. The command policy, the allowlist and the file jail still apply on top."
            : chief
            ? "The chief has every tool; each bot's tools are cut from these. What runs without asking is the command policy's call, and anything else asks you in the chat."
            : "Switch on the tools this bot may use (none is chat-only, the default). \"Ask me before every use\" puts each use in front of you as an approval, on top of the command policy.";
        var policy = perms?.Policy ?? _lastStatus?.Policy;
        PolicyLine.Text = policy is null ? ""
            : $"Command policy {policy.CommandPolicy} · command execution {(policy.CommandExecutionEnabled ? "on" : "off")} · {policy.AllowlistedForms} exact command form(s) run without asking. A tool here never loosens that: the allowlist, your approvals and the file jail still apply.";
        PanelPermissionsSave.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        FillQuickAbilities(detail);
    }

    private List<PermRow> PermRows => (PanelTools.ItemsSource as IEnumerable<PermRow>)?.ToList() ?? new List<PermRow>();

    private void UpdatePermissionsSave()
    {
        if (PanelBot is not { } bot || SavePermissions is null) return;
        var on = PermRows.Where(r => r.On).Select(r => r.Name).ToHashSet();
        var ask = PermRows.Where(r => r.On && r.AskFirst).Select(r => r.Name).ToHashSet();
        var askBefore = (PanelDetail?.Permissions?.AskFirst ?? new List<string>()).ToHashSet();
        SavePermissions.IsEnabled = PanelDetail is { } pd && CanEditPermissions(pd) && !_working && (!on.SetEquals(bot.Tools) || !ask.SetEquals(askBefore));
    }

    private void OnToolTicked(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        SavedPermissions.Visibility = Visibility.Collapsed;
        UpdatePermissionsSave();
    }

    private async void OnSavePermissions(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null || _crew is null) return;
        var on = PermRows.Where(r => r.On).Select(r => r.Name).ToList();
        var ask = PermRows.Where(r => r.On && r.AskFirst).Select(r => r.Name).ToList();
        var priorOn = bot.Tools.ToList();
        var priorAsk = (PanelDetail?.Permissions?.AskFirst ?? new List<string>()).ToList();
        var saved = await SaveStepAsync(async () =>
        {
            if (HasSettings) await _client.SaveSettingsAsync(Token, bot.Id, new SettingsChange { Tools = on, AskFirst = ask });
            else await _crew.EditBotAsync(bot.Id, new BotFields(Tools: on));
        }, SavedPermissions, FillPermissions, UpdatePermissionsSave);
        if (saved)
            OfferUndo(bot.Id, "the permissions change", () => SaveStepAsync(async () =>
            {
                if (HasSettings) await _client.SaveSettingsAsync(Token, bot.Id, new SettingsChange { Tools = priorOn, AskFirst = priorAsk });
                else await _crew.EditBotAsync(bot.Id, new BotFields(Tools: priorOn));
            }, SavedPermissions, FillPermissions, UpdatePermissionsSave));
    }

    // ================================================================== Voice & alerts

    /// <summary>The voices installed on this PC (Windows' own list). Nothing is invented: none found means none shown.</summary>
    private static List<string> InstalledVoices()
    {
        var names = new List<string>();
        foreach (var key in new[] { @"SOFTWARE\Microsoft\Speech\Voices\Tokens", @"SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens" })
        {
            try
            {
                using var root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key);
                if (root is null) continue;
                foreach (var sub in root.GetSubKeyNames())
                {
                    using var token = root.OpenSubKey(sub);
                    if (token?.GetValue("") is string name && name.Length > 0 && !names.Contains(name)) names.Add(name);
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { }
        }
        return names;
    }

    private void FillVoice(BotDetail detail)
    {
        var voice = detail.Voice ?? new VoiceSection();
        ReadAloud.IsEnabled = true;
        ReadAloud.IsChecked = _prefs.LocalReadAloud || (voice.Playback.Available && voice.ReadAloud);
        ReadAloudComingSoon.Text = " · Free local voice";
        PlaybackWhy.Text = "Free local voice is ready on this PC (Windows Built-in SAPI). Optional free engines (Edge TTS, Piper, Kokoro) need no API keys or signups.";
        FillFreeVoiceEngines();
        var installed = InstalledVoices();
        var list = new List<Choice> { new() { Name = "", Title = "Windows' default voice", On = voice.Voice.Length == 0 } };
        list.AddRange(installed.Select(v => new Choice { Name = v, Title = v, On = v == voice.Voice }));
        if (voice.Voice.Length > 0 && !installed.Contains(voice.Voice))
            list.Add(new Choice { Name = voice.Voice, Title = voice.Voice + " (saved, not installed on this PC)", On = true });
        VoiceList.ItemsSource = list;
        VoicesNote.Text = installed.Count == 0 ? "No voices are installed on this PC that TolkienAI can see." : $"{installed.Count} voice(s) installed on this PC.";
        AlertApproval.IsChecked = voice.Alert("approval_needed");
        AlertDone.IsChecked = voice.Alert("task_done");
        AlertFailed.IsChecked = voice.Alert("task_failed");
        _voiceLoaded = VoiceSignature();
        _alertPrefs[detail.Bot.Id] = voice;
        var chosenSound = MainWindow.AlertSounds.ContainsKey(_prefs.AlertSound ?? "") ? _prefs.AlertSound! : "Asterisk";
        AlertSoundList.ItemsSource = MainWindow.AlertSounds.Keys.Select(s => new Choice { Name = s, Title = s, On = s == chosenSound }).ToList();
        OsToastsToggle.IsChecked = OsToastsOn;
        AnimatedAvatarsToggle.IsChecked = AnimatedAvatarsOn;
    }

    /// <summary>The alert sound is kept on this PC, not the service — it takes effect the moment it's picked.</summary>
    private void OnAlertSoundChanged(object sender, RoutedEventArgs e)
    {
        if (_filling || sender is not FrameworkElement { DataContext: Choice c }) return;
        _prefs.AlertSound = c.Name;
        _prefs.Save();
    }

    /// <summary>Speaks a short sample in the given SAPI voice (by its registry display name) so the user can
    /// hear volume and tone before picking it. "" asks for Windows' current default voice. Quietly does
    /// nothing if SAPI is not available on this PC (no speech engine installed) — there is nothing to fall
    /// back to, and a silent no-op is better than an error dialog over a preview button.</summary>
        /// <summary>
    /// Speaks a short sample in the given SAPI voice (by its registry display name).
    /// Returns null on success or a friendly error message if Windows speech fails — never crashes the app.
    /// </summary>
    internal static string? SpeakSample(string voiceName)
    {
        try
        {
            var voiceType = Type.GetTypeFromProgID("SAPI.SpVoice");
            if (voiceType is null) return "Windows speech is not available on this PC.";
            dynamic spVoice = Activator.CreateInstance(voiceType)!;
            if (!string.IsNullOrWhiteSpace(voiceName))
            {
                dynamic tokens = spVoice.GetVoices("", "");
                int count = tokens.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic token = tokens.Item(i);
                    string desc = (string)token.GetDescription(0);
                    if (string.Equals(desc, voiceName, StringComparison.OrdinalIgnoreCase))
                    {
                        spVoice.Voice = token;
                        break;
                    }
                }
            }
            spVoice.Speak("This is what I sound like.", 1); // 1 = SVSFlagsAsync
            return null;
        }
        catch (Exception ex)
        {
            return $"Could not play a voice sample on this PC ({ex.GetType().Name}). Try another voice or Windows' default voice.";
        }
    }

    private void OnTestVoice(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Choice c }) return;
        var problem = SpeakSample(c.Name);
        if (problem is not null) ShowToast(problem);
    }

    private string PickedVoice => (VoiceList.ItemsSource as IEnumerable<Choice>)?.FirstOrDefault(c => c.On)?.Name ?? "";

    private string VoiceSignature() => $"{ReadAloud.IsChecked}|{PickedVoice}|{AlertApproval.IsChecked}|{AlertDone.IsChecked}|{AlertFailed.IsChecked}";

    private void UpdateVoiceSave()
    {
        if (SaveVoice is null) return;
        SaveVoice.IsEnabled = HasSettings && !_working && VoiceSignature() != _voiceLoaded;
    }

    private void OnVoiceChanged(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        if (ReferenceEquals(sender, ReadAloud))
        {
            _prefs.LocalReadAloud = ReadAloud.IsChecked == true;
            _prefs.Save();
            if (!_prefs.LocalReadAloud) StopSpeaking();
        }
        SavedVoice.Visibility = Visibility.Collapsed;
        UpdateVoiceSave();
    }

    private async void OnSaveVoice(object sender, RoutedEventArgs e)
    {
        if (PanelBot is not { } bot || _client is null) return;
        var prior = PanelDetail?.Voice ?? new VoiceSection();
        var saved = await SaveStepAsync(() => _client.SaveSettingsAsync(Token, bot.Id, new SettingsChange
        {
            ReadAloud = ReadAloud.IsChecked == true, Voice = PickedVoice,
            Alerts = new Dictionary<string, bool>
            {
                ["approval_needed"] = AlertApproval.IsChecked == true, ["task_done"] = AlertDone.IsChecked == true, ["task_failed"] = AlertFailed.IsChecked == true,
            },
        }), SavedVoice, FillVoice, UpdateVoiceSave);
        if (saved)
            OfferUndo(bot.Id, "the voice and alerts change", () => SaveStepAsync(() => _client.SaveSettingsAsync(Token, bot.Id, new SettingsChange
            {
                ReadAloud = prior.ReadAloud, Voice = prior.Voice,
                Alerts = new Dictionary<string, bool>
                {
                    ["approval_needed"] = prior.Alert("approval_needed"), ["task_done"] = prior.Alert("task_done"), ["task_failed"] = prior.Alert("task_failed"),
                },
            }), SavedVoice, FillVoice, UpdateVoiceSave));
    }

    private void OnTestAlert(object sender, RoutedEventArgs e)
    {
        Alert(force: true);
        if (OsToastsOn)
            ShowOsToast(new OsNotification(OsNotificationKind.Test, "TolkienAI test notification",
                "Windows notifications are working on this PC."), force: true);
    }

    // ================================================================== History

    private void FillConversations(BotHistory history)
    {
        var mine = _crew?.ChiefSession ?? "";
        PanelConversations.ItemsSource = history.Conversations.Take(30).Select(c => new FileRow
        {
            Key = c.Id, Name = c.Id == mine ? "This PC's current chat" : c.Id,
            Line = $"{c.Door} · {c.Messages} message(s) · {Words.Ago(c.UpdatedAt)}", Preview = c.Preview,
        }).ToList();
        ConversationsLine.Text = history.Conversations.Count == 0 ? "No conversations yet."
            : $"{history.Conversations.Count} conversation(s) through every door. Click one to read it.";
    }

    private async void OnOpenConversation(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FileRow row } || _client is null) return;
        await OpenConversationAsync(row);
    }

    private async Task OpenConversationAsync(FileRow row)
    {
        if (_client is null) return;
        try
        {
            var messages = await _client.HistoryAsync(Token, row.Key, 200);
            var text = string.Join("\n\n", messages.Select(m =>
                $"{(m.FromOwner ? "You" : m.IsCrewReport ? "TolkienAI (report)" : "TolkienAI")} · {Times.Short(m.At)}{(string.IsNullOrEmpty(m.Brain) || m.FromOwner ? "" : " · " + m.Brain)}\n{m.Text}"));
            ShowViewer(row.Name, $"{row.Line} · read-only — the latest 200 messages", text.Length == 0 ? "(no messages)" : text);
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    private async void OnPanelThreadClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ThreadRow row } && PanelBot is { } bot) await OpenThreadAsync(row.Id, bot.Id);
    }

    // ================================================================== Usage

    private void FillUsage(BotUsageReport report)
    {
        PanelUsage.ItemsSource = new[] { Tile("Since reset", report.SinceReset), Tile("All time", report.AllTime) };
        UsageByBrain.ItemsSource = report.AllTimeByBrain.Where(b => b.Value.Turns > 0)
            .Select(b => new Fact(b.Key, $"{Words.Tokens(b.Value.TotalTokens)} · {b.Value.Turns:N0} turn(s) · ${b.Value.EstCostUsd:0.0000}")).ToList();
        UsageByBrainLabel.Visibility = report.AllTimeByBrain.Any(b => b.Value.Turns > 0) ? Visibility.Visible : Visibility.Collapsed;
        UsageRecent.ItemsSource = report.Recent.Take(10)
            .Select(t => new Fact(Times.Short(t.At), $"{Words.Tokens(t.TotalTokens)} · {t.Brain}" + (t.UsageKnown ? "" : " (usage unknown)"))).ToList();
        UsageRecentLabel.Visibility = report.Recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // No quota ceiling or next-reset time is in the usage read yet (just a past since_reset_at) -- say so
        // plainly rather than implying "resets" means a recurring limit, per bot and per brain alike.
        var note = "Per-engine limits and when they next reset aren't reported by the service yet.";
        if (report.SinceResetAt is { Length: > 0 } reset) note = $"Since reset counts from {Times.Short(reset)}. " + note;
        PanelUsageNote.Text = note;
    }

    // ================================================================== Custom commands

    private async Task LoadCommandsAsync()
    {
        if (_crew is null) return;
        try { await _crew.RefreshCommandsAsync(); }
        catch (ApiException) { /* an older service: no commands, the section says so */ }
        FillCommands();
    }

    private void FillCommands()
    {
        if (_crew is null || CommandList is null) return;
        CommandList.ItemsSource = _crew.Commands.Select(c => new CommandRow { Name = c.Name, Description = c.Description, Prompt = c.Prompt.Replace('\n', ' ') }).ToList();
        CommandsEmpty.Visibility = _crew.Commands.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateCommandSave()
    {
        if (SaveCommand is null) return;
        var name = CmdName.Text.Trim().TrimStart('/');
        SaveCommand.IsEnabled = name.Length > 0 && CmdPrompt.Text.Trim().Length > 0 && !_working;
        SaveCommand.Content = _crew?.Commands.Any(c => c.Name == name.ToLowerInvariant()) == true ? $"Replace /{name.ToLowerInvariant()}" : "Save command";
    }

    private void OnCommandFormChanged(object sender, TextChangedEventArgs e)
    {
        SavedCommand.Visibility = Visibility.Collapsed;
        CommandError.Visibility = Visibility.Collapsed;
        UpdateCommandSave();
    }

    private void OnEditCommand(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: CommandRow row } || _crew?.Commands.FirstOrDefault(c => c.Name == row.Name) is not { } cmd) return;
        CmdName.Text = "/" + cmd.Name;
        CmdDescription.Text = cmd.Description;
        CmdPrompt.Text = cmd.Prompt;
        CmdPrompt.Focus();
    }

    private async void OnSaveCommand(object sender, RoutedEventArgs e)
    {
        if (_client is null || _crew is null) return;
        try
        {
            var list = await _client.SaveCommandAsync(Token, CmdName.Text.Trim().TrimStart('/'), CmdDescription.Text.Trim(), CmdPrompt.Text.Trim());
            _crew.SetCommands(list);
            FillCommands();
            CmdName.Clear();
            CmdDescription.Clear();
            CmdPrompt.Clear();
            SavedCommand.Visibility = Visibility.Visible;
        }
        catch (ApiException ex) { CommandError.Text = ex.Message; CommandError.Visibility = Visibility.Visible; }
    }

    private async void OnDeleteCommand(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: CommandRow row } || _client is null || _crew is null) return;
        if (!await AskAsync($"Delete /{row.Name}?", "Typing it in a chat will no longer do anything.", "Delete", "Keep it")) return;
        try { await _client.DeleteCommandAsync(Token, row.Name); }
        catch (ApiException ex) { ShowError(ex); }
        await LoadCommandsAsync();
    }

    // ================================================================== the viewer

    private void ShowViewer(string title, string sub, string text)
    {
        ViewerTitle.Text = title;
        ViewerSub.Text = sub;
        ViewerText.Text = text;
        ViewerOverlay.Visibility = Visibility.Visible;
    }

    private void OnViewerClose(object sender, RoutedEventArgs e) => ViewerOverlay.Visibility = Visibility.Collapsed;

    private async void OnViewerCopy(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(ViewerText.Text); }
        catch (System.Runtime.InteropServices.ExternalException) { await AskAsync("Not copied", "Windows would not open the clipboard just now. Try again.", "OK"); }
    }
}
