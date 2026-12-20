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
            Directory.CreateDirectory(_folder);

            string filePath = Path.Combine(_folder, $"{conversation.Id:N}.json");
            string tempPath = Path.ChangeExtension(filePath, ".tmp");

            try
            {
                // Skriv till .tmp så att historiken aldrig läser en halvskriven JSON-fil.
                await using (FileStream stream = File.Create(tempPath))
                {
                    var options = new JsonSerializerOptions { WriteIndented = true };
                    await JsonSerializer.SerializeAsync(stream, conversation, options);
                }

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

            if (!Directory.Exists(_folder))
            {
                return (conversations, skippedFiles);
            }

            foreach (string filePath in Directory.EnumerateFiles(_folder, "*.json"))
            {
                try
                {
                    await using FileStream stream = File.OpenRead(filePath);

                    Conversation? conversation =
                        await JsonSerializer.DeserializeAsync<Conversation>(stream);

                    // Även giltig JSON kan sakna listan med meddelanden.
                    if (conversation is null || conversation.Messages is null)
                    {
                        skippedFiles++;
                        continue;
                    }

                    conversations.Add(conversation);
                }
                catch (JsonException)
                {
                    // En trasig fil ska inte hindra oss från att läsa resten av historiken.
                    skippedFiles++;
                }
            }

            return (conversations, skippedFiles);
        }
    }
}
