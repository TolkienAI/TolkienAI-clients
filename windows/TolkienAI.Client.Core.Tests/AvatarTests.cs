using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>Avatar templates (the face follows the bot's live state) and the Simple/Advanced mode rule.</summary>
public static class AvatarTests
{
    public static void Run(T t)
    {
        // ---- the catalog: Faces x6 + Folk x2, favourites first, tile kept, no sigils
        t.Seq("the picker's order: robot and sketch lead, tile kept, Folk last",
            new[] { "faces-robot", "faces-sketch", "faces-base", "faces-minimal-line", "faces-neon", "faces-tile", "folk-flat", "folk-pixel" },
            AvatarTemplates.All.Select(a => a.Id));
        t.Equal("six Faces and two Folk", (6, 2),
            (AvatarTemplates.All.Count(a => a.Family == "Faces"), AvatarTemplates.All.Count(a => a.Family == "Folk")));
        t.Check("no sigil template anywhere", AvatarTemplates.All.All(a => !a.Id.Contains("sigil") && !a.Name.Contains("Sigil")));
        t.Check("every template has a name and a line", AvatarTemplates.All.All(a => a.Name.Length > 0 && a.Blurb.Length > 0));
        t.Seq("six states, each its own art file",
            new[] { "idle", "working", "thinking", "done", "needs-you", "failed" },
            AvatarTemplates.States.Select(AvatarTemplates.FileName));
        t.Equal("states in plain words", "needs you", AvatarTemplates.Word(AvatarState.NeedsYou));

        // ---- defaults: stable, the chief is the robot, a fresh team is not one face copied
        t.Equal("the chief starts as the robot", "faces-robot", AvatarTemplates.DefaultFor("chief", true).Id);
        t.Equal("a bot's default never changes between runs", AvatarTemplates.DefaultFor("b-quill", false).Id,
            AvatarTemplates.DefaultFor("b-quill", false).Id);
        var ids = Enumerable.Range(0, 24).Select(i => AvatarTemplates.DefaultFor($"b-{i:x4}", false).Id).Distinct().Count();
        t.Check("24 bots get more than three different faces by default", ids > 3, $"distinct: {ids}");
        t.Equal("a picked template wins over the default", "folk-pixel", AvatarTemplates.For("b-quill", false, "folk-pixel").Id);
        t.Equal("an unknown pick falls back to the default", AvatarTemplates.DefaultFor("b-quill", false).Id,
            AvatarTemplates.For("b-quill", false, "faces-sigil").Id);
        t.Equal("the letter choice is not a template: the default stays", AvatarTemplates.DefaultFor("b-q", false).Id,
            AvatarTemplates.For("b-q", false, AvatarTemplates.Letter).Id);

        // ---- what to draw: a picture overrides, else the PC's choice, the old blob mascot becomes the template
        t.Equal("an uploaded picture that has arrived is drawn", AvatarDraw.Picture, AvatarTemplates.Resolve("image", true, "faces-robot"));
        t.Equal("a picture still on its way: the template meanwhile", AvatarDraw.Template, AvatarTemplates.Resolve("image", false, null));
        t.Equal("letter when this PC says so", AvatarDraw.Letter, AvatarTemplates.Resolve("glyph", false, AvatarTemplates.Letter));
        t.Equal("the old blob mascot style is drawn as the template", AvatarDraw.Template, AvatarTemplates.Resolve("mascot", false, null));
        t.Equal("nothing chosen yet: the template", AvatarDraw.Template, AvatarTemplates.Resolve("glyph", false, null));

        // ---- the face follows the live state
        var now = new DateTimeOffset(2026, 11, 22, 9, 0, 0, TimeSpan.FromHours(-8));
        LastActivity Last(string status, int minutesAgo) =>
            new() { Status = status, At = now.AddMinutes(-minutesAgo).ToString("yyyy-MM-dd'T'HH:mm:sszzz") };
        t.Equal("waiting for your yes: needs you", AvatarState.NeedsYou, AvatarStates.For("waiting-review", Last("failed", 1), now));
        t.Equal("a running task: working", AvatarState.Working, AvatarStates.For("working", null, now));
        t.Equal("a queued task: thinking", AvatarState.Thinking, AvatarStates.For("queued", null, now));
        t.Equal("answering in an open chat: thinking", AvatarState.Thinking, AvatarStates.For("idle", null, now, busy: true));
        t.Equal("just finished: done", AvatarState.Done, AvatarStates.For("idle", Last("done", 5), now));
        t.Equal("finished an hour ago: resting again", AvatarState.Idle, AvatarStates.For("idle", Last("done", 60), now));
        t.Equal("a failure today: failed", AvatarState.Failed, AvatarStates.For("idle", Last("failed", 90), now));
        t.Equal("a failure two days ago: resting again", AvatarState.Idle, AvatarStates.For("idle", Last("failed", 60 * 48), now));
        t.Equal("never ran: idle", AvatarState.Idle, AvatarStates.For("idle", null, now));
        t.Equal("an unreadable time: idle, no claims", AvatarState.Idle,
            AvatarStates.For("idle", new LastActivity { Status = "done", At = "soon" }, now));
        t.Equal("the service's own timestamp form (-0800) is read", AvatarState.Done,
            AvatarStates.For("idle", new LastActivity { Status = "done", At = "2026-11-22T08:55:00-0800" }, now));

        // ---- Simple / Advanced
        t.Check("a fresh install (nothing saved) opens Simple", !UiModes.IsAdvanced(null));
        t.Check("an unknown value opens Simple", !UiModes.IsAdvanced("expert"));
        t.Check("advanced opens Advanced", UiModes.IsAdvanced("advanced") && UiModes.IsAdvanced(" Advanced "));
        t.Equal("the switch saves both ways", ("advanced", "simple"), (UiModes.Save(true), UiModes.Save(false)));

        // ---- no teal or mint, anywhere this client draws a colour
        string[] teal = { "#5fc9c3", "#84c4b1" };
        t.Check("the palette has no teal or mint", Departments.AvatarPalette.All(h => !teal.Contains(h.ToLowerInvariant())));
        t.Equal("a bot the service coloured teal is drawn in the palette's olive", "#a3b36f", Departments.Drawn("#5FC9C3"));
        t.Equal("mint is redrawn too", "#a3b36f", Departments.Drawn(" #84c4b1 "));
        t.Equal("any other colour is left alone", "#f0c060", Departments.Drawn("#f0c060"));
        t.Equal("no colour stays no colour", "", Departments.Drawn(null));
        var first = Departments.FreeColor(new[] { Departments.AvatarPalette[0] });
        t.Check("a new bot gets a palette colour, not the chief's", first != Departments.AvatarPalette[0] && Departments.AvatarPalette.Contains(first), first);
        var taken = Departments.AvatarPalette.Skip(1).Take(3).ToArray();
        t.Check("a new bot gets a colour no bot wears yet", !taken.Contains(Departments.FreeColor(taken)), Departments.FreeColor(taken));
        var everyColour = Departments.AvatarPalette.Select(h => (string?)h).Append("#5fc9c3").Append(null).ToArray();
        var full = Departments.FreeColor(everyColour);
        t.Check("with every colour worn it still picks from the palette, never teal", Departments.AvatarPalette.Contains(full) && !teal.Contains(full), full);
    }
}
