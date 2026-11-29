using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TolkienAI.Client;

namespace TolkienAI.Windows;

internal sealed record LocalPhonePairInfo(
    string Code,
    int TtlSeconds,
    string QrBaseUrl,
    bool TailscaleReady,
    string PlainGuidance);

/// <summary>
/// Single-machine helper for an installed TolkienAI copy: starts/checks the bundled Windows service,
/// pairs this PC without a terminal, mints in-memory phone pairing QR codes, and configures local Ollama
/// or default cloud brains cleanly. Every background tool call runs windowless (CreateNoWindow = true).
/// </summary>
internal static class LocalServiceBridge
{
    private static readonly Regex PairCodeLine = new(@"Pairing code:\s+([A-Z0-9]{4}-[A-Z0-9]{4})", RegexOptions.Compiled);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Allows headless UI tests to simulate local single-machine availability without touching the machine.</summary>
    internal static Func<string, Task<LocalPhonePairInfo>>? TestMintPhoneCodeOverride { get; set; }
    internal static Func<Task<OllamaDetectionResult>>? TestDetectOllamaOverride { get; set; }
    internal static Func<string, Task>? TestConfigureOllamaOverride { get; set; }

    public static bool HasInstalledLocalService => InstallRuntimeConfig.Current.HasBundledService;

    public static async Task<bool> IsLocalServiceHealthyAsync(CancellationToken ct = default)
    {
        try
        {
            using var client = new ApiClient(InstallRuntimeConfig.Current.LocalServiceUri.ToString());
            var health = await client.HealthAsync(ct);
            return health.ValueKind == JsonValueKind.Object
                && health.TryGetProperty("ok", out var ok)
                && ok.ValueKind == JsonValueKind.True;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static async Task EnsureServiceRunningAsync(CancellationToken ct = default)
    {
        if (await IsLocalServiceHealthyAsync(ct)) return;

        var cfg = InstallRuntimeConfig.Current;
        if (!string.IsNullOrWhiteSpace(cfg.ServiceHostExe) && File.Exists(cfg.ServiceHostExe))
        {
            var args = string.IsNullOrWhiteSpace(cfg.InstallRoot) ? new[] { "start" } : new[] { "start", "--root", cfg.InstallRoot! };
            await RunHiddenAsync(cfg.ServiceHostExe!, args, Path.GetDirectoryName(cfg.ServiceHostExe!)!, null, 15, ct);
        }

        for (var i = 0; i < 30; i++)
        {
            if (await IsLocalServiceHealthyAsync(ct)) return;
            await Task.Delay(400, ct);
        }

        throw new InvalidOperationException("TolkienAI's background service on this computer is still starting. Wait a few seconds and click Start setup again.");
    }

    public static async Task<(ApiClient Client, Pairing Pairing)> PairThisPcAsync(
        ITokenStore store,
        string? ownerName,
        CancellationToken ct = default)
    {
        var cfg = InstallRuntimeConfig.Current;
        if (!cfg.HasBundledService)
            throw new InvalidOperationException("The local TolkienAI service files were not found in this installation. Re-run the TolkienAI installer to repair them.");

        var cleanOwner = (ownerName ?? "").Trim();
        var ownerChanged = false;
        if (cleanOwner.Length > 0)
            ownerChanged = UpdateUserConfigJson(cleanOwner, null, null);

        await EnsureServiceRunningAsync(ct);
        if (ownerChanged)
            await ReloadManagedServiceAsync(ct);

        var friendlyPc = string.IsNullOrWhiteSpace(Environment.MachineName) ? "This PC" : Environment.MachineName;
        var (exit, stdout, _) = await RunTolkienAiCliAsync(new[] { "pair", "--no-qr", "--name", friendlyPc }, 20, ct);
        var match = PairCodeLine.Match(stdout);
        if (exit != 0 || !match.Success)
            throw new InvalidOperationException("Could not create a local setup code on this computer yet. Wait a moment and try again.");

        var oneTimeCode = match.Groups[1].Value;
        var baseUrl = cfg.LocalServiceUri.ToString().TrimEnd('/');
        var client = new ApiClient(baseUrl);
        try
        {
            var res = await client.PairAsync(oneTimeCode, friendlyPc, ct);
            var pairing = new Pairing(baseUrl, res.NodeId, res.Token);
            store.Save(pairing);
            return (client, pairing);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public static async Task<LocalPhonePairInfo> MintPhoneCodeAsync(string deviceName, string fallbackBaseUrl, CancellationToken ct = default)
    {
        var cleanDevice = string.IsNullOrWhiteSpace(deviceName) ? "My Phone" : deviceName.Trim();
        if (TestMintPhoneCodeOverride is not null)
            return await TestMintPhoneCodeOverride(cleanDevice);

        var cfg = InstallRuntimeConfig.Current;
        if (!cfg.HasBundledService)
            throw new InvalidOperationException("Open TolkienAI on the computer running your service to generate a new phone code.");

        var (exit, stdout, _) = await RunTolkienAiCliAsync(new[] { "pair", "--no-qr", "--name", cleanDevice }, 20, ct);
        var match = PairCodeLine.Match(stdout);
        if (exit != 0 || !match.Success)
            throw new InvalidOperationException("Could not prepare a phone pairing code right now. Please try again.");

        var code = match.Groups[1].Value;
        var (tsReady, tsUrl) = await ProbeTailscaleShareUrlAsync(cfg.Port > 0 ? cfg.Port : 8787, ct);
        var qrBase = tsReady && !string.IsNullOrWhiteSpace(tsUrl) ? tsUrl! : fallbackBaseUrl;
        var guidance = tsReady
            ? "Scan this QR code from the TolkienAI app on your phone while both devices are signed in to your Tailscale account."
            : "Your one-time code is ready. For your phone to reach this computer safely from anywhere, make sure Tailscale is installed and signed in on both devices, or skip for now and pair your phone anytime later.";

        return new LocalPhonePairInfo(code, 600, qrBase, tsReady, guidance);
    }

    public static Task<OllamaDetectionResult> DetectOllamaAsync(CancellationToken ct = default)
    {
        if (TestDetectOllamaOverride is not null)
            return TestDetectOllamaOverride();
        return OllamaClientProber.ProbeAsync(FindOllamaExe() is not null, null, ct);
    }

    public static async Task<OllamaDetectionResult> StartOllamaAndDetectAsync(CancellationToken ct = default)
    {
        var exe = FindOllamaExe();
        if (exe is not null)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, "serve")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory,
                };
                Process.Start(psi);
            }
            catch (Exception)
            {
            }

            for (var i = 0; i < 15; i++)
            {
                await Task.Delay(400, ct);
                var check = await DetectOllamaAsync(ct);
                if (check.IsRunning) return check;
            }
        }
        return await DetectOllamaAsync(ct);
    }

    public static async Task ConfigureLocalOllamaAsync(ApiClient client, string token, string modelName, CancellationToken ct = default)
    {
        var chosen = string.IsNullOrWhiteSpace(modelName) ? "gemma4:12b" : modelName.Trim();
        if (TestConfigureOllamaOverride is not null)
        {
            await TestConfigureOllamaOverride(chosen);
            return;
        }

        if (HasInstalledLocalService)
        {
            EnsureSecretLine("OLLAMA_API_KEY", "ollama");
            await RunTolkienAiCliAsync(new[] { "secure-secrets" }, 15, ct);
            UpdateUserConfigJson(null, "ollama", chosen);
            await ReloadManagedServiceAsync(ct);
        }

        try { await client.SaveVaultKeyAsync(token, "ollama", "ollama", "OLLAMA_API_KEY", ct); }
        catch (ApiException) { /* Vault may not be created/unlocked; local secrets.env switch already enabled Ollama. */ }

        try { await client.CheckProvidersAsync(token, ct); } catch (ApiException) { }
        try { await client.EditBotAsync(token, "chief", new BotFields(Brain: "ollama"), ct); } catch (ApiException) { }
    }

    public static async Task SetPreferredCloudBrainAsync(ApiClient client, string token, string providerId, CancellationToken ct = default)
    {
        var mappedBrain = providerId.ToLowerInvariant() switch
        {
            "google" => "gemini",
            "anthropic" => "claude",
            "xai" => "grok",
            "moonshot" => "kimi",
            _ => providerId.ToLowerInvariant(),
        };

        if (HasInstalledLocalService && mappedBrain is "gemini" or "openai" or "openrouter" or "deepseek" or "groq" or "cerebras" or "muse")
        {
            UpdateUserConfigJson(null, mappedBrain, null);
        }

        // PUT /api/v1/settings/keys already publishes newly ready providers immediately; set chief's preferred brain.
        try { await client.EditBotAsync(token, "chief", new BotFields(Brain: mappedBrain), ct); } catch (ApiException) { }
    }

    private static bool UpdateUserConfigJson(string? ownerName, string? defaultBrain, string? ollamaModel)
    {
        var dataDir = InstallRuntimeConfig.Current.EffectiveDataDir;
        Directory.CreateDirectory(dataDir);
        var configPath = Path.Combine(dataDir, "config.json");
        JsonObject root;
        try
        {
            root = File.Exists(configPath)
                ? (JsonNode.Parse(File.ReadAllText(configPath)) as JsonObject ?? new JsonObject())
                : new JsonObject();
        }
        catch (Exception)
        {
            root = new JsonObject();
        }

        var before = root.ToJsonString();
        if (!string.IsNullOrWhiteSpace(ownerName))
        {
            var owner = root["owner"] as JsonObject ?? new JsonObject();
            owner["name"] = ownerName.Trim();
            root["owner"] = owner;
        }
        if (!string.IsNullOrWhiteSpace(defaultBrain))
        {
            var agent = root["agent"] as JsonObject ?? new JsonObject();
            agent["default_brain"] = defaultBrain.Trim();
            root["agent"] = agent;
        }
        if (!string.IsNullOrWhiteSpace(ollamaModel))
        {
            var brains = root["brains"] as JsonObject ?? new JsonObject();
            var ollama = brains["ollama"] as JsonObject ?? new JsonObject();
            ollama["kind"] = "standard";
            ollama["enabled"] = true;
            ollama["model"] = ollamaModel.Trim();
            ollama["timeout_s"] = 300;
            brains["ollama"] = ollama;
            root["brains"] = brains;
        }

        var after = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        if (before == root.ToJsonString()) return false;
        File.WriteAllText(configPath, after, Utf8NoBom);
        return true;
    }

    private static void EnsureSecretLine(string keyName, string value)
    {
        var dataDir = InstallRuntimeConfig.Current.EffectiveDataDir;
        Directory.CreateDirectory(dataDir);
        var secretsPath = Path.Combine(dataDir, "secrets.env");
        var lines = File.Exists(secretsPath)
            ? File.ReadAllLines(secretsPath).ToList()
            : new List<string>();

        var prefix = keyName + "=";
        var replaced = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].TrimStart().StartsWith(prefix, StringComparison.Ordinal))
            {
                lines[i] = prefix + value;
                replaced = true;
            }
        }
        if (!replaced) lines.Add(prefix + value);
        File.WriteAllText(secretsPath, string.Join(Environment.NewLine, lines) + Environment.NewLine, Utf8NoBom);
    }

    private static async Task ReloadManagedServiceAsync(CancellationToken ct)
    {
        var cfg = InstallRuntimeConfig.Current;
        if (string.IsNullOrWhiteSpace(cfg.ServiceHostExe) || !File.Exists(cfg.ServiceHostExe)) return;
        var args = string.IsNullOrWhiteSpace(cfg.InstallRoot) ? new[] { "reload" } : new[] { "reload", "--root", cfg.InstallRoot! };
        await RunHiddenAsync(cfg.ServiceHostExe!, args, Path.GetDirectoryName(cfg.ServiceHostExe!)!, null, 15, ct);
        for (var i = 0; i < 25; i++)
        {
            if (await IsLocalServiceHealthyAsync(ct)) return;
            await Task.Delay(350, ct);
        }
    }

    private static string? FindOllamaExe()
    {
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe");
        if (File.Exists(local)) return local;
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), "ollama.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch (Exception) { }
        }
        return null;
    }

    private static async Task<(bool Ready, string? Url)> ProbeTailscaleShareUrlAsync(int port, CancellationToken ct)
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale", "tailscale.exe"),
            "tailscale.exe",
        };
        foreach (var exe in candidates)
        {
            if (exe.Contains(Path.DirectorySeparatorChar) && !File.Exists(exe)) continue;
            try
            {
                var (exit, stdout, _) = await RunHiddenAsync(exe, new[] { "status", "--json" }, AppContext.BaseDirectory, null, 5, ct);
                if (exit != 0 || string.IsNullOrWhiteSpace(stdout)) continue;
                using var doc = JsonDocument.Parse(stdout);
                var state = doc.RootElement.TryGetProperty("BackendState", out var bs) ? bs.GetString() : "";
                if (!string.Equals(state, "Running", StringComparison.OrdinalIgnoreCase))
                    return (false, null);
                if (doc.RootElement.TryGetProperty("Self", out var selfObj) && selfObj.ValueKind == JsonValueKind.Object)
                {
                    var dns = selfObj.TryGetProperty("DNSName", out var d) ? (d.GetString() ?? "").Trim().TrimEnd('.') : "";
                    if (dns.EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase))
                        return (true, new UriBuilder("https", dns, 8443).Uri.ToString().TrimEnd('/'));
                    if (selfObj.TryGetProperty("TailscaleIPs", out var ips) && ips.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in ips.EnumerateArray())
                        {
                            var ip = (item.GetString() ?? "").Trim();
                            if (BaseUrlGuard.IsTailnetIp(ip))
                                return (true, new UriBuilder("http", ip, port).Uri.ToString().TrimEnd('/'));
                        }
                    }
                }
            }
            catch (Exception) { }
        }
        return (false, null);
    }

    private static Task<(int ExitCode, string Stdout, string Stderr)> RunTolkienAiCliAsync(
        IReadOnlyList<string> args,
        int timeoutSeconds,
        CancellationToken ct)
    {
        var cfg = InstallRuntimeConfig.Current;
        var fullArgs = new List<string> { "-m", "tolkienai" };
        fullArgs.AddRange(args);
        var env = new Dictionary<string, string>
        {
            ["TOLKIENAI_HOME"] = cfg.EffectiveDataDir,
            ["PYTHONUTF8"] = "1",
            ["PYTHONUNBUFFERED"] = "1",
        };
        if (!string.IsNullOrWhiteSpace(cfg.WorkspaceDir))
            env["TOLKIENAI_WORKSPACE"] = cfg.WorkspaceDir!;
        return RunHiddenAsync(cfg.PythonExe!, fullArgs, cfg.ServiceDir!, env, timeoutSeconds, ct);
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunHiddenAsync(
        string fileName,
        IReadOnlyList<string> args,
        string workingDir,
        IReadOnlyDictionary<string, string>? extraEnv,
        int timeoutSeconds,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDir,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (extraEnv is not null)
        {
            foreach (var kv in extraEnv)
                psi.Environment[kv.Key] = kv.Value;
        }

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Could not launch local helper.");
        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            await proc.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            throw;
        }
        return (proc.ExitCode, await outTask, await errTask);
    }
}
