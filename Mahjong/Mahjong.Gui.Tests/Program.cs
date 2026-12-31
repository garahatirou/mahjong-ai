using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mahjong.Gui;

static class GuiTests
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("GUI: " + label);
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--voice"])
        {
            System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.ConsoleTraceListener());
            foreach (var effect in ((SoundEffect[])Enum.GetValues(typeof(SoundEffect))).Where(e => JapaneseCalls.Phrase(e) != null))
            {
                var speech = Task.Run(() => JapaneseCalls.Find(effect)).GetAwaiter().GetResult();
                Check(speech != null && speech.Length > 2205, "Japanese Windows voice: " + effect);
                var wave = TableSounds.Wave(effect, 60, announce: true);
                Check(BitConverter.ToInt32(wave, 4) == wave.Length - 8 &&
                    BitConverter.ToInt32(wave, 40) == speech!.Length * 2 &&
                    wave.Length == 44 + speech.Length * 2, "voice-only WAV");
                for (int i = 0; i < speech!.Length; i++)
                    Check(BitConverter.ToInt16(wave, 44 + 2 * i) == speech[i] * 60 / 100, "unmixed speech");
                File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, effect + ".wav"), wave);
                Console.WriteLine($"{effect}: {speech!.Length} samples");
            }
            return;
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (args is ["--export-suits", var directory])
        {
            try { ExportSuitTiles(directory); }
            finally { app.Shutdown(); }
            return;
        }
        if (args is ["--single-file", var output])
        {
            AppContext.SetSwitch("Mahjong.SingleFile", true);
            try { CheckSingleFile(output); }
            finally { app.Shutdown(); }
            return;
        }
        if (args is ["--stress", _, _] or ["--stress", _, _, "--manual"])
        {
            try { GuiStress.Run(int.Parse(args[1]), int.Parse(args[2]), args.Length == 4); }
            finally { app.Shutdown(); }
            return;
        }
        if (args.Length != 0) throw new ArgumentException("Mahjong.Gui.Tests --stress <matches> <firstSeed> [--manual]");
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"MahjongGui-{Guid.NewGuid():N}"));
        try { Play(folder.FullName); }
        finally { folder.Delete(true); app.Shutdown(); }
    }

    static void ExportSuitTiles(string directory)
    {
        Directory.CreateDirectory(directory);
        var blank = new BitmapImage(new Uri(Path.GetFullPath("mahjong-tiles/tiles/5z.png")));
        blank.Freeze();
        foreach (char suit in "ps")
        foreach (char rank in "0123456789")
        {
            if (rank == '1' && suit == 's') continue; // The bird tile already uses the original PNG.
            string code = $"{rank}{suit}";
            var face = SuitFace.Draw(code, blank);
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen()) drawing.DrawImage(face, new Rect(0, 0, 216, 300));
            var bitmap = new RenderTargetBitmap(216, 300, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(directory, $"{code}.png"));
            encoder.Save(output);
            Console.WriteLine(code);
        }
    }

    static IEnumerable<T> Find<T>(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T item) yield return item;
            foreach (var nested in Find<T>(child)) yield return nested;
        }
    }

    static void CheckSingleFile(string output)
    {
        Check(!File.Exists(output), "new test configuration required");
        var setup = new SeatSetup("Config/settings.json", output, true);
        var seats = Find<System.Windows.Controls.ComboBox>(setup.seats).ToArray();
        Check(seats.Length == 4 && seats.All(box => box.SelectedItem as string == "付属AI"), "default players");
        seats[0].SelectedItem = "StrongAI";
        setup.official.IsChecked = false;
        Check(setup.Save(), "save StrongAI");
        setup.Close();
        var saved = Settings.Load(output);
        Check(saved.players[0].arguments is ["--strong-ai"], "StrongAI arguments");
        var reopened = new SeatSetup(output, output, true);
        Check(Find<System.Windows.Controls.ComboBox>(reopened.seats).First().SelectedItem as string == "StrongAI",
            "restore StrongAI");
        reopened.Close();
        foreach (var player in saved.players)
        {
            var result = ModuleTest.Run(player, saved.rules, saved.response_timeout_ms);
            Check(result.Code == "ok", result.ToString());
        }
        Console.WriteLine("Single-file role selection, reload and four connections passed");
    }

    static void CheckFaces(TableSurface table)
    {
        const int width = 1160, height = 642;
        var visual = new DrawingVisual();
        using (var g = visual.RenderOpen())
        {
            g.DrawRectangle(new SolidColorBrush(Color.FromRgb(12, 67, 60)), null, new Rect(0, 0, width, height));
            for (int i = 0; i < 10; i++)
            for (int suit = 0; suit < 2; suit++)
            {
                string code = $"{(i + 1) % 10}{"ps"[suit]}";
                var face = table.Face(code);
                bool sizeOk = face is BitmapSource pngFace
                    ? pngFace.PixelWidth == 216 && pngFace.PixelHeight == 300
                    : face.Width == 216 && face.Height == 300;
                Check(face.IsFrozen && sizeOk, code);
                g.DrawImage(face, new Rect(22 + 112 * i, 15 + suit * 158, 108, 150));
                g.DrawImage(face, new Rect(44 + 112 * i, 338 + suit * 92, 63, 87.5));
                g.DrawImage(face, new Rect(59 + 112 * i, 529 + suit * 53, 33, 46));
            }
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        // Inspect parts of the rendered face, allowing small variations in antialiasing.
        void ExpectInk(string code, int x, int y, char color)
        {
            int left = 22 + 112 * (code[0] - '1'), top = code[1] == 'p' ? 15 : 173;
            var pixels = new byte[12 * 12 * 4];
            bitmap.CopyPixels(new Int32Rect(left + x - 6, top + y - 6, 12, 12), pixels, 48, 0);
            int n = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                char ink = r > g + 70 ? 'R' : g > r + 45 && g > b + 15 ? 'G' : b > r + 45 ? 'B' : '-';
                if (ink == color) n++;
            }
            Check(n >= 24, $"{code} ({x}, {y}) expected {color}");
        }
        ExpectInk("7s", 54, 30, 'R');
        ExpectInk("7s", 27, 65, 'G');
        ExpectInk("7s", 80, 104, 'G');
        ExpectInk("8s", 42, 40, 'G');
        ExpectInk("8s", 66, 96, 'G');
        ExpectInk("7p", 27, 26, 'B');
        ExpectInk("7p", 81, 42, 'B');
        ExpectInk("7p", 33, 105, 'R');
        ExpectInk("8p", 33, 25, 'G');
        ExpectInk("8p", 74, 112, 'B');
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(AppContext.BaseDirectory, "suits.png"));
        png.Save(file);
    }

    static void Play(string directory)
    {
        CheckSetup(directory);
        CheckInterrupt(directory);
        bool restarted = false;
        var table = new TableSurface { Restart = () => restarted = true, Series = new Series(2) };
        CheckFaces(table);
        var size = new Size(table.Width, table.Height);
        var pictures = new HashSet<string>();
        void Render(string? picture = null)
        {
            table.Measure(size);
            table.Arrange(new Rect(size));
            table.UpdateLayout();
            if (picture == null || !pictures.Add(picture)) return;
            var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(table);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(AppContext.BaseDirectory, picture + ".png"));
            png.Save(file);
        }

        void Click(string key)
        {
            var item = table.ControlsOnScreen.SingleOrDefault(h => h.Key == key) ??
                throw new Exception($"Missing {key}: " + string.Join(",", table.ControlsOnScreen.Select(h => h.Key)));
            var rect = item.Bounds;
            var hit = table.At(new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2));
            Check(hit == item, "covered control " + key);
            hit!.Invoke();
        }

        const int seed = 100;
        var source = new LiveGame("Config/settings.json");
        table.Begin(true);
        int watched = 0, drawsHeard = 0;
        var expected = source.Play(seed, directory, null, new TableViewer(0, (state, kind, hands) =>
        {
            Check(hands?.Length == 4 && state.players.All(p => hands[p.seat].Length == p.concealed_count), "spectator hands");
            Check(state.self.seat == 0, "spectator perspective");
            table.Update(state, kind, hands);
            Render();
            Check(table.ControlsOnScreen.All(h => h.Key is "stop" or "speed"), "spectator action");
            if (watched++ != 0) return;
            CheckHeader(state, kind, hands);
            table.Update(state with { wareme = new(true, 1, 4, "dice", [3,3], big: true) }, kind, hands);
            Render("wareme-board");
            table.Update(state, kind, hands);
            Render();
            PlaySpeed speed = PlaySpeed.Standard;
            table.SpeedChanged = value => speed = value;
            Click("speed");
            Check(speed == PlaySpeed.Medium, "medium speed");
            Render();
            Click("speed");
            Check(speed == PlaySpeed.Fast, "fast speed");
            Render();
            Click("speed");
        }, (_, _) => { }) { Drawn = () => drawsHeard++ });
        Check(watched > 0, "no spectator snapshots");
        var log = ReplayLog.Load(source.ReplayPath!);
        Check(drawsHeard > 0 && drawsHeard == log.Rows.Count(r => r.GetProperty("type").GetString() == "draw"),
            "one draw notification per tile");
        var summaries = new List<RoundSummary>();
        var game = new LiveGame("Config/human.json") { RoundFinished = (_, r) => summaries.Add(r.Summary()) };
        int seat = game.HumanSeat!.Value;
        var moves = new Queue<JsonElement>(log.Rows.Where(r => r.GetProperty("type").GetString() == "decision" &&
            r.GetProperty("seat").GetInt32() == seat));
        int count = 0, rounds = 0, declarations = 0;
        table.Begin(false);
        Choice? Choose(object message)
        {
            if (message is not Request r) return null;
            Check(r.state.self.seat == seat, "wrong seat");
            var row = moves.Dequeue();
            Check(r.request_id == row.GetProperty("requestId").GetInt32(), "different request");
            var action = r.legal_actions.Single(a => a.id == row.GetProperty("choice").GetProperty("id").GetInt32());
            Choice? reply = null;
            table.Prompt(r, a => reply = a);
            Render(count++ == 0 ? "opening" : null);
            if (r.state.players.All(p => p.river.Count >= 10) && r.phase == "draw") Render("table");
            if (r.phase == "reaction") Render("reaction");
            if (r.phase == "after_call") Render("after-call");
            if (action.action == "riichi")
            {
                Click($"tile-{action.tile_id}");
                Render();
                Click("riichi");
                Render("riichi");
                Check(reply == null, "premature riichi");
                Click("confirm");
                declarations++;
            }
            else if (action.action == "discard")
            {
                Click($"tile-{action.tile_id}");
                Check(reply == null, "selected without confirmation");
                Render("selected");
                Click(count % 2 == 1 ? "confirm" : $"tile-{action.tile_id}");
            }
            else Click(action.action == "pass" ? "pass" : $"choice-{action.id}");
            Check(reply == action, "returned different action");
            return reply;
        }

        var viewer = new TableViewer(seat, (s, kind, hands) =>
        {
            Check(hands == null, "human viewer privacy");
            Check(s.self.seat == seat && s.self.drawn_tile == null, "private snapshot");
            table.Update(s, kind);
            Render();
        }, (data, indicators) =>
        {
            bool next = false;
            table.Settle(JsonSerializer.SerializeToElement(data), indicators, () => next = true);
            Check(indicators.Length is >= 1 and <= 5, "visible dora count");
            Check(table.ResultUra.Length == 0 || table.ResultUra.Length == indicators.Length, "matching ura count");
            Render("result");
            if (table.ResultUra.Length > 0) Render("result-riichi");
            PlaySpeed? speed = null;
            table.SpeedChanged = value => speed = value;
            Click("speed");
            Check(speed == PlaySpeed.Medium && !next, "round result speed");
            Render();
            Click("speed");
            Render();
            Click("speed");
            Render();
            if (rounds == 0)
            {
                Click("auto");
                Check(table.FinalResultSeconds == 0, "round setting leaves final manual");
                WaitForAdvance(() => next);
            }
            else
            {
                if (rounds == 1)
                    for (int i = 0; i < 3; i++) { Click("auto"); Render(); }
                Click("next");
            }
            Check(next, "round progression");
            rounds++;
        });
        var actual = game.Play(seed, directory, Choose, viewer);
        var sample = log.Rows.First(row => row.GetProperty("type").GetString() == "round_end" &&
            row.GetProperty("reason").GetString() == "ron");
        var triple = System.Text.Json.Nodes.JsonNode.Parse(sample.GetRawText())!;
        var wins = triple["details"]!.AsArray();
        for (int i = 1; i <= 2; i++)
        {
            var extra = wins[0]!.DeepClone();
            extra["winner"] = (wins[0]!["winner"]!.GetValue<int>() + i) % 4;
            wins.Add(extra);
        }
        wins[0]!["ura_indicators"] = new System.Text.Json.Nodes.JsonArray();
        string[] hidden = ["5s", "2m", "1z", "7p", "8s"];
        wins[1]!["ura_indicators"] = JsonSerializer.SerializeToNode(hidden);
        wins[2]!["ura_indicators"] = new System.Text.Json.Nodes.JsonArray();
        table.Settle(JsonSerializer.SerializeToElement(triple), ["3m", "7p", "4z", "8s", "5p"], () => { });
        Check(table.ResultUra.SequenceEqual(hidden), "ura shared when only second winner declared riichi");
        Render("triple");
        Click("next");
        // Dealer discards 8p into 2233445566778p. 1p indicates two dora.
        foreach (var mode in new[] { CountedYakuman.Single, CountedYakuman.Off })
        {
            var wall = Tiles.Wall(new Random(57), true);
            var reserved = new Dictionary<int, string> { [52] = "8p", [130] = "1p" };
            for (int i = 0; i < 13; i++) reserved[4 * i + 1] = "2233445566778"[i] + "p";
            var tiles = wall.ToList();
            foreach (var code in reserved.Values) Check(tiles.Remove(code), "scoring fixture tile");
            int pos = 0;
            for (int i = 0; i < wall.Length; i++) wall[i] = reserved.TryGetValue(i, out var tile) ? tile : tiles[pos++];
            JsonElement end = default;
            string[] shown = [];
            var io = new TableIO((_, msg) => msg is Request request
                ? request.legal_actions.First(c => c.action is "ron" or "pass" || c.action == "discard" && c.tsumogiri)
                : null, _ => { }, _ => false)
            {
                Viewer = new TableViewer(0, (_, _, _) => { }, (data, indicators) => { end = JsonSerializer.SerializeToElement(data); shown = indicators; })
            };
            int[] balances = [25000,25000,25000,25000];
            var fixture = new Round(0, 1, 0, balances, wall, io, new RuleOptions { counted_yakuman = mode });
            fixture.Play();
            var detail = end.GetProperty("details")[0];
            int total = mode == CountedYakuman.Off ? 24000 : 32000;
            Check(ScoreText.Value(detail, mode) == (mode == CountedYakuman.Off ? "三倍満（13翻）" : "数え役満（13翻）") &&
                ScoreText.Yaku(detail).Contains("ドラ2翻") && balances.Sum() == 100000 &&
                balances[1] == 25300 + total && fixture.Summary().Wins.Single().Points == total, "counted settlement and labels");
            table.CountedMode = mode;
            table.Settle(end, shown, () => { });
            Check(table.ResultIndicators.SequenceEqual(new[] { "1p" }) && table.ResultUra.Length == 0, "non-riichi clears ura");
            Render(mode == CountedYakuman.Off ? "sanbaiman" : "counted");
            Click("next");
            if (mode == CountedYakuman.Off)
            {
                var localRules = new LocalRules(Renhou.Yakuman, true, daisharin: true, value: WheelValue.Double);
                var combined = new Round(0, 0, 0, [25000,25000,25000,25000], wall, io,
                    new RuleOptions { local = localRules });
                combined.Play();
                var win = combined.Summary().Wins.Single();
                Check(win.Points == 96000 && win.Yaku.Contains("大車輪") && win.Yaku.Contains("人和"),
                    "local yakuman combination and best hand");
                table.Settle(end, shown, () => { });
                Render("local-yakuman");
                Click("next");
                var info = new WaremeInfo(true, 1, 4, "dice", [3,3], big: true);
                var marked = new Round(0, 2, 1, [24000,25000,25000,25000], wall, io,
                    new RuleOptions { wareme = new(WaremeMode.Big) }, info);
                marked.Play();
                var markedStats = new Series(1);
                markedStats.Complete(actual, [marked.Summary()]);
                Check(markedStats.Seats[1] is { WaremeRounds: 1, WaremeDelta: 72000, HighestReceived: 96000 }
                    && markedStats.Seats[1].Best!.Hand.Points == 24000, "wareme series totals");
                table.Settle(end, shown, () => { });
                Render("wareme-result");
                Click("next");
            }
        }
        var statsTest = new Series(1);
        statsTest.Complete(actual with { bust = new([0], [0,1,1,1], [-10,3.4m,3.3m,3.3m]) },
            [new(0,0,null,new int[4],[],true)]);
        Check(statsTest.Aborts == 1 && statsTest.Seats[0].Busts == 1 && statsTest.Seats[1].Knockouts == 1 &&
            statsTest.Seats[2].Awards == 3.3m, "aggregate busts and aborts");
        table.Finish(actual, game.ReplayPath, summaries);
        Render("final");
        PlaySpeed finalSpeed = PlaySpeed.Standard;
        table.SpeedChanged = value => finalSpeed = value;
        Click("speed");
        Check(finalSpeed == PlaySpeed.Medium, "final standings speed");
        Render();
        Check(declarations > 0 && moves.Count == 0 && expected.results.SequenceEqual(actual.results), "riichi and final result");
        Check(File.ReadLines(source.ReplayPath!).Skip(1).SequenceEqual(File.ReadLines(game.ReplayPath!).Skip(1)),
            "game differs from four AI baseline");
        ReplayLog.Load(game.ReplayPath!);
        Click("auto");
        Check(table.RoundResultSeconds == 0, "final setting leaves round manual");
        WaitForAdvance(() => restarted);
        Check(restarted, "restart button");
        summaries.Clear();
        var second = new LiveGame("Config/settings.json") { RoundFinished = (_, r) => summaries.Add(r.Summary()) };
        var missing = Path.Combine(directory, "missing");
        var secondEnd = second.Play(seed, missing, null, optionalReplay: true);
        Check(second.ReplayPath == null && !Directory.Exists(missing), "optional invalid replay directory");
        table.Begin(true);
        table.Finish(secondEnd, null, summaries);
        Render("series-end");
        Check(table.Series.Finished && table.ControlsOnScreen.All(h => h.Key != "restart" && h.Key != "auto"), "series limit");
        foreach (var standing in actual.results)
        {
            var stats = table.Series.Seats[standing.seat];
            Check(stats.Points == standing.points * 2 && stats.Placements[standing.rank - 1] == 2, "series ranking");
            Check(stats.Wins == summaries.Sum(r => r.Wins.Count(w => w.Seat == standing.seat)) * 2, "series wins");
            Check(stats.DealIns == summaries.Count(r => r.Discarder == standing.seat) * 2, "series deal-ins");
            Check(stats.Calls == summaries.Sum(r => r.Calls[standing.seat]) * 2, "series calls");
            if (stats.Best != null) Check(stats.Best.MatchNumber == 1, "keep first tied hand");
            Click($"stats-{standing.seat}");
            Render();
        }
        var abort = new LiveGame("Config/human.json");
        try
        {
            abort.Play(seed, directory, data => data is Request ? throw new OperationCanceledException(new CancellationToken(true)) : null);
            throw new Exception("Cancellation did not stop play");
        }
        catch (OperationCanceledException)
        {
            var aborted = ReplayLog.Load(abort.ReplayPath!);
            Check(aborted.Rows[^1].GetProperty("status").GetString() == "aborted" &&
                aborted.Rows.All(r => r.GetProperty("type").GetString() != "fault"), "cancellation replay");
        }
        Console.WriteLine($"GUI passed: {count} choices, {rounds} rounds, replay identical after header.");
        Console.WriteLine("Screens: " + string.Join(", ", pictures));
    }

    static void CheckHeader(State state, string kind, string[][]? hands)
    {
        var window = new GameWindow("Config/settings.json", 100);
        var table = window.Table;
        var sound = window.Sound;
        var view = (System.Windows.Controls.Viewbox)window.Content;
        var board = (FrameworkElement)view.Child;
        table.Begin(true);
        table.Update(state, kind, hands);
        foreach (var speed in new[] { PlaySpeed.Standard, PlaySpeed.Fast })
        {
            table.Speed = speed;
            table.SpeedChanged(speed);
            if (speed == PlaySpeed.Fast)
            {
                sound.enabled.IsChecked = false;
                sound.voice.IsChecked = false;
                sound.volume.Value = 100;
                table.Notify("テスト用の通知");
            }
            foreach (int width in new[] { 800, 1360 })
            {
                var size = new Size(width, width * table.Height / table.Width);
                view.Measure(size);
                view.Arrange(new Rect(size));
                view.UpdateLayout();
                var origin = sound.TranslatePoint(new Point(), board);
                Check(origin.X >= 520 && origin.X + sound.ActualWidth < 959 &&
                    origin.Y >= 0 && origin.Y + sound.ActualHeight <= 65, "sound controls fit header");
                Check(table.ActualHeight == board.ActualHeight && sound.volume.ActualWidth == 110, "no bottom bar");
                if (width != 1360) continue;
                var bitmap = new RenderTargetBitmap(width, (int)table.Height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(view);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(AppContext.BaseDirectory, $"header-{speed}.png"));
                png.Save(file);
            }
        }
        Check(sound.Options == new SoundOptions(false, 100, false), "compact sound settings");
        window.Close();
    }

    static void CheckInterrupt(string directory)
    {
        string config = Path.Combine(directory, "interrupt.json");
        File.WriteAllText(config, JsonSerializer.Serialize(Settings.Load("Config/human.json") with { replay_directory = "" }));
        int confirmations = 0;
        var window = new GameWindow(config, 100, () => ++confirmations == 2)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000,
            ShowInTaskbar = false, ShowActivated = false
        };
        var table = window.Table;
        window.ContentRendered += (_, _) =>
        {
            table.Interrupt();
            Check(!window.ReturnToSetup && window.IsVisible, "declined interruption");
            table.Interrupt();
        };
        window.ShowDialog();
        Check(window.ReturnToSetup && confirmations == 2 && table.Series.Completed == 0, "interrupt returns to setup");
        var fresh = new GameWindow(config, 101);
        var newTable = fresh.Table;
        Check(newTable.Series.Completed == 0 && newTable.Series.Length == 1, "new series after interruption");
        fresh.Close();
    }

    static void WaitForAdvance(Func<bool> advanced)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var elapsed = Stopwatch.StartNew();
        var poll = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        poll.Tick += (_, _) => { if (advanced() || elapsed.Elapsed.TotalSeconds > 4) frame.Continue = false; };
        poll.Start();
        try { System.Windows.Threading.Dispatcher.PushFrame(frame); }
        finally { poll.Stop(); }
        Check(advanced() && elapsed.ElapsedMilliseconds >= 900, "one second automatic progression");
    }

    static void CheckSetup(string directory)
    {
        string file = Path.Combine(directory, "gui.json");
        var opsFile = file + ".ops";
        string soundPath = file + ".audio";
        var audio = SoundOptions.Load(soundPath);
        Check(audio == new SoundOptions(true, 60) && audio.Audible(PlaySpeed.Standard) &&
            audio.Audible(PlaySpeed.Medium) && !audio.Audible(PlaySpeed.Fast), "sound defaults");
        Check(!new SoundOptions(false, 80).Audible(PlaySpeed.Standard) &&
            !new SoundOptions(true, 0).Audible(PlaySpeed.Medium), "mute");
        foreach (var effect in ((SoundEffect[])Enum.GetValues(typeof(SoundEffect))))
        {
            var full = TableSounds.Wave(effect, 100);
            var half = TableSounds.Wave(effect, 50);
            Check(full.Length > 44 && full.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                full.AsSpan(36, 4).SequenceEqual("data"u8) && full.Skip(44).Any(x => x != 0) &&
                TableSounds.Wave(effect, 0).Skip(44).All(x => x == 0), effect + " WAV");
            for (int i = 44; i < full.Length; i += 2)
                Check(BitConverter.ToInt16(half, i) == BitConverter.ToInt16(full, i) / 2, "PCM volume");
        }
        Check(TableSounds.ForEvent("kan_declared") == null && TableSounds.ForEvent("round_start") == null &&
            TableSounds.ForEvent("chi") == SoundEffect.Chi && TableSounds.ForEvent("pon") == SoundEffect.Pon &&
            TableSounds.ForEvent("riichi") == SoundEffect.Riichi &&
            new[] { "ankan", "kakan", "daiminkan" }.All(k => TableSounds.ForEvent(k) == SoundEffect.Kan),
            "confirmed calls only");
        Check(TableSounds.ForResult("tsumo") == SoundEffect.Tsumo && TableSounds.ForResult("ron") == SoundEffect.Ron &&
            TableSounds.ForResult("nagashi_mangan") == SoundEffect.Tsumo &&
            TableSounds.ForResult("triple_ron") == SoundEffect.DrawEnd &&
            TableSounds.ForResult("exhaustive") == SoundEffect.DrawEnd, "result sounds");
        var ops = new SeatSetup(Mahjong.Gui.Program.DefaultConfig, opsFile, true);
        var played = new List<SoundEffect>();
        var spoken = new List<string>();
        ops.sound.Output = (effect, _, announce) =>
        {
            played.Add(effect);
            if (announce) spoken.Add(JapaneseCalls.Phrase(effect)!);
        };
        ops.sound.Play(SoundEffect.Draw, PlaySpeed.Standard);
        ops.sound.Play(TableSounds.ForEvent("discard"), PlaySpeed.Medium);
        ops.sound.Play(SoundEffect.Chi, PlaySpeed.Fast);
        Check(ops.sound.Playback.Wait(2000) && played.SequenceEqual([SoundEffect.Draw, SoundEffect.Discard]), "ordered audio");
        played.Clear();
        for (int i = 0; i < ops.sound.selection.Items.Count; i++)
        {
            ops.sound.selection.SelectedIndex = i;
            Press(ops.sound.preview);
            Check(ops.sound.Playback.Wait(2000), "preview playback");
        }
        Check(played.SequenceEqual(((SoundEffect[])Enum.GetValues(typeof(SoundEffect)))), "all previews");
        Check(spoken.SequenceEqual(["チー", "ポン", "カン", "リーチ", "ロン", "ツモ"]), "calls");
        ops.sound.Play(TableSounds.ForResult("nagashi_mangan"), PlaySpeed.Standard, announce: false);
        Check(ops.sound.Playback.Wait(2000) && spoken.Count == 6, "silent nagashi announcement");
        ops.sound.voice.IsChecked = false;
        ops.sound.Play(SoundEffect.Pon, PlaySpeed.Standard);
        Check(ops.sound.Playback.Wait(2000) && spoken.Count == 6 && played.Last() == SoundEffect.Pon, "voice off");
        File.WriteAllText(soundPath, """{"Enabled":false,"Volume":30}""");
        Check(SoundOptions.Load(soundPath) == new SoundOptions(false, 30, true), "legacy settings");
        ops.sound.selection.SelectedIndex = 0;
        ops.sound.enabled.IsChecked = false;
        ops.sound.volume.Value = 37;
        ops.sound.Options.Save(soundPath);
        var bar = new SoundBar { Options = SoundOptions.Load(soundPath) };
        Check(bar.Options == new SoundOptions(false, 37, false), "remember mute and volume");
        ops.sound.Options = audio;
        RenderTab(ops, 1, "sound-settings", true);
        ops.replayDirectory.Text = "";
        Check(!ops.Save(), "organizer requires records");
        ops.replayDirectory.Text = Path.GetDirectoryName(opsFile)!;
        Check(ops.official.IsChecked == true && Equals(ops.startButton.Content, "本番開始"), "default official");
        RenderTab(ops, 0, "organizer-players");
        RenderTab(ops, 1, "organizer-game");
        Check(ops.Save() && Settings.Load(opsFile).mode == "match", "official mode");
        var practice = new SeatSetup(opsFile, opsFile, true);
        practice.official.IsChecked = false;
        Check(Equals(practice.startButton.Content, "リハーサル開始") && practice.Save() &&
            Settings.Load(opsFile).mode == "test", "manual rehearsal");
        var nextSetup = new SeatSetup(opsFile, opsFile, true);
        Check(nextSetup.official.IsChecked == true && nextSetup.Save() &&
            Settings.Load(opsFile).mode == "match", "reset to official after rehearsal");
        Check(OrganizerSession.CsvText(" =2,\"x\"") == "\"' =2,\"\"x\"\"\"", "safe CSV");
        var setup = new SeatSetup(Mahjong.Gui.Program.DefaultConfig, file);
        static void RenderTab(SeatSetup window, int tab, string name, bool tall = false)
        {
            window.tabs.SelectedIndex = tab;
            var panel = (FrameworkElement)window.Content;
            var size = new Size(944, tall ? 1030 : 736);
            panel.Measure(size);
            panel.Arrange(new Rect(size));
            panel.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(panel);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(AppContext.BaseDirectory, name + ".png"));
            png.Save(output);
        }

        static void Press(System.Windows.Controls.Button button) =>
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));

        void Probe(System.Windows.Controls.Button button, bool cancel = false)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var watch = Stopwatch.StartNew();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            timer.Tick += (_, _) =>
            {
                if (setup.testClose.Content.ToString() == "閉じる" || watch.Elapsed.TotalSeconds > 15)
                    frame.Continue = false;
            };
            setup.Dispatcher.InvokeAsync(() =>
            {
                Press(button);
                if (cancel) Press(setup.testClose);
            });
            timer.Start();
            try { System.Windows.Threading.Dispatcher.PushFrame(frame); }
            finally { timer.Stop(); }
            Check(setup.testPanel.Visibility == Visibility.Visible && setup.testClose.Content.ToString() == "閉じる"
                && !setup.main.IsEnabled && !File.Exists(file), "probe finishes without saving or starting");
        }

        RenderTab(setup, 0, "setup-seats");
        var tests = Find<System.Windows.Controls.Button>(setup.seats).Where(b => Equals(b.Content, "接続テスト")).ToArray();
        Check(tests.Length == 4, "one test per seat");
        Probe(tests[3]);
        Check(setup.testRows.Children.Count == 2 &&
            Find<System.Windows.Controls.TextBlock>(setup.testRows).Last().Text.Contains("正常応答"), "single seat connection");
        Press(setup.testClose);
        Check(setup.main.IsEnabled, "resume setup");
        Probe(tests[2], true);
        Check(Find<System.Windows.Controls.TextBlock>(setup.testRows).Last().Text.Contains("中止"), "cancel probe");
        Press(setup.testClose);
        var rules = Find<System.Windows.Controls.CheckBox>(setup.rules).ToArray();
        Check(rules.Select(c => c.IsChecked).SequenceEqual(new bool?[] { true, true, true, false, true }), "M league defaults");
        Check(setup.reset.Content.ToString() == "Mリーグ仕様に設定", "M league preset button");
        RenderTab(setup, 2, "setup-league");
        foreach (var box in rules) box.IsChecked = !box.IsChecked;
        var categories = Find<System.Windows.Controls.RadioButton>(setup.categories).ToArray();
        var ron = Find<System.Windows.Controls.ComboBox>(setup.ronPage).ToArray();
        var bust = Find<System.Windows.Controls.ComboBox>(setup.bustPage).ToArray();
        var draws = Find<System.Windows.Controls.ComboBox>(setup.drawPage).ToArray();
        Check(!ron[1].IsEnabled && !bust[3].IsEnabled && !draws[^1].IsEnabled, "inactive options");
        categories[1].IsChecked = true;
        ron[0].SelectedIndex = 1;
        ron[1].SelectedIndex = 1;
        Check(ron[1].IsEnabled && draws[^1].IsEnabled, "triple abort link");
        RenderTab(setup, 2, "setup-ron");
        categories[2].IsChecked = true;
        bust[0].SelectedIndex = 2;
        bust[3].SelectedIndex = 3;
        Check(bust[1].SelectedIndex == 1 && bust[5].IsEnabled && setup.customAward.IsEnabled, "bust dependencies");
        setup.customAward.Text = "0.01";
        Check(!setup.Save() && !File.Exists(file), "invalid award");
        setup.customAward.Text = "8.5";
        RenderTab(setup, 2, "setup-bust");
        categories[3].IsChecked = true;
        draws[0].SelectedIndex = 2;
        draws[^1].SelectedIndex = 2;
        RenderTab(setup, 2, "setup-draws");
        categories[4].IsChecked = true;
        var scoring = Find<System.Windows.Controls.ComboBox>(setup.scoringPage).ToArray();
        Check(scoring.Length == 2 && scoring.All(c => c.SelectedIndex == 0) && scoring[0].Items.Count == 4, "scoring defaults");
        scoring[0].SelectedIndex = 3;
        scoring[1].SelectedIndex = 1;
        RenderTab(setup, 2, "setup-scoring");
        categories[5].IsChecked = true;
        var local = Find<System.Windows.Controls.ComboBox>(setup.localPage).ToArray();
        var suits = Find<System.Windows.Controls.CheckBox>(setup.localPage).ToArray();
        Check(local.Length == 5 && local.Skip(1).All(c => !c.IsEnabled) && suits.Length == 3 &&
            suits.All(c => c.IsChecked == false), "local defaults");
        local[0].SelectedIndex = 4;
        local[1].SelectedIndex = 1;
        suits[0].IsChecked = suits[2].IsChecked = true;
        local[2].SelectedIndex = 1;
        local[3].SelectedIndex = 0;
        Check(local[1].IsEnabled && local[2].IsEnabled && !local[4].IsEnabled, "local dependencies");
        local[3].SelectedIndex = 2;
        Check(local[4].IsEnabled, "wheel stack enabled");
        RenderTab(setup, 2, "setup-local");
        categories[6].IsChecked = true;
        var special = Find<System.Windows.Controls.ComboBox>(setup.specialPage).ToArray();
        var apply = Find<System.Windows.Controls.CheckBox>(setup.specialPage).ToArray();
        Check(special.Length == 4 && special.Skip(1).All(c => !c.IsEnabled) && apply.All(c => !c.IsEnabled), "wareme off");
        special[0].SelectedIndex = 2;
        Check(!special[2].IsEnabled && apply.All(c => c.IsEnabled), "dice and independent options");
        special[1].SelectedIndex = 2;
        special[2].SelectedIndex = 1;
        special[3].SelectedIndex = 1;
        apply[0].IsChecked = apply[2].IsChecked = true;
        rules[3].IsChecked = false;
        Check(!apply[1].IsEnabled && special[2].IsEnabled, "nagashi dependency");
        rules[3].IsChecked = true;
        categories[0].IsChecked = true;
        var seats = Find<System.Windows.Controls.ComboBox>(setup.seats).ToArray();
        var round = Find<System.Windows.Controls.RadioButton>(setup.roundDelay).ToArray();
        var final = Find<System.Windows.Controls.RadioButton>(setup.finalDelay).ToArray();
        Check(round[0].IsChecked == true && final[0].IsChecked == true, "manual defaults");
        round[2].IsChecked = true;
        final[3].IsChecked = true;
        Find<System.Windows.Controls.RadioButton>(setup.speed).Last().IsChecked = true;
        RenderTab(setup, 1, "setup-game");
        RenderTab(setup, 2, "setup-rules");
        Press(setup.reset);
        RenderTab(setup, 2, "setup-reset");
        Press(setup.cancelReset);
        Check(rules[4].IsChecked == false, "cancel reset keeps changes");
        Check(seats.Length == 4 && seats.All(s => s.SelectedIndex == 1), "four bundled AI by default");
        seats[0].SelectedIndex = 0;
        seats[1].SelectedIndex = 0;
        Check(!setup.Save() && !File.Exists(file), "reject two humans");
        seats[0].SelectedIndex = 2;
        Check(setup.seriesLength.Text == "1" && setup.replayDirectory.Text == "Replays", "series and replay defaults");
        setup.seriesLength.Text = "0";
        Check(!setup.Save(), "positive series length");
        setup.seriesLength.Text = "3";
        setup.replayDirectory.Text = "";
        var fields = Find<System.Windows.Controls.TextBox>(setup.seats).ToArray();
        fields[0].Text = "青龍";
        fields[4].Text = "田中";
        Check(!tests[1].IsEnabled, "no test for human");
        fields[1].Text = Path.Combine(directory, "missing.exe");
        Probe(setup.testAll);
        var statuses = Find<System.Windows.Controls.TextBlock>(setup.testRows).Select(t => t.Text).ToArray();
        Check(statuses.Length == 8 && statuses[1].Contains("起動失敗") && statuses[3].Contains("対象外")
            && statuses[5].Contains("正常応答") && statuses[7].Contains("正常応答"), "independent test outcomes");
        RenderTab(setup, 0, "setup-connections");
        Press(setup.testClose);
        fields[1].Text = @"C:\My AI\player.exe";
        fields[2].Text = "--config\r\nmy config.json";
        fields[8].Text = "白虎";
        categories[6].IsChecked = true;
        Check(setup.error.Text == "", "corrected series length clears error");
        RenderTab(setup, 2, "setup-wareme");
        Check(((System.Windows.Controls.ComboBoxItem)special[2].SelectedItem).Content.ToString()!.Contains("田中"), "live fixed seat name");
        Check(setup.Save(), "save custom seats");
        var saved = Settings.Load(file);
        Check(saved.rules.wareme == new WaremeRules(WaremeMode.Big, WaremeMethod.Fixed, 1, true, true, false, true),
            "wareme save");
        Check(saved.rules.local == new LocalRules(Renhou.Yakuman, true, true, false, true, WheelRange.Consecutive,
            WheelValue.Double), "save local rules");
        Check(saved.rules.counted_yakuman == CountedYakuman.PerThirteen && saved.rules.double_wind_pair_fu == 4,
            "save scoring options");
        Check(saved.rules.ron == new RonRules(RonMode.Double, Split.Equal, triple_honba: HonbaChange.Clear) &&
            saved.rules.bust == new BustRules(BustLimit.NonPositive, Minimum.Thousand, award: 8.5m) &&
            saved.rules.draws.nine == NineMode.Forced, "phase one save");
        Check(saved.series_length == 3 && saved.replay_directory == "", "saved series and disabled replay");
        Check(saved.players[0].name == "青龍" && saved.players[1].name == "田中" && saved.players[2].name == "白虎", "saved player names");
        var namedTable = new TableSurface();
        namedTable.Begin(true, new LiveGame(file).PlayerNames);
        Check(namedTable.PlayerName(0) == "青龍" && namedTable.PlayerName(2) == "白虎", "display AI names");
        Check(saved.players[1].module == null && saved.players[0].module == fields[1].Text &&
            saved.players[0].arguments!.SequenceEqual(new[] { "--config", "my config.json" }), "custom seat arguments");
        var reopened = new SeatSetup(file, file);
        RenderTab(reopened, 0, "setup-external");
        Check(Find<System.Windows.Controls.CheckBox>(reopened.localPage).Select(c => c.IsChecked)
            .SequenceEqual(new bool?[] { true, false, true }), "reopen wheel suits");
        Check(Find<System.Windows.Controls.ComboBox>(reopened.scoringPage).Select(c => c.SelectedIndex)
            .SequenceEqual(new[] {3, 1}), "reopen scoring options");
        Check(Find<System.Windows.Controls.CheckBox>(reopened.rules).Select(c => c.IsChecked)
            .SequenceEqual(new bool?[] { false, false, false, true, false }), "reopen custom rules");
        var customGame = new LiveGame(Settings.Load(Mahjong.Gui.Program.DefaultConfig) with { rules = saved.rules });
        customGame.Play(100, directory, null);
        var replay = ReplayLog.Load(customGame.ReplayPath!);
        Check(replay.Rows[0].GetProperty("settings").GetProperty("rules").Deserialize<RuleOptions>() == saved.rules &&
            replay.Rows[1].GetProperty("wall").EnumerateArray().All(c => c.GetString()![0] != '0'), "custom GUI replay");
        Check(Find<System.Windows.Controls.ComboBox>(reopened.seats).Select(s => s.SelectedIndex)
            .SequenceEqual(new[] { 2, 0, 1, 1 }), "reopen seat settings");
        Check(saved.play_speed == "fast" && saved.round_result_seconds == 5 && saved.final_result_seconds == 10, "speed and delays");
        var gameWindow = new GameWindow(file, 100);
        var table = gameWindow.Table;
        Check(table.Speed == PlaySpeed.Fast && gameWindow.Icon != null && reopened.Icon != null, "initial speed and icons");
        gameWindow.Close();
        RenderTab(reopened, 2, "setup-before-reset");
        Press(reopened.reset);
        Press(reopened.confirmReset);
        Check(reopened.Save(), "save reset rules");
        var restored = Settings.Load(file);
        Check(restored.rules == RuleOptions.Default &&
            JsonSerializer.Serialize(restored) == JsonSerializer.Serialize(saved with { rules = RuleOptions.Default }),
            "reset only changes rules");
        reopened.tabs.SelectedIndex = 2;
        var specialTab = (System.Windows.Controls.RadioButton)reopened.categories.Children[6];
        Check(specialTab.IsEnabled, "special rules tab enabled after M League reset");
        specialTab.IsChecked = true;
        RenderTab(reopened, 2, "setup-special-reset");
        var resetFields = Find<System.Windows.Controls.ComboBox>(reopened.specialPage).ToArray();
        Check(reopened.specialPage.Visibility == Visibility.Visible && resetFields[0].IsEnabled &&
            resetFields[0].Opacity == 1 && resetFields[0].SelectedIndex == 0 &&
            resetFields.Skip(1).All(c => !c.IsEnabled), "wareme selectable after M League reset");
        resetFields[0].SelectedIndex = (int)WaremeMode.Big;
        Check(resetFields[1].IsEnabled && resetFields[3].IsEnabled, "wareme controls after reset");
        resetFields[1].SelectedIndex = (int)WaremeMethod.Fixed;
        Check(resetFields[2].IsEnabled, "fixed seat after reset");
        resetFields[2].SelectedIndex = 3;
        Check(reopened.Save() && Settings.Load(file).rules == (RuleOptions.Default with
            { wareme = new(WaremeMode.Big, WaremeMethod.Fixed, 3) }), "customize M League after reset");
        seats[1].SelectedIndex = 1;
        Check(setup.Save() && new LiveGame(file).HumanSeat == null, "four AI setup");

        // Test the setup separately from --scripts, without requiring either runtime on the test PC.
        var scriptSetup = new SeatSetup("Config/scripts.json", file);
        var inputs = Find<System.Windows.Controls.TextBox>(scriptSetup.seats).ToArray();
        var placeholder = Path.Combine(directory, "テスト runtime.exe");
        inputs[3].Text = placeholder + ".missing";
        inputs[7].Text = placeholder;
        Check(!scriptSetup.Save() && scriptSetup.error.Text.Contains("Python"), "missing Python runtime");
        File.WriteAllText(placeholder, "");
        inputs[3].Text = placeholder;
        Check(scriptSetup.error.Text == "", "clear runtime error when edited");
        RenderTab(scriptSetup, 0, "setup-scripts");
        Check(scriptSetup.Save(), "save script seats");
        var scripts = Settings.Load(file);
        Check(scripts.players[0].runtime == placeholder && scripts.players[1].runtime == placeholder &&
            scripts.players[2].runtime == null, "script runtimes persisted separately");
        var loaded = new SeatSetup(file, file);
        var scriptFields = Find<System.Windows.Controls.TextBox>(loaded.seats).ToArray();
        Check(scriptFields[3].Text == placeholder && scriptFields[7].Text == placeholder, "reload script paths");
        scriptFields[1].Text = "missing.MJS";
        Check(scriptFields[3].Text == "" && !loaded.Save() && loaded.error.Text.Contains("スクリプト"),
            "changing language clears previous runtime and checks script");
        scriptFields[1].Text = "example.exe";
        Check(loaded.Save() && Settings.Load(file).players[0].runtime == null, "switch back to executable");
        var previous = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
        previous["rules"] = JsonSerializer.SerializeToNode(RuleOptions.Legacy);
        foreach (string key in new[] { "counted_yakuman", "double_wind_pair_fu" }) previous["rules"]!.AsObject().Remove(key);
        File.WriteAllText(file, previous.ToJsonString());
        Check(Settings.Load(file).rules == RuleOptions.Legacy, "previous non-league scoring defaults");
        foreach (string field in new[] { "m_league", "ron", "bust", "draws" }) previous["rules"]!.AsObject().Remove(field);
        File.WriteAllText(file, previous.ToJsonString());
        var migrated = new SeatSetup(file, file);
        Check(migrated.Save() && Settings.Load(file).rules == RuleOptions.Default, "migrate old GUI defaults");
        Console.WriteLine("GUI seat settings passed");
    }
}
