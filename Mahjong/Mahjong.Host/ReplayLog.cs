using System.Text;
using System.Text.Json;

public sealed class ReplayLog
{
    readonly List<JsonElement> rows = [];
    readonly List<RoundSummary> rounds = [];
    int index;
    public int Seed { get; private set; }
    public string Ruleset { get; private set; } = "";
    public CountedYakuman CountedMode { get; private set; }
    public bool Current => Ruleset is Match.Ruleset or Match.Version5 or Match.Version4 or Match.Version3 or Match.Version2 or Match.PreviousRuleset or Match.FixedRuleset;
    public IReadOnlyList<JsonElement> Rows => rows;
    public IReadOnlyList<RoundSummary> Rounds => rounds;

    public static ReplayLog Load(string path)
    {
        var log = new ReplayLog();
        foreach (string line in File.ReadLines(path, new UTF8Encoding(false, true)))
        {
            try
            {
                var row = JsonElement.Parse(line, new JsonDocumentOptions { AllowDuplicateProperties = false });
                if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("type", out var type) ||
                    type.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("type がありません。");
                log.rows.Add(row);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                throw new InvalidDataException($"{log.rows.Count + 1}行目のJSONが不正です。{ex.Message}", ex);
            }
        }
        log.Validate();
        return log;
    }

    JsonElement Next => index < rows.Count ? rows[index] : throw new InvalidDataException("牌譜が途中で終了しています。");

    void Validate()
    {
        try
        {
            var header = Next;
            if (header.GetProperty("type").GetString() != "header") throw new InvalidDataException("header が必要です。");
            if (header.GetProperty("protocol_version").GetInt32() != 1 ||
                header.GetProperty("wall_version").GetString() != "net10-shuffle-v1")
                throw new InvalidDataException("未対応の通信または山生成バージョンです。");
            Seed = header.GetProperty("seed").GetInt32();
            Ruleset = header.GetProperty("ruleset").GetString()!;
            if (!Current && Ruleset is not ("calls-v1" or "closed-scoring-v1" or "closed-preview"))
                throw new InvalidDataException("未対応のルールです。");
            var settings = header.GetProperty("settings");
            string? mode = settings.GetProperty("mode").GetString();
            var rules = RuleOptions.Legacy;
            if (Ruleset is Match.Ruleset or Match.Version5 or Match.Version4 or Match.Version3 or Match.Version2 or Match.PreviousRuleset)
            {
                var saved = settings.GetProperty("rules");
                rules = saved.Deserialize<RuleOptions>() ?? throw new InvalidDataException("対局ルールがありません。");
                if (Ruleset == Match.PreviousRuleset)
                    rules = rules with { m_league = false };
                if (Ruleset != Match.Ruleset) rules = rules with { wareme = new() };
                if (Ruleset is not (Match.Ruleset or Match.Version5)) rules = rules with { local = new() };
                if (Ruleset is not (Match.Ruleset or Match.Version5 or Match.Version4))
                {
                    var preset = rules.m_league ? RuleOptions.Default : RuleOptions.Legacy;
                    rules = rules with { counted_yakuman = preset.counted_yakuman, double_wind_pair_fu = preset.double_wind_pair_fu };
                    if (Ruleset != Match.Version3)
                        rules = rules with { ron = preset.ron, bust = preset.bust, draws = preset.draws };
                }
                rules.Validate();
            }
            if (mode is not ("test" or "match")) throw new InvalidDataException("障害モードが不正です。");
            index++;
            CountedMode = rules.counted_yakuman;
            if (Current) VerifyMatch(mode, rules);
            else VerifyLegacy();
            if (index != rows.Count) throw new InvalidDataException("終了記録の後にデータがあります。");
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or
            KeyNotFoundException or FormatException or JsonException or OverflowException or ArgumentException or IndexOutOfRangeException)
        {
            throw new InvalidDataException($"{index + 1}行目で再生できません。{ex.Message}", ex);
        }
    }

    void Expect(object actual)
    {
        var generated = JsonSerializer.SerializeToElement(actual);
        if (!JsonElement.DeepEquals(Next, generated))
            throw new InvalidDataException($"再計算した {generated.GetProperty("type")} と記録が一致しません。");
        index++;
    }

    sealed class Interrupted : Exception { }

    void VerifyMatch(string mode, RuleOptions rules)
    {
        var match = new Match(Seed, rules);
        string? faultReason = null;
        // Faults are external inputs. Apply them before the next request or settlement.
        void ReadFaults()
        {
            while (Next.GetProperty("type").GetString() == "fault")
            {
                var fault = Next;
                int seat = fault.GetProperty("seat").GetInt32();
                match.Disable(seat);
                faultReason = fault.GetProperty("reason").GetString();
                if (string.IsNullOrWhiteSpace(faultReason) ||
                    fault.GetProperty("round").GetInt32() != match.RoundIndex ||
                    fault.GetProperty("honba").GetInt32() != match.Honba)
                    throw new InvalidDataException("障害記録の局または理由が不正です。");
                index++;
                if (mode == "test")
                {
                    if (Next.GetProperty("type").GetString() != "match_end" ||
                        Next.GetProperty("status").GetString() != "aborted")
                        throw new InvalidDataException("テスト時の障害後に中断記録がありません。");
                    break;
                }
                if (fault.TryGetProperty("request_id", out var id) && id.ValueKind != JsonValueKind.Null &&
                    (Next.GetProperty("type").GetString() != "decision" || Next.GetProperty("seat").GetInt32() != seat ||
                     Next.GetProperty("requestId").GetInt32() != id.GetInt32() ||
                     Next.GetProperty("phase").GetString() != fault.GetProperty("phase").GetString()))
                    throw new InvalidDataException("障害記録と代行判断が一致しません。");
            }
            if (Next.GetProperty("type").GetString() == "match_end" &&
                Next.GetProperty("status").GetString() == "aborted") throw new Interrupted();
        }

        Choice? ReadChoice(int seat, object message)
        {
            if (message is not Request request) return null;
            var row = Next;
            if (row.GetProperty("type").GetString() != "decision" || row.GetProperty("seat").GetInt32() != seat ||
                row.GetProperty("requestId").GetInt32() != request.request_id)
                throw new InvalidDataException($"席{seat}の判断 #{request.request_id} が必要です。");
            if (match.Broken(seat)) return Match.Substitute(request);
            int id = row.GetProperty("choice").GetProperty("id").GetInt32();
            return request.legal_actions.Find(a => a.id == id)
                ?? throw new InvalidDataException($"席{seat}の候補ID {id} は合法手にありません。");
        }

        void Compare(object actual)
        {
            Expect(actual);
            ReadFaults();
        }

        try
        {
            ReadFaults();
            var table = new TableIO(ReadChoice, Compare, match.Broken);
            var result = match.Play(table, round => rounds.Add(round.Summary()));
            Expect(Ruleset is Match.Ruleset or Match.Version5 or Match.Version4 or Match.Version3 ? result : result with { bust = null });
        }
        catch (Interrupted)
        {
            VerifyAbort(match.Scores, match.Pot);
            string? reason = Next.GetProperty("reason").GetString();
            if (string.IsNullOrWhiteSpace(reason) || mode == "test" && faultReason != null && reason != faultReason ||
                Next.GetProperty("round").GetInt32() != match.RoundIndex || Next.GetProperty("honba").GetInt32() != match.Honba ||
                Next.GetProperty("pot").GetInt32() != match.Pot)
                throw new InvalidDataException("中断理由または中断時の局情報が一致しません。");
            index++;
        }
    }

    void VerifyAbort(int[] scores, int pot)
    {
        if (!JsonElement.DeepEquals(Next.GetProperty("scores"), JsonSerializer.SerializeToElement(scores)) ||
            Next.TryGetProperty("pot", out var recorded) && recorded.GetInt32() != pot)
            throw new InvalidDataException("中断時の点数または供託が一致しません。");
    }

    // Earlier versions had different legal actions and scoring. Keep their recorded rulings.
    void VerifyLegacy()
    {
        var rng = new Random(Seed);
        int[] scores = [25000, 25000, 25000, 25000];
        int[] before = [];
        string[] wall = [];
        int pot = 0, draw = 0, kans = 0, rounds = 0;
        bool playing = false;
        while (true)
        {
            var row = Next;
            string? kind = row.GetProperty("type").GetString();
            if (kind == "match_end")
            {
                if (row.GetProperty("status").GetString() == "aborted")
                {
                    VerifyAbort(scores, pot);
                    index++;
                }
                else
                {
                    if (playing || rounds == 0) throw new InvalidDataException("局結果が不足しています。");
                    Expect(Match.FinalResult(scores, pot));
                }
                return;
            }
            if (kind == "round_start" && !playing)
            {
                int round = row.GetProperty("round").GetInt32();
                wall = Tiles.Wall(rng);
                before = scores.ToArray();
                if (round is < 0 or > 11 || row.GetProperty("pot").GetInt32() != pot ||
                    !row.GetProperty("scores").Deserialize<int[]>()!.SequenceEqual(scores) ||
                    !row.GetProperty("wall").Deserialize<string[]>()!.SequenceEqual(wall) ||
                    !JsonElement.DeepEquals(row.GetProperty("hands"), JsonSerializer.SerializeToElement(Round.Deal(wall, round % 4))))
                    throw new InvalidDataException("山・配牌・局開始点が一致しません。");
                playing = true;
                rounds++;
                draw = 52;
                kans = 0;
            }
            else if (kind == "draw" && playing)
            {
                bool rinshan = row.TryGetProperty("rinshan", out var replacement) && replacement.GetBoolean();
                int tile = rinshan ? 131 + kans : draw++;
                if (tile >= 136 || (!rinshan && tile >= 122 - kans) ||
                    row.GetProperty("drawn").Deserialize<Tile>() != new Tile(tile, wall[tile]))
                    throw new InvalidDataException("山とツモ牌が一致しません。");
            }
            else if (kind == "event" && (playing || row.GetProperty("event_type").GetString() == "penalty"))
            {
                var payload = row.GetProperty("payload");
                string? tag = row.GetProperty("event_type").GetString();
                if (tag == "dora")
                {
                    if (++kans > 4 || payload.GetProperty("indicator").GetString() != wall[130 - 2 * kans])
                        throw new InvalidDataException("槓ドラが一致しません。");
                }
                if (tag is "riichi" or "penalty")
                {
                    int seat = payload.GetProperty("seat").GetInt32();
                    if (seat is < 0 or > 3) throw new InvalidDataException("席番号が不正です。");
                    if (tag == "riichi")
                    {
                        scores[seat] -= 1000;
                        pot++;
                    }
                    else for (int i = 0; i < 4; i++) scores[i] += i == seat ? -9000 : 3000;
                    if (!scores.SequenceEqual(payload.GetProperty("scores").Deserialize<int[]>()!))
                        throw new InvalidDataException("点数移動が一致しません。");
                }
            }
            else if (kind == "round_end" && playing)
            {
                scores = row.GetProperty("scores").Deserialize<int[]>() ?? throw new InvalidDataException("局終了点が必要です。");
                pot = row.GetProperty("pot").GetInt32();
                if (scores.Length != 4 || pot < 0 || scores.Sum() + 1000L * pot != 100000 ||
                    !scores.Zip(before, (a, b) => a - b).SequenceEqual(row.GetProperty("delta").Deserialize<int[]>()!))
                    throw new InvalidDataException("局収支が一致しません。");
                playing = false;
            }
            else if (kind != "fault" && !(kind == "decision" && playing))
                throw new InvalidDataException("記録の順序が不正です。");
            index++;
        }
    }
}
