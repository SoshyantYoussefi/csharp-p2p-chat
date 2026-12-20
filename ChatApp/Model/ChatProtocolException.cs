using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ChatApp.Model
{
    // JSON kan vara giltig även om meddelandet bryter mot chattprotokollet.
    internal sealed class ChatProtocolException : Exception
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
