namespace TolkienAI.Client;

public sealed partial class ApiClient
{
    /// <summary>Gets the owner-wide first-run state. Service job #53 owns this endpoint.</summary>
    public Task<WalkthroughState> WalkthroughAsync(string token, CancellationToken ct = default) =>
        SendAsync<WalkthroughState>(HttpMethod.Get, "/api/v1/settings/walkthrough", token, null, DefaultTimeout, ct);

    /// <summary>
    /// Records completion and turns tools on. This is deliberately one service-side action so an
    /// unpaired client cannot claim that tools were enabled when it only changed a local preference.
    /// </summary>
    public Task<WalkthroughState> CompleteWalkthroughAsync(string token, CancellationToken ct = default) =>
        SendAsync<WalkthroughState>(HttpMethod.Put, "/api/v1/settings/walkthrough", token,
            new Dictionary<string, object> { ["completed"] = true, ["tools_enabled"] = true }, DefaultTimeout, ct);
}
