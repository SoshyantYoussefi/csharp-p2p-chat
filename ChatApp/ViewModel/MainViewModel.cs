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



        // Lokal historik för den användare som är inloggad i Windows.
        private readonly SaveConversation _saveConversation = new(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ChatApp",
                "Conversations"));


        // Chattmeddelanden och frånkoppling delar samma skrivare.
        // En skrivning får pågå åt gången.
        private readonly SemaphoreSlim _sendGate = new(1, 1);

        private StreamWriter? _chatWriter;
        private string _localChatName = "";
        private string _draftMessage = "";

        public AsyncCommand SendMessageCommand { get; }

        //Ljudbuzz
        public AsyncCommand BuzzCommand { get; }

        // Vi får svar när motparten skickar en Buzz.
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

                // WPF läser om textfältet när vi exempelvis tömmer det efter sändning.
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DraftMessage)));

                // Knappen omprövas direkt när användaren skriver eller raderar text.
                SendMessageCommand.RaiseCanExecuteChanged();
            }
        }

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

        // En post per sparad konversation. Messages innehåller raderna i den aktiva chatten.
        public ObservableCollection<Conversation> History { get; } = new();

        //Sökning i historiken:
        private string _historySearch = "";
        private Conversation? _selectedConversation;

        public string HistorySearch
        {
            get => _historySearch;
            set
            {
                if (_historySearch == value)
                {
                    return;
                }

                _historySearch = value;

                // Söktexten ändrades, så WPF behöver läsa om träfflistan.
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HistorySearch)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FilteredHistory)));
            }
        }

        public IEnumerable<Conversation> FilteredHistory
        {
            get
            {
                string query = HistorySearch.Trim();

                // Where väljer ut träffarna och behåller den befintliga datumordningen.
                return History
                    .Where(conversation =>
                        query.Length == 0 ||
                        (conversation.OtherName ?? "").Contains(query, StringComparison.OrdinalIgnoreCase))
                    .ToArray();
            }
        }

        public Conversation? SelectedConversation
        {
            get => _selectedConversation;
            set
            {
                if (_selectedConversation == value)
                {
                    return;
                }

                _selectedConversation = value;

                // Ett nytt val påverkar både vilka meddelanden som visas och om panelen syns.
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedConversation)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHistoryOpen)));
            }
        }

        // Historiken visas till höger när den aktiva chatten är stängd.
        public bool IsHistoryOpen => SelectedConversation is not null && !IsChatOpen;

        private string _historyStatus = "";

        public string HistoryStatus
        {
            get => _historyStatus;
            private set
            {
                _historyStatus = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HistoryStatus)));
            }
        }

        public async Task LoadHistoryAsync()
        {
            try
            {
                // Plocka ut båda värdena som LoadAsync returnerar.
                var (conversations, skippedFiles) = await _saveConversation.LoadAsync();

                // Töm den gamla listan när läsningen lyckats så att posterna inte dubbleras.
                History.Clear();

                foreach (Conversation conversation in conversations.OrderByDescending(c => c.StartedAt))
                {
                    History.Add(conversation);
                }

                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FilteredHistory)));

                HistoryStatus = skippedFiles > 0
                    ? $"Kunde inte läsa {skippedFiles} historikfil(er)."
                    : "";
            }
            catch (IOException)
            {
                HistoryStatus = "Gick inte att läsa.";
            }
        }

        // WPF får besked när en chattrad läggs till eller tas bort. ObservableCOllection enligt kurskrav.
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

            SendMessageCommand = new AsyncCommand(SendChatMessageAsync, CanSendMessage);

            BuzzCommand = new AsyncCommand(SendBuzzAsync, CanSendToPeer);
        }      
                             //CancellationTokenSource inbyggd .NET


        private void RefreshCommands()
        {
            // WPF frågar varje kommando om dess knapp ska vara klickbar.
            StartListeningCommand.RaiseCanExecuteChanged();
            InviteCommand.RaiseCanExecuteChanged();
            AcceptCommand.RaiseCanExecuteChanged();
            RejectCommand.RaiseCanExecuteChanged();
            DisconnectCommand.RaiseCanExecuteChanged();
            SendMessageCommand.RaiseCanExecuteChanged();
            BuzzCommand.RaiseCanExecuteChanged();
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

        private async Task SendAsync(StreamWriter writer, Message message)
        {
            // Vänta asynkront om en annan JSON-rad håller på att skrivas.
            await _sendGate.WaitAsync();

            try
            {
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

            // Metoden börjar när inbjudan har accepterats.
            DateTimeOffset startedAt = DateTimeOffset.UtcNow;


            // Varje anslutning får en egen signal för lokal frånkoppling.
            using var disconnect = new CancellationTokenSource();
            _disconnect = disconnect;

            // Skicka använder skrivaren och namnet för den här anslutningen.
            _chatWriter = writer;
            _localChatName = localName;
            DraftMessage = "";

            Messages.Clear(); // Varje ny anslutning börjar med en tom konversation.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChatOpen)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHistoryOpen)));

            Status = $"Ansluten till {peerName}.";
            RefreshCommands();

            try
            {
                while (true)
                {
                    // En läsning åt gången. Efter en chattrad väntar vi på nästa.
                    string? line = await reader.ReadLineAsync(disconnect.Token);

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

                        // Gå direkt till nästa läsning och håll anslutningen öppen.
                        continue;
                    }

                    if (message?.Type != "chat" || string.IsNullOrWhiteSpace(message.Text))
                    {
                        // Kurskrav: Eget definierat exception används här
                        throw new ChatProtocolException();
                    }

                    // Vi fick namnet från motparten redan när inbjudan accepterades.
                    Messages.Add(new ChatScreen(peerName, message.Text));
                }
            }

            catch (ChatProtocolException)
            {
                // Visa ett begripligt fel. Befintliga finally återställer chattläget.
                Status = $"Oväntat meddelande från {peerName}. Anslutningen stängs.";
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
                // Stäng för nya skickförsök och dölj konversationsytan.
                _chatWriter = null;
                _disconnect = null;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChatOpen)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHistoryOpen)));
                RefreshCommands();

                // Låt en pågående skrivning bli klar innan anroparen stänger strömmen.
                await _sendGate.WaitAsync();
                _sendGate.Release();

                if (Messages.Count > 0)
                {
                    // ToArray tar en egen kopia av raderna för just den här konversationen.
                    var conversation = new Conversation(
                        Guid.NewGuid(), localName, peerName, startedAt, Messages.ToArray());

                    try
                    {
                        await _saveConversation.SaveAsync(conversation);
                        await LoadHistoryAsync();
                    }
                    catch (IOException)
                    {
                        Status += " Gick ej att spara.";
                    }
                }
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

                await MonitorConnectionAsync(reader, writer, reply.Name, name);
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

        private bool CanSendToPeer()
        {
            // Både text och Buzz behöver en aktiv anslutning.
            return _chatWriter is not null &&
                   _disconnect is { IsCancellationRequested: false };
        }

        private bool CanSendMessage()
        {
            // Textknappen behöver dessutom något att skicka.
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
                // Buzz behöver bara en meddelandetyp. Motparten vet redan vem vi är.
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

            // Spara den aktuella texten. Användaren kan fortsätta skriva under tiden.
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

                // Töm bara fältet om användaren fortfarande har kvar samma utkast.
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


