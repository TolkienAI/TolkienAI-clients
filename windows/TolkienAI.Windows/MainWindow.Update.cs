using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Workstream 8: an auto-update check with an OFF switch. The repo is not public on GitHub yet and
// has cut no releases (see UpdateChecker.cs), so the full loop (a real release exists -> the app
// sees it -> the user updates) is GATED until that happens. This wires the mechanism, the OFF
// switch, and the "update found" choice (update now / later / skip this version) — it never
// installs anything itself.
public partial class MainWindow
{
    private UpdateCheckResult? _lastUpdateCheck;

    /// <summary>Set by the headless self-test so it never phones GitHub for a real check.</summary>
    internal static bool DisableUpdateCheckForTest { get; set; }

    private void InitAutoUpdateToggle() => AutoUpdateToggle.IsChecked = _prefs.AutoUpdateCheck != false;

    private async Task CheckForUpdatesOnLaunchAsync()
    {
        if (_prefs.AutoUpdateCheck == false) return; // the OFF switch: never phones home until turned back on
        await RunUpdateCheckAsync();
    }

    private async void OnCheckForUpdateNow(object sender, RoutedEventArgs e) => await RunUpdateCheckAsync();

    private async Task RunUpdateCheckAsync()
    {
        if (DisableUpdateCheckForTest)
        {
            UpdateLine.Text = "Update checks are off in this test run.";
            return;
        }
        using var checker = new UpdateChecker();
        var result = await checker.CheckAsync(typeof(MainWindow).Assembly.GetName().Version ?? new Version(0, 0, 0));
        _lastUpdateCheck = result;
        RenderUpdateResult();
    }

    private void RenderUpdateResult()
    {
        if (UpdateLine is null || _lastUpdateCheck is null) return;
        var r = _lastUpdateCheck;
        var skipped = r.Outcome == UpdateCheckOutcome.UpdateAvailable && r.Latest?.TagName == _prefs.SkippedUpdateVersion;
        UpdateLine.Text = r.Message;
        UpdateActions.Visibility = r.Outcome == UpdateCheckOutcome.UpdateAvailable && !skipped
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAutoUpdateToggleClick(object sender, RoutedEventArgs e)
    {
        _prefs.AutoUpdateCheck = AutoUpdateToggle.IsChecked == true;
        _prefs.Save();
    }

    private void OnUpdateNow(object sender, RoutedEventArgs e)
    {
        if (_lastUpdateCheck?.Latest is { HtmlUrl.Length: > 0 } release)
            Process.Start(new ProcessStartInfo(release.HtmlUrl) { UseShellExecute = true });
    }

    private void OnUpdateLater(object sender, RoutedEventArgs e) => UpdateActions.Visibility = Visibility.Collapsed;

    private void OnUpdateSkip(object sender, RoutedEventArgs e)
    {
        if (_lastUpdateCheck?.Latest is { } release)
        {
            _prefs.SkippedUpdateVersion = release.TagName;
            _prefs.Save();
        }
        UpdateActions.Visibility = Visibility.Collapsed;
    }
}
