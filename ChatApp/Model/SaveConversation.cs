using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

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
    }
}