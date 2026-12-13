using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Controls;
namespace ChatApp.Model
{
    internal static class P2pConnection
    {
         //ListenOnceAsync öppnar porten och väntar på en klient.När en klient ansluter får du en TcpClient för just den anslutningen. finally stänger lyssnaren även vid fel.Den accepterade klienten kan leva vidare på egen hand.
        public static async Task<TcpClient> ListenOnceAsync(int port)
        {

            TcpListener listener = TcpListener.Create(port);

            try
            {
                listener.Start();
                return await listener.AcceptTcpClientAsync();
            }
            finally { listener.Stop(); }
        }

        //ConnectAsync skapar klienten på den sida som tar initierar. Om anslutningen misslyckas städar catch upp klienten. throw skickar felet vidare till ViewModelen.
        public static async Task<TcpClient> ConnectAsync(IPAddress address, int port)
        {

            var client = new TcpClient(address.AddressFamily);

            try
            {
                await client.ConnectAsync(address, port);
                return client;
            }
            catch
            {
                client.Dispose();
                throw;
            }



        }
    }
}

