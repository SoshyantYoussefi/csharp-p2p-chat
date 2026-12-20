using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ChatApp.Model
{
    internal sealed class ChatProtocolException : Exception

    //fångar felet som koden kastar när ett meddelande bryter mot chattens regler.
    {
        public ChatProtocolException()
            : base("Meddelandet följer inte chattprotokollet.")
        {
        }

        public ChatProtocolException(string message)
            : base(message)
        {
        }

        public ChatProtocolException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
