using ChatApp.Model;
using ChatApp.ViewModel.Commands;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;

namespace ChatApp.ViewModel
{
    public sealed partial class MainViewModel
    {
        public string UserName { get; set; } = "";
        public string ListenPort { get; set; } = "5000";
        public string RemoteAddress { get; set; } = "127.0.0.1";
        public string RemotePort { get; set; } = "5000";

        public AsyncCommand StartListeningCommand { get; }
        public AsyncCommand InviteCommand { get; }
        public AsyncCommand AcceptCommand { get; }
        public AsyncCommand RejectCommand { get; }

        private bool _isBusy;

        private TaskCompletionSource<bool>? _invitationDecision;

        private static bool TryParsePort(string text, out int port)
        {
            // Ett portnummer har 16 bitar. Högsta värdet är 2^16 - 1 = 65535.
            return int.TryParse(text, out port) && port >= 1 && port <= 65535;
        }

        // Lyssna och Bjud in delar spärr så att de inte kan starta varsin anslutning.
        private async Task RunConnectionAsync(Func<Task> action)
        {
            _isBusy = true;
            RefreshCommands();

            try
            {
                await action();
            }
            finally
            {
                _isBusy = false;
                RefreshCommands();
            }
        }

        private Task AnswerInvitationAsync(bool accepted)
        {
            // TrySetResult ger den väntande metoden vårt svar. Bara första svaret räknas.
            _invitationDecision?.TrySetResult(accepted);
            RefreshCommands();
            return Task.CompletedTask;
        }

        private async Task StartListeningAsync()
        {

            string ownName = UserName.Trim();

            if (ownName.Length == 0)
            {
                Status = "Ange ditt namn innan du börjar lyssna.";
                return;
            }

            if (!TryParsePort(ListenPort, out int port))
            {
                Status = "Ange lyssningsport mellan 1 och 65535.";
                return;
            }

            try
            {
                Status = $"Väntar på TCP-connection på port {port}…";
                using TcpClient peer = await P2pConnection.ListenOnceAsync(port);

                // leaveOpen gör att läsaren och skrivaren kan dela strömmen tills klienten stängs.
                NetworkStream stream = peer.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
                // AutoFlush gör att ett svar inte blir kvar i skrivarens buffert.
                using var writer = new StreamWriter(stream, leaveOpen: true) { AutoFlush = true };

                string? line = await reader.ReadLineAsync();

                if (line is null)
                {
                    Status = "Motparten kopplade bort innan invite kom.";
                    return;
                }

                Message? invitation = JsonSerializer.Deserialize<Message>(line);

                if (invitation?.Type != "invite" || string.IsNullOrWhiteSpace(invitation.Name))
                {
                    Status = "Ogiltigt.";
                    return;
                }

                // Knapptrycket ger oss svaret utan att vi behöver blockera fönstret.
                // Fortsättningen körs separat från anropet till TrySetResult.
                var decision = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                _invitationDecision = decision;
                Status = $"{invitation.Name} vill chatta med dig.";
                RefreshCommands();

                bool accepted;
                try
                {
                    accepted = await decision.Task;
                }
                finally
                {
                    _invitationDecision = null;
                    RefreshCommands();
                }

                if (!accepted)
                {
                    await SendAsync(writer, new Message("reject", null));
                    Status = "Du nekade inbjudan.";
                    return;
                }

                await SendAsync(writer, new Message("accept", ownName));
                await MonitorConnectionAsync(reader, writer, invitation.Name, ownName);

            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                Status = $"Port {port} används redan";
            }
            catch (SocketException)
            {
                Status = $"Gick inte att lyssna på port {port}.";
            }
            catch (JsonException)
            {
                Status = "Inbjudan gick inte att läsa som JSON.";
            }
            catch (IOException)
            {
                Status = "Anslutningen bröts när inbjudan skulle läsas.";
            }

        }

        private async Task InviteAsync()
        {

            string name = UserName.Trim();

            if (name.Length == 0)
            {
                Status = "Ange ditt namn innan du bjuder in.";
                return;
            }

            if (!IPAddress.TryParse(RemoteAddress.Trim(), out IPAddress? address))
            {
                Status = "Ange en giltig IP-adress för motparten.";
                return;
            }

            if (!TryParsePort(RemotePort, out int port))
            {
                Status = "Ange en port mellan 1 och 65535 för motparten.";
                return;
            }

            try
            {
                Status = $"Ansluter till {address} på port {port}…";
                using TcpClient peer = await P2pConnection.ConnectAsync(address, port);

                NetworkStream stream = peer.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
                using var writer = new StreamWriter(stream, leaveOpen: true) { AutoFlush = true };

                await SendAsync(writer, new Message("invite", name));
                Status = "Skickad invite. Väntar svar";

                string? line = await reader.ReadLineAsync();

                if (line is null)
                {
                    Status = "Andra personen kopplade från innan svar kom.";
                    return;
                }

                Message? reply = JsonSerializer.Deserialize<Message>(line);

                if (reply?.Type == "reject")
                {
                    Status = "Andra person rejectade inbjudan.";
                    return;
                }

                if (reply?.Type != "accept" || string.IsNullOrWhiteSpace(reply.Name))
                {
                    Status = "Motparten skickade ett ogiltigt svar.";
                    return;
                }

                // Efter ett ja använder båda sidor samma chattkod i MainViewModel.Chat.cs.
                await MonitorConnectionAsync(reader, writer, reply.Name, name);
            }
            catch (SocketException)
            {
                Status = $"Det gick inte att ansluta till {address} på port {port}.";
            }
            catch (JsonException)
            {
                Status = "Meddelandet gick inte att läsa som JSON.";
            }
            catch (IOException)
            {
                Status = "Anslutningen bröts.";
            }
        }
    }
}
