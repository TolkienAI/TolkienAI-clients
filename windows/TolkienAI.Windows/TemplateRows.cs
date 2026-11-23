using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>A template on the Explore page (a ready-made bot, or a team).</summary>
public sealed class TemplateRow
{
    public TemplateRow(TemplateCard card)
    {
        Card = card;
        Name = card.Name;
        Sub = string.Join(" · ", new[] { card.Blurb, card.Category }.Where(s => s.Length > 0));
        Description = card.Description;
        TryLine = card.Try.Length > 0 ? $"Try: “{card.Try}”" : "";
        Notes = string.Join(" · ", card.Notes);
        Counts = card.IsTeam ? TemplateRules.TeamLine(card) : "";
        Imported = card.IsImported;
        Action = card.IsTeam ? "Load" : "+ Add";
        ActionName = (card.IsTeam ? "Load " : "Add ") + card.Name;
        var color = string.IsNullOrEmpty(card.Avatar?.Color) ? "#f0c060" : card.Avatar!.Color;
        var glyph = string.IsNullOrEmpty(card.Avatar?.Glyph) ? card.Name[..Math.Min(1, card.Name.Length)] : card.Avatar!.Glyph;
        Avatar = card.IsBot ? Avatars.For(color, glyph) : Avatars.Chief;
    }

    public TemplateCard Card { get; }
    public string Name { get; }
    public string Sub { get; }
    public string Description { get; }
    public string TryLine { get; }
    public string Notes { get; }
    public string Counts { get; }
    public bool Imported { get; }
    public string Action { get; }
    public string ActionName { get; }
    public ImageSource Avatar { get; }
    public bool HasDescription => Description.Length > 0;
    public bool HasTry => TryLine.Length > 0;
    public bool HasNotes => Notes.Length > 0;
}

/// <summary>A bot of the owner's on the Share page.</summary>
public sealed class ShareRow
{
    public ShareRow(Bot bot)
    {
        Bot = bot;
        Name = bot.Name;
        Role = bot.Role;
        ActionName = "Export " + bot.Name;
        Avatar = AvatarsFor.Bot(bot);
    }

    public Bot Bot { get; }
    public string Name { get; }
    public string Role { get; }
    public string ActionName { get; }
    public ImageSource Avatar { get; }
}
