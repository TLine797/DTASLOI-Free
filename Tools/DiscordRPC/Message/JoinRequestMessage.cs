using Valve.Newtonsoft.Json;

namespace DTASLOI.Tools.DiscordRPC
{
public class JoinRequestMessage : IMessage
    {
public override MessageType Type { get { return MessageType.JoinRequest; } }

[JsonProperty("user")]
        public User User { get; internal set; }
    }
}
