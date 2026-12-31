using System.Text.Json;

namespace Mahjong.AndroidApp;

internal sealed class ReplayViewerPage : ContentPage
{
    static readonly Color Cream = Color.FromArgb("#FFF4D8");
    static readonly Color Gold = Color.FromArgb("#F3CC7A");
    readonly IReadOnlyList<ReplayFrame> frames;
    readonly ReplayHistoryEntry entry;
    readonly CountedYakuman countedMode;
    readonly TableDrawing table = new();
    readonly GraphicsView board;
    readonly ResultPresentation presentation;
    readonly Grid result = new() { IsVisible = false, BackgroundColor = Color.FromArgb("#0B292E") };
    readonly Label title = new() { TextColor = Gold, FontSize = 16, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center };
    readonly Label action = new() { TextColor = Cream, FontSize = 14, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation, VerticalTextAlignment = TextAlignment.Center };
    readonly Label counter = new() { TextColor = Cream, FontSize = 13, VerticalTextAlignment = TextAlignment.Center };
    readonly Slider slider;
    readonly Button previousRound = Button("前局"), previous = Button("戻る"), next = Button("進む"), nextRound = Button("次局"), detail = Button("局結果");
    int position = -1;
    bool showDetails, exporting;

    public ReplayViewerPage(ReplayHistoryEntry entry, CountedYakuman countedMode, IReadOnlyList<ReplayFrame> frames,
        Dictionary<string, Microsoft.Maui.Graphics.IImage> images, Func<string, ImageSource> tileSource)
    {
        this.entry = entry;
        this.countedMode = countedMode;
        this.frames = frames;
        BackgroundColor = Color.FromArgb("#0B292E");
        foreach (var pair in images) table.Images.Add(pair.Key, pair.Value);
        table.PlayerName = seat => entry.Names[seat];
        presentation = new ResultPresentation(tileSource, table.PlayerName);
        board = new GraphicsView { Drawable = table };
        slider = new Slider { Minimum = 0, Maximum = Math.Max(1, frames.Count - 1), MinimumTrackColor = Gold, MaximumTrackColor = Color.FromArgb("#345A58"), ThumbColor = Gold };
        slider.ValueChanged += (_, e) => Show(Math.Clamp((int)Math.Round(e.NewValue), 0, frames.Count - 1));
        previous.Clicked += (_, _) => Show(position - 1);
        next.Clicked += (_, _) => Show(position + 1);
        previousRound.Clicked += (_, _) => JumpRound(-1);
        nextRound.Clicked += (_, _) => JumpRound(1);
        detail.Clicked += (_, _) => { showDetails = !showDetails; Render(); };
        var export = Button("出力");
        export.Clicked += async (_, _) =>
        {
            if (exporting) return;
            exporting = true;
            try { if (await ReplayHistoryPage.ExportAsync(entry.Path)) await DisplayAlertAsync("牌譜出力", "出力しました。", "閉じる"); }
            catch (Exception ex) { await DisplayAlertAsync("牌譜出力", ex.Message, "閉じる"); }
            finally { exporting = false; }
        };
        var close = Button("履歴へ");
        close.Clicked += async (_, _) => { if (!exporting) await Navigation.PopModalAsync(); };
        var header = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)], Padding = new Thickness(9, 3), ColumnSpacing = 8 };
        header.Add(title); header.Add(action, 1); header.Add(export, 2); header.Add(close, 3);
        var controls = new Grid { Padding = new Thickness(6, 3), ColumnSpacing = 5,
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)] };
        controls.Add(previousRound); controls.Add(previous, 1); controls.Add(slider, 2); controls.Add(counter, 3); controls.Add(next, 4); controls.Add(nextRound, 5); controls.Add(detail, 6);
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        layout.Add(header); layout.Add(board, 0, 1); layout.Add(result, 0, 1); layout.Add(controls, 0, 2);
        Content = layout;
        Show(0);
    }

    static Button Button(string title) => new() { Text = title, FontSize = 13, BackgroundColor = Color.FromArgb("#345A58"), TextColor = Cream, Padding = new Thickness(9, 4), MinimumHeightRequest = 40 };

    void JumpRound(int direction)
    {
        for (int i = position + direction; i >= 0 && i < frames.Count; i += direction)
            if (frames[i].RoundStart) { Show(i); return; }
        Show(direction > 0 ? frames.Count - 1 : 0);
    }

    void Show(int index)
    {
        if (frames.Count == 0) return;
        index = Math.Clamp(index, 0, frames.Count - 1);
        if (index == position) return;
        position = index;
        slider.Value = position;
        showDetails = frames[position].Result.HasValue;
        Render();
    }

    void Render()
    {
        var frame = frames[position];
        title.Text = frame.Board?.RoundTitle ?? "牌譜再生";
        action.Text = frame.Text.Split('\n')[0];
        counter.Text = $"{position + 1:N0} / {frames.Count:N0}";
        previous.IsEnabled = previousRound.IsEnabled = position > 0;
        next.IsEnabled = nextRound.IsEnabled = position < frames.Count - 1;
        detail.IsVisible = frame.Result.HasValue && frame.Board != null;
        detail.Text = showDetails ? "卓表示" : "局結果";
        result.Children.Clear();
        result.IsVisible = showDetails || frame.Board == null;
        if (result.IsVisible)
        {
            View content;
            if (frame.Result is JsonElement data && data.GetProperty("type").GetString() == "round_end" && frame.Board is { } snapshot)
            {
                var dora = JsonSerializer.SerializeToElement(snapshot.State.dora).GetProperty("indicators").Deserialize<string[]>()!;
                content = presentation.RoundResult(data, dora, snapshot.RoundTitle, countedMode);
            }
            else content = new Label { Text = frame.Text, FontSize = 20, TextColor = Cream, Padding = new Thickness(18), LineBreakMode = LineBreakMode.WordWrap };
            result.Add(new ScrollView { Content = content });
        }
        if (frame.Board is { } state)
        {
            table.State = state.State;
            table.RevealedHands = state.Hands;
            table.LastEvent = state.LastEvent;
        }
        else table.Clear();
        board.Invalidate();
    }

    protected override bool OnBackButtonPressed() => exporting || base.OnBackButtonPressed();
}
