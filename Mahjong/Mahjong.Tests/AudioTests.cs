using Mahjong.AndroidApp;
using Mahjong.Gui;

static class AudioTests
{
    public static void Run()
    {
        var defaults = new AudioOptions();
        Scenario.Check(defaults.Enabled && defaults.Voice && defaults.Volume == 60, "default audio options");
        Scenario.Check(defaults.Audible("standard") && defaults.Audible("medium") && !defaults.Audible("fast"), "audio speed");
        Scenario.Check(!(defaults with { Enabled = false }).Audible("standard") &&
            !(defaults with { Volume = 0 }).Audible("standard"), "mute and zero volume");

        var voiced = new[] { SoundEffect.Chi, SoundEffect.Pon, SoundEffect.Kan, SoundEffect.Riichi, SoundEffect.Ron, SoundEffect.Tsumo };
        foreach (var (effect, _) in TableSounds.Choices)
        {
            Scenario.Check(defaults.Speak(effect, true) == voiced.Contains(effect), $"voice mapping {effect}");
            Scenario.Check(!defaults.Speak(effect, false) && !(defaults with { Voice = false }).Speak(effect, true), $"voice disabled {effect}");
        }
        Scenario.Check(TableSounds.ForEvent("discard") == SoundEffect.Discard && TableSounds.ForEvent("riichi") == SoundEffect.Riichi &&
            TableSounds.ForEvent("chi") == SoundEffect.Chi && TableSounds.ForEvent("pon") == SoundEffect.Pon &&
            TableSounds.ForEvent("ankan") == SoundEffect.Kan && TableSounds.ForEvent("kakan") == SoundEffect.Kan &&
            TableSounds.ForEvent("daiminkan") == SoundEffect.Kan, "confirmed event sounds");
        foreach (string kind in new[] { "draw", "round_start", "riichi_declared", "kan_declared", "ron", "tsumo" })
            Scenario.Check(TableSounds.ForEvent(kind) == null, "no duplicate or premature event sound");
        foreach (string reason in new[] { "exhaustive", "kyuushu_kyuuhai", "four_winds", "four_honors", "four_same", "four_riichi", "four_kans", "triple_ron" })
            Scenario.Check(TableSounds.ForResult(reason) == SoundEffect.DrawEnd, "draw end sound");
        Scenario.Check(TableSounds.ForResult("ron") == SoundEffect.Ron && TableSounds.ForResult("tsumo") == SoundEffect.Tsumo &&
            TableSounds.ForResult("nagashi_mangan") == SoundEffect.Tsumo &&
            !defaults.Speak(TableSounds.ForResult("nagashi_mangan")!.Value, false), "win and nagashi voice rules");
        Scenario.Check(AndroidAudioEvents.ConfirmedChoice(new(1, "discard")) == SoundEffect.Discard &&
            AndroidAudioEvents.ConfirmedChoice(new(2, "riichi")) == SoundEffect.Discard &&
            AndroidAudioEvents.ConfirmedChoice(new(3, "pass")) == null &&
            AndroidAudioEvents.ConfirmedChoice(new(4, "pon")) == null, "human confirmed discard only");
        Scenario.Check(AndroidAudioEvents.ForEvent("discard", true) == null &&
            AndroidAudioEvents.ForEvent("discard", false) == SoundEffect.Discard &&
            AndroidAudioEvents.ForEvent("riichi", true) == SoundEffect.Riichi, "no duplicate human discard, AI and riichi preserved");
        Console.WriteLine("Android audio: default settings, mute, volume, speed, event/result mappings and voice selection passed");
    }
}
