using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class FixPassTests
{
    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- Nov 22 fix-pass core tests (vault, QR, pair code, bot names, abilities)");

        // 1. Vault contract (vault_exists, vault_locked, keys, other_secrets, unlock create)
        var canned = new Canned()
            .On("GET /api/v1/settings/keys", 200, """
                {
                  "ok": true,
                  "vault_exists": false,
                  "vault_locked": true,
                  "keys": [
                    {"provider": "anthropic", "label": "Anthropic", "configured": false, "env_var": "ANTHROPIC_API_KEY"},
                    {"provider": "gemini", "label": "Google Gemini", "configured": true, "env_var": "GEMINI_API_KEY"}
                  ],
                  "other_secrets": [
                    {"name": "ELEVENLABS_API_KEY", "configured": true}
                  ]
                }
                """)
            .On("POST /api/v1/settings/keys/unlock", 200, """{"ok":true,"vault_locked":false}""")
            .On("PUT /api/v1/settings/keys", 200, """{"ok":true}""")
            .On("DELETE /api/v1/settings/keys/anthropic", 200, """{"ok":true}""")
            .On("DELETE /api/v1/settings/keys", 200, """{"ok":true}""")
            .On("POST /api/v1/pair/code", 200, """{"ok":true,"code":"4ZJB-SPUW","ttl_s":600,"expires_at":"2026-11-23T12:00:00Z","name":"Phone"}""")
            .On("GET /api/v1/bots", 200, """
                {
                  "ok": true,
                  "bots": [
                    {
                      "id": "roam",
                      "name": "Roam",
                      "role": "Researcher",
                      "abilities": {"web_search": false, "web_fetch": false},
                      "first_run": true
                    }
                  ]
                }
                """);

        using var api = new ApiClient("https://example.ts.net:8443", canned);

        var vk = await api.VaultKeysAsync("TOK");
        t.Equal("vault_exists=false and vault_locked=true parsed cleanly", (false, true), (vk.VaultExists, vk.VaultLocked));
        t.Equal("vault keys and other_secrets parsed", (2, 1, "ELEVENLABS_API_KEY"), (vk.Keys.Count, vk.OtherSecrets.Count, vk.OtherSecrets[0].Name));

        await api.UnlockVaultAsync("TOK", "correct-horse-battery", create: true);
        t.Equal("first-run create sends create=true on the wire only",
            """{"passphrase":"correct-horse-battery","create":true}""", canned.Seen[^1].Body);

        await api.UnlockVaultAsync("TOK", "correct-horse-battery", create: false);
        t.Equal("regular unlock omits create",
            """{"passphrase":"correct-horse-battery"}""", canned.Seen[^1].Body);

        await api.SaveVaultKeyAsync("TOK", "anthropic", "sk-ant-test");
        t.Equal("LLM provider key saves by provider", """{"provider":"anthropic","key":"sk-ant-test"}""", canned.Seen[^1].Body);

        await api.SaveVaultKeyAsync("TOK", "elevenlabs", "sk-11-test", secretName: "ELEVENLABS_API_KEY");
        t.Equal("voice key saves by secret name", """{"name":"ELEVENLABS_API_KEY","key":"sk-11-test"}""", canned.Seen[^1].Body);

        await api.DeleteVaultKeyAsync("TOK", "anthropic");
        t.Equal("provider key delete hits /settings/keys/{provider}", "/api/v1/settings/keys/anthropic", canned.Seen[^1].PathAndQuery);

        await api.DeleteVaultKeyAsync("TOK", "elevenlabs", secretName: "ELEVENLABS_API_KEY");
        t.Equal("named secret delete sends name in body", """{"name":"ELEVENLABS_API_KEY"}""", canned.Seen[^1].Body);

        // 2. VaultErrorSanitizer strips create=true from user-facing messages
        var cleaned = VaultErrorSanitizer.Clean("vault missing; pass create=true to initialize");
        t.Check("sanitizer removes create=true completely", !cleaned.Contains("create=true", StringComparison.OrdinalIgnoreCase));
        t.Check("sanitizer replaces with helpful guidance", cleaned.Contains("create your vault", StringComparison.OrdinalIgnoreCase));
        t.Equal("sanitizer preserves ordinary errors", "Wrong passphrase.", VaultErrorSanitizer.Clean("  Wrong passphrase.  "));

        // 3. ProviderGuides
        var anth = ProviderGuides.For("anthropic");
        t.Check("anthropic guide has console URL and steps", anth.ConsoleUrl.Contains("anthropic.com") && anth.Steps.Count >= 3);
        var eleven = ProviderGuides.For("elevenlabs");
        t.Check("elevenlabs guide saves by secret name", eleven.SaveBySecretName && eleven.SecretName == "ELEVENLABS_API_KEY");
        var custom = ProviderGuides.For("my-custom");
        t.Equal("unknown provider gets sensible env var name", "MY_CUSTOM_API_KEY", custom.SecretName);

        // 4. Pair code endpoint + QR encoder
        var pc = await api.RequestPairCodeAsync("TOK", "Phone");
        t.Equal("pair code parsed from POST /api/v1/pair/code", ("4ZJB-SPUW", 600), (pc.Code, pc.TtlSeconds));
        var pairUrl = QrCodeEncoder.PairingUrl("https://hermes.ts.net:8443/", "4zjb-spuw", "My Phone");
        t.Equal("pairing URL matches Android PairingPayloadParser contract",
            "https://hermes.ts.net:8443/?code=4ZJB-SPUW&name=My%20Phone", pairUrl);

        var qr = QrCodeEncoder.Encode(pairUrl);
        int size = qr.GetLength(0);
        t.Check("QR matrix is square and at least 21x21", size == qr.GetLength(1) && size >= 21 && (size - 17) % 4 == 0);
        // Top-left 7x7 finder pattern border & center check
        bool finderOk = qr[0, 0] && qr[0, 6] && qr[6, 0] && qr[6, 6] && qr[3, 3] && !qr[1, 1] && !qr[1, 5];
        t.Check("QR top-left finder pattern is valid", finderOk);
        bool topRightOk = qr[0, size - 7] && qr[0, size - 1] && qr[3, size - 4] && !qr[1, size - 6];
        t.Check("QR top-right finder pattern is valid", topRightOk);
        bool bottomLeftOk = qr[size - 7, 0] && qr[size - 1, 0] && qr[size - 4, 3] && !qr[size - 6, 1];
        t.Check("QR bottom-left finder pattern is valid", bottomLeftOk);

        // 5. BotNameSuggester (Roam -> Roam2 -> Roam3)
        t.Equal("unused starter name stays unchanged", "Roam", BotNameSuggester.NextAvailable("Roam", new[] { "Wren" }));
        t.Equal("duplicate starter name becomes Roam2", "Roam2", BotNameSuggester.NextAvailable("Roam", new[] { "roam", "Wren" }));
        t.Equal("second duplicate becomes Roam3", "Roam3", BotNameSuggester.NextAvailable("Roam", new[] { "Roam", "Roam2" }));
        t.Check("BotNameSuggester.Exists is case-insensitive", BotNameSuggester.Exists("ROAM", new[] { "Roam" }));

        // 6. BasicAbilityCatalog & Bot abilities/first_run
        var bots = await api.BotsAsync("TOK");
        t.Equal("bot abilities and first_run parsed from /api/v1/bots",
            (2, false, true), (bots.Bots[0].Abilities.Count, bots.Bots[0].Abilities["web_search"], bots.Bots[0].FirstRun));
        var catalog = BasicAbilityCatalog.For(bots.Bots[0].Abilities.Keys);
        t.Equal("catalog maps web_search and web_fetch cleanly",
            ("Web search", "Read web pages"), (catalog[0].Title, catalog[1].Title));
        var fallbackCatalog = BasicAbilityCatalog.For(Array.Empty<string>());
        t.Equal("empty abilities falls back to web_search", "web_search", fallbackCatalog[0].Id);
    }
}
