using System.Windows;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public partial class MainWindow
{
    private static readonly (string Title, string Body)[] WalkthroughSteps =
    {
        (
            "Welcome to TolkienAI",
            "A short start-up tour, then you are ready to chat. You can run it again any time from Settings. Skip is safe: the app stays chat-only until you choose to turn tools on."
        ),
        (
            "What needs your say-so",
            "Bots may read allowed files, use approved read-only commands, and fetch pages. Anything beyond their allowlist, anything that changes something, sends a message, or uses network tools waits in the approval queue. You see the exact action before you approve it. No answer for 10 minutes means no."
        ),
        (
            "Get work to the right bot",
            "Ask the Chief in plain words, such as “ask Wren to tighten this.” You can also write @wren or /task. Each bot has its own tools, so give a job to the one built for it. The approval queue is where requests needing your answer wait."
        ),
        (
            "Make the app fit you",
            "Settings is where you change a bot's tools, LLM (brain), voice, and other details. Simple mode keeps the everyday surface calm; Advanced mode shows the whole bench. Finish this tour to turn tools on, or Skip to keep every bot chat-only."
        ),
    };

    private static readonly TimeSpan OnboardingVideoOpenTimeout = TimeSpan.FromMilliseconds(1200);

    private int _walkthroughStep;
    private bool _walkthroughServiceAvailable;
    private bool _skipWalkthroughCheckForTest;
    private WalkthroughState? _walkthroughState;
    private DispatcherTimer? _onboardingVideoWatchdog;
    private bool _onboardingVideoActive;
    private bool _onboardingVideoOpened;
    private bool _onboardingVideoEnded;
    private bool _onboardingVideoSkipped;

    /// <summary>True once the service confirmed walkthrough completion with tools enabled.</summary>
    internal bool WalkthroughToolsUnlocked => _walkthroughState is { Completed: true, ToolsEnabled: true };

    /// <summary>True when the onboarding motion video player is currently mounted and visible.</summary>
    internal bool OnboardingVideoVisible =>
        WalkthroughVideoStage.Visibility == Visibility.Visible && OnboardingVideo.Visibility == Visibility.Visible;

    /// <summary>Fresh paired installs get the tour before interacting with the app. A deliberate Skip is kept locally; completion itself stays service-side.</summary>
    private async Task MaybeShowWalkthroughAsync()
    {
        if (_prefs.WalkthroughDismissed || _client is null || _pairing is null) return;
        try
        {
            var state = await _client.WalkthroughAsync(Token);
            _walkthroughState = state;
            _walkthroughServiceAvailable = true;
            RenderCreationWalkthroughGates();
            if (state.Completed) { _prefs.WalkthroughDismissed = true; _prefs.Save(); return; }
        }
        catch (ApiException ex) when (ex.HttpCode == 404)
        {
            // Job #53 is contract-only during this desktop wave. The user may still read the tour,
            // but we do not pretend its Finish button enabled tools on an older service.
            _walkthroughServiceAvailable = false;
        }
        catch (ApiException)
        {
            // Do not block a usable offline app behind an overlay it cannot complete. The next paired
            // start tries again; this is not a Skip and is never written to the local preference.
            return;
        }
        BeginWalkthrough();
    }

    /// <summary>Lets the headless UI check render the tour without asking its older service rig for the draft endpoint.</summary>
    internal Task ShowWalkthroughForTestAsync()
    {
        _walkthroughServiceAvailable = false;
        BeginWalkthrough();
        return Task.CompletedTask;
    }

    /// <summary>For the self-test: trigger the silent onboarding-video fallback path.</summary>
    internal void SimulateOnboardingVideoFailureForTest() => FallbackOnboardingVideo();

    private void BeginWalkthrough()
    {
        _walkthroughStep = 0;
        _onboardingVideoSkipped = false;
        WalkthroughOverlay.Visibility = Visibility.Visible;
        RenderWalkthrough();
    }

    private void RenderWalkthrough()
    {
        var step = WalkthroughSteps[_walkthroughStep];
        WalkthroughStep.Text = $"{_walkthroughStep + 1} of {WalkthroughSteps.Length}";
        WalkthroughTitle.Text = step.Title;
        WalkthroughBody.Text = step.Body;
        WalkthroughBack.Visibility = _walkthroughStep == 0 ? Visibility.Collapsed : Visibility.Visible;
        var last = _walkthroughStep == WalkthroughSteps.Length - 1;
        WalkthroughNext.Content = last ? "Finish and turn tools on" : "Next";
        WalkthroughNote.Text = last && !_walkthroughServiceAvailable
            ? "This service does not have walkthrough controls yet, so Finish cannot turn tools on. You can still skip now and run the tour again after the service is updated."
            : "";

        if (_walkthroughStep == 0 && !_onboardingVideoSkipped)
        {
            if (!_onboardingVideoActive && !_onboardingVideoEnded) StartOnboardingVideo();
        }
        else
        {
            StopOnboardingVideo();
        }
    }

    private void StartOnboardingVideo()
    {
        StopOnboardingVideo();
        if (!SystemParameters.ClientAreaAnimation || !MotionVideoAssets.TryGetOnboardingUri(out var uri) || uri is null)
            return;

        try
        {
            _onboardingVideoActive = true;
            _onboardingVideoOpened = false;
            _onboardingVideoEnded = false;
            WalkthroughVideoStage.Visibility = Visibility.Visible;
            OnboardingVideo.Visibility = Visibility.Visible;
            WalkthroughSkipVideo.Content = "Skip video";
            WalkthroughSkipVideo.Visibility = Visibility.Visible;
            OnboardingVideo.Source = uri;
            OnboardingVideo.Position = TimeSpan.Zero;
            OnboardingVideo.Play();

            _onboardingVideoWatchdog = new DispatcherTimer { Interval = OnboardingVideoOpenTimeout };
            _onboardingVideoWatchdog.Tick += (_, _) =>
            {
                _onboardingVideoWatchdog?.Stop();
                _onboardingVideoWatchdog = null;
                if (_onboardingVideoActive && !_onboardingVideoOpened) FallbackOnboardingVideo();
            };
            _onboardingVideoWatchdog.Start();
        }
        catch (Exception)
        {
            // No-hard-no: any playback failure silently hides the video stage and leaves the onboarding steps intact.
            FallbackOnboardingVideo();
        }
    }

    private void OnOnboardingVideoOpened(object sender, RoutedEventArgs e)
    {
        _onboardingVideoWatchdog?.Stop();
        _onboardingVideoWatchdog = null;
        if (!_onboardingVideoActive) return;
        _onboardingVideoOpened = true;
    }

    private void OnOnboardingVideoEnded(object sender, RoutedEventArgs e)
    {
        _onboardingVideoWatchdog?.Stop();
        _onboardingVideoWatchdog = null;
        if (!_onboardingVideoActive) return;
        _onboardingVideoEnded = true;
        WalkthroughSkipVideo.Content = "Replay video";
    }

    private void OnOnboardingVideoFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        // No-hard-no: fall back silently to the existing static onboarding card.
        FallbackOnboardingVideo();
    }

    private void OnWalkthroughSkipVideo(object sender, RoutedEventArgs e)
    {
        if (_onboardingVideoEnded)
        {
            _onboardingVideoSkipped = false;
            StartOnboardingVideo();
            return;
        }
        _onboardingVideoSkipped = true;
        StopOnboardingVideo();
    }

    private void FallbackOnboardingVideo()
    {
        _onboardingVideoSkipped = true;
        StopOnboardingVideo();
    }

    private void StopOnboardingVideo()
    {
        _onboardingVideoWatchdog?.Stop();
        _onboardingVideoWatchdog = null;
        _onboardingVideoActive = false;
        _onboardingVideoOpened = false;
        _onboardingVideoEnded = false;
        try
        {
            OnboardingVideo.Stop();
            OnboardingVideo.Close();
            OnboardingVideo.Source = null;
        }
        catch (Exception)
        {
            // Swallow teardown errors so hiding or skipping the video never crashes.
        }
        OnboardingVideo.Visibility = Visibility.Collapsed;
        WalkthroughVideoStage.Visibility = Visibility.Collapsed;
    }

    private void OnWalkthroughBack(object sender, RoutedEventArgs e)
    {
        if (_walkthroughStep == 0) return;
        _walkthroughStep--;
        RenderWalkthrough();
    }

    private async void OnWalkthroughNext(object sender, RoutedEventArgs e)
    {
        if (_walkthroughStep < WalkthroughSteps.Length - 1)
        {
            _walkthroughStep++;
            RenderWalkthrough();
            return;
        }
        if (_client is null || _pairing is null) return;
        WalkthroughNext.IsEnabled = false;
        WalkthroughNote.Text = "Turning tools on…";
        try
        {
            var state = await _client.CompleteWalkthroughAsync(Token);
            if (!state.Completed || !state.ToolsEnabled)
            {
                WalkthroughNote.Text = "The service did not confirm that tools are on. They remain chat-only for now.";
                return;
            }
            _walkthroughState = state;
            _prefs.WalkthroughDismissed = true;
            _prefs.Save();
            StopOnboardingVideo();
            WalkthroughOverlay.Visibility = Visibility.Collapsed;
            RenderCreationWalkthroughGates();
            ShowToast("Walkthrough complete. Interactive defaults are ready on creation cards; requests still ask for approval.");
        }
        catch (ApiException ex)
        {
            WalkthroughNote.Text = ex.HttpCode == 404
                ? "This service needs the walkthrough update before it can turn tools on. They remain chat-only for now."
                : "Couldn't turn tools on yet. The walkthrough stays open and tools remain chat-only. " + ex.Message;
        }
        finally { WalkthroughNext.IsEnabled = true; }
    }

    private void OnWalkthroughSkip(object sender, RoutedEventArgs e)
    {
        // Skip means exactly that: no service call, no local claim that tools are on.
        StopOnboardingVideo();
        _prefs.WalkthroughDismissed = true;
        _prefs.Save();
        WalkthroughOverlay.Visibility = Visibility.Collapsed;
        ShowToast("Skipped. Every bot stays chat-only until you turn tools on in its Settings.");
    }

    private void OnShowWalkthroughAgain(object sender, RoutedEventArgs e) => BeginWalkthrough();
}
