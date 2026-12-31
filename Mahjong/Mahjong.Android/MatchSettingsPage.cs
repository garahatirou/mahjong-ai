namespace Mahjong.AndroidApp;

internal sealed class MatchSettingsPage : ContentPage
{
    static readonly Color Cream = Color.FromArgb("#FFF4D8");
    static readonly Color Gold = Color.FromArgb("#F3CC7A");
    readonly VerticalStackLayout fields = new() { Spacing = 5, Padding = new Thickness(15, 4) };
    readonly ScrollView scroll;
    readonly string[] aiNames;
    readonly Label error = new() { TextColor = Color.FromArgb("#FFAE9D"), FontSize = 13 };
    RuleOptions rules;
    ProgressOptions progress;
    string humanName;
    int category = 7;

    public MatchSettingsPage(RuleOptions initial, ProgressOptions initialProgress, string initialHumanName, Action<RuleOptions, ProgressOptions, string> save, string[] aiNames)
    {
        rules = initial;
        progress = initialProgress;
        humanName = initialHumanName;
        this.aiNames = aiNames;
        BackgroundColor = Color.FromArgb("#0B292E");
        scroll = new ScrollView { Content = fields };
        var tabs = new HorizontalStackLayout { Spacing = 6, Padding = new Thickness(10, 4) };
        string[] categories = ["対局進行", "対局・基本", "複数ロン", "トビ終了", "途中流局", "得点計算", "ローカル役", "特殊ルール"];
        for (int i = 0; i < categories.Length; i++)
        {
            int index = (i + 7) % 8;
            var tab = Button(categories[i]);
            tab.Clicked += async (_, _) => { category = index; Build(); await scroll.ScrollToAsync(0, 0, false); };
            tabs.Add(tab);
        }
        var presets = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.End };
        var league = Button("Mリーグ初期値");
        league.Clicked += (_, _) => { rules = RuleOptions.Default with { east_only = rules.east_only }; Build(); };
        var standard = Button("標準初期値");
        standard.Clicked += (_, _) => { rules = RuleOptions.Legacy with { east_only = rules.east_only }; Build(); };
        presets.Add(league); presets.Add(standard);
        var title = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], Padding = new Thickness(12, 6) };
        title.Add(new Label { Text = "対局設定", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Cream, VerticalTextAlignment = TextAlignment.Center });
        title.Add(presets, 1);
        var cancel = Button("キャンセル");
        cancel.Clicked += async (_, _) => await Navigation.PopModalAsync();
        var apply = Button("設定する", true);
        apply.Clicked += async (_, _) =>
        {
            try { rules.Validate(); progress.Validate(); save(rules, progress, MatchDisplay.HumanName(humanName)); await Navigation.PopModalAsync(); }
            catch (Exception ex) { error.Text = ex.Message; }
        };
        var footer = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)], Padding = new Thickness(10, 5), ColumnSpacing = 6 };
        footer.Add(error); footer.Add(cancel, 1); footer.Add(apply, 2);
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        layout.Add(title); layout.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = tabs }, 0, 1);
        layout.Add(scroll, 0, 2); layout.Add(footer, 0, 3);
        Content = layout;
        Build();
    }

    static Button Button(string text, bool primary = false) => new() { Text = text, FontSize = 14,
        BackgroundColor = primary ? Gold : Color.FromArgb("#345A58"), TextColor = primary ? Color.FromArgb("#102A2F") : Cream, Padding = new Thickness(10, 4) };

    void Row(string title, View value)
    {
        var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 12, MinimumHeightRequest = 42 };
        row.Add(new Label { Text = title, TextColor = Cream, FontSize = 15, VerticalTextAlignment = TextAlignment.Center });
        row.Add(value, 1);
        fields.Add(row);
    }

    void Choose(string title, int current, Action<int> change, params string[] labels)
    {
        var picker = new Picker { ItemsSource = labels, SelectedIndex = current, TextColor = Cream, BackgroundColor = Color.FromArgb("#234540"), FontSize = 15 };
        picker.SelectedIndexChanged += (_, _) => { if (picker.SelectedIndex >= 0) { change(picker.SelectedIndex); error.Text = ""; } };
        Row(title, picker);
    }

    void Toggle(string title, bool current, Action<bool> change)
    {
        var toggle = new Switch { IsToggled = current, OnColor = Gold, HorizontalOptions = LayoutOptions.End };
        toggle.Toggled += (_, e) => { change(e.Value); error.Text = ""; };
        Row(title, toggle);
    }

    void Build()
    {
        fields.Children.Clear(); error.Text = "";
        switch (category)
        {
            case 7:
                Choose("プレイヤー構成", progress.Observe ? 1 : 0, i => progress = progress with { Observe = i == 1 }, "人間1人・AI3人", "AI4人（観戦）");
                var name = new Entry { Text = humanName, Placeholder = MatchDisplay.DefaultHumanName, MaxLength = 24,
                    TextColor = Cream, BackgroundColor = Color.FromArgb("#234540"), ReturnType = ReturnType.Done };
                name.TextChanged += (_, e) => humanName = e.NewTextValue ?? "";
                Row("人間プレイヤー名", name);
                Choose("AI障害時", progress.FaultMode == "match" ? 0 : 1, i => progress = progress with { FaultMode = i == 0 ? "match" : "test" }, "本番（罰点・代行）", "テスト（中断）");
                Choose("打牌速度", progress.Speed switch { "standard" => 0, "medium" => 1, _ => 2 }, i => progress = progress with { Speed = new[] { "standard", "medium", "fast" }[i] }, "標準", "中速", "高速");
                int[] delays = Settings.ResultDelays.ToArray();
                string[] labels = delays.Select(ProgressOptions.DelayLabel).ToArray();
                Choose("局結果の自動送り", Array.IndexOf(delays, progress.RoundDelay), i => progress = progress with { RoundDelay = delays[i] }, labels);
                Choose("最終結果の自動送り", Array.IndexOf(delays, progress.FinalDelay), i => progress = progress with { FinalDelay = delays[i] }, labels);
                var length = new Entry { Text = progress.Length > 0 ? progress.Length.ToString() : "", Keyboard = Keyboard.Numeric, TextColor = Cream, BackgroundColor = Color.FromArgb("#234540") };
                length.TextChanged += (_, e) => progress = progress with { Length = int.TryParse(e.NewTextValue, out int value) ? value : 0 };
                Row("連続対局数", length);
                break;
            case 0:
                Choose("対局形式", rules.east_only ? 1 : 0, i => rules = rules with { east_only = i == 1 }, "東南戦", "東風戦");
                Choose("対局進行・順位精算", rules.m_league ? 0 : 1, i => rules = rules with { m_league = i == 0 }, "Mリーグ方式", "標準方式");
                Toggle("赤五", rules.red_fives, v => rules = rules with { red_fives = v });
                Toggle("喰いタン", rules.open_tanyao, v => rules = rules with { open_tanyao = v });
                Toggle("一発", rules.ippatsu, v => rules = rules with { ippatsu = v });
                Toggle("流し満貫", rules.nagashi_mangan, v => rules = rules with { nagashi_mangan = v });
                Toggle("切り上げ満貫", rules.kiriage_mangan, v => rules = rules with { kiriage_mangan = v });
                break;
            case 1:
                Choose("成立条件", (int)rules.ron.mode, i => rules = rules with { ron = rules.ron with { mode = (RonMode)i } }, "頭ハネ", "ダブロン・三家和流局", "トリプルロン");
                Choose("本場の支払い", (int)rules.ron.honba, i => rules = rules with { ron = rules.ron with { honba = (Split)i } }, "上家取り", "均等分配", "全員に各300点／本場");
                Toggle("供託リーチ棒を均等分配", rules.ron.share_sticks, v => rules = rules with { ron = rules.ron with { share_sticks = v } });
                Toggle("親連荘を上家取りで判定", rules.ron.first_dealer, v => rules = rules with { ron = rules.ron with { first_dealer = v } });
                Toggle("三家和流局時に親流れ", rules.ron.triple_rotate, v => rules = rules with { ron = rules.ron with { triple_rotate = v } });
                Choose("三家和流局時の本場", (int)rules.ron.triple_honba, i => rules = rules with { ron = rules.ron with { triple_honba = (HonbaChange)i } }, "追加", "維持", "リセット");
                break;
            case 2:
                Choose("終了条件", (int)rules.bust.limit, i =>
                {
                    var minimum = i != 0 && rules.bust.minimum == Minimum.Free ? Minimum.Thousand : rules.bust.minimum;
                    rules = rules with { bust = rules.bust with { limit = (BustLimit)i, minimum = minimum } }; Build();
                }, "なし", "0点未満", "0点以下");
                Choose("立直必要点数", rules.bust.limit == BustLimit.Off ? (int)rules.bust.minimum : (int)rules.bust.minimum - 1,
                    i => rules = rules with { bust = rules.bust with { minimum = (Minimum)(i + (rules.bust.limit == BustLimit.Off ? 0 : 1)) } },
                    rules.bust.limit == BustLimit.Off ? ["制限なし", "1,000点以上", "1,000点超過"] : ["1,000点以上", "1,000点超過"]);
                Toggle("立直成立時にもトビ判定", rules.bust.immediate, v => rules = rules with { bust = rules.bust with { immediate = v } });
                var award = new Entry { Text = rules.bust.award.ToString(System.Globalization.CultureInfo.InvariantCulture), Keyboard = Keyboard.Numeric, TextColor = Cream, BackgroundColor = Color.FromArgb("#234540") };
                award.TextChanged += (_, e) =>
                {
                    rules = rules with { bust = rules.bust with { award = decimal.TryParse(e.NewTextValue, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out decimal value) ? value : -1 } };
                };
                Row("トビ賞（0～999.9pt）", award);
                Choose("複数ロン時のトビ賞", (int)rules.bust.ron_split, i => rules = rules with { bust = rules.bust with { ron_split = (Split)i } }, "上家取り", "均等分配", "全員取得", "なし");
                Choose("流し満貫時のトビ賞", (int)rules.bust.nagashi_split, i => rules = rules with { bust = rules.bust with { nagashi_split = (Split)i } }, "上家取り", "均等分配", "全員取得", "なし");
                break;
            case 3:
                Choose("九種九牌", (int)rules.draws.nine, i => rules = rules with { draws = rules.draws with { nine = (NineMode)i } }, "なし", "任意", "強制");
                Choose("九種九牌の必要種類数", rules.draws.threshold - 9, i => rules = rules with { draws = rules.draws with { threshold = 9 + i } }, "9種類", "10種類", "11種類");
                Choose("四連打", (int)rules.draws.first, i => rules = rules with { draws = rules.draws with { first = (FirstDiscards)i } }, "なし", "四風連打", "四字連打", "四同連打");
                Toggle("四家立直", rules.draws.four_riichi, v => rules = rules with { draws = rules.draws with { four_riichi = v } });
                Choose("四槓散了", (int)rules.draws.kans, i => rules = rules with { draws = rules.draws with { kans = (KanDraw)i } }, "なし", "複数人の槓", "常に流局");
                Choose("四槓散了のタイミング", (int)rules.draws.timing, i => rules = rules with { draws = rules.draws with { timing = (KanTiming)i } }, "槓成立直後", "嶺上ツモ後", "打牌後");
                Abort("九種九牌", () => rules.draws.terminals, p => rules = rules with { draws = rules.draws with { terminals = p } });
                Abort("四連打", () => rules.draws.discards, p => rules = rules with { draws = rules.draws with { discards = p } });
                Abort("四家立直", () => rules.draws.riichi, p => rules = rules with { draws = rules.draws with { riichi = p } });
                Abort("四槓散了", () => rules.draws.kan, p => rules = rules with { draws = rules.draws with { kan = p } });
                break;
            case 4:
                Choose("数え役満", (int)rules.counted_yakuman, i => rules = rules with { counted_yakuman = (CountedYakuman)i }, "なし（三倍満上限）", "役満上限", "ダブル役満上限", "13翻ごとに加算");
                Choose("連風牌の雀頭", rules.double_wind_pair_fu == 4 ? 1 : 0, i => rules = rules with { double_wind_pair_fu = i == 1 ? 4 : 2 }, "2符", "4符");
                break;
            case 5:
                Choose("人和", (int)rules.local.renhou, i => rules = rules with { local = rules.local with { renhou = (Renhou)i } }, "なし", "5翻役", "満貫", "倍満", "役満");
                Toggle("人和と他の役満の複合", rules.local.renhou_stack, v => rules = rules with { local = rules.local with { renhou_stack = v } });
                Toggle("大車輪（筒子）", rules.local.daisharin, v => rules = rules with { local = rules.local with { daisharin = v } });
                Toggle("大数隣（萬子）", rules.local.daisuurin, v => rules = rules with { local = rules.local with { daisuurin = v } });
                Toggle("大竹林（索子）", rules.local.daichikurin, v => rules = rules with { local = rules.local with { daichikurin = v } });
                Choose("大車輪系の数字範囲", (int)rules.local.range, i => rules = rules with { local = rules.local with { range = (WheelRange)i } }, "2～8限定", "連続7種類", "同一色の七対子");
                Choose("大車輪系の得点", (int)rules.local.value, i => rules = rules with { local = rules.local with { value = (WheelValue)i } }, "倍満", "役満", "ダブル役満");
                Toggle("大車輪系と他の役満の複合", rules.local.wheel_stack, v => rules = rules with { local = rules.local with { wheel_stack = v } });
                break;
            case 6:
                Choose("割れ目", (int)rules.wareme.mode, i => rules = rules with { wareme = rules.wareme with { mode = (WaremeMode)i } }, "なし", "割れ目（2倍）", "大割れ目（2倍・4倍）", "常時4倍");
                Choose("決定方法", (int)rules.wareme.method, i => rules = rules with { wareme = rules.wareme with { method = (WaremeMethod)i } }, "サイコロ", "完全ランダム", "プレイヤー指定");
                Choose("対象プレイヤー", rules.wareme.seat, i => rules = rules with { wareme = rules.wareme with { seat = i } },
                    [progress.Observe ? aiNames[3] : MatchDisplay.HumanName(humanName), .. aiNames.Take(3)]);
                Toggle("親が変わるまで割れ目維持", rules.wareme.keep, v => rules = rules with { wareme = rules.wareme with { keep = v } });
                Toggle("本場への倍率適用", rules.wareme.apply_honba, v => rules = rules with { wareme = rules.wareme with { apply_honba = v } });
                Toggle("流し満貫への倍率適用", rules.wareme.apply_nagashi, v => rules = rules with { wareme = rules.wareme with { apply_nagashi = v } });
                Toggle("不聴罰符への倍率適用", rules.wareme.apply_noten, v => rules = rules with { wareme = rules.wareme with { apply_noten = v } });
                break;
        }
    }

    void Abort(string name, Func<AbortPolicy> get, Action<AbortPolicy> set)
    {
        Choose(name + "の親", (int)get().dealer, i => set(get() with { dealer = (DealerChange)i }), "連荘", "親流れ", "聴牌時連荘");
        Choose(name + "の本場", (int)get().honba, i => set(get() with { honba = (HonbaChange)i }), "追加", "維持", "リセット");
    }
}
