using Mahjong.Gui;

namespace Mahjong.AndroidApp;

internal sealed class SoundSettingsPage : ContentPage
{
    static readonly Color Cream = Color.FromArgb("#FFF4D8");
    static readonly Color Gold = Color.FromArgb("#F3CC7A");
    readonly TableAudio audio;
    readonly Action<AudioOptions> save;
    readonly Action closed;
    readonly Label voiceStatus = new() { TextColor = Cream, FontSize = 13 };
    AudioOptions options;
    bool closing;

    public SoundSettingsPage(AudioOptions initial, TableAudio audio, Action<AudioOptions> save, Action closed)
    {
        options = initial;
        this.audio = audio;
        this.save = save;
        this.closed = closed;
        BackgroundColor = Color.FromArgb("#0B292E");

        var enabled = new Switch { IsToggled = options.Enabled, OnColor = Gold, HorizontalOptions = LayoutOptions.End };
        enabled.Toggled += (_, e) => Change(options with { Enabled = e.Value });
        var voice = new Switch { IsToggled = options.Voice, OnColor = Gold, HorizontalOptions = LayoutOptions.End };
        voice.Toggled += (_, e) => Change(options with { Voice = e.Value });
        var volumeText = new Label { Text = $"{options.Volume}%", TextColor = Cream, VerticalTextAlignment = TextAlignment.Center, WidthRequest = 48 };
        var slider = new Slider { Minimum = 0, Maximum = 100, Value = options.Volume, MinimumTrackColor = Gold,
            MaximumTrackColor = Color.FromArgb("#345A58"), ThumbColor = Gold };
        slider.ValueChanged += (_, e) =>
        {
            int volume = (int)Math.Round(e.NewValue);
            volumeText.Text = $"{volume}%";
            if (volume != options.Volume) Change(options with { Volume = volume });
        };
        var volumeRow = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        volumeRow.Add(slider); volumeRow.Add(volumeText, 1);

        var selection = new Picker { ItemsSource = TableSounds.Choices.Select(c => c.Label).ToArray(),
            SelectedIndex = 0, TextColor = Cream, BackgroundColor = Color.FromArgb("#234540"), FontSize = 15 };
        var preview = Button("試聴");
        preview.Clicked += (_, _) =>
        {
            if (selection.SelectedIndex < 0) return;
            audio.Stop();
            audio.Play(TableSounds.Choices[selection.SelectedIndex].Sound, options, "standard");
        };
        var previewRow = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        previewRow.Add(selection); previewRow.Add(preview, 1);
        var fields = new VerticalStackLayout { Spacing = 7, Padding = new Thickness(16, 6) };
        fields.Add(Row("効果音", enabled));
        fields.Add(Row("発声", voice));
        fields.Add(voiceStatus);
        fields.Add(Row("音量", volumeRow));
        fields.Add(Row("効果音・発声の試聴", previewRow));
        fields.Add(new Label { Text = "高速対局では自動的に消音されます。", TextColor = Cream, FontSize = 13 });

        var finish = Button("閉じる");
        finish.Clicked += async (_, _) => await Close();
        var header = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], Padding = new Thickness(12, 6) };
        header.Add(new Label { Text = "効果音・発声設定", TextColor = Gold, FontSize = 21, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center });
        header.Add(finish, 1);
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        layout.Add(header); layout.Add(new ScrollView { Content = fields }, 0, 1);
        Content = layout;
        UpdateVoice();
    }

    static Button Button(string label) => new() { Text = label, TextColor = Cream, BackgroundColor = Color.FromArgb("#345A58"),
        Padding = new Thickness(12, 4), FontSize = 15 };

    static Grid Row(string title, View control)
    {
        var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 12, MinimumHeightRequest = 42 };
        row.Add(new Label { Text = title, TextColor = Cream, FontSize = 15, VerticalTextAlignment = TextAlignment.Center });
        row.Add(control, 1);
        return row;
    }

    void Change(AudioOptions next)
    {
        options = next;
        save(options);
    }

    void UpdateVoice() => voiceStatus.Text = !audio.VoiceChecked ? "日本語音声を確認中…" : audio.VoiceAvailable
        ? "端末内の日本語音声を使用します。" : "端末内の日本語音声が利用できないため、効果音で再生します。";

    protected override void OnAppearing()
    {
        base.OnAppearing();
        audio.VoiceAvailabilityChanged += UpdateVoice;
        UpdateVoice();
    }

    protected override void OnDisappearing()
    {
        audio.VoiceAvailabilityChanged -= UpdateVoice;
        audio.Stop();
        base.OnDisappearing();
    }

    async Task Close()
    {
        if (closing) return;
        closing = true;
        try { await Navigation.PopModalAsync(); }
        finally { closed(); }
    }

    protected override bool OnBackButtonPressed()
    {
        _ = Close();
        return true;
    }
}
