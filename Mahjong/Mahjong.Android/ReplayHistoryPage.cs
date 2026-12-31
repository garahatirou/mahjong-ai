namespace Mahjong.AndroidApp;

internal sealed class ReplayHistoryPage : ContentPage
{
    static readonly Color Cream = Color.FromArgb("#FFF4D8");
    static readonly Color Gold = Color.FromArgb("#F3CC7A");
    static readonly Color Mint = Color.FromArgb("#A9D3C6");
    readonly CollectionView history = new() { SelectionMode = SelectionMode.None };
    readonly Label status = new() { Text = "牌譜を読み込み中…", TextColor = Mint, VerticalTextAlignment = TextAlignment.Center, FontSize = 13 };
    readonly Button close = Button("タイトルへ");
    readonly Dictionary<string, Microsoft.Maui.Graphics.IImage> images;
    readonly Func<string, ImageSource> tileSource;
    readonly int? hiddenSeed;
    readonly bool completedOnly;
    bool loaded, busy;

    public ReplayHistoryPage(Dictionary<string, Microsoft.Maui.Graphics.IImage> images, Func<string, ImageSource> tileSource, int? hiddenSeed, bool completedOnly)
    {
        this.images = images;
        this.tileSource = tileSource;
        this.hiddenSeed = hiddenSeed;
        this.completedOnly = completedOnly;
        BackgroundColor = Color.FromArgb("#0B292E");
        var header = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], Padding = new Thickness(12, 5), ColumnSpacing = 8 };
        header.Add(new Label { Text = "牌譜管理", FontSize = 22, TextColor = Gold, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center });
        header.Add(close, 1);
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();
        history.ItemTemplate = new DataTemplate(BuildCard);
        history.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 };
        history.EmptyView = new Label { Text = "閲覧できる牌譜がありません。", TextColor = Cream, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center, FontSize = 17 };
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], Padding = new Thickness(10, 5) };
        layout.Add(header); layout.Add(history, 0, 1); layout.Add(status, 0, 2);
        Content = layout;
        Loaded += async (_, _) =>
        {
            if (loaded) return;
            loaded = true;
            await LoadHistory();
        };
    }

    static Button Button(string title, bool primary = false) => new() { Text = title, FontSize = 14, Padding = new Thickness(12, 5),
        BackgroundColor = primary ? Gold : Color.FromArgb("#345A58"), TextColor = primary ? Color.FromArgb("#102A2F") : Cream };

    View BuildCard()
    {
        var card = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)],
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 8, RowSpacing = 3,
            Padding = new Thickness(12, 8), BackgroundColor = Color.FromArgb("#163F3B") };
        var title = new Label { FontSize = 17, TextColor = Gold, FontAttributes = FontAttributes.Bold };
        var names = new Label { FontSize = 14, TextColor = Cream, LineBreakMode = LineBreakMode.WordWrap };
        var result = new Label { FontSize = 14, TextColor = Mint, LineBreakMode = LineBreakMode.WordWrap };
        var view = Button("再生", true);
        var export = Button("出力");
        card.Add(title); card.Add(names, 0, 1); card.Add(result, 0, 2);
        card.Add(view, 1, 1); card.Add(export, 2, 1);
        card.BindingContextChanged += (_, _) =>
        {
            if (card.BindingContext is not ReplayHistoryEntry entry) return;
            title.Text = $"{entry.Date:yyyy/MM/dd HH:mm}　{(entry.EastOnly ? "東風戦" : "東南戦")}　{(entry.Completed ? "完了" : "中断")}　{entry.RoundCount}局";
            names.Text = string.Join("　/　", entry.Names);
            result.Text = entry.Completed ? string.Join("　", entry.Standings.OrderBy(s => s.rank).Select(s => $"{s.rank}位 {entry.Names[s.seat]} {s.score:N0}点"))
                : entry.AbortReason ?? "中断";
        };
        view.Clicked += async (_, _) => { if (card.BindingContext is ReplayHistoryEntry entry) await Open(entry); };
        export.Clicked += async (_, _) => { if (card.BindingContext is ReplayHistoryEntry entry) await Export(entry); };
        return card;
    }

    void SetBusy(bool value)
    {
        busy = value;
        history.IsEnabled = close.IsEnabled = !value;
    }

    async Task LoadHistory()
    {
        SetBusy(true);
        try
        {
            var catalog = await Task.Run(() => ReplayCatalog.List(Path.Combine(FileSystem.AppDataDirectory, "Replays"), hiddenSeed, completedOnly));
            history.ItemsSource = catalog.Entries;
            var messages = new List<string> { $"{catalog.Entries.Length}件" };
            if (catalog.IncompleteCount > 0) messages.Add($"未完了 {catalog.IncompleteCount}件");
            if (catalog.UnreadableCount > 0) messages.Add($"読込不可 {catalog.UnreadableCount}件");
            if (hiddenSeed.HasValue || completedOnly) messages.Add("再開待ちの対局は終了後に表示");
            status.Text = string.Join("　", messages);
        }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { SetBusy(false); }
    }

    async Task Open(ReplayHistoryEntry entry)
    {
        if (busy) return;
        SetBusy(true);
        string previous = status.Text;
        status.Text = "牌譜の整合性を確認中…";
        try
        {
            var (log, frames) = await Task.Run(() =>
            {
                var verified = ReplayLog.Load(entry.Path);
                return (verified, ReplayTimeline.Build(verified));
            });
            await Navigation.PushModalAsync(new ReplayViewerPage(entry, log.CountedMode, frames, images, tileSource));
        }
        catch (Exception ex) { await DisplayAlertAsync("牌譜を再生できません", ex.Message, "閉じる"); }
        finally { status.Text = previous; SetBusy(false); }
    }

    async Task Export(ReplayHistoryEntry entry)
    {
        if (busy) return;
        SetBusy(true);
        try { if (await ExportAsync(entry.Path)) status.Text = "牌譜を出力しました。"; }
        catch (Exception ex) { await DisplayAlertAsync("牌譜出力", ex.Message, "閉じる"); }
        finally { SetBusy(false); }
    }

    internal static Task<bool> ExportAsync(string path) => Platform.CurrentActivity is MainActivity activity
        ? activity.ExportReplayAsync(path) : throw new InvalidOperationException("出力先を選択できません。");

    protected override bool OnBackButtonPressed() => busy || base.OnBackButtonPressed();
}
