using ChatApp.Model;
using ChatApp.ViewModel.Commands;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ChatApp.ViewModel
{
    public sealed partial class MainViewModel
    {
        // En skrivning åt gången så att text, Buzz och frånkoppling inte blandas på samma rad.
        private readonly SemaphoreSlim _sendGate = new(1, 1);

        private StreamWriter? _chatWriter;
        private string _localChatName = "";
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

        public bool IsChatOpen => _disconnect is not null;

        public AsyncCommand DisconnectCommand { get; }

        private CancellationTokenSource? _disconnect;

        private Task DisconnectAsync()
        {
            // Cancel avbryter ReadLineAsync även när motparten är tyst.
            _disconnect?.Cancel();
            RefreshCommands();
            return Task.CompletedTask;
        }

        private async Task SendAsync(StreamWriter writer, Message message)
        {
            await _sendGate.WaitAsync();

            try
            {
                // TCP ger oss en ström av byte. Radslutet markerar var ett JSON-meddelande slutar.
                await writer.WriteLineAsync(JsonSerializer.Serialize(message));
            }
            finally
            {
                _sendGate.Release();
            }
        }

        private async Task MonitorConnectionAsync(
            StreamReader reader, StreamWriter writer, string peerName, string localName)
        {

            DateTimeOffset startedAt = DateTimeOffset.UtcNow;


            using var disconnect = new CancellationTokenSource();
            _disconnect = disconnect;

            _chatWriter = writer;
            _localChatName = localName;
            DraftMessage = "";

            Messages.Clear();
            // Båda panelernas synlighet beror på om chatten är öppen.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChatOpen)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHistoryOpen)));

            Status = $"Ansluten till {peerName}.";
            RefreshCommands();

            try
            {
                while (true)
                {
                    string? line = await reader.ReadLineAsync(disconnect.Token);

                    // null betyder att strömmen tog slut utan ett meddelande om frånkoppling.
                    if (line is null)
                    {
                        Status = $"Anslutningen till {peerName} bröts.";
                        return;
                    }

                    Message? message = JsonSerializer.Deserialize<Message>(line);

                    if (message?.Type == "disconnect")
                    {
                        Status = $"{peerName} kopplade från.";
                        return;
                    }

                    if (message?.Type == "buzz")
                    {
                        Status = $"{peerName} skickade en Buzz.";
                        BuzzReceived?.Invoke(this, EventArgs.Empty);

                        // Hoppa till nästa läsning så att Buzz inte sparas som en chattrad.
                        continue;
                    }

                    if (message?.Type != "chat" || string.IsNullOrWhiteSpace(message.Text))
                    {
                        throw new ChatProtocolException();
                    }

                    Messages.Add(new ChatScreen(peerName, message.Text));
                }
            }

            catch (ChatProtocolException)
            {
                Status = $"Oväntat meddelande från {peerName}. Anslutningen stängs.";
            }

            catch (OperationCanceledException) when (disconnect.IsCancellationRequested)
            {
                // Meddela motparten så att den kan skilja ett knapptryck från ett avbrott.
                await SendAsync(writer, new Message("disconnect", null));
                Status = "Du kopplade från.";
            }
            finally
            {
                _chatWriter = null;
                _disconnect = null;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChatOpen)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHistoryOpen)));
                RefreshCommands();

                // Låt en pågående skrivning bli klar innan anroparen stänger strömmen.
                await _sendGate.WaitAsync();
                _sendGate.Release();

                await SaveConversationAsync(localName, peerName, startedAt);
            }
        }

        private bool CanSendToPeer()
        {
            return _chatWriter is not null &&
                   _disconnect is { IsCancellationRequested: false };
        }

        private bool CanSendMessage()
        {
            return CanSendToPeer() && !string.IsNullOrWhiteSpace(DraftMessage);
        }

        private async Task SendBuzzAsync()
        {
            StreamWriter? writer = _chatWriter;
            if (writer is null || !CanSendToPeer())
            {
                return;
            }

            try
            {
                await SendAsync(writer, new Message("buzz", Name: null));
            }
            catch (IOException)
            {
                Status = "Buzz kunde inte skickas.";
            }
        }

        private async Task SendChatMessageAsync()
        {
            StreamWriter? writer = _chatWriter;
            if (writer is null || !CanSendMessage())
            {
                return;
            }

            string draft = DraftMessage;
            string text = draft.Trim();

            try
            {
                await SendAsync(writer, new Message("chat", Name: null, Text: text));

                // Anslutningen kan ha stängts medan skrivningen pågick.
                if (_chatWriter != writer)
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
