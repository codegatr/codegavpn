using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Windows;

namespace CodegaVpn;

public partial class MainWindow
{
    private async void CheckDiscord_Click(object sender, RoutedEventArgs e)
    {
        CheckDiscordButton.IsEnabled = false;
        DiscordDiagnosticStatus.Visibility = Visibility.Visible;
        DiscordDiagnosticStatus.Text = "Discord ağ geçidi denetleniyor…";
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token);
        budget.CancelAfter(TimeSpan.FromSeconds(8));

        string result;
        try
        {
            var gateway = new Uri("wss://gateway.discord.gg/?v=10&encoding=json");
            var addresses = await Dns.GetHostAddressesAsync(gateway.Host, budget.Token);
            if (addresses.Length == 0)
                result = "Discord ağ geçidinin DNS adresi bulunamadı.";
            else
            {
                using var socket = new ClientWebSocket();
                await socket.ConnectAsync(gateway, budget.Token);
                var buffer = new byte[4096];
                var message = await socket.ReceiveAsync(buffer.AsMemory(), budget.Token);
                result = message.MessageType == WebSocketMessageType.Text
                    ? "Discord ağ geçidi yanıt verdi. Giriş ve ses bağlantısı bu testin kapsamı dışında."
                    : "Discord ağ geçidi beklenen bağlantı mesajını göndermedi.";
            }
        }
        catch (SocketException)
        {
            result = "Discord ağ geçidi için DNS sorgusu başarısız oldu.";
        }
        catch (WebSocketException)
        {
            result = "Discord ağ geçidine WebSocket bağlantısı kurulamadı.";
        }
        catch (OperationCanceledException)
        {
            result = "Discord ağ geçidi 8 saniye içinde yanıt vermedi.";
        }

        if (closed)
            return;
        DiscordDiagnosticStatus.Text = result;
        CheckDiscordButton.IsEnabled = true;
    }
}
