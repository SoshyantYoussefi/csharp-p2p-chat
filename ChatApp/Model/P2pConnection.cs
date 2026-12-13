using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
namespace ChatApp.Model
{
    internal static class P2pConnection
    {
        public static async Task<TcpClient> ListenOnceAsync(int port) {
            
            TcpListener listener = TcpListener.Create(port);

            try
            {
                listener.Start();
                return await listener.AcceptTcpClientAsync();
            }
            finally { listener.Stop(); }
 
    }
}
