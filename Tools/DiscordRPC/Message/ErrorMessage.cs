using Valve.Newtonsoft.Json;

namespace DTASLOI.Tools.DiscordRPC
{
public class ErrorMessage : IMessage
    {
public override MessageType Type { get { return MessageType.Error; } }

[JsonProperty("code")]
        public ErrorCode Code { get; internal set; }

[JsonProperty("message")]
        public string Message { get; internal set; }

    }

public enum ErrorCode
    {
Success = 0,

PipeException = 1,

ReadCorrupt = 2,

NotImplemented = 10,

UnknownError = 1000,

InvalidPayload = 4000,

InvalidCommand = 4002,

InvalidEvent = 4004,

    }
}
