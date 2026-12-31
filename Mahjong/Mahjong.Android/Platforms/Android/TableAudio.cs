using Android.Media;
using Android.OS;
using Android.Speech.Tts;
using Mahjong.Gui;
using SoundEffect = Mahjong.Gui.SoundEffect;
using TextToSpeech = Android.Speech.Tts.TextToSpeech;

namespace Mahjong.AndroidApp;

// All playback and queue changes run on the UI thread. The match worker never waits for audio.
internal sealed class TableAudio : IDisposable
{
    sealed record Clip(SoundEffect Effect, float Volume, bool Speak);
    readonly Queue<Clip> pending = new();
    MediaPlayer? player;
    SoundPool? shortSounds;
    readonly Dictionary<SoundEffect, int> shortSamples = new();
    readonly HashSet<int> loadedSamples = [];
    int shortStream;
    TextToSpeech? speech;
    InitListener? initListener;
    SpeechListener? speechListener;
    Clip? current;
    string? utterance;
    bool disposed;

    public bool VoiceAvailable { get; private set; }
    public bool VoiceChecked { get; private set; }
    public event Action? VoiceAvailabilityChanged;

    public void Initialize()
    {
        if (disposed) return;
        InitializeShortSounds();
        if (speech != null || VoiceChecked) return;
        try
        {
            initListener = new InitListener(this);
            speech = new TextToSpeech(global::Android.App.Application.Context, initListener);
        }
        catch (Exception) { CheckVoice(OperationResult.Error); }
    }

    void InitializeShortSounds()
    {
        if (shortSounds != null) return;
        try
        {
            using var attributesBuilder = new AudioAttributes.Builder();
            using var attributes = attributesBuilder.SetUsage(AudioUsageKind.Game)!.SetContentType(AudioContentType.Sonification)!.Build();
            using var builder = new SoundPool.Builder();
            var pool = builder.SetMaxStreams(1)!.SetAudioAttributes(attributes)!.Build()
                ?? throw new InvalidOperationException("短い効果音の再生を初期化できませんでした。");
            shortSounds = pool;
            pool.LoadComplete += (_, e) => MainThread.BeginInvokeOnMainThread(() =>
            {
                if (ReferenceEquals(shortSounds, pool) && e.Status == 0) loadedSamples.Add(e.SampleId);
            });
            foreach (SoundEffect effect in new[] { SoundEffect.Discard, SoundEffect.Draw })
            {
                using var asset = global::Android.App.Application.Context.Assets!.OpenFd($"effects/{effect}.wav")!;
                shortSamples[effect] = pool.Load(asset, 1);
            }
        }
        catch (Exception)
        {
            ReleaseShortSounds();
        }
    }

    void CheckVoice(OperationResult result)
    {
        if (disposed) return;
        try
        {
            if (result == OperationResult.Success && speech != null)
            {
                // Prefer an installed Japanese voice. No network voice or download is required for play.
                var voice = speech.Voices?.Where(v => v.Locale?.Language == "ja" && !v.IsNetworkConnectionRequired
                    && !(v.Features?.Contains("notInstalled") ?? false))
                    .OrderByDescending(v => v.Locale?.Country == "JP").FirstOrDefault();
                if (voice != null && speech.SetVoice(voice) == OperationResult.Success)
                {
                    speechListener = new SpeechListener(this);
                    VoiceAvailable = speech.SetOnUtteranceProgressListener(speechListener) == OperationResult.Success;
                    speech.SetPitch(1.122462f); // Two semitones above the default.
                    speech.SetSpeechRate(1.2f);
                }
            }
        }
        catch (Exception) { VoiceAvailable = false; }
        VoiceChecked = true;
        VoiceAvailabilityChanged?.Invoke();
    }

    public void Play(SoundEffect? effect, AudioOptions options, string speed, bool announce = true)
    {
        if (disposed || effect is not SoundEffect value || !options.Audible(speed)) return;
        pending.Enqueue(new Clip(value, options.Volume / 100f, options.Speak(value, announce)));
        Next();
    }

    void Next()
    {
        if (current != null || disposed) return;
        while (pending.TryDequeue(out var clip))
        {
            current = clip;
            if (clip.Speak && VoiceAvailable && speech != null && TableSounds.Phrase(clip.Effect) is string phrase)
            {
                string id = Guid.NewGuid().ToString("N");
                utterance = id;
                try
                {
                    using var parameters = new Bundle();
                    parameters.PutFloat(TextToSpeech.Engine.KeyParamVolume, clip.Volume);
                    if (speech.Speak(phrase, QueueMode.Flush, parameters, id) == OperationResult.Success)
                    {
                        _ = SpeechTimeout(id);
                        return;
                    }
                }
                catch (Exception) { }
                utterance = null;
            }
            if (PlayShort(clip) || PlayWave(clip)) return;
            current = null;
        }
    }

    async Task SpeechTimeout(string id)
    {
        await Task.Delay(5000);
        // A failed or disconnected engine must not block subsequent tile sounds.
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (utterance != id) return;
            utterance = null;
            try { speech?.Stop(); } catch (Exception) { }
            FallbackWave();
        });
    }

    void SpeechFinished(string? id, bool success)
    {
        if (id == null || utterance != id) return;
        utterance = null;
        if (!success) { FallbackWave(); return; }
        current = null;
        Next();
    }

    void FallbackWave()
    {
        if (current is Clip clip && PlayWave(clip)) return;
        current = null;
        Next();
    }

    bool PlayShort(Clip clip)
    {
        if (shortSounds == null || !shortSamples.TryGetValue(clip.Effect, out int sample) || !loadedSamples.Contains(sample))
            return false;
        try
        {
            shortStream = shortSounds.Play(sample, clip.Volume, clip.Volume, 1, 0, 1f);
            if (shortStream == 0) return false;
            // SoundPool has no playback-complete callback. Allow the original clip to finish before the next queued sound.
            _ = FinishShort(clip, clip.Effect == SoundEffect.Discard ? 110 : 40);
            return true;
        }
        catch (Exception) { shortStream = 0; return false; }
    }

    async Task FinishShort(Clip clip, int milliseconds)
    {
        await Task.Delay(milliseconds);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!ReferenceEquals(current, clip)) return;
            shortStream = 0;
            current = null;
            Next();
        });
    }

    void ReleaseShortSounds()
    {
        shortSamples.Clear();
        loadedSamples.Clear();
        try { shortSounds?.Release(); } catch (Exception) { }
        shortSounds?.Dispose();
        shortSounds = null;
        shortStream = 0;
    }

    bool PlayWave(Clip clip)
    {
        try
        {
            using var fd = global::Android.App.Application.Context.Assets!.OpenFd($"effects/{clip.Effect}.wav")!;
            var output = new MediaPlayer();
            player = output;
            output.Completion += (_, _) => WaveFinished(output);
            output.Error += (_, args) => { args.Handled = true; WaveFinished(output); };
            output.SetDataSource(fd.FileDescriptor, fd.StartOffset, fd.Length);
            output.SetVolume(clip.Volume, clip.Volume);
            output.Prepare();
            output.Start();
            return true;
        }
        catch (Exception)
        {
            ReleaseWave();
            return false;
        }
    }

    void WaveFinished(MediaPlayer output)
    {
        if (!ReferenceEquals(player, output)) return;
        ReleaseWave();
        current = null;
        Next();
    }

    void ReleaseWave()
    {
        var output = player;
        player = null;
        if (output == null) return;
        try { output.Release(); } catch (Exception) { }
        output.Dispose();
    }

    public void Stop()
    {
        pending.Clear();
        current = null;
        utterance = null;
        if (shortStream != 0)
        {
            try { shortSounds?.Stop(shortStream); } catch (Exception) { }
            shortStream = 0;
        }
        if (VoiceAvailable) { try { speech?.Stop(); } catch (Exception) { } }
        ReleaseWave();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Stop();
        ReleaseShortSounds();
        try { speech?.Shutdown(); } catch (Exception) { }
        speech?.Dispose();
        speech = null;
        initListener?.Dispose();
        speechListener?.Dispose();
    }

    sealed class InitListener(TableAudio owner) : Java.Lang.Object, TextToSpeech.IOnInitListener
    {
        public void OnInit(OperationResult status) => MainThread.BeginInvokeOnMainThread(() => owner.CheckVoice(status));
    }

    sealed class SpeechListener(TableAudio owner) : UtteranceProgressListener
    {
        public override void OnStart(string? utteranceId) { }
        public override void OnDone(string? utteranceId) => MainThread.BeginInvokeOnMainThread(() => owner.SpeechFinished(utteranceId, true));
        [Obsolete("Compatibility callback for Android speech engines.")]
        public override void OnError(string? utteranceId) => MainThread.BeginInvokeOnMainThread(() => owner.SpeechFinished(utteranceId, false));
        public override void OnError(string? utteranceId, TextToSpeechError errorCode) => MainThread.BeginInvokeOnMainThread(() => owner.SpeechFinished(utteranceId, false));
    }
}
