using ChatApp.ViewModel.Commands;
using System.ComponentModel;

namespace ChatApp.ViewModel
{
    // partial gör att Connection, Chat och History tillhör samma klass och delar tillstånd.
    public sealed partial class MainViewModel : INotifyPropertyChanged
    {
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
            // Första lambdan kör kommandot. Den andra avgör om knappen är aktiv.
            StartListeningCommand = new AsyncCommand(
                () => RunConnectionAsync(StartListeningAsync), () => !_isBusy);

            InviteCommand = new AsyncCommand(
                () => RunConnectionAsync(InviteAsync), () => !_isBusy);

            AcceptCommand = new AsyncCommand(
                () => AnswerInvitationAsync(true),
                () => _invitationDecision?.Task.IsCompleted == false);

            RejectCommand = new AsyncCommand(
                () => AnswerInvitationAsync(false),
                () => _invitationDecision?.Task.IsCompleted == false);

            DisconnectCommand = new AsyncCommand(
                DisconnectAsync,
                () => _disconnect is { IsCancellationRequested: false });

            SendMessageCommand = new AsyncCommand(SendChatMessageAsync, CanSendMessage);

            BuzzCommand = new AsyncCommand(SendBuzzAsync, CanSendToPeer);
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
