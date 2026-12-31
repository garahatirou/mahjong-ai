using Mahjong.Gui;

namespace Mahjong.AndroidApp;

internal sealed record AudioOptions(bool Enabled = true, int Volume = 60, bool Voice = true)
{
    public bool Audible(string speed) => Enabled && Volume > 0 && speed != "fast";
    public bool Speak(SoundEffect effect, bool announce) => Voice && announce && TableSounds.Phrase(effect) != null;
}
