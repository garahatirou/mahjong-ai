using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mahjong.Gui;

sealed partial class TableSurface : FrameworkElement
{
    const string Ink = "#102A2F", Cream = "#FFF4D8", Gold = "#F3CC7A", Mint = "#A9D3C6";
    static readonly Dictionary<string, SolidColorBrush> BrushesByColor = [];
    readonly Dictionary<string, ImageSource> images = [];
    readonly DrawingBrush grain;
    readonly RadialGradientBrush felt;
    readonly Typeface normal = new("Segoe UI, Yu Gothic UI, Meiryo");
    readonly Typeface bold = new(new FontFamily("Segoe UI, Yu Gothic UI, Meiryo"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    readonly Typeface title = new(new FontFamily("Yu Mincho, Meiryo"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    DrawingContext dc = null!;

    static SolidColorBrush ColorBrush(string color)
    {
        if (BrushesByColor.TryGetValue(color, out var cached)) return cached;
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        b.Freeze();
        return BrushesByColor[color] = b;
    }

    public TableSurface()
    {
        Width = 1360;
        Height = 860;
        Focusable = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        var blank = LoadTile("5z");
        foreach (var code in Tiles.Codes.Concat(["0m", "0p", "0s", "back"]))
            images.Add(code, code switch
            {
                "5z" => blank,
                "1s" => LoadTile(code),
                [_, 'p' or 's'] => SuitFace.Draw(code, blank),
                _ => LoadTile(code)
            });
        felt = new RadialGradientBrush(Color.FromRgb(33, 119, 100), Color.FromRgb(9, 61, 58)) { RadiusX = .74, RadiusY = .72 };
        felt.Freeze();
        var dots = new DrawingGroup();
        var random = new Random(47);
        using (var g = dots.Open())
            for (int i = 0; i < 2200; i++)
                g.DrawRectangle(ColorBrush(i % 2 == 0 ? "#09FFFFFF" : "#11001B12"), null,
                    new Rect(random.Next(96), random.Next(96), 1.4, 1));
        grain = new DrawingBrush(dots) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 96, 96), ViewportUnits = BrushMappingMode.Absolute };
        grain.Freeze();
    }

    internal static BitmapImage LoadTile(string code)
    {
        var image = new BitmapImage(new Uri($"pack://application:,,,/Mahjong.Gui;component/Tiles/{code}.png"));
        image.Freeze();
        return image;
    }

    internal ImageSource Face(string code) => images[code];

    void Box(double x, double y, double w, double h, string color, double radius = 0, string? stroke = null, double thick = 1)
        => dc.DrawRoundedRectangle(ColorBrush(color), stroke == null ? null : new Pen(ColorBrush(stroke), thick),
            new Rect(x, y, w, h), radius, radius);

    void Line(double x1, double y1, double x2, double y2, string color, double w = 1)
        => dc.DrawLine(new Pen(ColorBrush(color), w), new Point(x1, y1), new Point(x2, y2));

    void Dot(double x, double y, double radius, string color)
        => dc.DrawEllipse(ColorBrush(color), null, new Point(x, y), radius, radius);

    void Text(string s, double x, double y, double size, string color = Cream, bool strong = false,
        bool center = false, bool serif = false, double max = 0)
    {
        var t = new FormattedText(s, CultureInfo.GetCultureInfo("ja-JP"), FlowDirection.LeftToRight,
            serif ? title : strong ? bold : normal, size, ColorBrush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (max > 0) { t.MaxTextWidth = max; t.Trimming = TextTrimming.CharacterEllipsis; t.MaxLineCount = 1; }
        dc.DrawText(t, new Point(x - (center ? t.Width / 2 : 0), y - t.Height / 2));
    }

    void TileImage(string code, double x, double y, double width, double angle = 0, double opacity = 1)
    {
        double height = width * 300 / 216;
        if (angle != 0) dc.PushTransform(new RotateTransform(angle, x, y));
        if (opacity != 1) dc.PushOpacity(opacity);
        dc.DrawImage(Face(code), new Rect(x - width / 2, y - height / 2, width, height));
        if (opacity != 1) dc.Pop();
        if (angle != 0) dc.Pop();
    }

    void Field()
    {
        dc.DrawRectangle(felt, null, new Rect(0, 64, Width, 654));
        dc.DrawRectangle(grain, null, new Rect(0, 64, Width, 654));
        // Subtle interlocking arcs along the four felt corners.
        for (int i = 0; i < 4; i++)
        {
            double x = i % 2 == 0 ? 0 : Width, y = i < 2 ? 64 : 718;
            for (int r = 96; r <= 260; r += 18)
                dc.DrawEllipse(null, new Pen(ColorBrush("#105BD2A8"), 1.4), new Point(x, y), r, r);
        }
        Box(0, 0, Width, 65, "#0B2227");
        Line(0, 65, Width, 65, "#907848", 2);
        Box(0, 716, Width, 144, "#0C262B");
        Line(0, 716, Width, 716, "#977F52", 2);
        Line(0, 722, Width, 722, "#315052");
        dc.PushTransform(new RotateTransform(-18, 42, 32));
        Box(24, 14, 25, 35, "#194D42", 4, Gold, 1.5);
        dc.Pop();
        Box(38, 14, 25, 35, Gold, 4);
        Dot(50.5, 31, 5, "#A1342C");
        Text("四人麻雀", 80, 32, 26, Cream, serif: true);
        Line(210, 20, 210, 45, "#466365");
        Text("東南戦", 232, 32, 17, Gold, true);
        Text(spectator ? "AI 4席  ・  観戦" : "人間 1席  ・  AI 3席", 314, 32, 15, Mint);
        if (finished || result != null) return;
        SpeedControl(959, 32);
        Button("stop", "対局を中断", 1178, 13, 148, 39, Interrupt);
    }

    void SpeedControl(double x, double y)
    {
        Text("進行速度", x, y, 15, Mint);
        string label = Speed switch { PlaySpeed.Standard => "標準", PlaySpeed.Medium => "中速", _ => "高速" };
        Button("speed", label + "  ›", x + 77, y - 19, 107, 39, () =>
        {
            Speed = Speed switch { PlaySpeed.Standard => PlaySpeed.Medium, PlaySpeed.Medium => PlaySpeed.Fast, _ => PlaySpeed.Standard };
            SpeedChanged(Speed);
            InvalidateVisual();
        });
    }
}
