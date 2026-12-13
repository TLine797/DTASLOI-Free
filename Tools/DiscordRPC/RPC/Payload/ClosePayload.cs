using Valve.Newtonsoft.Json;

namespace DTASLOI.Tools.DiscordRPC
{
    internal class ClosePayload : IPayload
    {
[JsonProperty("code")]
        public int Code { get; set; }

[JsonProperty("message")]
        public string Reason { get; set; }

        [JsonConstructor]
        public ClosePayload()
            : base()
        {
            Code = -1;
            Reason = "";
        }
    }
}
