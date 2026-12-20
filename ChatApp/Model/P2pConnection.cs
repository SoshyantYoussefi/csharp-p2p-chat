using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Controls;
namespace ChatApp.Model
{
    internal static class P2pConnection
    {
        public static async Task<TcpClient> ListenOnceAsync(int port)
        {

            TcpListener listener = TcpListener.Create(port);

            try
            {
                listener.Start();
                return await listener.AcceptTcpClientAsync();
            }
            // Lyssnaren kan stängas direkt. Den accepterade klienten har en egen anslutning.
            finally { listener.Stop(); }
        }

        public static async Task<TcpClient> ConnectAsync(IPAddress address, int port)
        {

            var client = new TcpClient(address.AddressFamily);

            try
            {
                await client.ConnectAsync(address, port);
                // Vid lyckad anslutning tar anroparen över ansvaret för att stänga klienten.
                return client;
            }
            catch
            {
                client.Dispose();
                // throw skickar vidare samma fel och bevarar stackspåret.
                throw;
            }



        }
    }
}

