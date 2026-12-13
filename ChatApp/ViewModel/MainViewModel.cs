using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.ComponentModel;
using ChatApp.ViewModel.Commands;
using System.Net;
using System.Net.Sockets;
using ChatApp.Model;

namespace ChatApp.ViewModel
{
    public sealed class MainViewModel: INotifyPropertyChanged
    {
    
        private static bool TryParsePort(string text, out int port)
        { //16 bitar för TCP =>2^16=65535
            return int.TryParse(text, out port) && port >= 1 && port <= 65535;
        }
        public string UserName { get; set; } = "";
        public string ListenPort { get; set; } = "5000";
        public string RemoteAddress{ get; set; } = "127.0.0.1";
        public string RemotePort { get; set; } = "5000";

        private string _status = "Redo";
        
            public event PropertyChangedEventHandler? PropertyChanged;

            public string Status
        {
            get => _status;
            private set
            {
                if (_status == value) { return; }

                _status = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));

            } 

        }

        public AsyncCommand StartListeningCommand { get; }

        public AsyncCommand InviteCommand { get; }
        public AsyncCommand AcceptCommand { get; }
        public AsyncCommand RejectCommand { get; }
        public AsyncCommand DisconnectCommand { get; }

        public MainViewModel()
        {
            StartListeningCommand = new AsyncCommand(StartListeningAsync);

            InviteCommand = new AsyncCommand(InviteAsync);
            AcceptCommand = new AsyncCommand(() => Task.CompletedTask, () => false);
            RejectCommand = new AsyncCommand(() => Task.CompletedTask, () => false);
            DisconnectCommand = new AsyncCommand(() => Task.CompletedTask, () => false); 
        }


        // Validerar lyssningsporten, väntar asynchronous på en TCP-klient och visar resultatet i statusraden.
        private async Task StartListeningAsync()
        {
            if (!TryParsePort(ListenPort, out int port))
            {
                Status = "Ange lyssningsport mellan 1 och 65535.";
                return;
            }

            try
            {
                Status = $"Väntar på TCP-connection på port {port}…";
                using TcpClient peer = await P2pConnection.ListenOnceAsync(port);
                Status = $"TCP-client anslöt på port {port}.";
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                Status = $"Port {port} används redan";
            }
            catch (SocketException)
            {
                Status = $"Gick inte att lyssna på port {port}.";
            }
        }


        /// Validerar motpartens IP-adress och port, försöker ansluta via TCP och visar resultatet i statusraden.
        private async Task InviteAsync()
        {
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
                using TcpClient peer = await PeerConnection.ConnectAsync(address, port);
                Status = $"TCP-anslutningen till {address} på port {port} lyckades.";
            }
            catch (SocketException)
            {
                Status = $"Det gick inte att ansluta till {address} på port {port}.";
            }
        }
    }

}


