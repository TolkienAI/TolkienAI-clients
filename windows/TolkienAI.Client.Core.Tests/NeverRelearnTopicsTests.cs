using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class NeverRelearnTopicsTests
{
    public static Task RunAsync(T t)
    {
        t.Equal("never-relearn: trims and lowercases", "my-clients", NeverRelearnTopics.Normalize("  My-Clients  "));
        t.Equal("never-relearn: different case/spacing still matches", NeverRelearnTopics.Normalize("CLIENTS"), NeverRelearnTopics.Normalize("  clients  "));
        return Task.CompletedTask;
    }
}
