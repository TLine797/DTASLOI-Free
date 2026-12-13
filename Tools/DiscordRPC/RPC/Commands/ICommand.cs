namespace DTASLOI.Tools.DiscordRPC
{
    internal interface ICommand
    {
        IPayload PreparePayload(long nonce);
    }
}
