using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class DeliverablesTests
{
    public static async Task RunAsync(T t)
    {
        var library = new[] { "reports/q3.pdf", "notes/todo.md", "archive" };

        t.Equal("deliverables: a result naming a library file is found", 1,
            Deliverables.Named("Done — see reports/q3.pdf for the write-up.", library).Count);
        t.Equal("deliverables: match is case-insensitive", "notes/todo.md",
            Deliverables.Named("Updated NOTES/TODO.MD with the new items.", library)[0]);
        t.Equal("deliverables: a folder with no extension is never offered, even if named", 0,
            Deliverables.Named("Filed it under archive.", library).Count);
        t.Equal("deliverables: a file not in the library is never offered", 0,
            Deliverables.Named("See report.pdf.", library).Count);
        t.Equal("deliverables: no result text means nothing to offer", 0,
            Deliverables.Named("", library).Count);
        t.Equal("deliverables: no library loaded yet means nothing to offer, never a guess", 0,
            Deliverables.Named("See reports/q3.pdf.", null).Count);
        await Task.CompletedTask;
    }
}
