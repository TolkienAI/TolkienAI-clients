using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// "Pair a device" screen: shows an in-memory expiring QR code + pairing code so a phone can pair
// without opening a terminal. Security invariants:
//   - QR code and pairing code are generated and held strictly in memory (never written to disk or logs).
//   - Every active code carries a countdown timer and is wiped automatically upon expiration or view close.
public partial class MainWindow
{
    private string _pairActiveCode = "";
    private DateTimeOffset? _pairExpiresAt;

    private async void OnOpenPairDevice(object sender, RoutedEventArgs e)
    {
        NavPairDevice.IsChecked = true;
        Go(View.PairDevice);
        await RefreshPairDevicesListAsync();
    }

    private async Task RefreshPairDevicesListAsync()
    {
        if (_client is null || _pairing is null || PairDeviceNodesList is null) return;
        try
        {
            var nodes = await _client.NodesAsync(Token);
            PairDeviceNodesList.ItemsSource = nodes.Select(n => new Fact(
                n.Name.Length > 0 ? n.Name : n.Id,
                $"{n.Platform} · {string.Join(", ", n.Capabilities)}" + (n.Id == _pairing.NodeId ? " (this PC)" : ""))).ToList();
            PairDeviceNodesEmpty.Visibility = nodes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (ApiException)
        {
            PairDeviceNodesList.ItemsSource = null;
            PairDeviceNodesEmpty.Visibility = Visibility.Visible;
        }
    }

    private async void OnGeneratePairCode(object sender, RoutedEventArgs e)
    {
        if (_client is null || _pairing is null || _working) return;
        var deviceName = string.IsNullOrWhiteSpace(PairDeviceNameBox.Text) ? "Phone" : PairDeviceNameBox.Text.Trim();
        _working = true;
        PairDeviceGenerateBtn.IsEnabled = false;
        PairDeviceNote.Visibility = Visibility.Collapsed;
        PairManualFallback.Visibility = Visibility.Collapsed;
        try
        {
            var res = await _client.RequestPairCodeAsync(Token, deviceName);
            var ttl = res.TtlSeconds > 0 ? Math.Min(res.TtlSeconds, 600) : 600;
            ShowActivePairingQr(res.Code, deviceName, ttl);
        }
        catch (ApiException ex) when (ex.IsMissingEndpoint())
        {
            if (LocalServiceBridge.HasInstalledLocalService || LocalServiceBridge.TestMintPhoneCodeOverride is not null)
            {
                try
                {
                    var local = await LocalServiceBridge.MintPhoneCodeAsync(deviceName, _pairing.BaseUrl);
                    ShowActivePairingQr(local.Code, deviceName, local.TtlSeconds, local.QrBaseUrl);
                    PairDeviceNote.Text = local.PlainGuidance;
                    PairDeviceNote.Visibility = Visibility.Visible;
                    return;
                }
                catch (Exception localEx)
                {
                    ClearActivePairingCode();
                    PairDeviceNote.Text = PlainWordsSanitizer.FriendlyMessage(localEx);
                    PairDeviceNote.Visibility = Visibility.Visible;
                    return;
                }
            }
            ClearActivePairingCode();
            PairManualCommand.Text = $"tolkienai pair --name \"{deviceName}\"";
            PairManualFallback.Visibility = Visibility.Visible;
            PairDeviceNote.Text = "This service issues one-time pairing codes from its host CLI. Run the command below and paste the code here to show a scannable QR code for your phone.";
            PairDeviceNote.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ClearActivePairingCode();
            PairDeviceNote.Text = Describe(ex);
            PairDeviceNote.Visibility = Visibility.Visible;
        }
        finally
        {
            _working = false;
            PairDeviceGenerateBtn.IsEnabled = true;
        }
    }

    private void OnCopyPairCommand(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(PairManualCommand.Text))
            CopyText(PairManualCommand.Text, "Pairing command copied.");
    }

    private void OnShowManualPairQr(object sender, RoutedEventArgs e)
    {
        var raw = (PairManualCodeBox.Text ?? "").Trim().ToUpperInvariant();
        if (raw.Length < 4)
        {
            PairDeviceNote.Text = "Paste a one-time pairing code (for example ABCD-2345) to display the QR code.";
            PairDeviceNote.Visibility = Visibility.Visible;
            return;
        }
        var deviceName = string.IsNullOrWhiteSpace(PairDeviceNameBox.Text) ? "Phone" : PairDeviceNameBox.Text.Trim();
        PairManualCodeBox.Clear();
        PairDeviceNote.Visibility = Visibility.Collapsed;
        ShowActivePairingQr(raw, deviceName, 600);
    }

    internal void ShowActivePairingQr(string code, string deviceName, int ttlSeconds, string? baseUrlOverride = null)
    {
        if (_pairing is null) return;
        _pairActiveCode = code.Trim().ToUpperInvariant();
        _pairExpiresAt = DateTimeOffset.UtcNow.AddSeconds(ttlSeconds);

        var qrBase = !string.IsNullOrWhiteSpace(baseUrlOverride) ? baseUrlOverride! : _pairing.BaseUrl;
        var payload = QrCodeEncoder.PairingUrl(qrBase, _pairActiveCode, deviceName);
        var matrix = QrCodeEncoder.Encode(payload);
        PairQrImage.Source = BuildQrDrawingImage(matrix);
        PairCodeDisplay.Text = _pairActiveCode;
        PairQrCard.Visibility = Visibility.Visible;
        UpdatePairCountdown();
    }

    private void OnClearPairCode(object sender, RoutedEventArgs e) => ClearActivePairingCode();

    private void ClearActivePairingCode()
    {
        _pairActiveCode = "";
        _pairExpiresAt = null;
        if (PairQrImage is not null) PairQrImage.Source = null;
        if (PairCodeDisplay is not null) PairCodeDisplay.Text = "";
        if (PairExpiryText is not null) PairExpiryText.Text = "";
        if (PairQrCard is not null) PairQrCard.Visibility = Visibility.Collapsed;
    }

    private void PairDeviceTick()
    {
        if (_pairExpiresAt is null) return;
        var left = _pairExpiresAt.Value - DateTimeOffset.UtcNow;
        if (left <= TimeSpan.Zero)
        {
            ClearActivePairingCode();
            if (PairDeviceNote is not null)
            {
                PairDeviceNote.Text = "That pairing code expired and was cleared. Generate a fresh code when you are ready.";
                PairDeviceNote.Visibility = Visibility.Visible;
            }
            return;
        }
        UpdatePairCountdown();
    }

    private void UpdatePairCountdown()
    {
        if (_pairExpiresAt is null || PairExpiryText is null) return;
        var left = _pairExpiresAt.Value - DateTimeOffset.UtcNow;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        PairExpiryText.Text = $"⏱ Expires in {(int)left.TotalMinutes}:{left.Seconds:00} · one-time use · held in memory only";
    }

    private static DrawingImage BuildQrDrawingImage(bool[,] modules)
    {
        int n = modules.GetLength(0);
        const int quiet = 4;
        int total = n + quiet * 2;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, total, total))));

        var darkGeo = new StreamGeometry();
        using (var ctx = darkGeo.Open())
        {
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    if (!modules[y, x]) continue;
                    int px = x + quiet, py = y + quiet;
                    ctx.BeginFigure(new Point(px, py), isFilled: true, isClosed: true);
                    ctx.LineTo(new Point(px + 1, py), false, false);
                    ctx.LineTo(new Point(px + 1, py + 1), false, false);
                    ctx.LineTo(new Point(px, py + 1), false, false);
                }
        }
        darkGeo.Freeze();
        group.Children.Add(new GeometryDrawing(Brushes.Black, null, darkGeo));
        group.Freeze();
        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }
}