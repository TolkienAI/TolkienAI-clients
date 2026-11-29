using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TolkienAI.Windows;

/// <summary>
/// Reads optional install-manifest.json placed by the Windows installer beside TolkienAI.exe (or its parent
/// install root). Unpackaged dev/test runs have no manifest and keep standard defaults untouched.
/// </summary>
internal sealed class InstallRuntimeConfig
{
    [JsonPropertyName("install_root")] public string? InstallRoot { get; set; }
    [JsonPropertyName("service_dir")] public string? ServiceDir { get; set; }
    [JsonPropertyName("python_exe")] public string? PythonExe { get; set; }
    [JsonPropertyName("service_host_exe")] public string? ServiceHostExe { get; set; }
    [JsonPropertyName("data_dir")] public string? DataDir { get; set; }
    [JsonPropertyName("workspace_dir")] public string? WorkspaceDir { get; set; }
    [JsonPropertyName("task_name")] public string? TaskName { get; set; }
    [JsonPropertyName("port")] public int Port { get; set; } = 8787;
    [JsonPropertyName("credential_target")] public string? CredentialTarget { get; set; }
    [JsonPropertyName("prefs_path")] public string? PrefsPath { get; set; }
    [JsonPropertyName("side_by_side_isolated")] public bool SideBySideIsolated { get; set; }

    public static InstallRuntimeConfig Current { get; } = Load();

    public bool HasBundledService =>
        !string.IsNullOrWhiteSpace(ServiceDir) && Directory.Exists(ServiceDir)
        && !string.IsNullOrWhiteSpace(PythonExe) && File.Exists(PythonExe);

    public string EffectiveCredentialTarget =>
        !string.IsNullOrWhiteSpace(CredentialTarget) ? CredentialTarget! : CredentialTokenStore.DefaultTarget;

    public string EffectiveDataDir =>
        !string.IsNullOrWhiteSpace(DataDir)
            ? DataDir!
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".tolkienai");

    public Uri LocalServiceUri => new UriBuilder("http", System.Net.IPAddress.Loopback.ToString(), Port > 0 ? Port : 8787).Uri;

    private static InstallRuntimeConfig Load()
    {
        foreach (var candidate in CandidatePaths())
        {
            try
            {
                if (!File.Exists(candidate)) continue;
                var loaded = JsonSerializer.Deserialize<InstallRuntimeConfig>(File.ReadAllText(candidate));
                if (loaded is not null) return loaded;
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
            }
        }
        return new InstallRuntimeConfig();
    }

    private static IEnumerable<string> CandidatePaths()
    {
        var env = Environment.GetEnvironmentVariable("TOLKIENAI_INSTALL_MANIFEST");
        if (!string.IsNullOrWhiteSpace(env)) yield return env;

        var baseDir = AppContext.BaseDirectory;
        if (!string.IsNullOrWhiteSpace(baseDir))
        {
            yield return Path.Combine(baseDir, "install-manifest.json");
            var parent = Directory.GetParent(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (parent is not null)
                yield return Path.Combine(parent.FullName, "install-manifest.json");
        }
    }
}
