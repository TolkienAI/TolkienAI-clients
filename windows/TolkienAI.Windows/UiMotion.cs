using System.Windows;

namespace TolkienAI.Windows;

// The tab-switch underline's grow/fade duration (Nav, TabPill in App.xaml). Read once via
// {x:Static} so the value is baked into the Storyboard like a literal — a live {DynamicResource}
// here crashes WPF's Style sealing with "Cannot freeze this Storyboard timeline tree for use
// across threads" the first time a Nav/TabPill style is requested. Checking
// SystemParameters.ClientAreaAnimation once, matching the convention in MainWindow.Panel.cs,
// MainWindow.Splash.cs and WaveDots.cs, keeps reduced motion honoured without that crash.
public static class UiMotion
{
    public static Duration TabAnimDuration { get; } =
        SystemParameters.ClientAreaAnimation ? new Duration(TimeSpan.FromSeconds(0.16)) : new Duration(TimeSpan.Zero);
}
