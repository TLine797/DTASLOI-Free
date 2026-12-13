using System;

namespace DTASLOI.Tools.DiscordRPC
{
[Obsolete("Not actually used anywhere")]
    public class InvalidPipeException : Exception
    {
        internal InvalidPipeException(string message) : base(message) { }
    }
}
