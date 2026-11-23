using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Detachable pop-out live output window for one bot (Workstream 6).
/// Polls GET /api/v1/bots/&lt;id&gt; via CrewSession and updates elapsed time every second.
/// </summary>
public partial class LiveOutputWindow : Window
{
    private readonly string _botId;
    private readonly Func<LiveBotSnapshot?> _readSnapshot;
    private readonly Func<ImageSource> _readAvatar;
    private readonly Func<Task> _pollBot;
    private readonly Func<Task<string>> _stopBot;
    private readonly DispatcherTimer _pollTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _tickTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string _stepsSignature = "";
    private bool _polling;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public LiveOutputWindow(string botId, Func<LiveBotSnapshot?> readSnapshot, Func<ImageSource> readAvatar,
        Func<Task> pollBot, Func<Task<string>> stopBot)
    {
        InitializeComponent();
        _botId = botId;
        _readSnapshot = readSnapshot;
        _readAvatar = readAvatar;
        _pollBot = pollBot;
        _stopBot = stopBot;
        _pollTimer.Tick += async (_, _) => await PollNowAsync();
        _tickTimer.Tick += (_, _) => RenderSnapshot();
        Loaded += async (_, _) =>
        {
            RenderSnapshot();
            _pollTimer.Start();
            _tickTimer.Start();
            await PollNowAsync();
        };
        Closed += (_, _) =>
        {
            _pollTimer.Stop();
            _tickTimer.Stop();
        };
    }

    public string BotId => _botId;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var dark = 1;
        var handle = new WindowInteropHelper(this).Handle;
        DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
    }

    public async Task PollNowAsync()
    {
        if (_polling) return;
        _polling = true;
        try { await _pollBot(); }
        catch { /* quiet: next tick retries */ }
        finally
        {
            _polling = false;
            RenderSnapshot();
        }
    }

    public void RenderSnapshot()
    {
        var snap = _readSnapshot();
        if (snap is null) return;
        var row = new LiveBotRow(snap, _readAvatar());
        Title = $"Live output — {row.BotName}";
        BotTitle.Text = row.BotName;
        BotAvatar.Source = row.Avatar;
        StatePill.Background = row.StateBack;
        StateText.Text = row.StateLabel;
        StateText.Foreground = row.StateBrush;
        ElapsedLabel.Text = row.ElapsedText;
        ElapsedLabel.Foreground = row.State == LiveBotState.Stuck
            ? (Brush)Application.Current.Resources["Bad"]
            : (Brush)Application.Current.Resources["Gold"];
        var act = row.HasLastActivity ? row.LastActivityText : "Waiting for activity";
        ActivityLine.Text = $"{act} · {row.SourceBadge}";
        TaskTitleText.Text = row.HasTaskTitle ? row.TaskTitle : "Idle — no active task.";
        StopBtn.IsEnabled = row.CanStop;
        StepsHeaderText.Text = row.StepsHeader;

        // Avoid rebuilding the ItemsControl every second unless steps actually changed (keeps expanders open!).
        var sig = string.Join("|", row.Steps.Select(s => $"{s.Index}:{s.State}:{s.Name}:{s.Detail.Length}"));
        if (sig != _stepsSignature)
        {
            _stepsSignature = sig;
            StepsList.ItemsSource = row.Steps;
        }
        NoStepsText.Visibility = row.HasSteps ? Visibility.Collapsed : Visibility.Visible;

        ResultCard.Visibility = row.HasResultOrError ? Visibility.Visible : Visibility.Collapsed;
        ResultBox.Text = row.ResultOrError;
        ResultBox.Foreground = row.ResultBrush;
    }

    private async void OnRefresh(object sender, RoutedEventArgs e) => await PollNowAsync();

    private async void OnStop(object sender, RoutedEventArgs e)
    {
        StopBtn.IsEnabled = false;
        try
        {
            var summary = await _stopBot();
            FooterNote.Text = summary;
            await PollNowAsync();
        }
        finally
        {
            RenderSnapshot();
        }
    }
}
