using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// The avatar templates' art: Assets/avatars/{template}/{state}.png, 192 px, one face per live state, drawn for
/// TolkienAI (see Assets/avatars/README.md). Each face is decoded once, frozen and shared by every list.
/// </summary>
public static class AvatarArt
{
    private static readonly Dictionary<string, ImageSource?> Cache = new();

    /// <summary>A template's face for a state, or null when the art cannot be read (the caller draws the letter).</summary>
    public static ImageSource? Face(string templateId, AvatarState state)
    {
        var file = templateId == AvatarTemplates.Robot ? AvatarTemplates.FileName(state) : "idle";
        var key = $"{templateId}/{file}";
        if (Cache.TryGetValue(key, out var hit)) return hit;
        ImageSource? face = null;
        if (AvatarTemplates.Find(templateId) is not null)
        {
            try
            {
                // The assembly is named in the URI: the headless self-test runs from another entry assembly.
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri($"pack://application:,,,/TolkienAI;component/Assets/avatars/{key}.png", UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                face = bitmap;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or ArgumentException or UriFormatException)
            {
                face = null;
            }
        }
        Cache[key] = face;
        return face;
    }
}

/// <summary>
/// Pictures the owner uploaded (the override above any template): fetched once per version, decoded small, and
/// shrunk on this PC before an upload.
/// </summary>
public static class Pictures
{
    private static readonly Dictionary<string, ImageSource> Fetched = new();

    /// <summary>A picture already fetched for this bot at this version, if any.</summary>
    public static ImageSource? Picture(string botId, string? version) =>
        Fetched.TryGetValue($"{botId}|{version}", out var image) ? image : null;

    public static ImageSource? Remember(string botId, string? version, byte[] data)
    {
        try
        {
            var image = new BitmapImage();
            using var stream = new MemoryStream(data);
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 128;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            Fetched[$"{botId}|{version}"] = image;
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException)
        {
            return null; // a picture this PC cannot decode: the bot keeps its template
        }
    }

    /// <summary>
    /// A picture from disk, shrunk to at most 256 px on its longer side and encoded small enough for the service
    /// (PNG, or JPEG when the PNG would be too large). Null and a reason when it cannot be read.
    /// </summary>
    public static (byte[]? Data, string Why) Shrink(string path, long maxBytes)
    {
        try
        {
            var source = new BitmapImage();
            source.BeginInit();
            source.CacheOption = BitmapCacheOption.OnLoad;
            source.UriSource = new Uri(path);
            source.EndInit();
            return Shrink(source, maxBytes);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException or UnauthorizedAccessException)
        {
            return (null, "That file could not be read as a picture (PNG, JPEG, GIF or WebP).");
        }
    }

    /// <summary>The same shrink, from bytes already in memory (a generated picture, say) rather than a file on disk.</summary>
    public static (byte[]? Data, string Why) Shrink(byte[] data, long maxBytes)
    {
        try
        {
            var source = new BitmapImage();
            using var stream = new MemoryStream(data);
            source.BeginInit();
            source.CacheOption = BitmapCacheOption.OnLoad;
            source.StreamSource = stream;
            source.EndInit();
            return Shrink(source, maxBytes);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException)
        {
            return (null, "That could not be read as a picture.");
        }
    }

    private static (byte[]? Data, string Why) Shrink(BitmapSource source, long maxBytes)
    {
        var scale = Math.Min(1.0, 256.0 / Math.Max(source.PixelWidth, source.PixelHeight));
        BitmapSource small = scale < 1.0 ? new TransformedBitmap(source, new ScaleTransform(scale, scale)) : source;
        foreach (var encoder in new BitmapEncoder[] { new PngBitmapEncoder(), new JpegBitmapEncoder { QualityLevel = 88 }, new JpegBitmapEncoder { QualityLevel = 70 } })
        {
            encoder.Frames.Add(BitmapFrame.Create(small));
            using var output = new MemoryStream();
            encoder.Save(output);
            if (output.Length <= maxBytes) return (output.ToArray(), "");
        }
        return (null, "Even shrunk to 256 px it is too large to send. Try a simpler picture.");
    }
}

/// <summary>How a bot is drawn everywhere in the app.</summary>
public static class AvatarsFor
{
    /// <summary>This PC's choice per bot: a template id, or "letter". A bot not listed gets its default template.</summary>
    public static IReadOnlyDictionary<string, string> Picks { get; set; } = new Dictionary<string, string>();

    /// <summary>Bots this window is waiting on in an open chat: they wear the thinking face meanwhile.</summary>
    public static HashSet<string> Busy { get; } = new();

    /// <summary>The bot's face right now: its uploaded picture, else its template in its live state, else its letter.</summary>
    public static ImageSource Bot(Bot? bot) => bot is null ? Avatars.Chief : Of(bot, State(bot));

    /// <summary>What the bot is doing, as its face shows it (idle, working, thinking, done, needs you, failed).</summary>
    public static AvatarState State(Bot bot) =>
        AvatarStates.For(bot.Status, bot.LastActivity, DateTimeOffset.Now, Busy.Contains(bot.Id));

    /// <summary>The letter a Murmur-drawn bot shows: its glyph if it has one, else the first letter of its
    /// name, uppercased — the exact rule <see cref="Avatars.For(Avatar?, string)"/> draws the still tile with.</summary>
    public static char Letter(Bot bot)
    {
        var glyph = bot.Avatar.Glyph;
        if (!string.IsNullOrEmpty(glyph)) return char.ToUpperInvariant(glyph[0]);
        return bot.Name.Length > 0 ? char.ToUpperInvariant(bot.Name[0]) : '?';
    }

    public static ImageSource Of(Bot bot, AvatarState state, string? picked = null)
    {
        picked ??= Picks.GetValueOrDefault(bot.Id);
        var picture = bot.Look.Style == "image" ? Pictures.Picture(bot.Id, bot.Look.ImageUpdatedAt) : null;
        var template = AvatarTemplates.For(bot.IsChief, picked);
        return AvatarTemplates.Resolve(bot.Look.Style, picture is not null, template.Id) switch
        {
            AvatarDraw.Picture => picture!,
            _ => AvatarArt.Face(template.Id, state) ?? Avatars.For(bot.Avatar, bot.Name),
        };
    }
}
