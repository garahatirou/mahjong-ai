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
            foreach (var effect in Enum.GetValues<SoundEffect>())
            {
                if (Phrase(effect) is not string text) continue;
                dynamic output = Create("SAPI.SpMemoryStream");
                dynamic format = Create("SAPI.SpAudioFormat");
                format.Type = 34; // SAFT44kHz16BitMono
                output.Format = format;
                voice.AudioOutputStream = output;
                voice.Speak(text, 0);
                if (output.Format.Type != 34) throw new InvalidDataException("日本語音声の形式に対応していません。");
                byte[] data = output.GetData();
                var samples = MemoryMarshal.Cast<byte, short>(data.AsSpan());
                int start = 0, end = samples.Length;
                while (start < end && Math.Abs((int)samples[start]) < 96) start++;
                while (end > start && Math.Abs((int)samples[end - 1]) < 96) end--;
                if (start < end)
                    result[effect] = samples[Math.Max(0, start - 441)..Math.Min(samples.Length, end + 882)].ToArray();
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidDataException or InvalidCastException
            or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or UnauthorizedAccessException or TypeLoadException)
        {
            System.Diagnostics.Trace.WriteLine(ex);
        }
        return result;
    }

    internal static byte[] Mix(byte[] wave, short[] speech, int volume)
    {
        // Leave the initial tile impact clear. Both sources are mono PCM16 at 44.1 kHz.
        const int offset = 2646;
        int size = Math.Max(wave.Length, 44 + (speech.Length + offset) * 2);
        Array.Resize(ref wave, size);
        BitConverter.TryWriteBytes(wave.AsSpan(4), size - 8);
        BitConverter.TryWriteBytes(wave.AsSpan(40), size - 44);
        var samples = MemoryMarshal.Cast<byte, short>(wave.AsSpan(44));
        for (int i = 0; i < speech.Length; i++)
        {
            int mixed = samples[offset + i] / 2 + speech[i] * volume / 100;
            samples[offset + i] = (short)Math.Clamp(mixed, short.MinValue, short.MaxValue);
        }
        return wave;
    }
}
