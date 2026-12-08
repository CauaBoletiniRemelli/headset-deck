using System.Windows;
using System.Windows.Media;

namespace HeadsetConfig.App;

/// <summary>Miniatura da janela do app desenhada num tema (claro, escuro ou dividido para "sistema").</summary>
public sealed class ThemePreview : FrameworkElement
{
    public static readonly DependencyProperty VariantProperty = DependencyProperty.Register(
        nameof(Variant), typeof(AppTheme), typeof(ThemePreview),
        new FrameworkPropertyMetadata(AppTheme.Light, FrameworkPropertyMetadataOptions.AffectsRender));

    public AppTheme Variant
    {
        get => (AppTheme)GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    private const double W = 200, H = 125;

    private sealed record Palette(Color Window, Color Stroke, Color Card, Color Subtle, Color Text, Color TextSecondary, Color Track, Color Thumb);

    private static readonly Palette Light = new(
        Rgb(0xF3F3F3), Rgb(0xE0E0E0), Rgb(0xFFFFFF), Rgb(0xEAEAEA), Rgb(0x1B1B1B), Rgb(0x6E6E6E), Rgb(0xC8C8C8), Rgb(0xFFFFFF));

    private static readonly Palette Dark = new(
        Rgb(0x202020), Rgb(0x3A3A3A), Rgb(0x2B2B2B), Rgb(0x2F2F2F), Rgb(0xFFFFFF), Rgb(0xBDBDBD), Rgb(0x5C5C5C), Rgb(0x454545));

    public ThemePreview()
    {
        Width = W;
        Height = H;
        SnapsToDevicePixels = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var accent = AccentColor();
        var frame = new RectangleGeometry(new Rect(0, 0, W, H), 6, 6);
        dc.PushClip(frame);

        if (Variant == AppTheme.Dark)
        {
            Draw(dc, Dark, accent);
        }
        else
        {
            Draw(dc, Light, accent);
            if (Variant == AppTheme.System)
            {
                // Metade escura em diagonal, como na escolha de tema do próprio Windows.
                var half = new PathGeometry([new PathFigure(new Point(125, 0),
                    [new LineSegment(new Point(W, 0), false), new LineSegment(new Point(W, H), false),
                     new LineSegment(new Point(75, H), false)], closed: true)]);
                dc.PushClip(half);
                Draw(dc, Dark, accent);
                dc.Pop();
            }
        }

        dc.Pop();
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)), 1), frame);
    }

    private static void Draw(DrawingContext dc, Palette p, Color accent)
    {
        var text = Brush(p.Text);
        var secondary = Brush(p.TextSecondary);
        var card = Brush(p.Card);
        var stroke = new Pen(Brush(p.Stroke), 1);
        var accentBrush = Brush(accent);

        dc.DrawRectangle(Brush(p.Window), null, new Rect(0, 0, W, H));

        // Barra lateral
        Line(dc, text, 8, 10, 30, 5);
        dc.DrawEllipse(Brush(Rgb(0x32CD32)), null, new Point(10, 21), 2, 2);
        Line(dc, secondary, 15, 19.5, 20, 3);
        dc.DrawRoundedRectangle(Brush(p.Subtle), null, new Rect(5, 32, 45, 11), 2, 2);
        dc.DrawRoundedRectangle(accentBrush, null, new Rect(6, 35, 2, 5), 1, 1);
        for (var i = 0; i < 3; i++) Line(dc, i == 0 ? text : secondary, 12, 36 + i * 14, 24, 3);
        dc.DrawRoundedRectangle(card, stroke, new Rect(6, 109, 43, 9), 2, 2);

        // Conteúdo
        Line(dc, text, 62, 9, 48, 7);

        dc.DrawRoundedRectangle(card, stroke, new Rect(62, 24, 130, 38), 4, 4);
        Line(dc, text, 68, 30, 36, 4);
        dc.DrawRoundedRectangle(Brush(p.Subtle), stroke, new Rect(174, 28, 12, 9), 2, 2);
        Slider(dc, p, accentBrush, 68, 49, 112, 0.62);

        dc.DrawRoundedRectangle(card, stroke, new Rect(62, 68, 130, 50), 4, 4);
        Line(dc, text, 68, 74, 28, 4);
        Line(dc, secondary, 68, 82, 70, 3);
        Slider(dc, p, accentBrush, 68, 95, 112, 0.5);
        Slider(dc, p, accentBrush, 68, 107, 112, 0.5);
    }

    private static void Slider(DrawingContext dc, Palette p, Brush accent, double x, double y, double width, double fraction)
    {
        dc.DrawRoundedRectangle(Brush(p.Track), null, new Rect(x, y - 1, width, 2), 1, 1);
        dc.DrawRoundedRectangle(accent, null, new Rect(x, y - 1, width * fraction, 2), 1, 1);
        var thumb = new Point(x + width * fraction, y);
        dc.DrawEllipse(Brush(p.Thumb), new Pen(Brush(p.Stroke), 1), thumb, 4, 4);
        dc.DrawEllipse(accent, null, thumb, 2.2, 2.2);
    }

    private static void Line(DrawingContext dc, Brush brush, double x, double y, double width, double height) =>
        dc.DrawRoundedRectangle(brush, null, new Rect(x, y, width, height), height / 2, height / 2);

    private static Color AccentColor()
    {
        try { return SystemColors.AccentColor; }
        catch (Exception) { return Rgb(0x0078D4); }
    }

    private static SolidColorBrush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
