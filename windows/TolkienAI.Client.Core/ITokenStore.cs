namespace TolkienAI.Client;

/// <summary>
/// Where the pairing lives. The Windows implementation keeps the token in
/// Windows Credential Manager; nothing in this library writes it to a file.
/// </summary>
public interface ITokenStore
{
    /// <summary>Null when this machine is not paired.</summary>
    Pairing? Load();
    void Save(Pairing pairing);
    void Clear();
}

public sealed record Pairing(string BaseUrl, string NodeId, string Token)
{
    // A record's generated ToString would print the token.
    public override string ToString() => $"Pairing {{ BaseUrl = {BaseUrl}, NodeId = {NodeId} }}";
}
