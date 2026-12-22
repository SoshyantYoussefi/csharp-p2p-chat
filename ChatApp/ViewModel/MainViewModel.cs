using ChatApp.Model;
using ChatApp.ViewModel.Commands;
using System.ComponentModel;

namespace ChatApp.ViewModel
{
    // partial gör att Connection, Chat och History tillhör samma klass och delar tillstånd.
    public sealed partial class MainViewModel : INotifyPropertyChanged
    {
        private readonly ChatConnection _connection = new();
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

        public MainViewModel()
        {
            _connection.InvitationReceived += (_, name) =>
            {
                Status = $"{name} vill chatta med dig.";
                RefreshCommands();
            };
            _connection.InvitationSent += (_, _) => Status = "Skickad invite. Väntar svar";
            _connection.InvitationRejected += (_, _) => Status = "Andra person rejectade inbjudan.";
            _connection.ConnectionFailed += (_, error) => Status = error;
            _connection.Connected += OnConnected;
            _connection.MessageReceived += (_, text) => Messages.Add(new ChatScreen(_peerName, text));
            _connection.BuzzReceived += OnBuzzReceived;
            _connection.Disconnected += OnDisconnected;

            // Första lambdan kör kommandot. Den andra avgör om knappen är aktiv.
            StartListeningCommand = new AsyncCommand(
                () => RunConnectionAsync(StartListeningAsync), () => !_isBusy);

            InviteCommand = new AsyncCommand(
                () => RunConnectionAsync(InviteAsync), () => !_isBusy);

            AcceptCommand = new AsyncCommand(
                () => AnswerInvitationAsync(true),
                () => _connection.HasPendingInvitation);

            RejectCommand = new AsyncCommand(
                () => AnswerInvitationAsync(false),
                () => _connection.HasPendingInvitation);

            DisconnectCommand = new AsyncCommand(DisconnectAsync, () => _connection.CanSend);

            SendMessageCommand = new AsyncCommand(SendChatMessageAsync, CanSendMessage);

            BuzzCommand = new AsyncCommand(SendBuzzAsync, () => _connection.CanSend);
        }

        private void RefreshCommands()
        {
            // När anslutningen ändras behöver WPF kontrollera flera knappar samtidigt.
            StartListeningCommand.RaiseCanExecuteChanged();
            InviteCommand.RaiseCanExecuteChanged();
            AcceptCommand.RaiseCanExecuteChanged();
            RejectCommand.RaiseCanExecuteChanged();
            DisconnectCommand.RaiseCanExecuteChanged();
            SendMessageCommand.RaiseCanExecuteChanged();
            BuzzCommand.RaiseCanExecuteChanged();
        }
    }
}
