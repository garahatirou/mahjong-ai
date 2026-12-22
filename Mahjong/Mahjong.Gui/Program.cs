using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Mahjong.Gui;

static class Program
{
    internal const string DefaultConfig = "Config/settings.json";
    [STAThread]
    static int Main(string[] args)
    {
#if FRAMEWORK_PROBE
        if (args is ["--probe"]) return WpfProbe.Run();
#endif
#if NETFRAMEWORK
        bool portable = true;
#else
        // The portable package shares one runtime, but still starts a separate process for each AI.
        if (args is ["--basic-ai" or "--host", ..])
        {
            var entry = args[0] == "--basic-ai" ? System.Reflection.Assembly.Load("Mahjong.BasicAI") : typeof(LiveGame).Assembly;
            try
            {
                entry.EntryPoint!.Invoke(null, [args.Skip(1).ToArray()]);
                return Environment.ExitCode;
            }
            catch (System.Reflection.TargetInvocationException e)
            {
                Console.Error.WriteLine(e.InnerException?.Message ?? e.Message);
                return 1;
            }
        }
        bool portable = AppContext.TryGetSwitch("Mahjong.Portable", out bool value) && value;
#endif
        if (portable && (args.Length == 0 || args is ["--prepare"]))
        {
            try
            {
                PortableSetup.Prepare();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                string message = "書き込み可能なフォルダーに展開してください。\n" + e.Message;
                if (args.Length == 0) MessageBox.Show(message, "四人麻雀");
                else Console.Error.WriteLine(message);
                return 1;
            }
        }
        else if (!File.Exists(DefaultConfig))
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, DefaultConfig))) dir = dir.Parent;
            if (dir != null) Directory.SetCurrentDirectory(dir.FullName);
        }
        var app = new Application();
        string config = args.ElementAtOrDefault(0) ?? DefaultConfig;
        try
        {
            int? seed = args.Length > 1 ? int.Parse(args[1]) : null;
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            const string saved = "Config/gui.json";
            const string soundPath = "Config/sound.json";
            var sound = SoundOptions.Load(soundPath);
            void Remember(SoundOptions current)
            {
                if (sound == current) return;
                sound = current;
                try { sound.Save(soundPath); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    MessageBox.Show("効果音の設定を保存できませんでした。\n" + e.Message, "効果音");
                }
            }
            bool showSetup = args.Length == 0;
            if (portable && args is ["--prepare"])
            {
                // Verify the packaged WPF resources and settings without opening a visible window.
                var check = new SeatSetup(DefaultConfig, saved, File.Exists("Config/organizer.flag"));
                check.Measure(new Size(960, 780));
                if (PortableSetup.SingleFile)
                {
                    if (AppDomain.CurrentDomain.GetData("Mahjong.Help") is not Func<string> help ||
                        !help().Contains("System.Text.Json")) throw new InvalidDataException("使用許諾がありません。");
                    foreach (SoundEffect effect in Enum.GetValues(typeof(SoundEffect)))
                        if (TableSounds.Wave(effect, 100).Length <= 44) throw new InvalidDataException(effect.ToString());
                }
                check.Close();
                app.Shutdown();
                return 0;
            }
            bool organizer = showSetup && File.Exists("Config/organizer.flag");
            if (showSetup && File.Exists(saved)) config = saved;
            while (true)
            {
                if (showSetup)
                {
                    var setup = new SeatSetup(config, saved, organizer);
                    setup.sound.Options = sound;
                    var start = setup.ShowDialog();
                    Remember(setup.sound.Options);
                    if (start != true) break;
                    config = saved;
                }
                var window = new GameWindow(config, seed, organizer: organizer);
                window.Sound.Options = sound;
                window.ShowDialog();
                Remember(window.Sound.Options);
                if (!window.ReturnToSetup) break;
                showSetup = true;
                seed = null;
            }
            app.Shutdown();
            return 0;
        }
        catch (Exception ex)
        {
            if (portable && args is ["--prepare"]) Console.Error.WriteLine(ex);
            else MessageBox.Show(ex.Message, "四人麻雀", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}

sealed class GameWindow : Window
{
    readonly TableSurface table = new();
    internal TableSurface Table => table;
    internal SoundBar Sound { get; } = new();
    readonly Settings settings;
    CancellationTokenSource? stop;
    bool closing;
    public bool ReturnToSetup { get; private set; }
    readonly string replayDirectory;
    volatile PlaySpeed speed;

    readonly OrganizerSession? session;

    public GameWindow(string config, int? seed, Func<bool>? confirmInterrupt = null, bool organizer = false)
    {
        settings = Settings.Load(config);
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Mahjong.Gui;component/Mahjong.ico"));
        table.Speed = speed = (PlaySpeed)Enum.Parse(typeof(PlaySpeed), settings.play_speed, true);
        replayDirectory = settings.replay_directory;
        table.Series = new Series(settings.series_length);
        table.RoundResultSeconds = settings.round_result_seconds;
        table.FinalResultSeconds = settings.final_result_seconds;
        Title = "四人麻雀  •  東南戦";
        if (organizer)
        {
            session = new OrganizerSession(settings);
            Title = $"【{session.Mode}】{Title}";
        }
        Background = new SolidColorBrush(Color.FromRgb(10, 30, 34));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = Math.Min(SystemParameters.WorkArea.Width * .94, 1460);
        Height = Math.Min(SystemParameters.WorkArea.Height * .94, Width * table.Height / table.Width + 40);
        MinWidth = 800;
        MinHeight = 520;
        // Scale the controls with the board so they stay on the same line as the speed button.
        Sound.UseCompactLayout();
        Sound.HorizontalAlignment = HorizontalAlignment.Left;
        Sound.VerticalAlignment = VerticalAlignment.Top;
        Sound.Margin = new Thickness(540, 13, 0, 0);
        Content = new Viewbox { Child = new Grid
        {
            Width = table.Width, Height = table.Height, Children = { table, Sound }
        } };
        void SetSpeed(PlaySpeed value)
        {
            speed = value;
            if (value == PlaySpeed.Fast) Sound.CancelPending();
            Sound.fast.Visibility = value == PlaySpeed.Fast ? Visibility.Visible : Visibility.Collapsed;
        }
        SetSpeed(speed);
        table.SpeedChanged = SetSpeed;
        table.Interrupt = () =>
        {
            ReturnToSetup = true;
            Close();
        };
        table.Restart = () => Start(null);
        ContentRendered += Ready;
        void Ready(object? sender, EventArgs e)
        {
            ContentRendered -= Ready;
            table.Focus();
            Start(seed);
        }
        Closing += (_, e) =>
        {
            table.StopAutoAdvance();
            if (stop == null) return;
            e.Cancel = true;
            if (closing) return;
            bool confirmed = confirmInterrupt?.Invoke() ?? (MessageBox.Show(this,
                ReturnToSetup ? "対局を中断して初期設定画面に戻りますか？" : "対局を中断して終了しますか？",
                "対局の中断", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);
            if (!confirmed)
            {
                ReturnToSetup = false;
                table.ScheduleAutoAdvance();
                return;
            }
            closing = true;
            if (stop != null) stop.Cancel();
            else Dispatcher.InvokeAsync(Close);
        };
    }

    async void Start(int? seed)
    {
        if (stop != null || table.Series.Finished) return;
        using var cancel = new CancellationTokenSource();
        stop = cancel;
        var token = cancel.Token;
        LiveGame? game = null;
        try
        {
            var rounds = new List<RoundSummary>();
            game = new LiveGame(settings)
            {
                Faulted = message => Dispatcher.Invoke(() => table.Notify(message)),
                RoundFinished = (_, round) => rounds.Add(round.Summary())
            };
            int seat = game.HumanSeat ?? 0;
            table.CountedMode = game.CountedMode;
            table.Begin(game.HumanSeat == null, game.PlayerNames);
            table.Focus();
            // Only the worker waits. No module timeout runs during a human decision or a result screen.
            Choice? Ask(object message)
            {
                if (message is not Request request) return null;
                var reply = new TaskCompletionSource<Choice>(TaskCreationOptions.RunContinuationsAsynchronously);
                Dispatcher.Invoke(() => table.Prompt(request, choice => reply.TrySetResult(choice)));
                return reply.Task.WaitAsync(token).GetAwaiter().GetResult();
            }
            var viewer = new TableViewer(seat, (state, kind, hands) =>
            {
                token.ThrowIfCancellationRequested();
                Dispatcher.Invoke(() =>
                {
                    table.Update(state, kind, hands);
                    Sound.Play(TableSounds.ForEvent(kind), speed);
                });
                int delay = speed switch
                {
                    PlaySpeed.Standard => kind == "discard" ? 1000 : 1500,
                    PlaySpeed.Medium => kind == "discard" ? 500 : 750,
                    _ => 0
                };
                if (delay > 0) token.WaitHandle.WaitOne(delay);
                token.ThrowIfCancellationRequested();
            }, (result, indicators) =>
            {
                var next = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var data = JsonSerializer.SerializeToElement(result);
                Dispatcher.Invoke(() =>
                {
                    table.Settle(data, indicators, () => next.TrySetResult(true));
                    string? reason = data.GetProperty("reason").GetString();
                    Sound.Play(TableSounds.ForResult(reason), speed, announce: reason is "ron" or "tsumo");
                });
                next.Task.WaitAsync(token).GetAwaiter().GetResult();
            })
            {
                Drawn = () =>
                {
                    if (speed != PlaySpeed.Fast)
                        Dispatcher.Invoke(() => Sound.Play(SoundEffect.Draw, speed));
                }
            };
            int actualSeed = seed ?? MatchSeed.Next();
            string directory = session?.Prepare() ?? replayDirectory;
            var end = await Task.Run(() => game.Play(actualSeed, directory,
                game.HumanSeat == null ? null : Ask, viewer, optionalReplay: session == null));
            table.Finish(end, game.ReplayPath, rounds);
            if (session != null)
            {
                try { session.Export(table.Series, end, table.PlayerName, actualSeed, game.ReplayPath!); }
                catch (Exception ex)
                {
                    table.StopAutoAdvance();
                    MessageBox.Show(this, $"成績CSVの保存に失敗しました。牌譜を確認してください。\n{game.ReplayPath}\n{ex.Message}",
                        "運営記録", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
        catch (OperationCanceledException) when (closing) { }
        catch (Exception ex) { table.Failed(ex.Message, game?.ReplayPath); }
        finally
        {
            stop = null;
            if (closing) Close();
        }
    }
}
