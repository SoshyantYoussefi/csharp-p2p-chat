using ChatApp.ViewModel.Commands;
using System;
using System.Net;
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

                // En nekad inbjudan ska inte spara den förra chatten igen.
                if (_startedAt is DateTimeOffset startedAt)
                {
                    await SaveConversationAsync(_localChatName, _peerName, startedAt);
                }
            }
            finally
            {
                _startedAt = null;
                _isBusy = false;
                RefreshCommands();
            }
        }

        private Task AnswerInvitationAsync(bool accepted)
        {
            _connection.AnswerInvitation(accepted);
            if (!accepted)
            {
                Status = "Du nekade inbjudan.";
            }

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

            Status = $"Väntar på TCP-connection på port {port}…";
            _localChatName = ownName;
            await _connection.ListenAsync(port, ownName);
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

            Status = $"Ansluter till {address} på port {port}…";
            _localChatName = name;
            await _connection.InviteAsync(address, port, name);
        }
    }
}
