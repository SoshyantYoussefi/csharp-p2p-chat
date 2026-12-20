using ChatApp.Model;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ChatApp.ViewModel
{
    public sealed partial class MainViewModel
    {
        private readonly SaveConversation _saveConversation = new(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ChatApp",
                "Conversations"));

        public ObservableCollection<Conversation> History { get; } = new();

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

                // FilteredHistory beror på söktexten, så WPF behöver få besked om båda.
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HistorySearch)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FilteredHistory)));
            }
        }

        public IEnumerable<Conversation> FilteredHistory
        {
            get
            {
                string query = HistorySearch.Trim();

                // Tom sökning visar alla. OrdinalIgnoreCase gör att Bo och bo ger samma träffar.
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

                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedConversation)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHistoryOpen)));
            }
        }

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
                var (conversations, skippedFiles) = await _saveConversation.LoadAsync();

                History.Clear();

                foreach (Conversation conversation in conversations.OrderByDescending(c => c.StartedAt))
                {
                    History.Add(conversation);
                }

                // FilteredHistory är en kopia och uppdateras inte automatiskt när History ändras.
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

        private async Task SaveConversationAsync(
            string localName, string peerName, DateTimeOffset startedAt)
        {
            if (Messages.Count > 0)
            {
                // Kopiera raderna innan nästa chatt kan tömma Messages.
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
}
