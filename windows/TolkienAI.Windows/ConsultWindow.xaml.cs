using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Ask-for-advice dialog (#batch3-1): one question, one answer, from POST /api/v1/bots/{id}/consult.
/// Consult-only — no task is created here and this window never polls.
/// </summary>
public partial class ConsultWindow : Window
{
    private readonly string _botId;
    private readonly Func<string, Task<ConsultResult>> _consult;
    private bool _asking;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public ConsultWindow(string botId, string botName, Func<string, Task<ConsultResult>> consult)
    {
        InitializeComponent();
        _botId = botId;
        _consult = consult;
        HeaderText.Text = $"Ask {botName} for advice";
        Loaded += (_, _) => QuestionBox.Focus();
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

    private void OnQuestionChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        AskBtn.IsEnabled = !_asking && QuestionBox.Text.Trim().Length > 0;

    private async void OnAsk(object sender, RoutedEventArgs e)
    {
        var question = QuestionBox.Text.Trim();
        if (_asking || question.Length == 0) return;
        _asking = true;
        AskBtn.IsEnabled = false;
        AskingText.Visibility = Visibility.Visible;
        ErrorBar.Visibility = Visibility.Collapsed;
        try
        {
            var result = await _consult(question);
            AdviceBox.Text = result.Advice;
            AdviceCard.Visibility = Visibility.Visible;
        }
        catch (ApiException ex)
        {
            ErrorText.Text = ex.Message;
            ErrorBar.Visibility = Visibility.Visible;
        }
        finally
        {
            _asking = false;
            AskingText.Visibility = Visibility.Collapsed;
            AskBtn.IsEnabled = QuestionBox.Text.Trim().Length > 0;
        }
    }
}
