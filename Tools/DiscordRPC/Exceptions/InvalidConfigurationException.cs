using System;

namespace DTASLOI.Tools.DiscordRPC
{
public class InvalidConfigurationException : Exception
    {
        internal InvalidConfigurationException(string message) : base(message) { }
    }
}
