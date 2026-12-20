using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ChatApp.Model
{
    public sealed record Conversation(
        Guid Id,
        string LocalName,
        string OtherName,
        DateTimeOffset StartedAt,
        ChatScreen[] Messages);
}
