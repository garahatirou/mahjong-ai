namespace Mahjong.AndroidApp;

internal sealed record ProgressOptions(bool Observe = false, string Speed = "standard", int RoundDelay = 0, int FinalDelay = 0, int Length = 1, string FaultMode = "test")
{
    public void Validate()
    {
        if (Speed is not ("standard" or "medium" or "fast") || !Settings.ResultDelays.Contains(RoundDelay) ||
            !Settings.ResultDelays.Contains(FinalDelay) || Length < 1 || FaultMode is not ("test" or "match"))
            throw new InvalidDataException("対局進行の設定が不正です。連続対局数は1以上を指定してください。");
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string SpeedLabel => Speed switch { "standard" => "標準", "medium" => "中速", _ => "高速" };
    [System.Text.Json.Serialization.JsonIgnore]
    public string NextSpeed => Speed switch { "standard" => "medium", "medium" => "fast", _ => "standard" };
    public int EventDelay(string kind) => Speed switch { "standard" => kind == "discard" ? 1000 : 1500, "medium" => kind == "discard" ? 500 : 750, _ => 0 };
    public static string DelayLabel(int seconds) => seconds == 0 ? "手動" : $"{seconds}秒";
    public static int NextDelay(int seconds) => Settings.ResultDelays.FirstOrDefault(value => value > seconds);
}
