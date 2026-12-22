using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ChatApp.Model
{
    internal enum DisconnectReason { Local, Remote, ConnectionLost, InvalidMessage }

    internal sealed class ChatConnection
    {
        // En skrivning åt gången så att text, Buzz och frånkoppling inte blandas på samma rad.
        private readonly SemaphoreSlim _sendGate = new(1, 1);
        private StreamWriter? _chatWriter;
        private CancellationTokenSource? _disconnect;
        private TaskCompletionSource<bool>? _invitationDecision;

        public event EventHandler<string>? InvitationReceived;
        public event EventHandler? InvitationSent;
        public event EventHandler? InvitationRejected;
        public event EventHandler<string>? ConnectionFailed;
        public event EventHandler<string>? Connected;
        public event EventHandler<string>? MessageReceived;
        public event EventHandler? BuzzReceived;
        public event EventHandler<DisconnectReason>? Disconnected;

        public bool HasPendingInvitation => _invitationDecision?.Task.IsCompleted == false;
        public bool IsConnected => _disconnect is not null;
        public bool CanSend => _disconnect is { IsCancellationRequested: false };

        public void AnswerInvitation(bool accepted)
        {
            // TrySetResult ger den väntande metoden vårt svar. Bara första svaret räknas.
            _invitationDecision?.TrySetResult(accepted);
        }

        public async Task ListenAsync(int port, string ownName)
        {
            try
            {
                using TcpClient peer = await P2pConnection.ListenOnceAsync(port);

                // leaveOpen gör att läsaren och skrivaren kan dela strömmen tills klienten stängs.
                NetworkStream stream = peer.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
                // AutoFlush gör att ett svar inte blir kvar i skrivarens buffert.
                using var writer = new StreamWriter(stream, leaveOpen: true) { AutoFlush = true };

                string? line = await reader.ReadLineAsync();

                if (line is null)
                {
                    ConnectionFailed?.Invoke(this, "Motparten kopplade bort innan invite kom.");
                    return;
                }

                Message? invitation = JsonSerializer.Deserialize<Message>(line);

                if (invitation?.Type != "invite" || string.IsNullOrWhiteSpace(invitation.Name))
                {
                    ConnectionFailed?.Invoke(this, "Ogiltigt.");
                    return;
                }

                // Knapptrycket ger oss svaret utan att vi behöver blockera fönstret.
                var decision = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                _invitationDecision = decision;
                bool accepted;
                try
                {
                    InvitationReceived?.Invoke(this, invitation.Name);
                    accepted = await decision.Task;
                }
                finally
                {
                    _invitationDecision = null;
                }

                if (!accepted)
                {
                    await SendAsync(writer, new Message("reject", null));
                    return;
                }

                await SendAsync(writer, new Message("accept", ownName));
                await MonitorConnectionAsync(reader, writer, invitation.Name);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                ConnectionFailed?.Invoke(this, $"Port {port} används redan");
            }
            catch (SocketException)
            {
                ConnectionFailed?.Invoke(this, $"Gick inte att lyssna på port {port}.");
            }
            catch (JsonException)
            {
                ConnectionFailed?.Invoke(this, "Inbjudan gick inte att läsa som JSON.");
            }
            catch (IOException)
            {
                ConnectionFailed?.Invoke(this, "Anslutningen bröts när inbjudan skulle läsas.");
            }
        }

        public async Task InviteAsync(IPAddress address, int port, string name)
        {
            try
            {
                using TcpClient peer = await P2pConnection.ConnectAsync(address, port);

                NetworkStream stream = peer.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
                using var writer = new StreamWriter(stream, leaveOpen: true) { AutoFlush = true };

                await SendAsync(writer, new Message("invite", name));
                InvitationSent?.Invoke(this, EventArgs.Empty);

                string? line = await reader.ReadLineAsync();

                if (line is null)
                {
                    ConnectionFailed?.Invoke(this, "Andra personen kopplade från innan svar kom.");
                    return;
                }

                Message? reply = JsonSerializer.Deserialize<Message>(line);

                if (reply?.Type == "reject")
                {
                    InvitationRejected?.Invoke(this, EventArgs.Empty);
                    return;
                }

                if (reply?.Type != "accept" || string.IsNullOrWhiteSpace(reply.Name))
                {
                    ConnectionFailed?.Invoke(this, "Motparten skickade ett ogiltigt svar.");
                    return;
                }

                await MonitorConnectionAsync(reader, writer, reply.Name);
            }
            catch (SocketException)
            {
                ConnectionFailed?.Invoke(this, $"Det gick inte att ansluta till {address} på port {port}.");
            }
            catch (JsonException)
            {
                ConnectionFailed?.Invoke(this, "Meddelandet gick inte att läsa som JSON.");
            }
            catch (IOException)
            {
                ConnectionFailed?.Invoke(this, "Anslutningen bröts.");
            }
        }

        public void Disconnect()
        {
            // Cancel avbryter ReadLineAsync även när motparten är tyst.
            _disconnect?.Cancel();
        }

        public Task<bool> SendMessageAsync(string text)
        {
            return SendToPeerAsync(new Message("chat", Name: null, Text: text));
        }

        public Task SendBuzzAsync()
        {
            return SendToPeerAsync(new Message("buzz", Name: null));
        }

        private async Task<bool> SendToPeerAsync(Message message)
        {
            StreamWriter? writer = _chatWriter;
            if (writer is null || !CanSend)
            {
                return false;
            }

            await SendAsync(writer, message);
            // Anslutningen kan ha stängts medan skrivningen pågick.
            return _chatWriter == writer;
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
            StreamReader reader, StreamWriter writer, string peerName)
        {
            using var disconnect = new CancellationTokenSource();
            _disconnect = disconnect;
            _chatWriter = writer;
            var reason = DisconnectReason.ConnectionLost;

            try
            {
                Connected?.Invoke(this, peerName);

                while (true)
                {
                    string? line = await reader.ReadLineAsync(disconnect.Token);

                    // null betyder att strömmen tog slut utan ett meddelande om frånkoppling.
                    if (line is null)
                    {
                        return;
                    }

                    Message? message = JsonSerializer.Deserialize<Message>(line);

                    if (message?.Type == "disconnect")
                    {
                        reason = DisconnectReason.Remote;
                        return;
                    }

                    if (message?.Type == "buzz")
                    {
                        BuzzReceived?.Invoke(this, EventArgs.Empty);
                        continue;
                    }

                    if (message?.Type != "chat" || string.IsNullOrWhiteSpace(message.Text))
                    {
                        throw new ChatProtocolException();
                    }

                    MessageReceived?.Invoke(this, message.Text);
                }
            }
            catch (IOException)
            {
                reason = DisconnectReason.ConnectionLost;
            }
            catch (ChatProtocolException)
            {
                reason = DisconnectReason.InvalidMessage;
            }
            catch (JsonException)
            {
                reason = DisconnectReason.InvalidMessage;
            }
            catch (OperationCanceledException) when (disconnect.IsCancellationRequested)
            {
                // Meddela motparten så att den kan skilja ett knapptryck från ett avbrott.
                await SendAsync(writer, new Message("disconnect", null));
                reason = DisconnectReason.Local;
            }
            finally
            {
                _chatWriter = null;
                _disconnect = null;
                Disconnected?.Invoke(this, reason);

                // Låt en pågående skrivning bli klar innan anroparen stänger strömmen.
                await _sendGate.WaitAsync();
                _sendGate.Release();
            }
        }
    }
}
