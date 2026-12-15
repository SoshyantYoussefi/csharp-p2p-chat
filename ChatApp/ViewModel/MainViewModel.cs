using ChatApp.Model;
using ChatApp.ViewModel.Commands;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.ObjectModel;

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

        // WPF får besked när en chattrad läggs till eller tas bort.
        public ObservableCollection<ChatScreen> Messages { get; } = new();

        // _disconnect finns från det att anslutningen är accepterad
        // tills MonitorConnectionAsync avslutar den.
        public bool IsChatOpen => _disconnect is not null;

        public AsyncCommand StartListeningCommand { get; }
        public AsyncCommand InviteCommand { get; }
        public AsyncCommand AcceptCommand { get; }
        public AsyncCommand RejectCommand { get; }
        public AsyncCommand DisconnectCommand { get; }

        // En instans hanterar en nätverksoperation åt gången.
        private bool _isBusy;

        // Nätverksmetoden väntar på att Acceptera eller Neka fyller i svaret.
        private TaskCompletionSource<bool>? _invitationDecision;

        // Koppla från använder den här för att avbryta väntan på nästa rad.
        private CancellationTokenSource? _disconnect;

        public MainViewModel() //Konstruktorn
                               //() tar emot några argument (lambda).
        {
            StartListeningCommand = new AsyncCommand(
                () => RunConnectionAsync(StartListeningAsync), () => !_isBusy); //första argumentet säger vad som ska köras. 
            //Vid klick körs RunConnectionAsync, som sätter _isBusy = true, väntar på StartListeningAsync och återställer _isBusy i finally när arbetet är klart

            InviteCommand = new AsyncCommand(
                () => RunConnectionAsync(InviteAsync), () => !_isBusy);

            // isBusy raden fungerar så att när nån frågar om knappen får användas, returnera true om vi inte är upptagna

            // Knapparna är aktiva bara medan det finns ett obesvarat val.
            AcceptCommand = new AsyncCommand(
                () => AnswerInvitationAsync(true), 
                () => _invitationDecision?.Task.IsCompleted == false);

            RejectCommand = new AsyncCommand(   
                () => AnswerInvitationAsync(false),
                () => _invitationDecision?.Task.IsCompleted == false);

            DisconnectCommand = new AsyncCommand(
                DisconnectAsync,
                () => _disconnect is { IsCancellationRequested: false }); // Knappen Koppla från får användas om _disconnect finns och ingen frånkoppling har begärts ännu.
        }                           //CancellationTokenSource inbyggd .NET


        private void RefreshCommands()
        {
            // WPF frågar varje kommando om dess knapp ska vara klickbar.
            StartListeningCommand.RaiseCanExecuteChanged();
            InviteCommand.RaiseCanExecuteChanged();
            AcceptCommand.RaiseCanExecuteChanged();
            RejectCommand.RaiseCanExecuteChanged();
            DisconnectCommand.RaiseCanExecuteChanged();
        }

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
                // Efter svar, frånkoppling eller fel kan användaren försöka igen.
                _isBusy = false;
                RefreshCommands();
            }
        }


        private Task AnswerInvitationAsync(bool accepted)
        {
            // TrySetResult väcker metoden som väntar på valet.
            // true betyder acceptera. false betyder neka.
            _invitationDecision?.TrySetResult(accepted);
            RefreshCommands();
            return Task.CompletedTask;
        }

        private Task DisconnectAsync()
        {
            // Knappen signalerar att vi vill avsluta.
            // Metoden som äger anslutningen skickar sedan frånkopplingsmeddelandet.
            _disconnect?.Cancel();
            RefreshCommands();
            return Task.CompletedTask;
        }

        private static Task SendAsync(StreamWriter writer, Message message)
        {
            // Samma format för inbjudan, svar och frånkoppling. Ett JSON-objekt per rad.
            return writer.WriteLineAsync(JsonSerializer.Serialize(message));
        }

        private async Task MonitorConnectionAsync( 
                                                   
    StreamReader reader, StreamWriter writer, string peerName)
        {
            // Varje anslutning får en egen signal för lokal frånkoppling.
            using var disconnect = new CancellationTokenSource();
            _disconnect = disconnect;

            Messages.Clear(); // Varje ny anslutning börjar med en tom konversation.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChatOpen)));

            Status = $"Ansluten till {peerName}.";
            RefreshCommands();

            try
            {
                // Metoden håller anslutningen öppen medan vi väntar på motparten.
                string? line = await reader.ReadLineAsync(disconnect.Token);

                if (line is null)
                {
                    // Strömmen stängdes innan vi fick ett frånkopplingsmeddelande.
                    Status = $"Anslutningen till {peerName} bröts.";
                    return;
                }

                Message? message = JsonSerializer.Deserialize<Message>(line);
                Status = message?.Type == "disconnect"
                    ? $"{peerName} kopplade från."
                    : $"Oväntat meddelande från {peerName}. Anslutningen stängs.";
            }
            catch (OperationCanceledException) when (disconnect.IsCancellationRequested)
            {
                // Vårt eget knapptryck avbröt läsningen. Säg till motparten innan vi stänger. Vid klick på Koppla från skickar vi "disconnect" så att motparten
                                                            //kan visa vem som kopplade från. Annars visar ett strömslut att anslutningen bröts.
                await SendAsync(writer, new Message("disconnect", null));
                Status = "Du kopplade från.";
            }
            finally
            {
                // När anslutningen är slut ska knappen bli grå igen.
                _disconnect = null;
                // När anslutningen avslutas läser WPF om IsChatOpen och döljer ytan.
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChatOpen)));
                RefreshCommands();
            }
        }


        // Validerar lyssningsporten, väntar asynchronous på en TCP-klient och visar resultatet i statusraden.
        private async Task StartListeningAsync()
        {

            // Spara och kontrollera namnet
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

                // TCP-stream både läsa och skriva.
                NetworkStream stream = peer.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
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

                // Skapa ett väntande svar innan knapparna aktiveras.
                var decision = new TaskCompletionSource<bool>( // Vänta på användarens val. Vid acceptans skickar vi tillbaka vårt namn.
                    TaskCreationOptions.RunContinuationsAsynchronously);

                _invitationDecision = decision;
                Status = $"{invitation.Name} vill chatta med dig.";
                RefreshCommands();

                bool accepted;
                try
                {
                    // nätverksmetoden väntar. WPF fortsätter ta tryck.
                    accepted = await decision.Task;
                }
                finally
                {
                    // Ta bort option att svara igen när man valt.
                    _invitationDecision = null;
                    RefreshCommands();
                }

                if (!accepted)
                {
                    // Skicka status innan metoden lämnas och stänger TCP-connectionen.
                    await SendAsync(writer, new Message("reject", null));
                    Status = "Du nekade inbjudan.";
                    return;
                }

                // Skicka mottagarens namn
                await SendAsync(writer, new Message("accept", ownName));
                await MonitorConnectionAsync(reader, writer, invitation.Name);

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
            //Vi kollar först att en rad kom fram, sedan att den är giltig JSON och sen att den innehåller rätt typ och ett namn.

        }

        /// Validerar motpartens IP-adress och port, försöker ansluta via TCP och visar resultatet i statusraden.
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

                // Vi väntar på svaret över samma TCP-anslutning som vi skickade inbjudan på.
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

                // För att gå vidare behöver vi både ett accepterat svar och motpartens namn.
                if (reply?.Type != "accept" || string.IsNullOrWhiteSpace(reply.Name))
                {
                    Status = "Motparten skickade ett ogiltigt svar.";
                    return;
                }

                await MonitorConnectionAsync(reader, writer, reply.Name);
            }
            catch (SocketException)
            {
                // TCP-anslutningen kunde inte upprättas.
                Status = $"Det gick inte att ansluta till {address} på port {port}.";
            }
            catch (JsonException)
            {
                // Motpartens meddelande gick inte att tolka.
                Status = "Meddelandet gick inte att läsa som JSON.";
            }
            catch (IOException)
            {
                // Ett fel uppstod när vi läste eller skrev på anslutningen.
                Status = "Anslutningen bröts.";
            }
        } 
    } 
} 


