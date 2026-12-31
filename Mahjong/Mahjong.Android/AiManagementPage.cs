using System.Security.Cryptography;
using System.Text.Json;

namespace Mahjong.AndroidApp;

internal sealed record AiSeatSetting(string Name, string? Module)
{
    public static string DefaultName(int seat) => $"AI {seat}";
    public static string NormalizeName(string? name, int seat) => string.IsNullOrWhiteSpace(name) ? DefaultName(seat) : name.Trim();
    public string ModuleLabel => Module switch
    {
        null or EmbeddedModule.BasicId => "内蔵 BasicAI",
        EmbeddedModule.StrongId => "内蔵 StrongAI",
        _ => Path.GetFileName(Module)
    };
    public string ModuleSummary => Module switch
    {
        null or EmbeddedModule.BasicId => "BasicAI",
        EmbeddedModule.StrongId => "StrongAI",
        _ => "Python"
    };

    public static AiSeatSetting[] Load()
    {
        try
        {
            string json = Preferences.Default.Get("ai-settings", "");
            if (!string.IsNullOrEmpty(json) && JsonSerializer.Deserialize<AiSeatSetting[]>(json) is { } saved && saved.Length is 3 or 4 && saved.All(s => s != null))
                return Enumerable.Range(0, 4).Select(i => i < saved.Length ? saved[i] with { Name = NormalizeName(saved[i].Name, i + 1) }
                    : new AiSeatSetting(DefaultName(i + 1), null)).ToArray();
        }
        catch (JsonException) { }
        // Migrate the seat-specific selections saved by v1.1 and v1.2.
        return Enumerable.Range(1, 4).Select(i => new AiSeatSetting(DefaultName(i), Preferences.Default.Get<string?>($"ai-module-{i}", null))).ToArray();
    }

    public static void Save(AiSeatSetting[] settings) => Preferences.Default.Set("ai-settings", JsonSerializer.Serialize(settings));
}

internal sealed class AiManagementPage : ContentPage
{
    const int Timeout = 5000;
    static readonly Color Cream = Color.FromArgb("#FFF4D8");
    static readonly Color Gold = Color.FromArgb("#F3CC7A");
    static readonly Color Mint = Color.FromArgb("#A9D3C6");
    static readonly Color Red = Color.FromArgb("#FFAE9D");
    readonly RuleOptions rules;
    readonly AiSeatSetting[] draft;
    readonly int seatCount;
    readonly Entry[] names = new Entry[4];
    readonly Label[] modules = new Label[4], results = new Label[4];
    readonly Button[] choose = new Button[4], test = new Button[4];
    readonly Button testAll = Button("全席テスト"), stop = Button("テスト中止"), cancel = Button("キャンセル"), apply = Button("設定する", true);
    CancellationTokenSource? testing;
    bool choosing;

    public AiManagementPage(AiSeatSetting[] initial, RuleOptions rules, bool observe, Action<AiSeatSetting[]> save)
    {
        draft = (AiSeatSetting[])initial.Clone();
        seatCount = observe ? 4 : 3;
        this.rules = rules;
        BackgroundColor = Color.FromArgb("#0B292E");
        var header = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)], Padding = new Thickness(12, 5), ColumnSpacing = 6 };
        header.Add(Label("AI管理", 21, Gold, true)); header.Add(testAll, 1); header.Add(stop, 2);
        testAll.Clicked += async (_, _) => await Test(Enumerable.Range(0, seatCount).ToArray());
        stop.Clicked += (_, _) => testing?.Cancel();
        stop.IsVisible = false;
        var content = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12, 5) };
        for (int i = 0; i < seatCount; i++) content.Add(BuildSeat(i));
        var footer = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)], Padding = new Thickness(12, 5), ColumnSpacing = 6 };
        footer.Add(Label("設定は新しい対局から適用されます。", 13, Mint)); footer.Add(cancel, 1); footer.Add(apply, 2);
        cancel.Clicked += async (_, _) => await Navigation.PopModalAsync();
        apply.Clicked += async (_, _) =>
        {
            for (int i = 0; i < seatCount; i++) draft[i] = draft[i] with { Name = AiSeatSetting.NormalizeName(names[i].Text, i + 1) };
            save((AiSeatSetting[])draft.Clone());
            await Navigation.PopModalAsync();
        };
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        layout.Add(header); layout.Add(new ScrollView { Content = content }, 0, 1); layout.Add(footer, 0, 2);
        Content = layout;
    }

    static Button Button(string text, bool primary = false) => new() { Text = text, FontSize = 13,
        BackgroundColor = primary ? Gold : Color.FromArgb("#345A58"), TextColor = primary ? Color.FromArgb("#102A2F") : Cream, Padding = new Thickness(9, 4) };

    static Label Label(string text, double size = 15, Color? color = null, bool bold = false) => new() { Text = text,
        TextColor = color ?? Cream, FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, VerticalTextAlignment = TextAlignment.Center };

    View BuildSeat(int i)
    {
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)],
            ColumnSpacing = 8, RowSpacing = 4, RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)], Padding = new Thickness(10, 7), BackgroundColor = Color.FromArgb("#163F3B") };
        grid.Add(Label($"AI {i + 1}", 16, Gold, true));
        grid.Add(Label("表示名", 12, Mint), 1);
        grid.Add(Label("モジュール", 12, Mint), 2);
        names[i] = new Entry { Text = draft[i].Name, Placeholder = AiSeatSetting.DefaultName(i + 1), MaxLength = 24, TextColor = Cream,
            BackgroundColor = Color.FromArgb("#234540"), FontSize = 15, ReturnType = ReturnType.Done };
        modules[i] = Label(draft[i].ModuleLabel, 14);
        modules[i].LineBreakMode = LineBreakMode.TailTruncation;
        modules[i].MaxLines = 1;
        choose[i] = Button("変更");
        test[i] = Button("接続テスト");
        choose[i].Clicked += async (_, _) => await ChooseModule(i);
        test[i].Clicked += async (_, _) => await Test([i]);
        grid.Add(names[i], 1, 1); grid.Add(modules[i], 2, 1); grid.Add(choose[i], 3, 1); grid.Add(test[i], 4, 1);
        results[i] = Label("未テスト", 13, Mint);
        grid.Add(results[i], 0, 2); Grid.SetColumnSpan(results[i], 5);
        return grid;
    }

    async Task ChooseModule(int i)
    {
        if (testing != null || choosing) return;
        choosing = true;
        SetBusy(true);
        try
        {
            string? kind = await DisplayActionSheetAsync($"AI {i + 1} のモジュール", "戻る", null,
                "内蔵 BasicAI", "内蔵 StrongAI", "Pythonファイルを選択（.py / .zip）", "Python BasicAI（サンプル）");
            string? module;
            switch (kind)
            {
                case "内蔵 BasicAI": module = null; break;
                case "内蔵 StrongAI": module = EmbeddedModule.StrongId; break;
                case "Pythonファイルを選択（.py / .zip）":
                    var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Python AI（.py / .zip）" });
                    if (file == null) return;
                    await using (var input = await file.OpenReadAsync()) module = await ImportAI(input, file.FileName);
                    break;
                case "Python BasicAI（サンプル）":
                    await using (var input = await FileSystem.OpenAppPackageFileAsync("python/basic-ai.zip")) module = await ImportAI(input, "basic-ai.zip");
                    break;
                default: return;
            }
            draft[i] = draft[i] with { Module = module };
            modules[i].Text = draft[i].ModuleLabel;
            results[i].Text = "未テスト"; results[i].TextColor = Mint;
        }
        catch (Exception ex) { await DisplayAlertAsync("AI管理", ex.Message, "閉じる"); }
        finally { choosing = false; SetBusy(false); }
    }

    static async Task<string> ImportAI(Stream input, string filename)
    {
        filename = Path.GetFileName(filename);
        string extension = Path.GetExtension(filename).ToLowerInvariant();
        if (extension is not (".py" or ".zip")) throw new InvalidDataException(".py または .zip を選択してください。");
        using var bytes = new MemoryStream();
        await input.CopyToAsync(bytes);
        byte[] data = bytes.ToArray();
        string directory = Path.Combine(FileSystem.AppDataDirectory, "ai", Convert.ToHexString(SHA256.HashData(data)));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, Path.GetFileNameWithoutExtension(filename) + extension);
        await File.WriteAllBytesAsync(path, data);
        return path;
    }

    async Task Test(int[] indices)
    {
        if (testing != null || choosing) return;
        using var source = new CancellationTokenSource();
        testing = source;
        SetBusy(true);
        stop.IsVisible = true;
        var token = source.Token;
        try
        {
            foreach (int i in indices)
            {
                if (token.IsCancellationRequested) break;
                results[i].Text = "接続テスト中…"; results[i].TextColor = Gold;
                ModuleTestResult result;
                try
                {
                    var config = new SeatConfig((i + 1) % 4, draft[i].Module ?? EmbeddedModule.BasicId, [], AiSeatSetting.NormalizeName(names[i].Text, i + 1));
                    Func<IPlayerModule> factory;
                    if (EmbeddedModule.IsPython(draft[i].Module))
                    {
                        await PythonRuntime.PrepareAsync(token);
                        factory = () => new PythonModule(draft[i].Module!, Timeout, token);
                    }
                    else
                    {
                        using var stream = await FileSystem.OpenAppPackageFileAsync("basic.json");
                        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: token);
                        var strategy = json.RootElement.GetProperty("strategy").Clone();
                        factory = () => EmbeddedModule.Create(draft[i].Module, strategy);
                    }
                    result = await Task.Run(() => ModuleTest.Run(config, rules, Timeout, token, factory));
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { result = new("cancelled", "中止しました。", 0); }
                catch (Exception ex) { result = new("startup", ex.Message, 0); }
                results[i].Text = result.Code switch
                {
                    "ok" => $"成功　{result.Message}　{result.Milliseconds:N0} ms",
                    "cancelled" => result.Message,
                    _ => $"失敗 [{result.Code}]　{result.Message}"
                };
                results[i].TextColor = result.Code == "ok" ? Mint : result.Code == "cancelled" ? Gold : Red;
            }
        }
        finally
        {
            stop.IsVisible = false;
            testing = null;
            SetBusy(false);
        }
    }

    void SetBusy(bool busy)
    {
        testAll.IsEnabled = apply.IsEnabled = cancel.IsEnabled = !busy;
        for (int i = 0; i < seatCount; i++) names[i].IsEnabled = choose[i].IsEnabled = test[i].IsEnabled = !busy;
    }

    protected override bool OnBackButtonPressed()
    {
        if (testing != null) { testing.Cancel(); return true; }
        return choosing || base.OnBackButtonPressed();
    }
}
