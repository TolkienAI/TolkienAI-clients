using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class ClusterClientsTests
{
    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- Cluster-clients tests (Items 10, 16, 56, 52, 13)");

        // -------------------------------------------------------------
        // Item 10: Vault first-run state & create=true sanitization
        // -------------------------------------------------------------
        var canned = new Canned()
            .On("GET /api/v1/settings/keys", 200, """{"vault_exists":false,"vault_locked":true,"keys":[],"other_secrets":[]}""")
            .On("POST /api/v1/settings/keys/unlock", 200, """{"ok":true,"vault_locked":false}""")
            .On("PUT /api/v1/settings/keys", 200, """{"ok":true}""")
            .On("POST /api/v1/providers/check", 200, """{"ok":true,"providers":[],"count":0,"now_available":[],"pickable":[]}""")
            .On("PUT /api/v1/settings/walkthrough", 200, """{"completed":true,"tools_enabled":true}""");

        using var api = new ApiClient("https://example.ts.net:8443", canned);

        var firstRunVault = await api.VaultKeysAsync("TOK");
        t.Check("Item 10: first-run vault reports Exists == false", !firstRunVault.Exists);
        t.Check("Item 10: first-run vault reports IsLocked == true", firstRunVault.IsLocked);

        var jsonAlt = JsonSerializer.Deserialize<VaultKeysResponse>("""{"exists":false,"locked":true}""");
        t.Check("Item 10: alt JSON exists:false maps to Exists == false", jsonAlt != null && !jsonAlt.Exists);

        var jsonInit = JsonSerializer.Deserialize<VaultKeysResponse>("""{"initialized":false,"locked":true}""");
        t.Check("Item 10: alt JSON initialized:false maps to Exists == false", jsonInit != null && !jsonInit.Exists);

        var jsonMsg = JsonSerializer.Deserialize<VaultKeysResponse>("""{"message":"There is no vault yet. Create one by unlocking with create=true."}""");
        t.Check("Item 10: message containing no vault maps to Exists == false", jsonMsg != null && !jsonMsg.Exists);

        // VaultErrorSanitizer checks
        var s1 = VaultErrorSanitizer.Clean("There is no vault yet. Create one by unlocking with create=true.");
        t.Check("Item 10: create=true banner sanitized away completely", !s1.Contains("create=true", StringComparison.OrdinalIgnoreCase));
        t.Check("Item 10: banner replaced with clean plain words", s1.Contains("create your vault", StringComparison.OrdinalIgnoreCase));

        var s2 = VaultErrorSanitizer.Clean("Missing parameter create = true");
        t.Check("Item 10: create = true with spaces sanitized away", !s2.Contains("create = true", StringComparison.OrdinalIgnoreCase));

        // Wire call sends create=true only on the wire
        await api.UnlockVaultAsync("TOK", "pass123", create: true);
        t.Equal("Item 10: wire unlock payload sends create:true on wire only",
            """{"passphrase":"pass123","create":true}""", canned.Seen[^1].Body);

        // -------------------------------------------------------------
        // Item 16: API vault provider key save mapping & status text
        // -------------------------------------------------------------
        // Check provider guides secret names
        t.Equal("Item 16: openai maps to OPENAI_API_KEY", "OPENAI_API_KEY", ProviderGuides.For("openai").SecretName);
        t.Equal("Item 16: openrouter maps to OPENROUTER_API_KEY", "OPENROUTER_API_KEY", ProviderGuides.For("openrouter").SecretName);
        t.Equal("Item 16: deepseek maps to DEEPSEEK_API_KEY", "DEEPSEEK_API_KEY", ProviderGuides.For("deepseek").SecretName);
        t.Equal("Item 16: groq maps to GROQ_API_KEY", "GROQ_API_KEY", ProviderGuides.For("groq").SecretName);
        t.Equal("Item 16: cerebras maps to CEREBRAS_API_KEY", "CEREBRAS_API_KEY", ProviderGuides.For("cerebras").SecretName);
        t.Equal("Item 16: muse maps to MODEL_API_KEY", "MODEL_API_KEY", ProviderGuides.For("muse").SecretName);
        t.Equal("Item 16: ollama maps to OLLAMA_API_KEY", "OLLAMA_API_KEY", ProviderGuides.For("ollama").SecretName);
        t.Equal("Item 16: grok maps to XAI_API_KEY", "XAI_API_KEY", ProviderGuides.For("grok").SecretName);
        t.Equal("Item 16: xai maps to XAI_API_KEY", "XAI_API_KEY", ProviderGuides.For("xai").SecretName);
        t.Equal("Item 16: kimi maps to MOONSHOT_API_KEY", "MOONSHOT_API_KEY", ProviderGuides.For("kimi").SecretName);
        t.Equal("Item 16: moonshot maps to MOONSHOT_API_KEY", "MOONSHOT_API_KEY", ProviderGuides.For("moonshot").SecretName);
        t.Equal("Item 16: elevenlabs maps to ELEVENLABS_API_KEY", "ELEVENLABS_API_KEY", ProviderGuides.For("elevenlabs").SecretName);
        t.Equal("Item 16: fishaudio maps to FISHAUDIO_API_KEY", "FISHAUDIO_API_KEY", ProviderGuides.For("fishaudio").SecretName);

        // Save key with provider and secret name
        await api.SaveVaultKeyAsync("TOK", "deepseek", "sk-deep-123", secretName: "DEEPSEEK_API_KEY");
        t.Check("Item 16: deepseek save payload includes provider and secret_name",
            canned.Seen[^1].Body.Contains("\"provider\":\"deepseek\"") &&
            canned.Seen[^1].Body.Contains("\"name\":\"DEEPSEEK_API_KEY\"") &&
            canned.Seen[^1].Body.Contains("\"secret_name\":\"DEEPSEEK_API_KEY\"") &&
            canned.Seen[^1].Body.Contains("\"key\":\"sk-deep-123\""));

        // Ping providers check
        await api.CheckProvidersAsync("TOK");
        t.Equal("Item 16: check providers endpoint pinged", ("POST", "/api/v1/providers/check"),
            (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery));

        // Friendly status text sanitizer
        var b1 = BrainStatusSanitizer.Sanitize("OPENAI_API_KEY is not in the secrets file");
        t.Equal("Item 16: raw secrets file error sanitized to plain words", "Key not set yet — add in API keys (vault)", b1);

        var b2 = BrainStatusSanitizer.Sanitize("Add OPENAI_API_KEY=... to ~/.tolkienai/secrets.env (mode 600).");
        t.Equal("Item 16: mode 600 instruction sanitized to plain words", "Open API keys (vault) to save your key.", b2);

        // -------------------------------------------------------------
        // Item 56: Walkthrough 'Finish and turn tools on'
        // -------------------------------------------------------------
        var finishState = await api.CompleteWalkthroughAsync("TOK");
        t.Check("Item 56: walkthrough completed and tools enabled", finishState.Completed && finishState.ToolsEnabled);

        // Nested walkthrough support
        var nestedState = JsonSerializer.Deserialize<WalkthroughState>("""{"walkthrough":{"completed":true,"tools_enabled":true,"default_tools":["web_search"]}}""");
        t.Check("Item 56: nested walkthrough parsed properly", nestedState != null && nestedState.Completed && nestedState.ToolsEnabled && nestedState.DefaultTools.Contains("web_search"));

        // -------------------------------------------------------------
        // Item 52: Chief distinct default soul
        // -------------------------------------------------------------
        t.Check("Item 52: Chief distinct default soul is defined and non-empty",
            !string.IsNullOrWhiteSpace(DefaultSoul.ChiefText));
        t.Check("Item 52: Chief default soul starts with coordinator framing",
            DefaultSoul.ChiefText.StartsWith("Steward and coordinator of your team", StringComparison.OrdinalIgnoreCase));
        t.Check("Item 52: Chief default soul is distinct from bot default soul",
            DefaultSoul.ChiefText != DefaultSoul.Text);

        // -------------------------------------------------------------
        // Item 13: Bot creation ability toggles
        // -------------------------------------------------------------
        var bfEmpty = new BotFields(Name: "Scout", Tools: new List<string>());
        var bodyEmpty = bfEmpty.ToBody();
        t.Check("Item 13: bot creation with empty tools sends empty tools array",
            bodyEmpty.ContainsKey("tools") && ((Array)bodyEmpty["tools"]!).Length == 0);

        var bfSelected = new BotFields(Name: "Scout", Tools: new[] { "web_search", "run_command" });
        var bodySelected = bfSelected.ToBody();
        t.Check("Item 13: bot creation with selected tools sends chosen tools",
            bodySelected.ContainsKey("tools") && ((Array)bodySelected["tools"]!).Length == 2);
    }
}
