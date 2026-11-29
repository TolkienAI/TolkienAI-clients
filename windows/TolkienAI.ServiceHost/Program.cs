using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Xml;

namespace TolkienAI.ServiceHost;

// Windowless Windows service supervisor & single-machine installer bootstrapper for TolkienAI.
// Commands:
//   install [--root <installRoot>]   Configure manifest + private data dir + Scheduled Task + start service
//   uninstall [--root <installRoot>] Stop & remove our managed Scheduled Task + manifest cleanly
//   start                            Start our managed Scheduled Task
//   stop                             Write stop flag & end supervised child cleanly
//   reload                           Restart supervised child so config changes take effect immediately
//   run                              Supervisor loop invoked by Task Scheduler (Job Object + crash backoff)
//   status                           Print JSON health/task status
internal static class Program
{
    private const string DefaultTaskName = "TolkienAI";
    private const string SideBySideTaskName = "TolkienAI-Local";
    private static readonly double[] BackoffSeconds = { 2, 5, 10, 30, 60 };
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static async Task<int> Main(string[] args)
    {
        var action = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "status";
        var rootOverride = GetOption(args, "--root");
        var installRoot = ResolveInstallRoot(rootOverride);
        var manifestPath = Path.Combine(installRoot, "install-manifest.json");

        try
        {
            return action switch
            {
                "install" => await InstallAsync(installRoot, manifestPath),
                "uninstall" => Uninstall(installRoot, manifestPath),
                "start" => await StartAsync(manifestPath),
                "stop" => Stop(manifestPath),
                "reload" => await ReloadAsync(manifestPath),
                "run" => RunSupervisor(manifestPath),
                "status" => await StatusAsync(manifestPath),
                _ => 2,
            };
        }
        catch (Exception ex)
        {
            TryLog(installRoot, $"error in '{action}': {ex.Message}");
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static string ResolveInstallRoot(string? rootOverride)
    {
        if (!string.IsNullOrWhiteSpace(rootOverride))
            return Path.GetFullPath(rootOverride.Trim().Trim('"'));

        var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var baseDir = exeDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Directory.GetParent(baseDir);
        if (parent is not null && Directory.Exists(Path.Combine(parent.FullName, "service")))
            return parent.FullName;
        return baseDir;
    }

    private static string? GetOption(string[] args, string flag)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }

    private static async Task<int> InstallAsync(string installRoot, string manifestPath)
    {
        var serviceDir = Path.Combine(installRoot, "service");
        var pythonExe = Path.Combine(installRoot, "python", "python.exe");
        var pythonwExe = Path.Combine(installRoot, "python", "pythonw.exe");
        var hostExe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "TolkienAI.ServiceHost.exe");

        if (!Directory.Exists(serviceDir))
            throw new InvalidOperationException($"Missing bundled service directory: {serviceDir}");
        if (!File.Exists(pythonExe))
            throw new InvalidOperationException($"Missing bundled Python runtime: {pythonExe}");

        // Ensure any supervisor from a prior install at this same root is cleanly terminated before probing ports
        TerminateSupervisorsForRoot(installRoot);

        // Check if an external \TolkienAI Scheduled Task already exists from another folder (e.g. live dev/server checkout).
        // Never overwrite or restart an external service checkout!
        var existingStartIn = QueryExistingTaskWorkingDir(DefaultTaskName);
        var externalTaskExists = !string.IsNullOrWhiteSpace(existingStartIn)
            && !PathsEqual(existingStartIn!, installRoot)
            && !PathsEqual(existingStartIn!, serviceDir)
            && !PathsEqual(existingStartIn!, Path.GetDirectoryName(hostExe) ?? "");

        string taskName;
        string dataDir;
        string workspaceDir;
        string credentialTarget;
        string? prefsPath;
        int port;

        if (externalTaskExists)
        {
            taskName = SideBySideTaskName;
            var localAppData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TolkienAI");
            dataDir = Path.Combine(localAppData, "service-home");
            workspaceDir = Path.Combine(localAppData, "workspace");
            credentialTarget = "TolkienAI/pairing-local";
            prefsPath = Path.Combine(localAppData, "desktop-local.json");
            port = PickAvailableLoopbackPort(preferred: 18787);
        }
        else
        {
            taskName = DefaultTaskName;
            dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".tolkienai");
            workspaceDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TolkienAI", "workspace");
            credentialTarget = "TolkienAI/pairing";
            prefsPath = null;
            port = PickAvailableLoopbackPort(preferred: 8787);
        }

        EnsureOwnerOnlyDirectory(dataDir);
        EnsureOwnerOnlyDirectory(Path.Combine(dataDir, "state"));
        Directory.CreateDirectory(workspaceDir);
        Directory.CreateDirectory(Path.Combine(installRoot, "logs"));

        EnsureInitialUserConfig(dataDir, port);

        var manifest = new ManifestData
        {
            InstallRoot = installRoot,
            ServiceDir = serviceDir,
            PythonExe = pythonExe,
            PythonwExe = File.Exists(pythonwExe) ? pythonwExe : pythonExe,
            ServiceHostExe = hostExe,
            DataDir = dataDir,
            WorkspaceDir = workspaceDir,
            TaskName = taskName,
            Port = port,
            CredentialTarget = credentialTarget,
            PrefsPath = prefsPath,
            SideBySideIsolated = externalTaskExists,
        };

        var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(manifestPath, json, Utf8NoBom);
        var appDir = Path.Combine(installRoot, "app");
        if (Directory.Exists(appDir))
            File.WriteAllText(Path.Combine(appDir, "install-manifest.json"), json, Utf8NoBom);

        RegisterScheduledTask(manifest);
        ClearFlags(manifest);
        RunSchtasks(new[] { "/Run", "/TN", manifest.TaskName! });
        await WaitForHealthyAsync(manifest.Port, TimeSpan.FromSeconds(18));
        return 0;
    }

    private static int Uninstall(string installRoot, string manifestPath)
    {
        var manifest = LoadManifest(manifestPath);
        if (manifest is not null && !string.IsNullOrWhiteSpace(manifest.TaskName))
        {
            // Double check we only ever touch a task pointing to our installRoot
            var taskDir = QueryExistingTaskWorkingDir(manifest.TaskName!);
            if (string.IsNullOrWhiteSpace(taskDir)
                || PathsEqual(taskDir!, installRoot)
                || taskDir!.StartsWith(installRoot, StringComparison.OrdinalIgnoreCase))
            {
                WriteFlag(StopFlagPath(manifest), "stop");
                _ = RunSchtasks(new[] { "/End", "/TN", manifest.TaskName! }, allowFail: true);
                TerminateSupervisorsForRoot(installRoot);
                _ = RunSchtasks(new[] { "/Delete", "/TN", manifest.TaskName!, "/F" }, allowFail: true);
            }
        }
        else
        {
            TerminateSupervisorsForRoot(installRoot);
        }

        TryDeleteFile(manifestPath);
        TryDeleteFile(Path.Combine(installRoot, "app", "install-manifest.json"));
        return 0;
    }

    private static async Task<int> StartAsync(string manifestPath)
    {
        var manifest = RequireManifest(manifestPath);
        ClearFlags(manifest);
        var (code, _) = RunSchtasks(new[] { "/Run", "/TN", manifest.TaskName! }, allowFail: true);
        if (code != 0)
        {
            RegisterScheduledTask(manifest);
            RunSchtasks(new[] { "/Run", "/TN", manifest.TaskName! });
        }
        await WaitForHealthyAsync(manifest.Port, TimeSpan.FromSeconds(15));
        return 0;
    }

    private static int Stop(string manifestPath)
    {
        var manifest = RequireManifest(manifestPath);
        WriteFlag(StopFlagPath(manifest), "stop");
        _ = RunSchtasks(new[] { "/End", "/TN", manifest.TaskName! }, allowFail: true);
        return 0;
    }

    private static async Task<int> ReloadAsync(string manifestPath)
    {
        var manifest = RequireManifest(manifestPath);
        TryDeleteFile(StopFlagPath(manifest));
        WriteFlag(ReloadFlagPath(manifest), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString());
        await Task.Delay(1200);
        if (!await IsHealthyAsync(manifest.Port))
        {
            _ = RunSchtasks(new[] { "/Run", "/TN", manifest.TaskName! }, allowFail: true);
            await WaitForHealthyAsync(manifest.Port, TimeSpan.FromSeconds(15));
        }
        return 0;
    }

    private static void TerminateSupervisorsForRoot(string installRoot)
    {
        var currentPid = Environment.ProcessId;
        var normRoot = Path.GetFullPath(installRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var proc in Process.GetProcessesByName("TolkienAI.ServiceHost"))
        {
            try
            {
                if (proc.Id == currentPid) continue;
                var procPath = proc.MainModule?.FileName;
                if (!string.IsNullOrWhiteSpace(procPath)
                    && procPath.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase))
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(4000);
                }
            }
            catch { }
            finally { proc.Dispose(); }
        }
    }

    private static async Task<int> StatusAsync(string manifestPath)
    {
        var manifest = LoadManifest(manifestPath);
        if (manifest is null)
        {
            Console.WriteLine("{\"installed\":false}");
            return 1;
        }
        var healthy = await IsHealthyAsync(manifest.Port);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            installed = true,
            task = manifest.TaskName,
            port = manifest.Port,
            healthy,
            side_by_side = manifest.SideBySideIsolated,
        }));
        return healthy ? 0 : 1;
    }

    // ---- Supervisor loop (invoked windowlessly by Task Scheduler) ----

    private static int RunSupervisor(string manifestPath)
    {
        var manifest = RequireManifest(manifestPath);
        EnsureOwnerOnlyDirectory(manifest.DataDir!);
        EnsureOwnerOnlyDirectory(Path.Combine(manifest.DataDir!, "state"));
        var logsDir = Path.Combine(manifest.InstallRoot!, "logs");
        Directory.CreateDirectory(logsDir);

        var mutexName = @"Local\TolkienAI_Supervisor_" + (manifest.TaskName ?? DefaultTaskName);
        using var singleInstance = new Mutex(true, mutexName, out var createdNew);
        if (!createdNew) return 0; // Another supervisor instance is already active.

        using var job = new KillOnCloseJob();
        var attempt = 0;
        var outLog = Path.Combine(logsDir, "service.out.log");

        while (true)
        {
            if (File.Exists(StopFlagPath(manifest)))
            {
                Thread.Sleep(600);
                continue;
            }

            TryDeleteFile(ReloadFlagPath(manifest));
            RotateIfLarge(outLog, 5_000_000);

            var startedAt = DateTime.UtcNow;
            using var child = StartServiceChild(manifest, outLog, job);
            if (child is not null)
            {
                while (!child.HasExited)
                {
                    if (File.Exists(StopFlagPath(manifest)) || File.Exists(ReloadFlagPath(manifest)))
                    {
                        TryDeleteFile(ReloadFlagPath(manifest));
                        try { child.Kill(entireProcessTree: true); } catch { }
                        child.WaitForExit(5000);
                        attempt = 0;
                        break;
                    }
                    Thread.Sleep(400);
                }

                if (File.Exists(StopFlagPath(manifest))) continue;
                if ((DateTime.UtcNow - startedAt).TotalSeconds >= 60) attempt = 0;
            }

            var delay = BackoffSeconds[Math.Min(attempt, BackoffSeconds.Length - 1)];
            attempt++;
            for (var ms = 0; ms < delay * 1000; ms += 250)
            {
                if (File.Exists(StopFlagPath(manifest)) || File.Exists(ReloadFlagPath(manifest))) break;
                Thread.Sleep(250);
            }
        }
    }

    private static Process? StartServiceChild(ManifestData manifest, string outLogPath, KillOnCloseJob job)
    {
        try
        {
            var psi = new ProcessStartInfo(manifest.PythonExe!)
            {
                WorkingDirectory = manifest.ServiceDir!,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("-m");
            psi.ArgumentList.Add("tolkienai");
            psi.ArgumentList.Add("serve");
            psi.Environment["TOLKIENAI_HOME"] = manifest.DataDir!;
            psi.Environment["TOLKIENAI_WORKSPACE"] = manifest.WorkspaceDir!;
            psi.Environment["PYTHONUNBUFFERED"] = "1";
            psi.Environment["PYTHONUTF8"] = "1";

            var proc = Process.Start(psi);
            if (proc is null) return null;
            job.Assign(proc.Handle);

            _ = PumpLogAsync(proc.StandardOutput, outLogPath);
            _ = PumpLogAsync(proc.StandardError, outLogPath);
            return proc;
        }
        catch (Exception ex)
        {
            TryLog(manifest.InstallRoot!, $"failed starting python service: {ex.Message}");
            return null;
        }
    }

    private static async Task PumpLogAsync(StreamReader reader, string logPath)
    {
        try
        {
            while (await reader.ReadLineAsync() is { } line)
            {
                try { File.AppendAllText(logPath, line + Environment.NewLine, Utf8NoBom); } catch { }
            }
        }
        catch { }
    }

    // ---- Task Scheduler registration (per-user InteractiveToken + explicit UserId, zero elevation needed) ----

    private static void RegisterScheduledTask(ManifestData manifest)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var userId = identity.Name; // DOMAIN\User — required in LogonTrigger for non-admin registration
        var userSid = identity.User?.Value ?? userId;

        // Run via pythonw.exe executing a 1-line launcher that spawns TolkienAI.ServiceHost.exe completely windowlessly
        var hostExe = manifest.ServiceHostExe!;
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>TolkienAI personal agent background supervisor</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{SecurityElementEscape(userId)}</UserId>
                  <Delay>PT15S</Delay>
                </LogonTrigger>
                <TimeTrigger>
                  <Repetition>
                    <Interval>PT1M</Interval>
                  </Repetition>
                  <StartBoundary>2026-01-01T00:00:00</StartBoundary>
                  <Enabled>true</Enabled>
                </TimeTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{SecurityElementEscape(userSid)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>LeastPrivilege</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <RestartOnFailure>
                  <Interval>PT1M</Interval>
                  <Count>999</Count>
                </RestartOnFailure>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <Hidden>true</Hidden>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{SecurityElementEscape(hostExe)}</Command>
                  <Arguments>{SecurityElementEscape($"run --root \"{manifest.InstallRoot}\"")}</Arguments>
                  <WorkingDirectory>{SecurityElementEscape(manifest.InstallRoot!)}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;

        var tempXml = Path.Combine(Path.GetTempPath(), $"tolkienai-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(tempXml, xml, Encoding.Unicode);
            RunSchtasks(new[] { "/Create", "/TN", manifest.TaskName!, "/XML", tempXml, "/F" });
        }
        finally
        {
            TryDeleteFile(tempXml);
        }
    }

    private static string? QueryExistingTaskWorkingDir(string taskName)
    {
        var (code, stdout) = RunSchtasks(new[] { "/Query", "/TN", taskName, "/XML" }, allowFail: true);
        if (code != 0 || string.IsNullOrWhiteSpace(stdout)) return null;
        try
        {
            var doc = new XmlDocument();
            doc.LoadXml(stdout);
            var nodes = doc.GetElementsByTagName("WorkingDirectory");
            if (nodes.Count > 0 && !string.IsNullOrWhiteSpace(nodes[0]?.InnerText))
                return nodes[0]!.InnerText.Trim();
        }
        catch { }
        return "UNKNOWN_EXISTING_TASK";
    }

    private static (int ExitCode, string Output) RunSchtasks(IReadOnlyList<string> strArgs, bool allowFail = false)
    {
        var schtasks = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe");
        var psi = new ProcessStartInfo(schtasks)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in strArgs) psi.ArgumentList.Add(a);
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start schtasks.exe");
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit(30_000);
        var combined = (stdout + Environment.NewLine + stderr).Trim();
        if (proc.ExitCode != 0 && !allowFail)
            throw new InvalidOperationException($"Task Scheduler command failed: {combined}");
        return (proc.ExitCode, stdout);
    }

    private static void EnsureInitialUserConfig(string dataDir, int port)
    {
        var cfgPath = Path.Combine(dataDir, "config.json");
        JsonObject root;
        if (File.Exists(cfgPath))
        {
            try
            {
                root = JsonNode.Parse(File.ReadAllText(cfgPath)) as JsonObject ?? new JsonObject();
            }
            catch { return; } // Never overwrite an unreadable existing user config.
        }
        else
        {
            root = new JsonObject
            {
                ["owner"] = new JsonObject { ["name"] = "Owner" },
                ["agent"] = new JsonObject { ["default_brain"] = "gemini" },
            };
        }

        var service = root["service"] as JsonObject ?? new JsonObject();
        if (service["bind"] is null) service["bind"] = IPAddress.Loopback.ToString();
        service["port"] = port;
        root["service"] = service;
        File.WriteAllText(cfgPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), Utf8NoBom);
    }

    private static void EnsureOwnerOnlyDirectory(string path)
    {
        var info = Directory.CreateDirectory(path);
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (identity.User is null) return;
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(
                identity.User,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            info.SetAccessControl(security);
        }
        catch { }
    }

    private static int PickAvailableLoopbackPort(int preferred)
    {
        if (CanBindLoopback(preferred)) return preferred;
        for (var port = 18787; port < 18820; port++)
            if (CanBindLoopback(port)) return port;
        return preferred;
    }

    private static bool CanBindLoopback(int port)
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, port);
            listener.ExclusiveAddressUse = true;
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static async Task WaitForHealthyAsync(int port, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await IsHealthyAsync(port)) return;
            await Task.Delay(350);
        }
    }

    private static async Task<bool> IsHealthyAsync(int port)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            var uri = new UriBuilder("http", IPAddress.Loopback.ToString(), port, "/api/health").Uri;
            using var resp = await http.GetAsync(uri);
            if (!resp.IsSuccessStatusCode) return false;
            var body = await resp.Content.ReadAsStringAsync();
            return body.Contains("\"ok\":true", StringComparison.OrdinalIgnoreCase)
                || body.Contains("\"ok\": true", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string StopFlagPath(ManifestData m) => Path.Combine(m.DataDir!, "state", "service.stop");
    private static string ReloadFlagPath(ManifestData m) => Path.Combine(m.DataDir!, "state", "service.reload");
    private static void ClearFlags(ManifestData m) { TryDeleteFile(StopFlagPath(m)); TryDeleteFile(ReloadFlagPath(m)); }
    private static void WriteFlag(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, Utf8NoBom);
    }

    private static ManifestData? LoadManifest(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<ManifestData>(File.ReadAllText(path)) : null;

    private static ManifestData RequireManifest(string path) =>
        LoadManifest(path) ?? throw new InvalidOperationException($"Install manifest not found at {path}");

    private static bool PathsEqual(string a, string b) =>
        string.Equals(
            Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private static string SecurityElementEscape(string s) =>
        System.Security.SecurityElement.Escape(s) ?? s;

    private static void RotateIfLarge(string path, long maxBytes)
    {
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length > maxBytes)
                File.Move(path, path + ".1", overwrite: true);
        }
        catch { }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryLog(string root, string line)
    {
        try
        {
            var dir = Path.Combine(root, "logs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "service-host.log"), $"{DateTimeOffset.Now:O} {line}{Environment.NewLine}", Utf8NoBom);
        }
        catch { }
    }

    private sealed class ManifestData
    {
        [JsonPropertyName("install_root")] public string? InstallRoot { get; set; }
        [JsonPropertyName("service_dir")] public string? ServiceDir { get; set; }
        [JsonPropertyName("python_exe")] public string? PythonExe { get; set; }
        [JsonPropertyName("pythonw_exe")] public string? PythonwExe { get; set; }
        [JsonPropertyName("service_host_exe")] public string? ServiceHostExe { get; set; }
        [JsonPropertyName("data_dir")] public string? DataDir { get; set; }
        [JsonPropertyName("workspace_dir")] public string? WorkspaceDir { get; set; }
        [JsonPropertyName("task_name")] public string? TaskName { get; set; }
        [JsonPropertyName("port")] public int Port { get; set; }
        [JsonPropertyName("credential_target")] public string? CredentialTarget { get; set; }
        [JsonPropertyName("prefs_path")] public string? PrefsPath { get; set; }
        [JsonPropertyName("side_by_side_isolated")] public bool SideBySideIsolated { get; set; }
    }

    private sealed class KillOnCloseJob : IDisposable
    {
        private IntPtr _handle;

        public KillOnCloseJob()
        {
            _handle = CreateJobObjectW(IntPtr.Zero, null);
            if (_handle == IntPtr.Zero) return;
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = 0x00002000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            SetInformationJobObject(_handle, 9, ref info, Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>());
        }

        public void Assign(IntPtr processHandle)
        {
            if (_handle != IntPtr.Zero)
                AssignProcessToJobObject(_handle, processHandle);
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero)
            {
                CloseHandle(_handle);
                _handle = IntPtr.Zero;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObjectW(IntPtr lpJobAttributes, string? lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION lpJobObjectInfo, int cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }
    }
}
