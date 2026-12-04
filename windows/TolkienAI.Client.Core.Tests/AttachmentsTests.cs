using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class AttachmentsTests
{
    public static async Task RunAsync(T t)
    {
        // Validation rules
        var empty = Array.Empty<ChatAttachment>();
        t.Check("attachments: empty file rejected with guidance",
            AttachmentRules.ValidateAdd(empty, "notes.txt", "text/plain", 0) is { Length: > 0 });
        t.Check("attachments: >10MB file rejected",
            AttachmentRules.ValidateAdd(empty, "huge.png", "image/png", AttachmentRules.MaxFileBytes + 1) is { Length: > 0 });
        t.Check("attachments: valid 1KB file accepted",
            AttachmentRules.ValidateAdd(empty, "notes.txt", "text/plain", 1024) is null);

        var four = Enumerable.Range(1, 4)
            .Select(i => new ChatAttachment($"a{i}", $"f{i}.txt", "text/plain", 100, "YQ=="))
            .ToList();
        t.Check("attachments: 5th file rejected (max 4)",
            AttachmentRules.ValidateAdd(four, "f5.txt", "text/plain", 100) is { Length: > 0 });

        var bigTwo = new[]
        {
            new ChatAttachment("b1", "a.bin", "application/octet-stream", 10L * 1024 * 1024, "AA=="),
            new ChatAttachment("b2", "b.bin", "application/octet-stream", 10L * 1024 * 1024, "AA=="),
        };
        t.Check("attachments: >20MB total rejected",
            AttachmentRules.ValidateAdd(bigTwo, "c.txt", "text/plain", 1024) is { Length: > 0 });

        // ReadUserPickedFile on real temp files
        var tmpDir = Path.Combine(Path.GetTempPath(), "tolkienai-att-test-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmpDir);
        try
        {
            var txtPath = Path.Combine(tmpDir, "hello.md");
            File.WriteAllText(txtPath, "# Hello\nBody text");
            var (txtAtt, txtErr) = AttachmentRules.ReadUserPickedFile(txtPath, empty);
            t.Check("attachments: reads picked markdown file without error", txtErr is null && txtAtt is not null);
            t.Equal("attachments: markdown MIME type", "text/markdown", txtAtt?.MimeType);
            t.Equal("attachments: text badge is FILE", "FILE", txtAtt?.KindBadge);
            t.Check("attachments: text preview captured", txtAtt?.TextPreview?.Contains("# Hello") == true);

            var pngPath = Path.Combine(tmpDir, "pic.png");
            File.WriteAllBytes(pngPath, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
            var (pngAtt, pngErr) = AttachmentRules.ReadUserPickedFile(pngPath, empty);
            t.Check("attachments: reads picked PNG file", pngErr is null && pngAtt is not null);
            t.Check("attachments: PNG detected as image", pngAtt?.IsImage == true && pngAtt.KindBadge == "IMG");

            var emptyPath = Path.Combine(tmpDir, "empty.txt");
            File.WriteAllBytes(emptyPath, Array.Empty<byte>());
            var (empAtt, empErr) = AttachmentRules.ReadUserPickedFile(emptyPath, empty);
            t.Check("attachments: empty disk file rejected", empAtt is null && empErr is not null);

            // Outgoing summary and text fallback
            var summary = AttachmentRules.FormatOutgoingSummary("Check this", new[] { txtAtt!, pngAtt! });
            t.Check("attachments: summary lists file & image tags",
                summary.Contains("[File: hello.md") && summary.Contains("[Image: pic.png") && summary.Contains("Check this"));
            var fallback = AttachmentRules.BuildTextFallback("Check this", new[] { txtAtt!, pngAtt! });
            t.Check("attachments: text fallback inlines markdown and tags binary image",
                fallback.Contains("--- Attached file: hello.md ---") && fallback.Contains("# Hello") && fallback.Contains("[Attachment staged (IMG): pic.png"));

            // VisionModelResolver
            var brains = new Dictionary<string, BrainStatus>
            {
                ["text-only"] = new() { Label = "Llama Text", Model = "llama-3.1-8b", State = "ready" },
                ["vision-one"] = new() { Label = "Gemini Vision", Model = "gemini-2.5-flash", State = "ready" },
            };
            var dNoImg = VisionModelResolver.Resolve(new[] { txtAtt! }, "text-only", "text-only", brains);
            t.Equal("vision: not needed for text-only attachments", VisionState.NotNeeded, dNoImg.State);

            var dAuto = VisionModelResolver.Resolve(new[] { pngAtt! }, "text-only", "text-only", brains);
            t.Equal("vision: auto-switches to ready vision brain", VisionState.AutoSwitched, dAuto.State);
            t.Equal("vision: auto-switched brain key", "vision-one", dAuto.EffectiveBrain);

            var dReady = VisionModelResolver.Resolve(new[] { pngAtt! }, "vision-one", "text-only", brains);
            t.Equal("vision: active ready when already vision brain", VisionState.ActiveReady, dReady.State);

            var textOnlyMap = new Dictionary<string, BrainStatus>
            {
                ["text-only"] = new() { Label = "Llama Text", Model = "llama-3.1-8b", State = "ready", SupportsVision = false },
            };
            var dMissing = VisionModelResolver.Resolve(new[] { pngAtt! }, "text-only", "text-only", textOnlyMap);
            t.Equal("vision: missing when no vision brain ready", VisionState.MissingVisionModel, dMissing.State);

            // Wire contract on ApiClient.ChatAsync and AssignTaskAsync
            var canned = new Canned()
                .On("POST /api/v1/chat", 200, """{"reply":"Got your file","turn_id":"t-1","brain":"vision-one"}""")
                .On("POST /api/v1/bots/wren/tasks", 200, """{"chief":"Queued","task":{"id":"task-1","bot":"wren","bot_name":"Wren","thread":"th-1","status":"queued"}}""");
            using var api = new ApiClient("http://100.64.0.1:8787", canned);

            await api.ChatAsync("tok", "win-1", "Inspect", brain: "vision-one", attachments: new[] { pngAtt! });
            var chatBody = canned.Seen[^1].Body;
            using (var doc = JsonDocument.Parse(chatBody))
            {
                var arr = doc.RootElement.GetProperty("attachments");
                t.Equal("wire: ChatAsync sends 1 attachment", 1, arr.GetArrayLength());
                var first = arr[0];
                t.Equal("wire: attachment name", "pic.png", first.GetProperty("name").GetString());
                t.Equal("wire: attachment mime_type", "image/png", first.GetProperty("mime_type").GetString());
                t.Equal("wire: attachment size_bytes", 8L, first.GetProperty("size_bytes").GetInt64());
                t.Equal("wire: attachment data_base64", pngAtt!.Base64Data, first.GetProperty("data_base64").GetString());
            }

            await api.AssignTaskAsync("tok", "wren", "Inspect", attachments: new[] { txtAtt! });
            var taskBody = canned.Seen[^1].Body;
            using (var doc = JsonDocument.Parse(taskBody))
            {
                var arr = doc.RootElement.GetProperty("attachments");
                t.Equal("wire: AssignTaskAsync sends 1 attachment", 1, arr.GetArrayLength());
                t.Equal("wire: task attachment name", "hello.md", arr[0].GetProperty("name").GetString());
            }
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }

        // ChatItem carries its sent attachments for the UI to render as chips.
        var bare = new ChatItem(ChatItemKind.Message, "m1") { FromOwner = true, Text = "hi" };
        t.Check("ChatItem: Attachments defaults to empty", bare.Attachments.Count == 0);
        var withFile = bare with { Attachments = new[] { new ChatAttachment("a1", "f.txt", "text/plain", 2, "aGk=") } };
        t.Check("ChatItem: Attachments round-trips", withFile.Attachments.Count == 1 && withFile.Attachments[0].Name == "f.txt");
        t.Check("ChatItem: original record unaffected by the 'with' copy", bare.Attachments.Count == 0);
    }
}
