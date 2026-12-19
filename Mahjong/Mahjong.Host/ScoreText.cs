using System.Text.Json;

// The yakuman field counts natural yakuman only. Counted hands retain han, fu and dora.
public static class ScoreText
{
    public static string WaremeLabel(WaremeInfo w) => !w.enabled ? "" :
        $"{(w.big ? "大割れ目" : "割れ目")} 席{w.seat} ×{w.multiplier}" +
        (w.dice is [int a, int b] ? $"　出目 {a}・{b}" : "");

    public static string Breakdown(PaymentDetail payment, int sticks)
    {
        var factors = Enumerable.Range(0, 4).Where(i => payment.normal[i] > 0)
            .Select(i => payment.factors[i]).Distinct().ToArray();
        string scale = factors.Length == 1 ? $"×{factors[0]}" : $"→ {payment.received:N0}";
        int counters = payment.honba.Sum();
        return $"通常 {payment.normal.Sum():N0} {scale}　 本場 {counters:N0}　 供託 {sticks * 1000:N0}　 受取計 {payment.received + counters + sticks * 1000:N0}点";
    }

    public static string Payers(PaymentDetail payment, Func<int, string> name) =>
        string.Join("　", Enumerable.Range(0, 4).Where(i => payment.normal[i] > 0)
            .Select(i => $"{name(i)} {payment.normal[i]:N0}×{payment.factors[i]}"));

    public static string Value(JsonElement win, CountedYakuman mode)
    {
        if (win.TryGetProperty("yakuman", out var limit) && limit.GetInt32() > 0)
            return $"役満×{limit}";
        int han = win.GetProperty("han").GetInt32();
        if (han is 5 or 8 && win.GetProperty("fu").GetInt32() == 0)
            return han == 5 ? "満貫" : "倍満";
        if (han < 13) return $"{han}翻{win.GetProperty("fu")}符";
        string rank = Points.CountedMultiplier(han, mode) switch
        {
            0 => "三倍満",
            1 => "数え役満",
            int count => $"数え役満×{count}"
        };
        return $"{rank}（{han}翻）";
    }

    public static string Yaku(JsonElement win)
    {
        bool breakdown = win.TryGetProperty("han", out var han) && han.GetInt32() >= 13;
        return string.Join("・", win.GetProperty("yaku").EnumerateArray().Select(item =>
            breakdown && item.TryGetProperty("han", out var value)
                ? $"{item.GetProperty("name")}{value}翻" : item.GetProperty("name").GetString()));
    }
}
