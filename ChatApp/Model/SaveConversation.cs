using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace ChatApp.Model
{
    internal sealed class SaveConversation
    {
        private readonly string _folder;

        public SaveConversation(string folder)
        {
            _folder = folder;
        }

        public async Task SaveAsync(Conversation conversation)
        {
            // Skapar historikmappen första gången den behövs.
            Directory.CreateDirectory(_folder);

            string filePath = Path.Combine(_folder, $"{conversation.Id:N}.json");
            string tempPath = Path.ChangeExtension(filePath, ".tmp");

            try
            {
                // Skriv hela konversationen till en tillfällig fil först.
                await using (FileStream stream = File.Create(tempPath))
                {
                    var options = new JsonSerializerOptions { WriteIndented = true };
                    await JsonSerializer.SerializeAsync(stream, conversation, options);
                }

                // Nu är filen färdig och kan få sitt slutliga namn.
                File.Move(tempPath, filePath);
            }
            finally
            {
                // Om skrivningen avbröts kan den tillfälliga filen ligga kvar.
                File.Delete(tempPath);
            }
        }

        public async Task<(List<Conversation> Conversations, int SkippedFiles)> LoadAsync()
        {
            var conversations = new List<Conversation>();
            int skippedFiles = 0;

            // Vid första starten kan historikmappen saknas.
            if (!Directory.Exists(_folder))
            {
                return (conversations, skippedFiles);
            }

            // Läs de färdiga JSON-filerna. Tillfälliga .tmp-filer matchar inte.
            foreach (string filePath in Directory.EnumerateFiles(_folder, "*.json"))
            {
                try
                {
                    await using FileStream stream = File.OpenRead(filePath);

                    // DeserializeAsync gör motsatsen till SerializeAsync.
                    // JSON-filen blir ett Conversation-objekt igen.
                    Conversation? conversation =
                        await JsonSerializer.DeserializeAsync<Conversation>(stream);

                    if (conversation is null || conversation.Messages is null)
                    {
                        skippedFiles++;
                        continue;
                    }

                    conversations.Add(conversation);
                }
                catch (JsonException)
                {
                    // Räkna den trasiga filen och fortsätt läsa nästa.
                    skippedFiles++;
                }
            }

            return (conversations, skippedFiles);
        }
    }
}