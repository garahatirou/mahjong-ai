using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mahjong.Gui;

internal static class WpfProbe
{
    static void Render(Window window, int width, int height, string name)
    {
        var panel = (FrameworkElement)window.Content;
        panel.Measure(new Size(width, height));
        panel.Arrange(new Rect(0, 0, width, height));
        panel.UpdateLayout();
        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(panel);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var file = File.Create(name + ".png");
        encoder.Save(file);
    }

    public static int Run()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            const string config = "Config/settings.json";
            var settings = Settings.Load(config);
            var setup = new SeatSetup(config, "Config/probe.json", true);
            Render(setup, 944, 736, "setup");
            setup.Close();
            foreach (var seat in settings.players)
            {
                var check = ModuleTest.Run(seat, settings.rules, settings.response_timeout_ms);
                if (check.Code != "ok") throw new IOException(check.Message);
            }
            var window = new GameWindow(config, 100);
            var table = window.Table;
            table.Begin(true);
            var rounds = new List<RoundSummary>();
            var game = new LiveGame(settings) { RoundFinished = (_, round) => rounds.Add(round.Summary()) };
            int discards = 0;
            var viewer = new TableViewer(0, (state, kind, hands) =>
            {
                table.Update(state, kind, hands);
                if (kind == "discard" && ++discards == 12) Render(window, 1360, 860, "table");
            }, (result, indicators) =>
            {
                table.Settle(JsonSerializer.SerializeToElement(result), indicators, () => { });
                if (rounds.Count <= 1) Render(window, 1360, 860, "result");
            });
            var end = game.Play(100, "gui", null, viewer);
            table.Finish(end, game.ReplayPath, rounds);
            Render(window, 1360, 860, "final");
            window.Close();
            if (discards < 12 || rounds.Count == 0 || end.status != "completed") throw new IOException("Incomplete game");
            File.WriteAllText("WpfProbe.txt", $"{AppDomain.CurrentDomain.SetupInformation.TargetFrameworkName}, CLR {Environment.Version}, 4 connections, {rounds.Count} rounds, {discards} discards");
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText("WpfProbe.txt", ex.ToString());
            return 1;
        }
        finally { app.Shutdown(); }
    }
}
