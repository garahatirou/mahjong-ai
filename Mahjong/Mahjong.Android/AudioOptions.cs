using Mahjong.Gui;

namespace Mahjong.AndroidApp;

internal sealed record AudioOptions(bool Enabled = true, int Volume = 60, bool Voice = true)
{
    public bool Audible(string speed) => Enabled && Volume > 0 && speed != "fast";
    public bool Speak(SoundEffect effect, bool announce) => Voice && announce && TableSounds.Phrase(effect) != null;
}

internal static class AndroidAudioEvents
{
    public static SoundEffect? ConfirmedChoice(Choice choice) =>
        choice.action is "discard" or "riichi" ? SoundEffect.Discard : null;

    // The human discard sound is played on confirmation. The following host event must not repeat it.
    public static SoundEffect? ForEvent(string kind, bool humanTurn) =>
        humanTurn && kind == "discard" ? null : TableSounds.ForEvent(kind);
}
