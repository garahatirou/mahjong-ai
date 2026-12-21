using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Mahjong.Gui;

sealed partial class SeatSetup : Window
{
    const string LengthError = "連続対局数は1以上の整数を指定してください。";
#if NETFRAMEWORK
    const string Bundled = "Mahjong.BasicAI/bin/{configuration}/net48/Mahjong.BasicAI.exe";
#else
    const string Bundled = "Mahjong.BasicAI/bin/{configuration}/net10.0/Mahjong.BasicAI.exe";
#endif
    static readonly string[] BasicArgs = ["--config", "Config/basic.json"];
    readonly Settings original;
    readonly CheckBox redFives, openTanyao, ippatsu, nagashiMangan, kiriageMangan;
    readonly string destination;
    bool mLeague;
    readonly List<Func<string>> readNames = [];
    readonly List<Func<SeatConfig>> readSeats = [];

    readonly bool organizer;

    public SeatSetup(string source, string destination, bool organizer = false)
    {
        InitializeComponent();
        if (PortableSetup.SingleFile && AppDomain.CurrentDomain.GetData("Mahjong.Help") is Func<string> help)
        {
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.F1) return;
                e.Handled = true;
                var dialog = new Window
                {
                    Title = "四人麻雀　使い方とライセンス", Owner = this,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Width = Math.Min(760, Width), Height = Math.Min(600, Height),
                    Content = new TextBox
                    {
                        Text = help(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                        FontSize = 15, Padding = new Thickness(20),
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                    }
                };
                dialog.ShowDialog();
            };
        }
        sound.preview.Visibility = Visibility.Visible;
        sound.selection.Visibility = Visibility.Visible;
        sound.fast.Visibility = Visibility.Visible;
        original = Settings.Load(source, migrateGuiDefaults: source == destination);
        SetBaseRules(original.rules.m_league);
        this.destination = destination;
        Width = Math.Min(960, SystemParameters.WorkArea.Width);
        Height = Math.Min(780, SystemParameters.WorkArea.Height);
        seriesLength.Text = original.series_length.ToString();
        seriesLength.TextChanged += (_, _) =>
        {
            if (error.Text == LengthError && int.TryParse(seriesLength.Text, out int n) && n > 0) error.Text = "";
        };
        replayDirectory.Text = original.replay_directory;
        this.organizer = organizer;
        if (organizer)
        {
            Title = "主催者用　対局設定";
            official.Visibility = Visibility.Visible;
            official.Checked += (_, _) => startButton.Content = "本番開始";
            official.Unchecked += (_, _) => startButton.Content = "リハーサル開始";
            official.IsChecked = true;
            outputHeading.Text = "運営記録（牌譜・成績・設定）";
            replayDirectory.ToolTip = "書き込み可能な既存フォルダーを指定してください。";
        }
        if (PortableSetup.SingleFile)
            Title += "  v" + typeof(SeatSetup).Assembly.GetName().Version!.ToString(3);
        AddOption(speed, "標準", "standard", original.play_speed);
        AddOption(speed, "中速", "medium", original.play_speed);
        AddOption(speed, "高速", "fast", original.play_speed);
        foreach (int seconds in Settings.ResultDelays)
        {
            string label = seconds == 0 ? "手動" : $"{seconds}秒";
            AddOption(roundDelay, label, seconds, original.round_result_seconds);
            AddOption(finalDelay, label, seconds, original.final_result_seconds);
        }
        redFives = AddRule("赤五", original.rules.red_fives, RuleOptions.Default.red_fives, "萬子・筒子・索子に赤五を各1枚入れます。");
        openTanyao = AddRule("喰いタン", original.rules.open_tanyao, RuleOptions.Default.open_tanyao, "鳴いた手でも断么九を認めます。");
        ippatsu = AddRule("一発", original.rules.ippatsu, RuleOptions.Default.ippatsu, "立直後、鳴きや槓が入らず次の自分のツモまでに和了すると1翻加算します。");
        nagashiMangan = AddRule("流し満貫", original.rules.nagashi_mangan, RuleOptions.Default.nagashi_mangan, "荒牌時に捨牌がすべて幺九牌で、1枚も鳴かれていなければ満貫相当を受け取ります。");
        kiriageMangan = AddRule("切り上げ満貫", original.rules.kiriage_mangan, RuleOptions.Default.kiriage_mangan, "4翻30符と3翻60符を満貫として精算します。");
        foreach (var player in original.players.OrderBy(p => p.seat)) AddSeat(player);
        BuildRules(original.rules);
        nagashiMangan.Checked += (_, _) => refreshRules();
        nagashiMangan.Unchecked += (_, _) => refreshRules();
    }

    static void AddOption<T>(Panel panel, string label, T value, T current)
    {
        panel.Children.Add(new RadioButton { Content = label, Tag = value, IsChecked = Equals(value, current) });
    }

    static T Selected<T>(Panel panel) =>
        (T)panel.Children.OfType<RadioButton>().Single(b => b.IsChecked == true).Tag;

    CheckBox AddRule(string label, bool enabled, bool initial, string description, Panel? container = null)
    {
        var box = new CheckBox { Content = label, IsChecked = enabled, Tag = initial, ToolTip = description };
        void UpdateColor() => box.Foreground = (Brush)FindResource(box.IsChecked == initial ? "Cream" : "Gold");
        box.Checked += (_, _) => UpdateColor();
        box.Unchecked += (_, _) => UpdateColor();
        UpdateColor();
        (container ?? rules).Children.Add(box);
        return box;
    }

    void AskReset(object sender, RoutedEventArgs e)
    {
        main.IsEnabled = false;
        confirmation.Visibility = Visibility.Visible;
        cancelReset.Focus();
    }

    void CancelReset(object sender, RoutedEventArgs e)
    {
        confirmation.Visibility = Visibility.Collapsed;
        main.IsEnabled = true;
        reset.Focus();
    }

    void SetBaseRules(bool enabled)
    {
        mLeague = enabled;
        ruleSummary.Text = enabled
            ? "西入なし　・　アガリ止めなし　・　聴牌止めなし"
            : "従来の裁定　・　西入あり";
    }

    void ConfirmReset(object sender, RoutedEventArgs e)
    {
        // BuildRules reads effective IsEnabled, inherited from the main panel.
        CancelReset(sender, e);
        SetBaseRules(true);
        BuildRules(RuleOptions.Default);
        foreach (var box in rules.Children.OfType<CheckBox>()) box.IsChecked = (bool)box.Tag;
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (testPanel.IsVisible && e.Key == System.Windows.Input.Key.Escape)
        {
            CloseTest(this, e);
            e.Handled = true;
            return;
        }
        if (confirmation.IsVisible && e.Key == System.Windows.Input.Key.Escape)
        {
            CancelReset(this, e);
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    void IncreaseLength(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(seriesLength.Text, out int count) || count < 1) seriesLength.Text = "1";
        else if (count < int.MaxValue) seriesLength.Text = (count + 1).ToString();
    }

    void DecreaseLength(object sender, RoutedEventArgs e)
    {
        seriesLength.Text = int.TryParse(seriesLength.Text, out int count) && count > 1 ? (count - 1).ToString() : "1";
    }

    void StartGame(object sender, RoutedEventArgs e)
    {
        if (Save()) DialogResult = true;
    }


    void BrowseFolder(object sender, RoutedEventArgs e)
    {
#if NETFRAMEWORK
        using var picker = new System.Windows.Forms.FolderBrowserDialog { Description = "牌譜の出力先" };
        if (picker.ShowDialog() == System.Windows.Forms.DialogResult.OK) replayDirectory.Text = picker.SelectedPath;
#else
        var picker = new OpenFolderDialog { Title = "牌譜の出力先" };
        if (picker.ShowDialog(this) == true) replayDirectory.Text = picker.FolderName;
#endif
    }

    void AddSeat(SeatConfig player)
    {
        var body = new StackPanel();
        seats.Children.Add(new Border { Style = (Style)FindResource("Card"), Child = body });
        var identity = new Grid();
        body.Children.Add(identity);
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
        identity.ColumnDefinitions.Add(new ColumnDefinition());
        identity.ColumnDefinitions.Add(new ColumnDefinition());
        var wind = new StackPanel { Orientation = Orientation.Horizontal };
        wind.Children.Add(new Image { Source = TableSurface.LoadTile($"{player.seat + 1}z"), Height = 55 });
        wind.Children.Add(new TextBlock { Text = $"{"東南西北"[player.seat]}家", Margin = new Thickness(10,0,0,0),
            FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        identity.Children.Add(wind);
        var name = new TextBox { Text = player.name ?? "" };
        string[] roles = PortableSetup.SingleFile
            ? ["人間", "付属AI", "外部モジュール", "StrongAI"] : ["人間", "付属AI", "外部モジュール"];
        var type = new ComboBox { ItemsSource = roles };
        AddField(1, "プレイヤー名", name);
        AddField(2, "担当", type);
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var test = new Button { Content = "接続テスト", Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(14, 0, 0, 0), Height = 40, VerticalAlignment = VerticalAlignment.Bottom };
        Grid.SetColumn(test, 3);
        identity.Children.Add(test);
        test.Click += async (_, _) => await TestSeats([player.seat]);

        void AddField(int column, string label, Control input)
        {
            var field = new StackPanel { Margin = new Thickness(16,0,0,0) };
            field.Children.Add(new TextBlock { Text = label, FontSize = 13, Foreground = (Brush)FindResource("Mint"),
                Margin = new Thickness(0,0,0,4) });
            field.Children.Add(input);
            Grid.SetColumn(field, column);
            identity.Children.Add(field);
        }

        bool basic = player.module == Bundled && (player.arguments ?? []).SequenceEqual(BasicArgs) ||
            player.module == PortableSetup.Module && (player.arguments ?? []).SequenceEqual(PortableSetup.Arguments);
        bool strong = PortableSetup.SingleFile && player.module == PortableSetup.Module &&
            (player.arguments ?? []).SequenceEqual(PortableSetup.StrongArguments);
        type.SelectedIndex = string.IsNullOrWhiteSpace(player.module) ? 0 : basic ? 1 : strong ? 3 : 2;
        var extra = new StackPanel { Margin = new Thickness(0,8,0,0) };
        body.Children.Add(extra);
        extra.Children.Add(new TextBlock { Text = "モジュール（EXE・Python・JavaScript）", Margin = new Thickness(0,6,0,2) });
        var row = new DockPanel();
        extra.Children.Add(row);
        var browse = new Button { Content = "参照…", Padding = new Thickness(12,1,12,1), Margin = new Thickness(6,0,0,0) };
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse);
        var path = new TextBox { Text = basic || strong ? "" : player.module ?? "" };
        row.Children.Add(path);
        browse.Click += (_, _) =>
        {
            var picker = new OpenFileDialog { Filter = "AIモジュール|*.exe;*.py;*.js;*.mjs;*.cjs|Python|*.py|JavaScript|*.js;*.mjs;*.cjs|実行ファイル|*.exe|すべてのファイル|*.*" };
            if (picker.ShowDialog(this) == true) path.Text = picker.FileName;
        };
        extra.Children.Add(new TextBlock { Text = "起動引数（任意・1行に1個）", Margin = new Thickness(0,6,0,2) });
        var args = new TextBox { Text = basic || strong ? "" : string.Join(Environment.NewLine, player.arguments ?? []),
            AcceptsReturn = true, MinLines = 2, MaxLines = 4, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        extra.Children.Add(args);
        var runtimePanel = new StackPanel();
        extra.Children.Add(runtimePanel);
        var runtimeLabel = new TextBlock { Margin = new Thickness(0,6,0,2) };
        runtimePanel.Children.Add(runtimeLabel);
        var runtimeRow = new DockPanel();
        runtimePanel.Children.Add(runtimeRow);
        var selectRuntime = new Button { Content = "参照…", Padding = browse.Padding, Margin = browse.Margin };
        DockPanel.SetDock(selectRuntime, Dock.Right);
        runtimeRow.Children.Add(selectRuntime);
        var runtime = new TextBox { Text = player.runtime ?? "" };
        runtimeRow.Children.Add(runtime);
        selectRuntime.Click += (_, _) =>
        {
            var picker = new OpenFileDialog { Filter = "実行ファイル|*.exe" };
            if (picker.ShowDialog(this) == true) runtime.Text = picker.FileName;
        };
        string? language = ScriptRuntime.Language(path.Text.Trim());
        string seatLabel = $"プレイヤー{player.seat + 1}の";
        void ClearSeatError()
        {
            if (error.Text.StartsWith(seatLabel, StringComparison.Ordinal)) error.Text = "";
        }
        void UpdateRuntime()
        {
            string? next = ScriptRuntime.Language(path.Text.Trim());
            if (language != next) runtime.Clear();
            language = next;
            runtimePanel.Visibility = language == null ? Visibility.Collapsed : Visibility.Visible;
            if (language == null) return;
            runtimeLabel.Text = $"{language} の実行ファイル（空欄で自動検出）";
            runtime.Tag = ScriptRuntime.Detect(language) ?? "未検出　右の参照から指定してください";
        }
        UpdateRuntime();
        path.TextChanged += (_, _) => { ClearSeatError(); UpdateRuntime(); };
        runtime.TextChanged += (_, _) => ClearSeatError();
        void Refresh()
        {
            test.IsEnabled = type.SelectedIndex != 0;
            test.Opacity = test.IsEnabled ? 1 : .45;
            extra.Visibility = type.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            name.Tag = type.SelectedIndex == 0 ? "あなた" : $"AI {player.seat + 1}";
        }
        Refresh();
        type.SelectionChanged += (_, _) => { ClearSeatError(); Refresh(); };
        readNames.Add(() => $"プレイヤー{player.seat + 1}　{(string.IsNullOrWhiteSpace(name.Text) ? name.Tag : name.Text.Trim())}");
        readSeats.Add(() =>
        {
            string? display = string.IsNullOrWhiteSpace(name.Text) ? null : name.Text.Trim();
            if (type.SelectedIndex == 0) return new SeatConfig(player.seat, null, [], display);
            if (type.SelectedIndex == 3)
                return new SeatConfig(player.seat, PortableSetup.Module, PortableSetup.StrongArguments, display);
            if (type.SelectedIndex == 1)
                return File.Exists("Config/portable.flag")
                    ? new SeatConfig(player.seat, PortableSetup.Module, PortableSetup.Arguments, display)
                    : new SeatConfig(player.seat, Bundled, BasicArgs, display);
            string module = path.Text.Trim();
            if (module.Length == 0) throw new InvalidDataException($"{seatLabel}モジュールを指定してください。");
            if (PortableSetup.SingleFile && string.Equals(Path.GetFullPath(module),
                Path.GetFullPath(PortableSetup.Module), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{seatLabel}内蔵AIは「担当」から付属AIまたはStrongAIを選んでください。");
            var exe = language == null || string.IsNullOrWhiteSpace(runtime.Text) ? null : runtime.Text.Trim();
            if (language != null)
            {
                if (!File.Exists(module)) throw new InvalidDataException($"{seatLabel}スクリプトが見つかりません。");
                if (!File.Exists(exe ?? ScriptRuntime.Detect(language)) ||
                    exe != null && !Path.GetExtension(exe).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"{seatLabel}{language} の実行ファイルを指定してください。");
            }
            return new SeatConfig(player.seat, module, args.Text.Length == 0 ? [] : args.Text.Replace("\r\n","\n").Replace("\r","\n").Split('\n'), display, exe);
        });
    }

    RuleOptions? CurrentRules() => ReadRules() is { } options ? options with
    {
        m_league = mLeague,
        red_fives = redFives.IsChecked == true,
        open_tanyao = openTanyao.IsChecked == true,
        ippatsu = ippatsu.IsChecked == true,
        nagashi_mangan = nagashiMangan.IsChecked == true,
        kiriage_mangan = kiriageMangan.IsChecked == true
    } : null;

    internal bool Save()
    {
        try
        {
            if (!int.TryParse(seriesLength.Text, out int length) || length < 1)
            {
                tabs.SelectedIndex = 1;
                error.Text = LengthError;
                seriesLength.Focus();
                return false;
            }
            if (CurrentRules() is not { } options)
            {
                tabs.SelectedIndex = 2;
                ((RadioButton)categories.Children[2]).IsChecked = true;
                error.Text = AwardError;
                customAward.Focus();
                return false;
            }
            if (organizer && !Directory.Exists(replayDirectory.Text.Trim()))
            {
                tabs.SelectedIndex = 1;
                error.Text = "運営記録の出力先に既存フォルダーを指定してください。";
                return false;
            }
            var settings = original with
            {
                mode = organizer ? (official.IsChecked == true ? "match" : "test") : original.mode,
                rules = options,
                play_speed = Selected<string>(speed),
                series_length = length,
                replay_directory = replayDirectory.Text.Trim(),
                players = readSeats.Select(read => read()).ToArray(),
                round_result_seconds = Selected<int>(roundDelay),
                final_result_seconds = Selected<int>(finalDelay)
            };
            if (settings.players.Count(p => p.module == null) > 1)
                throw new InvalidDataException("人間が2席以上あります。人間席を1席以下にしてください。");
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
                Settings.Load(temp);
                SettingsFile.Replace(temp, destination);
            }
            finally { File.Delete(temp); }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            if (ex is InvalidDataException) tabs.SelectedIndex = 0;
            error.Text = ex.Message;
            return false;
        }
    }
}
