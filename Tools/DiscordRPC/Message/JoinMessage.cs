using Valve.Newtonsoft.Json;

namespace DTASLOI.Tools.DiscordRPC
{
public class JoinMessage : IMessage
    {
public override MessageType Type { get { return MessageType.Join; } }

[JsonProperty("secret")]
        public string Secret { get; internal set; }
    }
}
