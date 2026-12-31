using System.Text.Json;
using Microsoft.Maui.Graphics.Platform;

namespace Mahjong.AndroidApp;

internal sealed class GamePage : ContentPage
{
    const double HeaderHeight = 38, MinimumActionHeight = 44;
    readonly TableDrawing table = new();
    readonly GraphicsView board;
    readonly Label status = new() { Text = "人間1人・AI3人　東南戦", TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
    readonly Button start = new() { Text = "対局開始", HeightRequest = 36, MinimumHeightRequest = 36, Padding = new Thickness(12, 0), FontSize = 14 };
    readonly Button sound = new() { Text = "効果音 ON", HeightRequest = 36, MinimumHeightRequest = 36, Padding = new Thickness(12, 0), FontSize = 14 };
    readonly HorizontalStackLayout actions = new() { Spacing = 6, Padding = new Thickness(4, 0) };
    readonly HorizontalStackLayout secondaryActions = new() { Spacing = 6, Padding = new Thickness(4, 0) };
    readonly Grid actionBar = new() { IsVisible = false, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
    readonly Dictionary<string, byte[]> tileAssets = [];
    readonly Grid layout;
    readonly Grid resultsPanel = new() { IsVisible = false, BackgroundColor = Color.FromArgb("#0B292E") };
    readonly Grid titlePanel = new() { BackgroundColor = Color.FromArgb("#17634F") };
    readonly Button newMatch = new() { Text = "対局開始", IsEnabled = false, BackgroundColor = Color.FromArgb("#E9CB84"), TextColor = Color.FromArgb("#102A2F"), MinimumWidthRequest = 148 };
    readonly Button resumeMatch = new() { Text = "続きから", IsEnabled = false, BackgroundColor = Color.FromArgb("#E9CB84"), TextColor = Color.FromArgb("#102A2F"), MinimumWidthRequest = 148 };
    readonly Button configureAI = new() { Text = "AI設定", BackgroundColor = Color.FromArgb("#345A58"), TextColor = Colors.White };
    readonly Button configureRules = new() { Text = "対局設定", BackgroundColor = Color.FromArgb("#345A58"), TextColor = Colors.White };
    readonly Label ruleSummary = new() { FontSize = 16, TextColor = Color.FromArgb("#F3CC7A"), HorizontalTextAlignment = TextAlignment.Center };
    RuleOptions configuredRules = LoadRules();
    readonly Label aiSummary = new() { FontSize = 12, TextColor = Color.FromArgb("#FFF4D8"), HorizontalTextAlignment = TextAlignment.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
    readonly string?[] aiModules = Enumerable.Range(1, 3).Select(i => Preferences.Default.Get<string?>($"ai-module-{i}", null)).ToArray();
    readonly string[] titleCodes = ["1m", "7p", "7s", "7z"];
    readonly Image[] titleTiles = new Image[4];
    readonly string checkpointPath = Path.Combine(FileSystem.AppDataDirectory, "current-match.json");
    readonly ManualResetEventSlim foreground = new(true);
    CancellationTokenSource? active;
    bool discardOnCancel;
    bool loadingTitle;
    Request? request;
    TaskCompletionSource<Choice>? decision;
    int? selectedTile;
    bool muted = !Preferences.Default.Get("sound", true);

    public GamePage()
    {
        BackgroundColor = Color.FromArgb("#0B292E");
        board = new GraphicsView { Drawable = table };
        board.EndInteraction += (_, e) =>
        {
            if (e.Touches.Length > 0) SelectTile(table.FindTile(e.Touches[0]));
        };
        start.Clicked += async (_, _) =>
        {
            if (active != null)
            {
                if (await DisplayAlertAsync("対局中断", "現在の対局と再開用の記録を終了しますか？", "終了", "続ける")) Interrupt();
                return;
            }
            ShowTitle();
        };
        sound.Text = muted ? "効果音 OFF" : "効果音 ON";
        sound.Clicked += (_, _) =>
        {
            muted = !muted;
            if (muted) TableAudio.Stop();
            Preferences.Default.Set("sound", !muted);
            sound.Text = muted ? "効果音 OFF" : "効果音 ON";
        };
        var header = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)], Padding = new Thickness(8, 1) };
        header.Add(status, 0, 0);
        header.Add(sound, 1, 0);
        header.Add(start, 2, 0);
        // Keep both control bands allocated throughout play. Showing a prompt must not resize the board.
        layout = new Grid { RowDefinitions = [new(new GridLength(HeaderHeight)), new(GridLength.Star), new(new GridLength(MinimumActionHeight))] };
        layout.SizeChanged += (_, _) =>
        {
            double available = Math.Max(0, layout.Height - HeaderHeight);
            double actionHeight = Math.Max(MinimumActionHeight, (available - 8) * TableDrawing.TileHeight / (TableDrawing.MinimumHeight + TableDrawing.TileHeight) + 8);
            layout.RowDefinitions[2].Height = new GridLength(actionHeight);
        };
        layout.Add(header, 0, 0);
        layout.Add(board, 0, 1);
        layout.Add(resultsPanel, 0, 1);
        actionBar.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = actions }, 0, 0);
        actionBar.Add(secondaryActions, 1, 0);
        layout.Add(actionBar, 0, 2);
        BuildTitle();
        layout.Add(titlePanel, 0, 1);
        Grid.SetRowSpan(titlePanel, 2);
        Content = layout;
        ShowTitle();
        Loaded += async (_, _) => await PrepareTitle();
    }

    void BuildTitle()
    {
        var tiles = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 6 };
        for (int i = 0; i < titleTiles.Length; i++)
        {
            titleTiles[i] = new Image { WidthRequest = 43, HeightRequest = 60, Aspect = Aspect.Fill };
            tiles.Children.Add(titleTiles[i]);
        }
        var buttons = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 10 };
        buttons.Children.Add(resumeMatch);
        buttons.Children.Add(newMatch);
        buttons.Children.Add(configureAI);
        buttons.Children.Add(configureRules);
        configureAI.Clicked += async (_, _) => await ConfigureAI();
        configureRules.Clicked += async (_, _) => await Navigation.PushModalAsync(new MatchSettingsPage(configuredRules, rules =>
        {
            configuredRules = rules;
            Preferences.Default.Set("match-rules", JsonSerializer.Serialize(rules));
            UpdateTitleButtons();
        }));
        newMatch.Clicked += async (_, _) =>
        {
            if (active != null) return;
            if (File.Exists(checkpointPath) && !await DisplayAlertAsync("新しい対局", "保存された対局を終了して、新しい対局を開始しますか？", "開始", "戻る")) return;
            await Play(false);
        };
        resumeMatch.Clicked += async (_, _) => { if (active == null) await Play(true); };
        var contents = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Spacing = 8 };
        contents.Children.Add(tiles);
        contents.Children.Add(new Label { Text = "四 人 麻 雀", FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#FFF4D8"), HorizontalTextAlignment = TextAlignment.Center });
        contents.Children.Add(ruleSummary);
        contents.Children.Add(aiSummary);
        contents.Children.Add(buttons);
        titlePanel.Add(new Border
        {
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
            BackgroundColor = Color.FromArgb("#0B3033"), Stroke = Color.FromArgb("#C6A760"), StrokeThickness = 2,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(18) },
            Padding = new Thickness(28, 14), Content = contents
        });
    }

    async Task PrepareTitle()
    {
        if (loadingTitle || table.Images.Count == 38) return;
        loadingTitle = true;
        try
        {
            await LoadTiles(CancellationToken.None);
            for (int i = 0; i < titleCodes.Length; i++)
            {
                string code = titleCodes[i];
                titleTiles[i].Source = ImageSource.FromStream(() => new MemoryStream(tileAssets[code]));
            }
            UpdateTitleButtons();
        }
        catch (Exception ex) { status.Text = "牌画像の読み込みに失敗しました　" + ex.Message; }
        finally { loadingTitle = false; }
    }

    async Task LoadTiles(CancellationToken token)
    {
        foreach (var code in Tiles.Codes.Concat(["0m", "0p", "0s", "back"]))
        {
            token.ThrowIfCancellationRequested();
            if (table.Images.ContainsKey(code)) continue;
            using var input = await FileSystem.OpenAppPackageFileAsync($"tiles/{code}.png");
            using var bytes = new MemoryStream();
            await input.CopyToAsync(bytes, token);
            tileAssets[code] = bytes.ToArray();
            using var imageStream = new MemoryStream(tileAssets[code]);
            table.Images.Add(code, PlatformImage.FromStream(imageStream));
        }
    }

    void UpdateTitleButtons()
    {
        bool hasSave = File.Exists(checkpointPath);
        newMatch.Text = hasSave ? "新しい対局" : "対局開始";
        resumeMatch.IsVisible = hasSave;
        newMatch.IsEnabled = resumeMatch.IsEnabled = table.Images.Count == 38;
        aiSummary.Text = string.Join("　", aiModules.Select((module, i) => $"AI {i + 1}：{(module == null ? "内蔵" : Path.GetFileName(module))}"));
        string format = configuredRules.east_only ? "東風戦" : "東南戦";
        ruleSummary.Text = $"{(configuredRules.m_league ? "Mリーグ方式" : "標準方式")}　{format}";
        if (active == null) status.Text = "人間1人・AI3人　" + format;
    }

    static RuleOptions LoadRules()
    {
        try
        {
            string json = Preferences.Default.Get("match-rules", "");
            if (string.IsNullOrEmpty(json)) return RuleOptions.Default;
            var rules = JsonSerializer.Deserialize<RuleOptions>(json) ?? RuleOptions.Default;
            rules.Validate();
            return rules;
        }
        catch (JsonException) { return RuleOptions.Default; }
        catch (InvalidDataException) { return RuleOptions.Default; }
    }

    async Task ConfigureAI()
    {
        try
        {
            string[] seats = aiModules.Select((module, i) => $"AI {i + 1}　{(module == null ? "内蔵 BasicAI" : Path.GetFileName(module))}").ToArray();
            string? selected = await DisplayActionSheetAsync("対局者を選択", "戻る", null, seats);
            int index = Array.IndexOf(seats, selected);
            if (index < 0) return;
            string? kind = await DisplayActionSheetAsync($"AI {index + 1}", "戻る", null, "内蔵 BasicAI", "Pythonファイルを選択（.py / .zip）", "Python BasicAI（サンプル）");
            switch (kind)
            {
                case "内蔵 BasicAI":
                    aiModules[index] = null;
                    Preferences.Default.Remove($"ai-module-{index + 1}");
                    break;
                case "Pythonファイルを選択（.py / .zip）":
                    var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Python AI（.py / .zip）" });
                    if (file == null) return;
                    await using (var input = await file.OpenReadAsync())
                        aiModules[index] = await ImportAI(input, file.FileName);
                    Preferences.Default.Set($"ai-module-{index + 1}", aiModules[index]!);
                    break;
                case "Python BasicAI（サンプル）":
                    await using (var input = await FileSystem.OpenAppPackageFileAsync("python/basic-ai.zip"))
                        aiModules[index] = await ImportAI(input, "basic-ai.zip");
                    Preferences.Default.Set($"ai-module-{index + 1}", aiModules[index]!);
                    break;
                default: return;
            }
            UpdateTitleButtons();
        }
        catch (Exception ex) { await DisplayAlertAsync("AI設定", ex.Message, "閉じる"); }
    }

    static async Task<string> ImportAI(Stream input, string filename)
    {
        filename = Path.GetFileName(filename);
        string extension = Path.GetExtension(filename).ToLowerInvariant();
        if (extension is not (".py" or ".zip")) throw new InvalidDataException(".py または .zip を選択してください。");
        using var bytes = new MemoryStream();
        await input.CopyToAsync(bytes);
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes.ToArray()));
        string directory = Path.Combine(FileSystem.AppDataDirectory, "ai", hash);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, Path.GetFileNameWithoutExtension(filename) + extension);
        await File.WriteAllBytesAsync(path, bytes.ToArray());
        return path;
    }

    void ShowTitle()
    {
        ResetActions();
        HideResults();
        titlePanel.IsVisible = true;
        start.IsVisible = false;
        UpdateTitleButtons();
    }

    void Interrupt()
    {
        discardOnCancel = true;
        active?.Cancel();
        TableAudio.Stop();
    }

    public void Pause()
    {
        foreground.Reset();
        TableAudio.Stop();
    }

    public void Resume() => foreground.Set();

    public void CloseWindow()
    {
        // A destroyed Android window must release its worker while retaining the checkpoint.
        active?.Cancel();
        TableAudio.Stop();
    }

    async Task Play(bool restore)
    {
        using var cancel = new CancellationTokenSource();
        active = cancel;
        discardOnCancel = false;
        var token = cancel.Token;
        MatchCheckpoint? checkpoint = null;
        bool returnToTitle = false;
        titlePanel.IsVisible = false;
        start.IsVisible = true;
        start.Text = "中断";
        status.Text = restore ? "保存された対局を再現中" : "対局準備中";
        table.Clear();
        HideResults();
        board.Invalidate();
        try
        {
            await LoadTiles(token);
            using var config = await FileSystem.OpenAppPackageFileAsync("basic.json");
            using var json = await JsonDocument.ParseAsync(config, cancellationToken: token);
            var strategy = json.RootElement.GetProperty("strategy").Clone();
            checkpoint = restore ? MatchCheckpoint.Load(checkpointPath) : MatchCheckpoint.Create(checkpointPath, MatchSeed.Next(), (string?[])aiModules.Clone(), configuredRules);
            string?[] modules = checkpoint.Modules;
            if (modules.Any(m => m != null)) await PythonRuntime.PrepareAsync(token);
            SeatConfig[] players = [new(0, null, [], "あなた"), .. Enumerable.Range(1, 3).Select(i => new SeatConfig(i, modules[i - 1] ?? "embedded:BasicAI", [], $"AI {i}"))];
            var settings = new Settings("test", 5000, players) { rules = checkpoint.Rules };
            var rounds = new List<RoundSummary>();
            var presentation = new ResultPresentation(code => ImageSource.FromStream(() => new MemoryStream(tileAssets[code])));
            var game = new LiveGame(settings) { PlayerModuleFactory = config => modules[config.seat - 1] is string script
                ? new PythonModule(script, settings.response_timeout_ms, checkpoint, token) : new EmbeddedModule(strategy),
                RoundFinished = (_, round) => rounds.Add(round.Summary()) };
            string currentRound = "";
            var viewer = new TableViewer(0, (state, kind, _) =>
            {
                foreground.Wait(token);
                var info = JsonSerializer.SerializeToElement(state.round);
                string wind = info.GetProperty("wind").GetString() switch { "east" => "東", "south" => "南", _ => "西" };
                currentRound = $"{wind}{info.GetProperty("number")}局 {info.GetProperty("honba")}本場";
                if (checkpoint.IsReplaying) return;
                MainThread.InvokeOnMainThreadAsync(() =>
                {
                    token.ThrowIfCancellationRequested();
                    Render(state, kind);
                    PlaySound(kind);
                }).GetAwaiter().GetResult();
                token.WaitHandle.WaitOne(kind == "discard" ? 330 : ActionName(kind) != null ? 1100 : 550);
                foreground.Wait(token);
            }, (result, indicators) =>
            {
                foreground.Wait(token);
                if (checkpoint.ReplayRoundAdvance(result)) return;
                var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var data = JsonSerializer.SerializeToElement(result);
                MainThread.InvokeOnMainThreadAsync(() =>
                {
                    token.ThrowIfCancellationRequested();
                    ResetActions();
                    ShowResults(presentation.RoundResult(data, indicators, currentRound, settings.rules.counted_yakuman));
                    status.Text = "局結果";
                    PlaySound(data.GetProperty("reason").GetString() ?? "");
                    board.Invalidate();
                    AddAction("次の局へ", () => next.TrySetResult());
                }).GetAwaiter().GetResult();
                next.Task.WaitAsync(token).GetAwaiter().GetResult();
                checkpoint.RecordRoundAdvance(result);
            }) { Drawn = () => { if (!checkpoint.IsReplaying && foreground.IsSet) MainThread.BeginInvokeOnMainThread(() => { if (!token.IsCancellationRequested) PlaySound("draw"); }); } };
            Choice? Ask(object message)
            {
                foreground.Wait(token);
                if (message is not Request current) return null;
                if (checkpoint.ReplayChoice(current) is Choice previous) return previous;
                var reply = new TaskCompletionSource<Choice>(TaskCreationOptions.RunContinuationsAsynchronously);
                MainThread.InvokeOnMainThreadAsync(() => { token.ThrowIfCancellationRequested(); Prompt(current, reply); }).GetAwaiter().GetResult();
                var choice = reply.Task.WaitAsync(token).GetAwaiter().GetResult();
                checkpoint.RecordChoice(current, choice);
                return choice;
            }
            var replays = Path.Combine(FileSystem.AppDataDirectory, "Replays");
            var result = await Task.Run(() => game.Play(checkpoint.Seed, replays, Ask, viewer));
            if (checkpoint.IsReplaying) throw new InvalidDataException("保存された対局の行動が終局後も残っています。");
            checkpoint.Complete();
            ResetActions();
            ShowResults(presentation.FinalResult(result, rounds, settings.rules.east_only));
            status.Text = "対局終了・牌譜保存済み";
            board.Invalidate();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (discardOnCancel) checkpoint?.Complete();
            returnToTitle = true;
        }
        catch (Exception ex)
        {
            HideResults();
            table.Result = ["対局を終了しました", ex.Message];
            status.Text = "エラー";
            board.Invalidate();
        }
        finally
        {
            ResetActions();
            active = null;
            start.Text = "タイトルへ";
            if (returnToTitle) ShowTitle();
        }
    }

    void Render(State state, string? kind = null)
    {
        ResetActions();
        HideResults();
        table.State = state;
        table.Result = null;
        table.LastEvent = kind;
        string? announcement = ActionName(kind);
        table.Announcement = announcement == null ? null : $"{PlayerName(state.turn_seat)} {announcement}";
        status.Text = $"{PlayerName(state.turn_seat)}の手番";
        if (table.Announcement != null) status.Text = table.Announcement;
        board.Invalidate();
    }

    void ShowResults(View content)
    {
        resultsPanel.Children.Clear();
        resultsPanel.Add(new ScrollView { Content = content });
        resultsPanel.IsVisible = true;
    }

    void HideResults()
    {
        resultsPanel.IsVisible = false;
        resultsPanel.Children.Clear();
    }

    void ResetActions()
    {
        request = null;
        decision = null;
        selectedTile = null;
        table.SelectedTile = null;
        table.LegalTiles = [];
        table.ChoosingRiichi = false;
        actions.Children.Clear();
        secondaryActions.Children.Clear();
        actionBar.IsVisible = false;
    }

    void Prompt(Request current, TaskCompletionSource<Choice> reply)
    {
        Render(current.state);
        request = current;
        decision = reply;
        ConfigureChoices(current, false);
    }

    void ConfigureChoices(Request current, bool riichi)
    {
        selectedTile = null;
        table.SelectedTile = null;
        table.ChoosingRiichi = riichi;
        actions.Children.Clear();
        secondaryActions.Children.Clear();
        actionBar.IsVisible = false;
        table.LegalTiles = current.legal_actions.Where(a => a.action == (riichi ? "riichi" : "discard")).Select(a => a.tile_id!.Value).ToHashSet();
        bool canRiichi = current.legal_actions.Any(a => a.action == "riichi");
        status.Text = riichi ? "リーチ宣言　赤枠の牌を2回タップ" : table.LegalTiles.Count > 0
            ? (canRiichi ? "リーチ可能　または打牌を2回タップ" : "打牌する牌を2回タップ") :
            current.state.target is string target ? $"{PlayerName(current.state.turn_seat)}の{TileName(target)}　鳴き・和了を選択" : "鳴き・和了を選択";
        if (riichi)
        {
            AddAction("リーチを取消", () => ConfigureChoices(current, false), true);
        }
        else
        {
            if (canRiichi) AddAction("リーチ", () => ConfigureChoices(current, true), false, true);
            foreach (var choice in current.legal_actions.Where(a => a.action is not ("discard" or "riichi")))
            {
                void Select() { if (ReferenceEquals(request, current)) Submit(choice); }
                if (choice.action is "chi" or "pon" or "daiminkan" or "ankan" or "kakan") AddMeldAction(choice, current.state, Select);
                else AddAction(ActionText(choice, current.state), Select, choice.action == "pass");
            }
        }
        board.Invalidate();
    }

    void SelectTile(int? tile)
    {
        if (tile == null || request == null) return;
        var action = table.ChoosingRiichi ? "riichi" : "discard";
        var choice = request.legal_actions.Find(a => a.action == action && a.tile_id == tile);
        if (choice == null) return;
        if (selectedTile == tile) Submit(choice);
        else
        {
            selectedTile = tile;
            table.SelectedTile = tile;
            board.Invalidate();
        }
    }

    void Submit(Choice choice)
    {
        var reply = decision;
        ResetActions();
        status.Text = "対局進行中";
        board.Invalidate();
        reply?.TrySetResult(choice);
    }

    void AddAction(string label, Action action, bool secondary = false, bool riichi = false)
    {
        var button = new Button { Text = label, HeightRequest = 42, MinimumHeightRequest = 42, Padding = new Thickness(12, 0),
            BackgroundColor = Color.FromArgb(riichi ? "#B44B45" : secondary ? "#315A59" : "#E9CB84"), TextColor = riichi || secondary ? Colors.White : Color.FromArgb("#102A2F") };
        button.Clicked += (_, _) => action();
        (secondary ? secondaryActions : actions).Children.Add(button);
        actionBar.IsVisible = true;
    }

    void AddMeldAction(Choice choice, State state, Action select)
    {
        var hand = state.self.hand.Concat(state.self.drawn_tile is Tile drawn ? [drawn] : []);
        var codes = hand.Where(t => choice.tile_ids?.Contains(t.id) == true).Select(t => t.code).ToList();
        if (choice.action == "kakan" && choice.meld_index is int index) codes.InsertRange(0, state.players[0].melds[index].tiles);
        string? target = choice.action is "chi" or "pon" or "daiminkan" ? state.target : null;
        var row = new HorizontalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center };
        row.Children.Add(new Label { Text = ActionName(choice.action), TextColor = Color.FromArgb("#102A2F"), FontSize = 15, VerticalTextAlignment = TextAlignment.Center });
        var display = codes.Select(code => (Code: code, Called: false)).ToList();
        if (target != null) display.Add((target, true));
        if (choice.action == "chi") display = display.OrderBy(tile => Tiles.Index(tile.Code)).ToList();
        foreach (var tile in display)
        {
            var preview = Preview(tile.Code);
            if (!tile.Called) { row.Children.Add(preview); continue; }
            var marked = new Grid { WidthRequest = table.DisplayTileWidth, HeightRequest = table.DisplayTileHeight };
            marked.Add(preview);
            marked.Add(new Border { Stroke = Color.FromArgb("#B44B45"), StrokeThickness = 2, Padding = 0, InputTransparent = true });
            row.Children.Add(marked);
        }
        var card = new Border { BackgroundColor = Color.FromArgb("#E9CB84"), StrokeThickness = 0, Padding = new Thickness(7, 1), HeightRequest = Math.Max(42, table.DisplayTileHeight + 8), Content = row };
        SemanticProperties.SetDescription(card, ActionText(choice, state) + (target == null ? "" : $"　対象 {TileName(target)}"));
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => select();
        card.GestureRecognizers.Add(tap);
        actions.Children.Add(card);
        actionBar.IsVisible = true;
    }

    Image Preview(string code) => new() { Source = ImageSource.FromStream(() => new MemoryStream(tileAssets[code])), WidthRequest = table.DisplayTileWidth, HeightRequest = table.DisplayTileHeight, Aspect = Aspect.Fill };

    static string? ActionName(string? kind) => kind switch
    {
        "chi" => "チー", "pon" => "ポン", "daiminkan" or "ankan" or "kakan" => "カン", "riichi" => "リーチ", _ => null
    };

    static string ActionText(Choice choice, State state)
    {
        var label = choice.action switch
        {
            "chi" => "チー", "pon" => "ポン", "daiminkan" or "ankan" or "kakan" => "カン",
            "ron" => "ロン", "tsumo" => "ツモ", "riichi" => "リーチ", "pass" => "見送り",
            "kyuushu_kyuuhai" => "九種九牌", _ => choice.action
        };
        var ids = choice.tile_ids ?? (choice.tile_id is int id ? [id] : []);
        var hand = state.self.hand.Concat(state.self.drawn_tile is Tile drawn ? [drawn] : []);
        var codes = hand.Where(t => ids.Contains(t.id)).Select(t => t.code).ToArray();
        return codes.Length > 0 ? $"{label} {string.Join(" ", codes.Select(TileName))}" : label;
    }

    static string TileName(string code)
    {
        var number = code[0] == '0' ? "赤5" : code[0].ToString();
        return code[1] switch
        {
            'm' => $"{number}萬", 'p' => $"{number}筒", 's' => $"{number}索",
            'z' => "東南西北白發中"[code[0] - '1'].ToString(), _ => code
        };
    }

    internal static string PlayerName(int seat) => seat == 0 ? "あなた" : $"AI {seat}";

    void PlaySound(string kind)
    {
        if (!muted && foreground.IsSet) TableAudio.Play(kind);
    }
}
