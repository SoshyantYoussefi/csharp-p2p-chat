using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ChatApp.Model
{
    //	Sealed = andra typer kan inte ärva från PeerMessage.
    // C#-typ bra för att bära data. Skapar en konstruktor och egenskaperna Type och Name åt oss.
    // Text används för chattmeddelanden. Name används när anslutningen upprättas.
    internal sealed record Message(string Type, string? Name, string? Text = null);
}
