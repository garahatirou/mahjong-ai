namespace Mahjong.AndroidApp;

internal static class MatchDisplay
{
    public const string DefaultHumanName = "あなた";
    public static string HumanName(string? name) => string.IsNullOrWhiteSpace(name) ? DefaultHumanName : name.Trim();

    public static string? FuritenLabel(Furiten furiten)
    {
        if (!furiten.active) return null;
        var reasons = new List<string>();
        if (furiten.discard) reasons.Add("捨牌");
        if (furiten.temporary) reasons.Add("同巡");
        if (furiten.riichi) reasons.Add("立直後");
        return reasons.Count == 1 ? reasons[0] + "フリテン" : $"フリテン（{string.Join("・", reasons)}）";
    }

    public static string WaremeKind(WaremeInfo wareme) => $"{(wareme.big ? "大割れ目" : "割れ目")} ×{wareme.multiplier}";
    public static string DiceLabel(WaremeInfo wareme) => wareme.dice is [int a, int b] ? $"　出目 {a}・{b}" : "";

    public static string WaremeLabel(WaremeInfo wareme, Func<int, string> name) =>
        wareme.enabled && wareme.seat is int seat ? $"{name(seat)}　{WaremeKind(wareme)}{DiceLabel(wareme)}" : "";

    public static string Payers(IReadOnlyList<int> payments, Func<int, string> name) =>
        string.Join("　", Enumerable.Range(0, payments.Count).Where(i => payments[i] > 0)
            .Select(i => $"{name(i)} {payments[i]:N0}点"));
}
