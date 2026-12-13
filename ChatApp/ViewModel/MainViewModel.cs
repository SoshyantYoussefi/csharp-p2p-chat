using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.ComponentModel;
using ChatApp.ViewModel.Commands;

namespace ChatApp.ViewModel
{
    public sealed class MainViewModel: INotifyPropertyChanged
    {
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



            InviteCommand = new AsyncCommand(PreviewInvitationAsync);
            AcceptCommand = new AsyncCommand(() => Task.CompletedTask, () => false);
            RejectCommand = new AsyncCommand(() => Task.CompletedTask, () => false);
            DisconnectCommand = new AsyncCommand(() => Task.CompletedTask, () => false);

                
        }

        private async Task StartListeningAsync()


        {


            string port = ListenPort;
            Status = $"Testar lyssningsknappen med port {port}…";
            await Task.Delay(1500);
            Status = $"Lyssningsknappen fungerar. Vald port är {port}.";
        }

        private Task PreviewInvitationAsync()
        {
            Status = $"Vald mottagare är {RemoteAddress}:{RemotePort}.";
            return Task.CompletedTask;
        }
    }

}


