namespace DTASLOI.Tools.DiscordRPC
{
public class ConnectionFailedMessage : IMessage
    {
public override MessageType Type { get { return MessageType.ConnectionFailed; } }

public int FailedPipe { get; internal set; }
    }
}
