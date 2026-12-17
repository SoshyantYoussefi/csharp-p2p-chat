using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ChatApp.Model
{
    internal sealed record Conversation(
        Guid Id, //Globally Unique Identifier
        string LocalName,
        string OtherName,
        DateTimeOffset StartedAt,
        ChatScreen[] Messages);
}
