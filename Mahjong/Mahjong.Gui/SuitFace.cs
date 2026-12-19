using System.Windows;
using System.Windows.Media;

namespace Mahjong.Gui;

// Coordinates are in the 216 x 300 tile frame. The ivory face ends above the green foot.
static class SuitFace
{
    static readonly Brush Jade = Ink(16, 105, 72);
    static readonly Brush Navy = Ink(27, 55, 106);
    static readonly Brush Red = Ink(180, 34, 47);
    static readonly Brush Ivory = Ink(255, 249, 232);

    static Brush Ink(byte r, byte g, byte b)
    {
        var ink = new SolidColorBrush(Color.FromRgb(r, g, b));
        ink.Freeze();
        return ink;
    }

    public static DrawingImage Draw(string code, ImageSource blank)
    {
        var face = new DrawingGroup();
        using (var g = face.Open())
        {
            g.DrawImage(blank, new Rect(0, 0, 216, 300));
            if (code[1] == 'p') Circles(g, code[0]);
            else Bamboo(g, code[0]);
        }
        var image = new DrawingImage(face);
        image.Freeze();
        return image;
    }

    static void Circles(DrawingContext g, char rank)
    {
        void Pip(double x, double y, Brush ink, double radius = 25)
        {
            var center = new Point(x, y);
            g.DrawEllipse(ink, null, center, radius, radius);
            g.DrawEllipse(Ivory, null, center, radius * .81, radius * .81);
            g.DrawEllipse(ink, null, center, radius * .69, radius * .69);
            for (int i = 0; i < 5; i++)
            {
                g.PushTransform(new RotateTransform(72 * i, x, y));
                g.DrawEllipse(Ivory, null, new Point(x, y - radius * .43), radius * .105, radius * .17);
                g.Pop();
            }
        }

        void Pair(double y, Brush left, Brush right, double radius = 28)
        {
            Pip(67, y, left, radius);
            Pip(149, y, right, radius);
        }

        switch (rank)
        {
            case '1':
                g.DrawEllipse(Navy, null, new Point(108, 137), 83, 83);
                g.DrawEllipse(Ivory, null, new Point(108, 137), 76, 76);
                for (int i = 0; i < 12; i++)
                {
                    g.PushTransform(new RotateTransform(30 * i, 108, 137));
                    g.DrawEllipse(Navy, null, new Point(108, 81), 11, 16);
                    g.DrawEllipse(Ivory, null, new Point(108, 81), 4, 8);
                    g.Pop();
                }
                Pip(108, 137, Red, 38);
                break;
            case '2':
                Pip(108, 86, Jade, 43);
                Pip(108, 188, Navy, 43);
                break;
            case '3':
                Pip(65, 65, Jade, 32);
                Pip(108, 137, Red, 32);
                Pip(151, 209, Navy, 32);
                break;
            case '4':
                Pair(83, Jade, Navy, 32);
                Pair(191, Navy, Jade, 32);
                break;
            case '5':
            case '0':
                Brush a = rank == '0' ? Red : Navy, b = rank == '0' ? Red : Jade;
                Pair(67, a, b);
                Pip(108, 137, Red, 28);
                Pair(207, b, a);
                break;
            case '6':
            case '7':
                if (rank == '6') Pair(62, Navy, Navy);
                else
                {
                    Pip(54, 52, Navy);
                    Pip(108, 68, Navy);
                    Pip(162, 84, Navy);
                }
                Pair(143, Red, Red);
                Pair(211, Red, Red);
                break;
            case '8':
                foreach (int y in new[] { 50, 108, 166, 224 }) Pair(y, Jade, Navy, 25);
                break;
            case '9':
                foreach (int x in new[] { 53, 108, 163 })
                {
                    Pip(x, 67, Jade);
                    Pip(x, 137, Red);
                    Pip(x, 207, Navy);
                }
                break;
            default: throw new ArgumentOutOfRangeException(nameof(rank));
        }
    }

    static void Bamboo(DrawingContext g, char rank)
    {
        void Stick(double x, double y, double height, Brush? color = null, double angle = 0)
        {
            var ink = color ?? Jade;
            double width = Math.Min(34, height * .45);
            g.PushTransform(new RotateTransform(angle, x, y));
            void Bar(double cx, double cy, double w, double h) =>
                g.DrawRoundedRectangle(ink, null, new Rect(cx - w / 2, cy - h / 2, w, h), 2, 2);
            foreach (int side in new[] { -1, 1 })
            {
                Bar(x + side * width * .218, y, width * .28, height * .92);
                Bar(x, y + side * height * .43, width, height * .14);
            }
            Bar(x, y, width * .87, height * .13);
            g.Pop();
        }

        void Row(int y, int height)
        {
            Stick(55, y, height);
            Stick(108, y, height);
            Stick(161, y, height);
        }

        switch (rank)
        {
            case '2':
                Stick(108, 82, 92);
                Stick(108, 192, 92);
                break;
            case '3':
                Stick(108, 82, 88);
                Stick(65, 192, 88);
                Stick(151, 192, 88);
                break;
            case '4':
            case '5':
            case '0':
                foreach (int x in new[] { 55, 161 })
                {
                    var ink = rank == '0' ? Red : Jade;
                    Stick(x, 82, 88, ink);
                    Stick(x, 192, 88, ink);
                }
                if (rank != '4') Stick(108, 137, 88, Red);
                break;
            case '6':
                Row(82, 88);
                Row(192, 88);
                break;
            case '7':
                Stick(108, 59, 55, Red);
                Row(130, 62);
                Row(208, 62);
                break;
            case '8':
                // Vertical outer strokes and two inward diagonals in each half.
                foreach (int half in new[] { -1, 1 })
                foreach (int side in new[] { -1, 1 })
                {
                    Stick(108 + side * 66, 137 + half * 56, 82);
                    Stick(108 + side * 24, 137 + half * 56, 80, Jade, side * half * 25);
                }
                break;
            case '9':
                foreach (int y in new[] { 62, 137, 212 })
                {
                    Stick(55, y, 62);
                    Stick(108, y, 62, Red);
                    Stick(161, y, 62);
                }
                break;
            default: throw new ArgumentOutOfRangeException(nameof(rank));
        }
    }
}
