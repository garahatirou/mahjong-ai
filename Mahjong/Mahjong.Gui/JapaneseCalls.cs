using System.IO;
using System.Runtime.InteropServices;

namespace Mahjong.Gui;

static class JapaneseCalls
{
    internal static string? Phrase(SoundEffect effect) => effect switch
    {
        SoundEffect.Pon => "ポン",
        SoundEffect.Chi => "チー",
        SoundEffect.Kan => "カン",
        SoundEffect.Riichi => "リーチ",
        SoundEffect.Ron => "ロン",
        SoundEffect.Tsumo => "ツモ",
        _ => null
    };

    // Keep the six short calls in memory. Never send text or audio outside the PC.
    static readonly Lazy<Dictionary<SoundEffect, short[]>> clips = new(Synthesize);
    public static short[]? Find(SoundEffect effect) =>
        Phrase(effect) == null ? null : clips.Value.GetValueOrDefault(effect);

    static dynamic Create(string id) => Activator.CreateInstance(Type.GetTypeFromProgID(id, true)!)!;

    static Dictionary<SoundEffect, short[]> Synthesize()
    {
        var result = new Dictionary<SoundEffect, short[]>();
        try
        {
            dynamic voice = Create("SAPI.SpVoice");
            dynamic voices = voice.GetVoices("Language=411", "");
            if (voices.Count == 0) return result;
            voice.Voice = voices.Item(0);
            voice.Rate = 2;
            voice.AllowAudioOutputFormatChangesOnNextSet = false;
            foreach (var effect in (SoundEffect[])Enum.GetValues(typeof(SoundEffect)))
            {
                if (Phrase(effect) is not string text) continue;
                dynamic output = Create("SAPI.SpMemoryStream");
                dynamic format = Create("SAPI.SpAudioFormat");
                format.Type = 34; // SAFT44kHz16BitMono
                output.Format = format;
                voice.AudioOutputStream = output;
                // SAPI XML: raise the voice two semitones without changing the rate.
                voice.Speak($"<pitch middle='2'>{text}</pitch>", 8);
                if (output.Format.Type != 34) throw new InvalidDataException("日本語音声の形式に対応していません。");
                byte[] data = output.GetData();
                var samples = MemoryMarshal.Cast<byte, short>(data.AsSpan());
                int start = 0, end = samples.Length;
                while (start < end && Math.Abs((int)samples[start]) < 96) start++;
                while (end > start && Math.Abs((int)samples[end - 1]) < 96) end--;
                if (start < end)
                    result[effect] = samples.Slice(0, Math.Min(samples.Length, end + 882)).Slice(Math.Max(0, start - 441)).ToArray();
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidDataException or InvalidCastException
            or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or UnauthorizedAccessException or TypeLoadException)
        {
            System.Diagnostics.Trace.WriteLine(ex);
        }
        return result;
    }

    internal static byte[] VoiceWave(short[] speech, int volume)
    {
        const int rate = 44100;
        int bytes = speech.Length * sizeof(short);
        using var stream = new MemoryStream(44 + bytes);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8.ToArray());
        writer.Write(bytes);
        foreach (short sample in speech) writer.Write((short)(sample * volume / 100));
        return stream.ToArray();
    }
}
