using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// TolkienAI's own mascots, drawn as vectors: ten bodies, ten expressions, light or dark features, and a
/// frame (none, circle, rounded, square). The names match the service's lists (section 10.1); anything
/// unknown falls back to the first of its kind, so a newer service never breaks the drawing.
/// </summary>
public static class Mascot
{
    private static readonly Dictionary<string, ImageSource> Cache = new();

    // Every body in a 40 x 40 box, its face centred near (20, 21).
    private static readonly Dictionary<string, string> Bodies = new()
    {
        ["pebble"] = "M20,6 C30,6 35,13 35,21 C35,30 29,35 20,35 C11,35 5,30 5,21 C5,13 10,6 20,6 Z",
        ["orb"] = "M6,21 A14,14 0 1 1 34,21 A14,14 0 1 1 6,21 Z",
        ["tile"] = "M13,7 H27 Q34,7 34,14 V28 Q34,35 27,35 H13 Q6,35 6,28 V14 Q6,7 13,7 Z",
        ["drop"] = "M20,4 C24,11 33,16 33,24 A13,12 0 0 1 7,24 C7,16 16,11 20,4 Z",
        ["bell"] = "M20,5 C28,5 31,12 31,20 L33.5,31 Q34,34 31,34 L9,34 Q6,34 6.5,31 L9,20 C9,12 12,5 20,5 Z",
        ["hex"] = "M20,4.5 L34,12.5 V29.5 L20,37.5 L6,29.5 V12.5 Z",
        ["kite"] = "M20,3.5 L36,21 L20,38.5 L4,21 Z",
        ["star"] = "M20,3.5 L24.6,14.2 L36,15.2 L27.4,22.8 L30,34 L20,28.1 L10,34 L12.6,22.8 L4,15.2 L15.4,14.2 Z",
        ["cloud"] = "M11,33 C5.5,33 3.5,28 6,24.5 C3.5,20 7.5,15 12,16.5 C13,10 20,7.5 24.5,11 C29,8.5 34.5,12.5 33.5,18 C37.5,20 37,28 32,30 C31,32.5 29,33 27,33 Z",
        ["leaf"] = "M20,4 C31,9 35,18 32,27 C29.5,33.5 24,36.5 20,37 C16,36.5 10.5,33.5 8,27 C5,18 9,9 20,4 Z",
    };

    public static IReadOnlyList<string> BodyNames => Bodies.Keys.ToList();

    public static IReadOnlyList<string> ExpressionNames { get; } =
        new[] { "calm", "happy", "grin", "wink", "curious", "focused", "sleepy", "surprised", "proud", "shy" };

    private static Color Shade(Color c, double f) => Color.FromRgb(
        (byte)Math.Clamp(c.R * f, 0, 255), (byte)Math.Clamp(c.G * f, 0, 255), (byte)Math.Clamp(c.B * f, 0, 255));

    private static Color Lift(Color c, double t) => Color.FromRgb(
        (byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));

    /// <summary>A mascot in the bot's colour. <paramref name="look"/> names the body, expression, features and frame.</summary>
    public static ImageSource Draw(string? colorHex, Look look)
    {
        var key = $"{colorHex}|{look.Shape}|{look.Body}|{look.Expression}|{look.Features}";
        if (Cache.TryGetValue(key, out var hit)) return hit;
        var color = Avatars.Parse(colorHex);
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 40, 40))));

        var framed = look.Shape is "circle" or "rounded" or "square";
        if (framed)
        {
            var tile = new LinearGradientBrush(Color.FromArgb(0x66, color.R, color.G, color.B), Color.FromArgb(0x26, color.R, color.G, color.B), 60);
            Geometry frame = look.Shape switch
            {
                "circle" => new EllipseGeometry(new Point(20, 20), 20, 20),
                "rounded" => new RectangleGeometry(new Rect(0, 0, 40, 40), 11, 11),
                _ => new RectangleGeometry(new Rect(0, 0, 40, 40), 3, 3),
            };
            group.Children.Add(new GeometryDrawing(tile, null, frame));
        }

        var body = new DrawingGroup();
        var fill = new LinearGradientBrush(Lift(color, 0.18), Shade(color, 0.78), new Point(0.3, 0), new Point(0.7, 1));
        var outline = new Pen(new SolidColorBrush(Shade(color, 0.62)), 1.1) { LineJoin = PenLineJoin.Round };
        var shape = Geometry.Parse(Bodies.TryGetValue(look.Body, out var path) ? path : Bodies["pebble"]);
        body.Children.Add(new GeometryDrawing(fill, outline, shape));
        // a soft highlight, so the body reads as a little object, not a flat badge
        body.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x38, 255, 255, 255)), null,
            new EllipseGeometry(new Point(14.5, 13), 4.2, 2.6)));
        Face(body, look.Expression, look.Features == "dark" ? Color.FromRgb(0x1b, 0x1d, 0x20) : Color.FromRgb(0xf6, 0xf3, 0xec));
        if (framed) body.Transform = new ScaleTransform(0.78, 0.78, 20, 21);
        group.Children.Add(body);

        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        Cache[key] = image;
        return image;
    }

    private static void Face(DrawingGroup g, string expression, Color ink)
    {
        var brush = new SolidColorBrush(ink);
        var pen = new Pen(brush, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        void Dot(double x, double y, double r) => g.Children.Add(new GeometryDrawing(brush, null, new EllipseGeometry(new Point(x, y), r, r)));
        void Stroke(string data) => g.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse(data)));
        void Fill(string data) => g.Children.Add(new GeometryDrawing(brush, null, Geometry.Parse(data)));

        switch (expression)
        {
            case "happy":
                Dot(15.5, 19, 1.7); Dot(24.5, 19, 1.7);
                Stroke("M14.5,24 Q20,29.5 25.5,24");
                break;
            case "grin":
                Stroke("M13.5,19.5 Q15.5,17 17.5,19.5"); Stroke("M22.5,19.5 Q24.5,17 26.5,19.5");
                Fill("M14,23.5 H26 Q25,30 20,30 Q15,30 14,23.5 Z");
                break;
            case "wink":
                Dot(15.5, 19, 1.7); Stroke("M22.5,19.3 H26.5");
                Stroke("M15.5,24.5 Q20,28 24.5,24.5");
                break;
            case "curious":
                Dot(15.5, 19, 2.3); Dot(24.5, 19.4, 1.4);
                Stroke("M18.5,26 A1.6,1.6 0 1 1 18.6,26");
                break;
            case "focused":
                Stroke("M13.5,19 H17.5"); Stroke("M22.5,19 H26.5"); Stroke("M13,16.5 L17.5,17.4"); Stroke("M27,16.5 L22.5,17.4");
                Stroke("M17,25.5 H23");
                break;
            case "sleepy":
                Stroke("M13.5,19 Q15.5,21 17.5,19"); Stroke("M22.5,19 Q24.5,21 26.5,19");
                Stroke("M19,26 A1.3,1.3 0 1 1 19.1,26");
                break;
            case "surprised":
                Dot(15.5, 18.5, 2.4); Dot(24.5, 18.5, 2.4);
                Stroke("M18.2,26.2 A1.9,2.2 0 1 1 18.3,26.2");
                break;
            case "proud":
                Stroke("M13.5,19.5 Q15.5,17.5 17.5,19.5"); Stroke("M22.5,19.5 Q24.5,17.5 26.5,19.5");
                Stroke("M16,25 Q21,27.5 25,23.5");
                break;
            case "shy":
                Dot(15.5, 20, 1.5); Dot(24.5, 20, 1.5);
                g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x70, 0xf0, 0x9a, 0x9a)), null, new EllipseGeometry(new Point(12, 23.5), 2.4, 1.4)));
                g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x70, 0xf0, 0x9a, 0x9a)), null, new EllipseGeometry(new Point(28, 23.5), 2.4, 1.4)));
                Stroke("M18,25.5 Q20,26.8 22,25.5");
                break;
            default: // calm
                Dot(15.5, 19, 1.7); Dot(24.5, 19, 1.7);
                Stroke("M16.5,24.5 Q20,26.5 23.5,24.5");
                break;
        }
    }

    // ---- uploaded pictures ----

    private static readonly Dictionary<string, ImageSource> Pictures = new();

    /// <summary>A picture already fetched for this bot at this version, if any.</summary>
    public static ImageSource? Picture(string botId, string? version) =>
        Pictures.TryGetValue($"{botId}|{version}", out var image) ? image : null;

    public static ImageSource? Remember(string botId, string? version, byte[] data)
    {
        try
        {
            var image = new BitmapImage();
            using var stream = new MemoryStream(data);
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 96;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            Pictures[$"{botId}|{version}"] = image;
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException)
        {
            return null; // a picture this PC cannot decode: the bot keeps its drawn look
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

public static class AvatarsFor
{
    /// <summary>
    /// How a bot is drawn everywhere in the app: its uploaded picture, its mascot, or its letter tile — whatever its
    /// look says (a picture not fetched yet shows the mascot meanwhile).
    /// </summary>
    public static ImageSource Bot(Bot? bot) => bot is null ? Avatars.Chief : Of(bot.Id, bot.Name, bot.Avatar, bot.Look);

    public static ImageSource Of(string id, string name, Avatar avatar, Look look)
    {
        if (look.Style == "image" && Mascot.Picture(id, look.ImageUpdatedAt) is { } picture) return picture;
        if (look.Style is "mascot" or "image") return Mascot.Draw(avatar.Color, look);
        return Avatars.For(avatar, name);
    }
}
