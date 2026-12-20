using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ChatApp.Model
{
    // Name används vid inbjudan och acceptans. Text behövs bara för en chattrad.
    internal sealed record Message(string Type, string? Name, string? Text = null);
}
