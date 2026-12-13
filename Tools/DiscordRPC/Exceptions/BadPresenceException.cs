using System;

namespace DTASLOI.Tools.DiscordRPC
{
public class BadPresenceException : Exception
    {
        internal BadPresenceException(string message) : base(message) { }
    }
}
