using Android.Media;

namespace Mahjong.AndroidApp;

internal static class TableAudio
{
    static MediaPlayer? player;

    public static void Play(string kind)
    {
        var name = kind switch
        {
            "discard" => "Discard", "draw" => "Draw", "chi" => "Chi", "pon" => "Pon",
            "ankan" or "kakan" or "daiminkan" => "Kan", "riichi" => "Riichi",
            "ron" => "Ron", "tsumo" => "Tsumo", "exhaustive" => "DrawEnd", _ => null
        };
        if (name == null) return;
        Stop();
        try
        {
            using var fd = global::Android.App.Application.Context.Assets!.OpenFd($"effects/{name}.wav")!;
            player = new MediaPlayer();
            player.SetDataSource(fd.FileDescriptor, fd.StartOffset, fd.Length);
            player.SetVolume(.6f, .6f);
            player.Prepare();
            player.Start();
        }
        catch (Exception)
        {
            Stop();
        }
    }

    public static void Stop()
    {
        player?.Release();
        player?.Dispose();
        player = null;
    }
}
