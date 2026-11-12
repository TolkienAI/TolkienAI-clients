namespace TolkienAI.Client;

/// <summary>
/// Tailnet-only rule, enforced before any request is made.
/// Allowed: https://name.ts.net, or http(s) to a 100.64.0.0/10 address.
/// </summary>
public static class BaseUrlGuard
{
    /// <summary>Returns the normalised base address or throws ArgumentException with the reason.</summary>
    public static Uri Check(string raw)
    {
        var text = (raw ?? "").Trim().TrimEnd('/');
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
            throw new ArgumentException("Not a valid address.");
        var host = uri.Host.ToLowerInvariant();
        var tailnetIp = IsTailnetIp(host);
        var tailnetName = host.EndsWith(".ts.net", StringComparison.Ordinal);
        if (uri.Scheme == Uri.UriSchemeHttps && (tailnetName || tailnetIp)) return uri;
        if (uri.Scheme == Uri.UriSchemeHttp && tailnetIp) return uri;
        if (uri.Scheme == Uri.UriSchemeHttp && tailnetName)
            throw new ArgumentException("Use https:// with a .ts.net name.");
        throw new ArgumentException("Only tailnet addresses are allowed (https://….ts.net or 100.64–100.127.x.x).");
    }

    public static bool IsTailnetIp(string host)
    {
        var parts = host.Split('.');
        if (parts.Length != 4) return false;
        var n = new int[4];
        for (var i = 0; i < 4; i++)
            if (!int.TryParse(parts[i], out n[i]) || n[i] < 0 || n[i] > 255) return false;
        return n[0] == 100 && n[1] >= 64 && n[1] <= 127;
    }
}
