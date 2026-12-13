using GorillaNetworking;

namespace DTASLOI.Core;

public static class VoiceState
{
    public const string PushToTalk = "PUSH TO TALK";
    public const string OpenMic = "OPEN MIC";
    public const string PushToMute = "PUSH TO MUTE";

    public static bool Enabled { get; private set; }
    public static string Mode { get; private set; } = PushToTalk;

    public static void Refresh()
    {
        GorillaComputer computer = GorillaComputer.instance;
        if (computer == null)
            return;

        Enabled = computer.voiceChatOn == "TRUE";
        Mode = string.IsNullOrEmpty(computer.pttType) ? PushToTalk : computer.pttType;
    }

    public static void ToggleEnabled()
    {
        Enabled = !Enabled;
        Apply();
    }

    public static void SetMode(string mode)
    {
        if (!Enabled)
            return;

        Mode = mode;
        Apply();
    }

    private static void Apply()
    {
        GorillaComputer computer = GorillaComputer.instance;
        if (computer == null)
            return;

        computer.voiceChatOn = Enabled ? "TRUE" : "FALSE";
        computer.pttType = Mode;
    }
}
