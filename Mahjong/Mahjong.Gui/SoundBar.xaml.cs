using System.IO;
using System.Media;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Mahjong.Gui;

sealed record SoundOptions(bool Enabled = true, int Volume = 60)
{
    public static SoundOptions Load(string path)
    {
        try
        {
            var options = JsonSerializer.Deserialize<SoundOptions>(File.ReadAllText(path));
            if (options is { Volume: >= 0 and <= 100 }) return options;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void Save(string path)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public bool Audible(PlaySpeed speed) => Enabled && Volume > 0 && speed != PlaySpeed.Fast;
}

sealed partial class SoundBar : UserControl
{
    public SoundBar() => InitializeComponent();

    public SoundOptions Options
    {
        get => new(enabled.IsChecked == true, (int)volume.Value);
        set { enabled.IsChecked = value.Enabled; volume.Value = value.Volume; }
    }

    void Refresh(object sender, RoutedEventArgs e)
    {
        var button = (System.Windows.Controls.Primitives.ToggleButton)sender;
        button.Content = button.IsChecked == true ? "効果音 ON" : "効果音 OFF";
    }

    void PreviewSound(object sender, RoutedEventArgs e) => PlayDiscard(PlaySpeed.Standard);

    public void PlayDiscard(PlaySpeed speed)
    {
        var options = Options;
        if (options.Audible(speed)) DiscardSound.Play(options.Volume);
    }
}

static class DiscardSound
{
    static int playing;

    internal static byte[] Wave(int volume)
    {
        using var stream = typeof(DiscardSound).Assembly.GetManifestResourceStream("Mahjong.Gui.Discard.wav")
            ?? throw new InvalidDataException("打牌音がありません。");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        byte[] data = buffer.ToArray();
        // Embedded PCM16 mono WAV with a 44-byte header. Scale this clip only.
        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(data.AsSpan(44));
        foreach (ref short sample in samples) sample = (short)(sample * volume / 100);
        return data;
    }

    public static void Play(int volume)
    {
        if (Interlocked.Exchange(ref playing, 1) != 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                using var stream = new MemoryStream(Wave(volume));
                using var player = new SoundPlayer(stream);
                player.PlaySync();
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
            {
                System.Diagnostics.Trace.WriteLine(e.Message);
            }
            finally { Volatile.Write(ref playing, 0); }
        });
    }
}
