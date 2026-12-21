using System.IO;
using System.Media;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Mahjong.Gui;

sealed record SoundOptions(bool Enabled = true, int Volume = 60, bool Voice = true)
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
            SettingsFile.Replace(temp, path);
        }
        finally { File.Delete(temp); }
    }

    public bool Audible(PlaySpeed speed) => Enabled && Volume > 0 && speed != PlaySpeed.Fast;
}

sealed partial class SoundBar : UserControl
{
    static readonly (SoundEffect Sound, string Label)[] choices =
    [
        (SoundEffect.Discard, "打牌"), (SoundEffect.Draw, "ツモ（摸牌）"),
        (SoundEffect.Chi, "チー"), (SoundEffect.Pon, "ポン"), (SoundEffect.Kan, "槓"),
        (SoundEffect.Riichi, "リーチ"), (SoundEffect.Ron, "ロン和了"),
        (SoundEffect.Tsumo, "ツモ和了"), (SoundEffect.DrawEnd, "流局")
    ];

    public SoundBar()
    {
        InitializeComponent();
        selection.ItemsSource = choices.Select(c => c.Label).ToArray();
        selection.SelectedIndex = 0;
        Loaded += async (_, _) =>
        {
            bool available = await Task.Run(() => JapaneseCalls.Find(SoundEffect.Pon) != null);
            missing.Visibility = available || compact ? Visibility.Collapsed : Visibility.Visible;
            voice.IsEnabled = available;
            if (!available)
            {
                voice.Content = "発声不可";
                voice.ToolTip = missing.Text;
                ToolTipService.SetShowOnDisabled(voice, true);
            }
        };
        volume.ValueChanged += (_, _) => CancelPending();
        Unloaded += (_, _) => CancelPending();
    }

    bool compact;
    internal void UseCompactLayout()
    {
        compact = true;
        FontSize = 15;
        enabled.Template = (ControlTemplate)Resources["Speaker"];
        enabled.Width = 46;
        enabled.Height = voice.Height = 39;
        voice.Width = 90;
        volumeLabel.Visibility = Visibility.Collapsed;
        volume.Width = 110;
        volume.Margin = new Thickness(14, 0, 0, 0);
        percent.Width = 48;
        fast.Margin = new Thickness(10, 0, 0, 0);
    }

    public SoundOptions Options
    {
        get => new(enabled.IsChecked == true, (int)volume.Value, voice.IsChecked == true);
        set { enabled.IsChecked = value.Enabled; volume.Value = value.Volume; voice.IsChecked = value.Voice; }
    }

    void Refresh(object sender, RoutedEventArgs e)
    {
        var button = (System.Windows.Controls.Primitives.ToggleButton)sender;
        button.Content = $"{button.Tag} {(button.IsChecked == true ? "ON" : "OFF")}";
        if (button.IsChecked != true) CancelPending();
    }

    void PreviewSound(object sender, RoutedEventArgs e)
    {
        if (selection.SelectedIndex < 0 || !Playback.IsCompleted) return;
        Play(choices[selection.SelectedIndex].Sound, PlaySpeed.Standard);
    }

    internal Task Playback { get; private set; } = Task.CompletedTask;
    internal Action<SoundEffect, int, bool> Output { get; set; } = TableSounds.Play;
    int generation;
    public void CancelPending() => Interlocked.Increment(ref generation);

    public void Play(SoundEffect? sound, PlaySpeed speed, bool announce = true)
    {
        if (sound is not SoundEffect effect || speed == PlaySpeed.Fast) return;
        var options = Options;
        if (!options.Audible(speed)) return;
        // Draw and discard can arrive in the same frame. Serialize playback off the UI thread.
        int current = generation;
        Playback = Playback.ContinueWith(_ =>
        {
            if (Volatile.Read(ref generation) == current)
                Output(effect, options.Volume, options.Voice && announce && JapaneseCalls.Phrase(effect) != null);
        }, TaskScheduler.Default);
    }
}

enum SoundEffect { Discard, Draw, Chi, Pon, Kan, Riichi, Ron, Tsumo, DrawEnd }

static class TableSounds
{
    public static SoundEffect? ForEvent(string kind) => kind switch
    {
        "discard" => SoundEffect.Discard,
        "chi" => SoundEffect.Chi,
        "pon" => SoundEffect.Pon,
        "ankan" or "kakan" or "daiminkan" => SoundEffect.Kan,
        "riichi" => SoundEffect.Riichi,
        _ => null
    };

    public static SoundEffect? ForResult(string? reason) => reason switch
    {
        "ron" => SoundEffect.Ron,
        "tsumo" or "nagashi_mangan" => SoundEffect.Tsumo,
        "exhaustive" or "kyuushu_kyuuhai" or "four_winds" or "four_honors" or "four_same"
            or "four_riichi" or "four_kans" or "triple_ron" => SoundEffect.DrawEnd,
        _ => null
    };

    internal static byte[] Wave(SoundEffect effect, int volume, bool announce = false)
    {
        if (announce && JapaneseCalls.Find(effect) is { } speech)
            return JapaneseCalls.VoiceWave(speech, volume);

        string file = effect == SoundEffect.Discard ? "Discard.wav" : $"Effects.{effect}.wav";
        using var stream = typeof(TableSounds).Assembly.GetManifestResourceStream("Mahjong.Gui." + file)
            ?? throw new InvalidDataException($"効果音がありません。{file}");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        byte[] data = buffer.ToArray();
        // Embedded PCM16 mono WAV with a 44-byte header. Scale this clip only.
        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(data.AsSpan(44));
        foreach (ref short sample in samples) sample = (short)(sample * volume / 100);
        return data;
    }

    public static void Play(SoundEffect effect, int volume, bool announce)
    {
        try
        {
            using var stream = new MemoryStream(Wave(effect, volume, announce));
            using var player = new SoundPlayer(stream);
            player.PlaySync();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            System.Diagnostics.Trace.WriteLine(e.Message);
        }
    }
}
