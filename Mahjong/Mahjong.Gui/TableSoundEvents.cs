namespace Mahjong.Gui;

enum SoundEffect { Discard, Draw, Chi, Pon, Kan, Riichi, Ron, Tsumo, DrawEnd }

static partial class TableSounds
{
    public static readonly (SoundEffect Sound, string Label)[] Choices =
    [
        (SoundEffect.Discard, "打牌"), (SoundEffect.Draw, "ツモ（摸牌）"),
        (SoundEffect.Chi, "チー"), (SoundEffect.Pon, "ポン"), (SoundEffect.Kan, "槓"),
        (SoundEffect.Riichi, "リーチ"), (SoundEffect.Ron, "ロン和了"),
        (SoundEffect.Tsumo, "ツモ和了"), (SoundEffect.DrawEnd, "流局")
    ];

    public static SoundEffect? ForEvent(string kind) => kind switch
    {
        "discard" => SoundEffect.Discard,
        "chi" => SoundEffect.Chi,
        "pon" => SoundEffect.Pon,
        "ankan" or "kakan" or "daiminkan" => SoundEffect.Kan,
        "riichi" => SoundEffect.Riichi,
        _ => null
    };

    public static SoundEffect? ForResult(string? reason) => reason switch
    {
        "ron" => SoundEffect.Ron,
        "tsumo" or "nagashi_mangan" => SoundEffect.Tsumo,
        "exhaustive" or "kyuushu_kyuuhai" or "four_winds" or "four_honors" or "four_same"
            or "four_riichi" or "four_kans" or "triple_ron" => SoundEffect.DrawEnd,
        _ => null
    };

    internal static string? Phrase(SoundEffect effect) => effect switch
    {
        SoundEffect.Pon => "ポン",
        SoundEffect.Chi => "チー",
        SoundEffect.Kan => "カン",
        SoundEffect.Riichi => "リーチ",
        SoundEffect.Ron => "ロン",
        SoundEffect.Tsumo => "ツモ",
        _ => null
    };

}
