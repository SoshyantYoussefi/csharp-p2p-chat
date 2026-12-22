using ChatApp.Model;
using ChatApp.ViewModel.Commands;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;

namespace ChatApp.ViewModel
{
    public sealed partial class MainViewModel
    {
        private string _localChatName = "";
        private string _peerName = "";
        private DateTimeOffset? _startedAt;
        private string _draftMessage = "";

        public AsyncCommand SendMessageCommand { get; }

        public AsyncCommand BuzzCommand { get; }

        public event EventHandler? BuzzReceived;

        public string DraftMessage
        {
            get => _draftMessage;
            set
            {
                if (_draftMessage == value)
                {
                    return;
                }

                _draftMessage = value;

                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DraftMessage)));

                SendMessageCommand.RaiseCanExecuteChanged();
            }
        }

        public ObservableCollection<ChatScreen> Messages { get; } = new();

        public bool IsChatOpen => _connection.IsConnected;

        public AsyncCommand DisconnectCommand { get; }

        private Task DisconnectAsync()
        {
            _connection.Disconnect();
            RefreshCommands();
            return Task.CompletedTask;
        }

        private void OnConnected(object? sender, string peerName)
        {
            _startedAt = DateTimeOffset.UtcNow;
            _peerName = peerName;
            DraftMessage = "";

            Messages.Clear();
            Status = $"Ansluten till {peerName}.";
            RefreshChat();
        }

        private void OnBuzzReceived(object? sender, EventArgs e)
        {
            Status = $"{_peerName} skickade en Buzz.";
            BuzzReceived?.Invoke(this, EventArgs.Empty);
        }

        private void OnDisconnected(object? sender, DisconnectReason reason)
        {
            Status = reason switch
            {
                DisconnectReason.Local => "Du kopplade från.",
                DisconnectReason.Remote => $"{_peerName} kopplade från.",
                DisconnectReason.InvalidMessage => $"Oväntat meddelande från {_peerName}. Anslutningen stängs.",
                _ => $"Anslutningen till {_peerName} bröts."
            };
            RefreshChat();
        }

        private void RefreshChat()
        {
            // Båda panelernas synlighet beror på om chatten är öppen.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChatOpen)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHistoryOpen)));
            RefreshCommands();
        }

        private bool CanSendMessage()
        {
            return _connection.CanSend && !string.IsNullOrWhiteSpace(DraftMessage);
        }

        private async Task SendBuzzAsync()
        {
            try
            {
                await _connection.SendBuzzAsync();
            }
            catch (IOException)
            {
                Status = "Buzz kunde inte skickas.";
            }
        }

        private async Task SendChatMessageAsync()
        {
            if (!CanSendMessage())
            {
                return;
            }

            string draft = DraftMessage;
            string text = draft.Trim();

            try
            {
                if (!await _connection.SendMessageAsync(text))
                {
                    return;
                }

                Messages.Add(new ChatScreen(_localChatName, text));

                // Behåll ny text som användaren hunnit skriva medan meddelandet skickades.
                if (DraftMessage == draft)
                {
                    DraftMessage = "";
                }
            }
            catch (IOException)
            {
                Status = "Meddelandet kunde inte skickas.";
            }
        }
    }
}
