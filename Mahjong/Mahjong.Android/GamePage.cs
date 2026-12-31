using System.Text.Json;
using Microsoft.Maui.Graphics.Platform;
using Mahjong.Gui;

namespace Mahjong.AndroidApp;

internal sealed class GamePage : ContentPage
{
    const double HeaderHeight = 38, MinimumActionHeight = 44;
    readonly TableDrawing table = new();
    readonly GraphicsView board;
    readonly Label status = new() { Text = "人間1人・AI3人　東南戦", TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
    readonly Button start = new() { Text = "対局開始", HeightRequest = 36, MinimumHeightRequest = 36, Padding = new Thickness(12, 0), FontSize = 14 };
    readonly Button sound = new() { Text = "効果音 ON", HeightRequest = 36, MinimumHeightRequest = 36, Padding = new Thickness(12, 0), FontSize = 14 };
    readonly Button soundSetup = new() { Text = "音設定", HeightRequest = 36, MinimumHeightRequest = 36, Padding = new Thickness(8, 0), FontSize = 14 };
    readonly Button speed = new() { Text = "速度 標準", HeightRequest = 36, MinimumHeightRequest = 36, Padding = new Thickness(10, 0), FontSize = 14, IsVisible = false };
    readonly HorizontalStackLayout actions = new() { Spacing = 6, Padding = new Thickness(4, 0) };
    readonly HorizontalStackLayout secondaryActions = new() { Spacing = 6, Padding = new Thickness(4, 0) };
    readonly Grid actionBar = new() { IsVisible = false, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
    readonly Dictionary<string, byte[]> tileAssets = [];
    readonly Grid layout;
    readonly Grid resultsPanel = new() { IsVisible = false, BackgroundColor = Color.FromArgb("#0B292E") };
    readonly Grid titlePanel = new() { BackgroundColor = Color.FromArgb("#17634F") };
    readonly Button newMatch = new() { Text = "対局開始", IsEnabled = false, BackgroundColor = Color.FromArgb("#E9CB84"), TextColor = Color.FromArgb("#102A2F"), MinimumWidthRequest = 148 };
    readonly Button resumeMatch = new() { Text = "続きから", IsEnabled = false, BackgroundColor = Color.FromArgb("#E9CB84"), TextColor = Color.FromArgb("#102A2F"), MinimumWidthRequest = 148 };
    readonly Button configureAI = new() { Text = "AI管理", BackgroundColor = Color.FromArgb("#345A58"), TextColor = Colors.White };
    readonly Button configureRules = new() { Text = "対局設定", BackgroundColor = Color.FromArgb("#345A58"), TextColor = Colors.White };
    readonly Button replayHistory = new() { Text = "牌譜管理", BackgroundColor = Color.FromArgb("#345A58"), TextColor = Colors.White, IsEnabled = false };
    readonly Label ruleSummary = new() { FontSize = 16, TextColor = Color.FromArgb("#F3CC7A"), HorizontalTextAlignment = TextAlignment.Center };
    RuleOptions configuredRules = LoadRules();
    ProgressOptions configuredProgress = LoadProgress();
    string configuredHumanName = MatchDisplay.HumanName(Preferences.Default.Get("human-name", ""));
    string matchHumanName = MatchDisplay.DefaultHumanName;
    volatile ProgressOptions runningProgress = new();
    MatchCheckpoint? activeCheckpoint;
    int gameNumber;
    readonly Label aiSummary = new() { FontSize = 12, TextColor = Color.FromArgb("#FFF4D8"), HorizontalTextAlignment = TextAlignment.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation, MaximumWidthRequest = 440 };
    AiSeatSetting[] aiSettings = AiSeatSetting.Load();
    string[] matchNames = Enumerable.Range(1, 3).Select(AiSeatSetting.DefaultName).ToArray();
    readonly string[] titleCodes = ["1m", "7p", "7s", "7z"];
    readonly Image[] titleTiles = new Image[4];
    readonly string checkpointPath = Path.Combine(FileSystem.AppDataDirectory, "current-match.json");
    readonly ManualResetEventSlim foreground = new(true);
    CancellationTokenSource? active;
    bool discardOnCancel;
    bool loadingTitle;
    Request? request;
    TaskCompletionSource<Choice>? decision;
    TaskCompletionSource? finalAcknowledgement;
    int? selectedTile;
    readonly TableAudio audio = new();
    AudioOptions audioOptions = new(Preferences.Default.Get("sound", true),
        Math.Clamp(Preferences.Default.Get("sound-volume", 60), 0, 100), Preferences.Default.Get("sound-voice", true));
    bool soundSettingsOpen, exportingResults, windowForeground = true;

    public GamePage()
    {
        BackgroundColor = Color.FromArgb("#0B292E");
        table.PlayerName = PlayerName;
        board = new GraphicsView { Drawable = table };
        board.EndInteraction += (_, e) =>
        {
            if (e.Touches.Length > 0) SelectTile(table.FindTile(e.Touches[0]));
        };
        start.Clicked += async (_, _) =>
        {
            if (exportingResults) return;
            if (finalAcknowledgement is { } final) { final.TrySetResult(); return; }
            if (active != null)
            {
                if (await DisplayAlertAsync("対局中断", "現在の対局と再開用の記録を終了しますか？", "終了", "続ける")) Interrupt();
                return;
            }
            ShowTitle();
        };
        UpdateSoundButton();
        sound.Clicked += (_, _) => SaveAudio(audioOptions with { Enabled = !audioOptions.Enabled });
        soundSetup.Clicked += async (_, _) => await OpenSoundSettings();
        speed.Clicked += async (_, _) =>
        {
            if (await ChangeProgress(runningProgress with { Speed = runningProgress.NextSpeed }))
            {
                speed.Text = "速度 " + runningProgress.SpeedLabel;
                if (runningProgress.Speed == "fast") audio.Stop();
            }
        };
        var header = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)], Padding = new Thickness(8, 1) };
        header.Add(status, 0, 0);
        header.Add(speed, 1, 0);
        header.Add(sound, 2, 0);
        header.Add(soundSetup, 3, 0);
        header.Add(start, 4, 0);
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
        Loaded += async (_, _) => { audio.Initialize(); await PrepareTitle(); };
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
        var management = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 8 };
        management.Add(configureAI);
        management.Add(configureRules);
        management.Add(replayHistory);
        replayHistory.Clicked += async (_, _) => await OpenReplayHistory();
        configureAI.Clicked += async (_, _) => await Navigation.PushModalAsync(new AiManagementPage(aiSettings, configuredRules, configuredProgress.Observe, settings =>
        {
            AiSeatSetting.Save(settings);
            aiSettings = settings;
            UpdateTitleButtons();
        }));
        configureRules.Clicked += async (_, _) => await Navigation.PushModalAsync(new MatchSettingsPage(configuredRules, configuredProgress, configuredHumanName, (rules, progress, humanName) =>
        {
            configuredRules = rules;
            configuredProgress = progress;
            configuredHumanName = MatchDisplay.HumanName(humanName);
            Preferences.Default.Set("human-name", configuredHumanName);
            Preferences.Default.Set("match-rules", JsonSerializer.Serialize(rules));
            Preferences.Default.Set("match-progress", JsonSerializer.Serialize(progress));
            UpdateTitleButtons();
        }, aiSettings.Select(s => s.Name).ToArray()));
        newMatch.Clicked += async (_, _) =>
        {
            if (active != null) return;
            if (File.Exists(checkpointPath) && !await DisplayAlertAsync("新しい対局", "保存された対局を終了して、新しい対局を開始しますか？", "開始", "戻る")) return;
            await Play(false);
        };
        resumeMatch.Clicked += async (_, _) => { if (active == null) await Play(true); };
        var contents = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Spacing = 6 };
        contents.Children.Add(tiles);
        contents.Children.Add(new Label { Text = "四 人 麻 雀", FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#FFF4D8"), HorizontalTextAlignment = TextAlignment.Center });
        contents.Children.Add(ruleSummary);
        contents.Children.Add(aiSummary);
        contents.Children.Add(buttons);
        contents.Children.Add(management);
        titlePanel.Add(new Border
        {
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
            BackgroundColor = Color.FromArgb("#0B3033"), Stroke = Color.FromArgb("#C6A760"), StrokeThickness = 2,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(18) },
            Padding = new Thickness(28, 10), Content = contents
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
        replayHistory.IsEnabled = table.Images.Count == 38;
        aiSummary.Text = string.Join("　", aiSettings.Take(configuredProgress.Observe ? 4 : 3).Select(s => $"{s.Name}：{s.ModuleSummary}"));
        if (!configuredProgress.Observe) aiSummary.Text = configuredHumanName + "　" + aiSummary.Text;
        string format = configuredRules.east_only ? "東風戦" : "東南戦";
        ruleSummary.Text = $"{(configuredRules.m_league ? "Mリーグ方式" : "標準方式")}　{format}";
        if (active == null) status.Text = $"{(configuredProgress.Observe ? "AI4人・観戦" : "人間1人・AI3人")}　{format}　{configuredProgress.Length}対局";
    }

    async Task OpenReplayHistory()
    {
        if (active != null) return;
        int? hiddenSeed = null;
        bool completedOnly = false;
        if (File.Exists(checkpointPath))
        {
            try
            {
                var checkpoint = MatchCheckpoint.Load(checkpointPath);
                if (!checkpoint.AwaitingAdvance) hiddenSeed = checkpoint.Seed;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
            { completedOnly = true; }
        }
        await Navigation.PushModalAsync(new ReplayHistoryPage(table.Images,
            code => ImageSource.FromStream(() => new MemoryStream(tileAssets[code])), hiddenSeed, completedOnly));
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

    static ProgressOptions LoadProgress()
    {
        try
        {
            string json = Preferences.Default.Get("match-progress", "");
            if (string.IsNullOrEmpty(json)) return new(FaultMode: "match");
            using var document = JsonDocument.Parse(json);
            var options = document.RootElement.Deserialize<ProgressOptions>() ?? new(FaultMode: "match");
            if (!document.RootElement.TryGetProperty("FaultMode", out _)) options = options with { FaultMode = "match" };
            options.Validate();
            return options;
        }
        catch (JsonException) { return new(FaultMode: "match"); }
        catch (InvalidDataException) { return new(FaultMode: "match"); }
    }

    async Task<bool> ChangeProgress(ProgressOptions options)
    {
        try
        {
            if (activeCheckpoint is not { } checkpoint) return false;
            checkpoint.UpdateProgress(options);
            runningProgress = options;
            configuredProgress = configuredProgress with { Speed = options.Speed, RoundDelay = options.RoundDelay, FinalDelay = options.FinalDelay };
            Preferences.Default.Set("match-progress", JsonSerializer.Serialize(configuredProgress));
            return true;
        }
        catch (Exception ex) { await DisplayAlertAsync("対局進行", ex.Message, "閉じる"); return false; }
    }

    void ShowTitle()
    {
        ResetActions();
        HideResults();
        titlePanel.IsVisible = true;
        start.IsVisible = false;
        speed.IsVisible = false;
        UpdateTitleButtons();
    }

    void Interrupt()
    {
        discardOnCancel = true;
        active?.Cancel();
        audio.Stop();
    }

    public void Pause()
    {
        windowForeground = false;
        foreground.Reset();
        audio.Stop();
    }

    public void Resume()
    {
        windowForeground = true;
        if (!soundSettingsOpen && !exportingResults) foreground.Set();
    }

    public void CloseWindow()
    {
        // A destroyed Android window must release its worker while retaining the checkpoint.
        active?.Cancel();
        audio.Dispose();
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
        speed.IsVisible = false;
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
            int seatCount = configuredProgress.Observe ? 4 : 3;
            checkpoint = restore ? MatchCheckpoint.Load(checkpointPath) : MatchCheckpoint.Create(checkpointPath, MatchSeed.Next(),
                aiSettings.Take(seatCount).Select(s => s.Module).ToArray(), configuredRules, aiSettings.Take(seatCount).Select(s => s.Name).ToArray(), configuredProgress, configuredHumanName);
            activeCheckpoint = checkpoint;
            runningProgress = checkpoint.Progress;
            matchNames = checkpoint.Names;
            matchHumanName = checkpoint.HumanName;
            speed.Text = "速度 " + runningProgress.SpeedLabel;
            speed.IsVisible = true;
            if (checkpoint.Modules.Any(EmbeddedModule.IsPython)) await PythonRuntime.PrepareAsync(token);
            var series = new Series(checkpoint.Progress.Length);
            foreach (var finished in checkpoint.Finished) series.Complete(finished.Result, finished.Rounds);
            var presentation = new ResultPresentation(code => ImageSource.FromStream(() => new MemoryStream(tileAssets[code])), PlayerName);
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (!checkpoint.AwaitingAdvance)
                {
                    gameNumber = series.Completed + 1;
                    ResetActions();
                    HideResults();
                    table.Clear();
                    status.Text = checkpoint.IsReplaying ? "保存された対局を再現中" : $"第{gameNumber}/{series.Length}対局　準備中";
                    board.Invalidate();
                    var (result, rounds, replayName) = await RunMatch(checkpoint, strategy, presentation, token);
                    if (checkpoint.IsReplaying) throw new InvalidDataException("保存された対局の行動が終局後も残っています。");
                    checkpoint.FinishMatch(result, rounds, replayName);
                    series.Complete(result, rounds);
                }
                var last = checkpoint.Finished[^1];
                string? externalExportError = await AutoExportReplay(last.ReplayName);
                var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                ResetActions();
                ShowResults(presentation.FinalResult(last.Result, series, checkpoint.Rules.east_only));
                status.Text = series.Finished ? $"全{series.Length}対局終了・牌譜保存済み" : $"第{series.Completed}/{series.Length}対局終了";
                if (externalExportError != null) status.Text = "外部出力失敗　" + status.Text + "　" + externalExportError;
                if (series.Finished)
                {
                    finalAcknowledgement = next;
                    start.Text = "タイトルへ";
                }
                AddAction(series.Finished ? "タイトルへ" : "次の対局へ", () => next.TrySetResult());
                AddAction("成績CSV", async () => await ExportSeriesCsv(series, last.Result, checkpoint.Seed, last.ReplayName));
                if (!series.Finished) AddAutoAdvance(false);
                await Task.Run(() => WaitForAdvance(next.Task, () => series.Finished ? 0 : runningProgress.FinalDelay, token));
                if (series.Finished)
                {
                    checkpoint.Complete();
                    returnToTitle = true;
                    break;
                }
                checkpoint.BeginNext(MatchSeed.Next());
            }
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
            audio.Stop();
            ResetActions();
            active = null;
            activeCheckpoint = null;
            finalAcknowledgement = null;
            speed.IsVisible = false;
            start.Text = "タイトルへ";
            if (returnToTitle) ShowTitle();
        }
    }

    async Task<(MatchResult Result, RoundSummary[] Rounds, string? ReplayName)> RunMatch(MatchCheckpoint checkpoint, JsonElement strategy, ResultPresentation presentation, CancellationToken token)
    {
        string?[] modules = checkpoint.Modules;
        bool observe = checkpoint.Progress.Observe;
        string? Module(int seat) => modules[(seat + 3) % 4];
        var players = Enumerable.Range(0, 4).Select(seat => new SeatConfig(seat,
            seat == 0 && !observe ? null : Module(seat) ?? EmbeddedModule.BasicId, [], PlayerName(seat))).ToArray();
        var settings = new Settings(checkpoint.Progress.FaultMode, 5000, players)
        {
            rules = checkpoint.Rules, play_speed = runningProgress.Speed, series_length = runningProgress.Length,
            round_result_seconds = runningProgress.RoundDelay, final_result_seconds = runningProgress.FinalDelay
        };
        var rounds = new List<RoundSummary>();
        bool continueOnFault = settings.mode == "match";
        var game = new LiveGame(settings)
        {
            PlayerModuleFactory = config => EmbeddedModule.IsPython(Module(config.seat))
                ? new SessionModule(new PythonModule(Module(config.seat)!, settings.response_timeout_ms, token), checkpoint, foreground.Wait, token, continueOnFault: continueOnFault)
                : new SessionModule(EmbeddedModule.Create(Module(config.seat), strategy), observe || continueOnFault ? checkpoint : null, foreground.Wait, token, continueOnFault: continueOnFault),
            PlayerFaulted = (seat, reason) =>
            {
                MainThread.InvokeOnMainThreadAsync(() =>
                {
                    table.SubstituteSeats.Add(seat);
                    status.Text = $"{PlayerName(seat)} 障害・代行（罰点9,000点）";
                    board.Invalidate();
                }).GetAwaiter().GetResult();
            },
            RoundFinished = (_, round) => rounds.Add(round.Summary())
        };
        string currentRound = "";
        var viewer = new TableViewer(0, (state, kind, hands) =>
        {
            foreground.Wait(token);
            var info = JsonSerializer.SerializeToElement(state.round);
            string wind = info.GetProperty("wind").GetString() switch { "east" => "東", "south" => "南", _ => "西" };
            currentRound = $"{wind}{info.GetProperty("number")}局 {info.GetProperty("honba")}本場";
            if (checkpoint.IsReplaying) return;
            MainThread.InvokeOnMainThreadAsync(() =>
            {
                token.ThrowIfCancellationRequested();
                Render(state, kind, hands);
                PlaySound(AndroidAudioEvents.ForEvent(kind, !observe && state.turn_seat == 0));
            }).GetAwaiter().GetResult();
            WaitDuration(runningProgress.EventDelay(kind), token);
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
                string? reason = data.GetProperty("reason").GetString();
                PlaySound(TableSounds.ForResult(reason), reason is "ron" or "tsumo");
                AddAction("次の局へ", () => next.TrySetResult());
                AddAutoAdvance(true);
            }).GetAwaiter().GetResult();
            WaitForAdvance(next.Task, () => runningProgress.RoundDelay, token);
            checkpoint.RecordRoundAdvance(result);
        }) { Drawn = () => { if (!checkpoint.IsReplaying && foreground.IsSet && runningProgress.Speed != "fast") MainThread.BeginInvokeOnMainThread(() => { if (!token.IsCancellationRequested) PlaySound(SoundEffect.Draw); }); } };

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
        var result = await Task.Run(() => game.Play(checkpoint.Seed, Path.Combine(FileSystem.AppDataDirectory, "Replays"), observe ? null : Ask, viewer));
        return (result, rounds.ToArray(), Path.GetFileName(game.ReplayPath));
    }

    void WaitDuration(int milliseconds, CancellationToken token)
    {
        while (milliseconds > 0)
        {
            foreground.Wait(token);
            int slice = Math.Min(100, milliseconds);
            if (token.WaitHandle.WaitOne(slice)) token.ThrowIfCancellationRequested();
            if (foreground.IsSet) milliseconds -= slice;
        }
        foreground.Wait(token);
    }

    void WaitForAdvance(Task next, Func<int> seconds, CancellationToken token)
    {
        int delay = -1, remaining = 0;
        while (!next.IsCompleted)
        {
            foreground.Wait(token);
            int current = seconds();
            if (current != delay) { delay = current; remaining = delay * 1000; }
            if (delay > 0 && remaining <= 0) break;
            int slice = delay == 0 ? 100 : Math.Min(remaining, 100);
            if (next.Wait(slice, token)) break;
            if (delay > 0 && foreground.IsSet) remaining -= slice;
        }
        foreground.Wait(token);
    }

    void AddAutoAdvance(bool round)
    {
        var button = new Button { Text = "自動送り " + ProgressOptions.DelayLabel(round ? runningProgress.RoundDelay : runningProgress.FinalDelay),
            BackgroundColor = Color.FromArgb("#345A58"), TextColor = Colors.White, FontSize = 15 };
        button.Clicked += async (_, _) =>
        {
            var changed = round ? runningProgress with { RoundDelay = ProgressOptions.NextDelay(runningProgress.RoundDelay) }
                : runningProgress with { FinalDelay = ProgressOptions.NextDelay(runningProgress.FinalDelay) };
            if (await ChangeProgress(changed)) button.Text = "自動送り " + ProgressOptions.DelayLabel(round ? changed.RoundDelay : changed.FinalDelay);
        };
        secondaryActions.Add(button);
        actionBar.IsVisible = true;
    }

    void Render(State state, string? kind = null, string[][]? hands = null)
    {
        ResetActions();
        HideResults();
        table.State = state;
        table.RevealedHands = hands;
        table.Result = null;
        table.LastEvent = kind;
        string? announcement = ActionName(kind);
        table.Announcement = announcement == null ? null : $"{PlayerName(state.turn_seat)} {announcement}";
        status.Text = (runningProgress.Length > 1 ? $"第{gameNumber}/{runningProgress.Length}対局　" : "") + $"{PlayerName(state.turn_seat)}の手番";
        if (table.Announcement != null) status.Text = table.Announcement;
        if (table.SubstituteSeats.Count > 0) status.Text += "　代行席あり（各罰点9,000点）";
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
        if (reply?.TrySetResult(choice) == true) PlaySound(AndroidAudioEvents.ConfirmedChoice(choice));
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

    string PlayerName(int seat) => seat == 0 && !runningProgress.Observe ? matchHumanName : matchNames[(seat + 3) % 4];

    void UpdateSoundButton() => sound.Text = audioOptions.Enabled ? "効果音 ON" : "効果音 OFF";

    void SaveAudio(AudioOptions options)
    {
        if (options != audioOptions) audio.Stop();
        audioOptions = options;
        Preferences.Default.Set("sound", options.Enabled);
        Preferences.Default.Set("sound-volume", options.Volume);
        Preferences.Default.Set("sound-voice", options.Voice);
        UpdateSoundButton();
    }

    async Task OpenSoundSettings()
    {
        if (soundSettingsOpen || exportingResults) return;
        soundSettingsOpen = true;
        foreground.Reset();
        audio.Stop();
        void Closed()
        {
            soundSettingsOpen = false;
            if (windowForeground && !exportingResults) foreground.Set();
        }
        try { await Navigation.PushModalAsync(new SoundSettingsPage(audioOptions, audio, SaveAudio, Closed)); }
        catch { Closed(); throw; }
    }

    static async Task<string?> AutoExportReplay(string? filename)
    {
        if (filename == null || Path.GetFileName(filename) != filename || MainActivity.ExportFolder == null || Platform.CurrentActivity is not MainActivity activity) return null;
        try
        {
            await activity.CopyToConfiguredFolderAsync(Path.Combine(FileSystem.AppDataDirectory, "Replays", filename), "application/x-ndjson");
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    async Task ExportSeriesCsv(Series series, MatchResult result, int seed, string? replayName)
    {
        if (exportingResults || Platform.CurrentActivity is not MainActivity activity) return;
        exportingResults = true;
        foreground.Reset();
        audio.Stop();
        string path = Path.Combine(FileSystem.CacheDirectory, $"成績-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}.csv");
        try
        {
            string mode = runningProgress.FaultMode == "match" ? "本番" : "テスト";
            File.WriteAllLines(path, SeriesCsv.Lines(mode, series, result, PlayerName, seed, replayName ?? ""), new System.Text.UTF8Encoding(true));
            if (await activity.ExportFileAsync(path, "text/csv"))
                await DisplayAlertAsync("成績CSV", "成績CSVを出力しました。", "閉じる");
        }
        catch (Exception ex) { await DisplayAlertAsync("成績CSV", ex.Message, "閉じる"); }
        finally
        {
            File.Delete(path);
            exportingResults = false;
            if (windowForeground && !soundSettingsOpen) foreground.Set();
        }
    }

    void PlaySound(SoundEffect? effect, bool announce = true)
    {
        if (foreground.IsSet) audio.Play(effect, audioOptions, runningProgress.Speed, announce);
    }
}
