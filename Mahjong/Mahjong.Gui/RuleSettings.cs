using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Mahjong.Gui;

sealed partial class SeatSetup
{
    const string AwardError = "トビ賞は0.1～999.9ポイントの範囲で小数第1位まで指定してください。";
    Func<RuleOptions?> ReadRules = null!;
    internal TextBox customAward = null!;

    Action refreshRules = null!;

    void BuildRules(RuleOptions settings)
    {
        categories.Children.Clear();
        StackPanel[] pages = [basicPage, ronPage, bustPage, drawPage, scoringPage, localPage, specialPage];
        string[] names = ["基本ルール", "複数ロン", "トビ終了", "途中流局", "得点計算", "ローカル役", "特殊ルール"];
        foreach (var page in pages)
        {
            if (page != basicPage) page.Children.Clear();
            var button = new RadioButton { Content = names[categories.Children.Count] };
            button.Checked += (_, _) =>
            {
                foreach (var p in pages) p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
                ruleScroll.ScrollToTop();
            };
            categories.Children.Add(button);
        }
        ((RadioButton)categories.Children[0]).IsChecked = true;

        var ron = settings.ron;
        var bust = settings.bust;
        var draws = settings.draws;
        var fields = new List<(ComboBox Box, TextBlock Label, int Default)>();
        Brush ColorOf(string key) => (Brush)FindResource(key);
        TextBlock Note(Panel page, string text)
        {
            var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = ColorOf("Mint"),
                Margin = new Thickness(4, 10, 4, 10) };
            page.Children.Add(note);
            return note;
        }
        void Row(Panel page, TextBlock label, Control value)
        {
            var row = new DockPanel { Margin = new Thickness(4, 3, 12, 3) };
            label.Width = 228;
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(label);
            row.Children.Add(value);
            page.Children.Add(row);
        }
        ComboBox Field(Panel page, string title, int value, string[] labels, int initial = 0)
        {
            var label = new TextBlock { Text = title };
            var box = new ComboBox { Tag = title };
            foreach (string name in labels) box.Items.Add(new ComboBoxItem { Content = name });
            box.SelectedIndex = value;
            Row(page, label, box);
            fields.Add((box, label, initial));
            return box;
        }
        var counted = Field(scoringPage, "数え役満", (int)settings.counted_yakuman,
            ["なし（三倍満上限）", "あり（役満上限）", "あり（ダブル役満上限）", "あり（13翻ごとに加算）"]);
        var pair = Field(scoringPage, "連風牌の雀頭", settings.double_wind_pair_fu == 4 ? 1 : 0, ["2符", "4符"]);
        pair.ToolTip = "場風と自風が同じ風牌を雀頭にした場合の符を指定します。";
        var w = settings.wareme;
        var kind = Field(specialPage, "割れ目", (int)w.mode, ["なし", "割れ目（2倍）", "大割れ目（2倍・4倍）", "常時4倍"]);
        var method = Field(specialPage, "決定方法", (int)w.method, ["サイコロ方式", "完全ランダム", "プレイヤー指定"]);
        var target = Field(specialPage, "対象プレイヤー", w.seat, readNames.Select(read => read()).ToArray());
        ((RadioButton)categories.Children[6]).Checked += (_, _) =>
        {
            int index = target.SelectedIndex;
            for (int i = 0; i < readNames.Count; i++) ((ComboBoxItem)target.Items[i]).Content = readNames[i]();
            target.SelectedIndex = index;
        };
        var keep = Field(specialPage, "連荘時の扱い", w.keep ? 1 : 0, ["毎局再抽選", "親が変わるまで維持"]);
        var hint = Note(specialPage, "");
        Note(specialPage, "倍率の適用対象");
        var targets = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        specialPage.Children.Add(targets);
        var applyHonba = AddRule("本場", w.apply_honba, false, "割れ目に関係する本場分も倍付けします。", targets);
        var applyNagashi = AddRule("流し満貫", w.apply_nagashi, false, "基本ルールで流し満貫を有効にしてください。", targets);
        var applyNoten = AddRule("不聴罰符", w.apply_noten, false, "荒牌時の割れ目席の受取・支払に倍率を適用します。", targets);
        var local = settings.local;
        var renhou = Field(localPage, "人和", (int)local.renhou, ["なし", "5翻役", "満貫", "倍満", "役満"]);
        renhou.ToolTip = "子が鳴き・槓のない第一ツモ前にロンした場合に適用します。";
        var renhouStack = Field(localPage, "人和　役満との複合", local.renhou_stack ? 1 : 0, ["複合なし", "複合あり"]);
        Note(localPage, "大車輪系");
        var suits = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        localPage.Children.Add(suits);
        var pin = AddRule("大車輪（筒子）", local.daisharin, false, "門前で筒子の7種類を各2枚そろえます。", suits);
        var man = AddRule("大数隣（萬子）", local.daisuurin, false, "門前で萬子の7種類を各2枚そろえます。", suits);
        var sou = AddRule("大竹林（索子）", local.daichikurin, false, "門前で索子の7種類を各2枚そろえます。", suits);
        var range = Field(localPage, "数字の範囲", (int)local.range, ["2～8限定", "連続する7種類", "同一色の七対子"]);
        var wheelValue = Field(localPage, "得点", (int)local.value, ["倍満", "役満", "ダブル役満"], 1);
        var wheelStack = Field(localPage, "大車輪系　役満との複合", local.wheel_stack ? 1 : 0, ["複合なし", "複合あり"], 1);
        Note(localPage, "満貫・倍満は通常の和了点と比較し、高い方を採用します。");
        string[] changes = ["1本追加", "維持", "リセット（0本場）"];
        string[] splits = ["上家取り", "均等分配", "全員取得", "トビ賞なし"];
        var mode = Field(ronPage, "成立条件", (int)ron.mode, ["頭ハネ", "ダブロンあり・三家和流局", "トリプルロンあり"]);
        var honba = Field(ronPage, "本場の支払い", (int)ron.honba, ["上家取り", "均等分配", "全員に各300点／本場"], 2);
        var sticks = Field(ronPage, "供託リーチ棒", ron.share_sticks ? 1 : 0, ["上家取り", "均等分配"]);
        var dealer = Field(ronPage, "親の連荘条件", ron.first_dealer ? 1 : 0, ["親が和了者に含まれる", "上家取り"]);
        var rotate = Field(ronPage, "三家和流局時の親", ron.triple_rotate ? 1 : 0, ["親連荘", "親流れ"]);
        Note(ronPage, "上家取りは放銃者の下家、対面、上家の順です。三家和の本場は「途中流局」で設定します。");

        var limit = Field(bustPage, "終了条件", (int)bust.limit, ["トビ終了なし", "0点未満で終了", "0点以下で終了"]);
        var minimum = Field(bustPage, "立直必要点数", (int)bust.minimum, ["制限なし", "1,000点以上", "1,000点超過"]);
        var immediate = Field(bustPage, "判定タイミング", bust.immediate ? 1 : 0, ["局終了時", "立直成立時も判定"]);
        var award = Field(bustPage, "トビ賞", bust.award switch { 0 => 0, 5 => 1, 10 => 2, _ => 3 },
            ["なし", "5ポイント", "10ポイント", "任意指定"]);
        customAward = new TextBox { Text = award.SelectedIndex == 3 ? bust.award.ToString(CultureInfo.InvariantCulture) : "",
            Tag = "0.1 ～ 999.9", MaxLength = 12 };
        void ClearError()
        {
            if (error.Text == AwardError) error.Text = "";
        }
        customAward.TextChanged += (_, _) => ClearError();
        var amountLabel = new TextBlock { Text = "任意指定（ポイント）" };
        Row(bustPage, amountLabel, customAward);
        var ronSplit = Field(bustPage, "複数ロン時の配分", (int)bust.ron_split, splits);
        var nagashiSplit = Field(bustPage, "流し満貫時の配分", (int)bust.nagashi_split, splits);
        Note(bustPage, "トビ賞は順位確定後に成績ポイントで精算します。");

        Func<AbortPolicy> Policy(string name, AbortPolicy policy, ComboBox trigger)
        {
            var parent = Field(drawPage, name + "　親", (int)policy.dealer, ["親連荘", "親流れ", "親聴牌時のみ連荘"]);
            var counter = Field(drawPage, name + "　本場", (int)policy.honba, changes);
            void Enable() => parent.IsEnabled = counter.IsEnabled = trigger.SelectedIndex != 0;
            Enable();
            trigger.SelectionChanged += (_, _) => Enable();
            return () => new((DealerChange)parent.SelectedIndex, (HonbaChange)counter.SelectedIndex);
        }
        var nine = Field(drawPage, "九種九牌", (int)draws.nine, ["なし", "任意宣言", "強制流局"]);
        var threshold = Field(drawPage, "必要な幺九牌", draws.threshold - 9, ["9種類以上", "10種類以上", "11種類以上"]);
        var terminals = Policy("九種九牌", draws.terminals, nine);
        var first = Field(drawPage, "第一打の一致", (int)draws.first, ["なし", "四風連打（風牌）", "四字連打（字牌）", "四同連打（全牌種）"]);
        var discards = Policy("第一打の一致", draws.discards, first);
        var ready = Field(drawPage, "四家立直", draws.four_riichi ? 1 : 0, ["続行", "流局"]);
        var riichi = Policy("四家立直", draws.riichi, ready);
        var kans = Field(drawPage, "四槓散了", (int)draws.kans, ["なし", "2人以上で計4槓", "同一人物を含め4槓で必ず流局"]);
        var timing = Field(drawPage, "判定タイミング", (int)draws.timing, ["槓成立直後", "嶺上ツモ後", "打牌後"]);
        var warning = Note(drawPage, "この組み合わせでは嶺上ツモ前に流局するため、四槓子は成立しません。");
        warning.Foreground = ColorOf("Gold");
        var kan = Policy("四槓散了", draws.kan, kans);
        var info = Note(drawPage, "");
        var triple = Field(drawPage, "三家和　本場", (int)ron.triple_honba, changes);

        void Refresh()
        {
            bool on = kind.SelectedIndex != 0;
            bool fixedSeat = method.SelectedIndex == (int)WaremeMethod.Fixed;
            bool big = kind.SelectedIndex == (int)WaremeMode.Big;
            method.IsEnabled = applyHonba.IsEnabled = applyNoten.IsEnabled = on;
            applyNagashi.IsEnabled = on && nagashiMangan.IsChecked == true;
            target.IsEnabled = on && fixedSeat;
            keep.IsEnabled = on && (!fixedSeat || big);
            foreach (var box in new[] { applyHonba, applyNagashi, applyNoten }) box.Opacity = box.IsEnabled ? 1 : .45;
            hint.Text = !on ? "割れ目の席が受け取る和了点と支払う和了点に倍率を適用します。" :
                big && method.SelectedIndex != 0 ? "大割れ目は対象席とは別に、6分の1の確率で4倍になります。" :
                method.SelectedIndex == 0 ? "親を1として、サイコロ2個の合計をツモ順に数えます。" + (big ? "ゾロ目は4倍です。" : "") :
                fixedSeat ? "席風が変わっても、指定したプレイヤーが対象です。" : "4席から均等な確率で選びます。";
            renhouStack.IsEnabled = renhou.SelectedIndex == (int)Renhou.Yakuman;
            range.IsEnabled = wheelValue.IsEnabled = pin.IsChecked == true || man.IsChecked == true || sou.IsChecked == true;
            wheelStack.IsEnabled = wheelValue.IsEnabled && wheelValue.SelectedIndex != (int)WheelValue.Baiman;
            bool enabled = limit.SelectedIndex != 0;
            if (enabled && minimum.SelectedIndex == 0) minimum.SelectedIndex = 1;
            ((ComboBoxItem)minimum.Items[0]).IsEnabled = !enabled;
            immediate.IsEnabled = award.IsEnabled = enabled;
            customAward.IsEnabled = enabled && award.SelectedIndex == 3;
            if (!customAward.IsEnabled) ClearError();
            customAward.Opacity = customAward.IsEnabled ? 1 : 0.45;
            amountLabel.Foreground = ColorOf(customAward.IsEnabled ? "Gold" : "Mint");
            ronSplit.IsEnabled = enabled && award.SelectedIndex != 0 && mode.SelectedIndex != 0;
            nagashiSplit.IsEnabled = enabled && award.SelectedIndex != 0 && nagashiMangan.IsChecked == true;
            honba.IsEnabled = sticks.IsEnabled = dealer.IsEnabled = mode.SelectedIndex != 0;
            rotate.IsEnabled = triple.IsEnabled = mode.SelectedIndex == 1;
            threshold.IsEnabled = nine.SelectedIndex != 0;
            timing.IsEnabled = kans.SelectedIndex != 0;
            warning.Visibility = kans.SelectedIndex == 2 && timing.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            info.Text = $"三家和　{((ComboBoxItem)mode.SelectedItem).Content}　／　親：{(rotate.IsEnabled ? ((ComboBoxItem)rotate.SelectedItem).Content : "流局なし")}";
            foreach (var (box, label, initial) in fields)
            {
                label.Foreground = ColorOf(box.SelectedIndex == initial ? "Cream" : "Gold");
                box.Opacity = label.Opacity = box.IsEnabled ? 1 : 0.45;
            }
        }
        foreach (var field in fields) field.Box.SelectionChanged += (_, _) => Refresh();
        foreach (var box in new[] { pin, man, sou })
        {
            box.Checked += (_, _) => Refresh();
            box.Unchecked += (_, _) => Refresh();
        }
        refreshRules = Refresh;
        Refresh();

        ReadRules = () =>
        {
            decimal value = award.SelectedIndex switch { 1 => 5, 2 => 10, _ => 0 };
            if (award.SelectedIndex == 3 && (!decimal.TryParse(customAward.Text, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value) || value is < 0.1m or > 999.9m || decimal.Round(value, 1) != value))
            {
                if (customAward.IsEnabled) return null;
                value = 0;
            }
            return new RuleOptions
            {
                wareme = new((WaremeMode)kind.SelectedIndex, (WaremeMethod)method.SelectedIndex, target.SelectedIndex,
                    keep.SelectedIndex == 1, applyHonba.IsChecked == true, applyNagashi.IsChecked == true, applyNoten.IsChecked == true),
                local = new((Renhou)renhou.SelectedIndex, renhouStack.SelectedIndex == 1,
                    pin.IsChecked == true, man.IsChecked == true, sou.IsChecked == true,
                    (WheelRange)range.SelectedIndex, (WheelValue)wheelValue.SelectedIndex, wheelStack.SelectedIndex == 1),
                counted_yakuman = (CountedYakuman)counted.SelectedIndex,
                double_wind_pair_fu = pair.SelectedIndex == 1 ? 4 : 2,
                ron = new((RonMode)mode.SelectedIndex, (Split)honba.SelectedIndex, sticks.SelectedIndex == 1,
                    dealer.SelectedIndex == 1, rotate.SelectedIndex == 1, (HonbaChange)triple.SelectedIndex),
                bust = new((BustLimit)limit.SelectedIndex, (Minimum)minimum.SelectedIndex, immediate.SelectedIndex == 1,
                    value, (Split)ronSplit.SelectedIndex, (Split)nagashiSplit.SelectedIndex),
                draws = new()
                {
                    nine = (NineMode)nine.SelectedIndex, threshold = 9 + threshold.SelectedIndex,
                    first = (FirstDiscards)first.SelectedIndex, four_riichi = ready.SelectedIndex == 1,
                    kans = (KanDraw)kans.SelectedIndex, timing = (KanTiming)timing.SelectedIndex,
                    terminals = terminals(), discards = discards(), riichi = riichi(), kan = kan()
                }
            };
        };
    }
}
