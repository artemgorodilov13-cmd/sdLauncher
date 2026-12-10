using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GameLauncher;

/// <summary>
/// Слой салюта. Отдельный FrameworkElement, чтобы можно было положить его поверх любой сцены.
/// 2–3 залпа за показ окна, каждый залп — 14 частиц с параболой и затуханием.
/// Рисуется на одном DrawingVisual, кадр ~15 fps, пока элемент виден.
/// </summary>
public class FireworksLayer : FrameworkElement
{
    private const int ParticlesPerBurst = 14;
    private const double BurstLife = 1.8;      // сколько секунд живёт один залп
    private const double BurstPeriod = 6.0;    // между залпами
    private const double FirstBurstAt = 0.6;   // первый залп — почти сразу после старта

    private static readonly Color[] Palette =
    {
        Color.FromRgb(0xFF, 0xD2, 0x9E), Color.FromRgb(0xF0, 0x65, 0x95), Color.FromRgb(0xFF, 0xA9, 0x4D),
        Color.FromRgb(0xFF, 0xE1, 0x8A), Color.FromRgb(0xC8, 0x8A, 0xFF), Color.FromRgb(0x8A, 0xD8, 0xFF)
    };

    private readonly DrawingVisual _visual = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public FireworksLayer()
    {
        AddVisualChild(_visual);

        _timer.Interval = TimeSpan.FromMilliseconds(66);
        _timer.Tick += (_, _) => Render();

        Loaded += (_, _) => { _clock.Restart(); _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { if (!_timer.IsEnabled) _timer.Start(); }
            else _timer.Stop();
        };
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _visual;

    protected override Size MeasureOverride(Size available) => available;

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Render();
    }

    private void Render()
    {
        using var dc = _visual.RenderOpen();
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var t = _clock.Elapsed.TotalSeconds;

        // Сколько залпов должно успеть произойти к текущему моменту
        var burstIndex = (int)Math.Floor((t - FirstBurstAt) / BurstPeriod);
        if (burstIndex < 0) return;

        // Рисуем последние 2 залпа — чтобы «хвост» от предыдущего не обрывался резко
        for (int b = 0; b < 2; b++)
        {
            var id = burstIndex - b;
            if (id < 0) continue;

            var start = FirstBurstAt + id * BurstPeriod;
            var age = t - start;
            if (age < 0 || age > BurstLife) continue;

            DrawBurst(dc, id, age, w, h);
        }
    }

    private static void DrawBurst(DrawingContext dc, int id, double age, double w, double h)
    {
        var k = age / BurstLife;             // 0..1
        var alpha = 1 - k;                   // затухание

        // Позиция залпа — детерминированно от id
        var bx = w * (0.15 + Rand(id, 1, 1) * 0.7);
        var by = h * (0.15 + Rand(id, 1, 2) * 0.30);

        var baseColor = Palette[(int)(Rand(id, 1, 3) * Palette.Length) % Palette.Length];

        // Залп из двух цветов — верхний и нижний «слои» разлетаются разными оттенками
        var colorA = baseColor;
        var colorB = Palette[(int)(Rand(id, 1, 4) * Palette.Length) % Palette.Length];

        for (int i = 0; i < ParticlesPerBurst; i++)
        {
            var ang = Rand(id, i, 5) * Math.PI * 2;
            var spd = 70 + Rand(id, i, 6) * 90;
            var px = bx + Math.Cos(ang) * spd * age;
            var py = by + Math.Sin(ang) * spd * age + 55 * age * age; // гравитация
            var r = 2.2 + Rand(id, i, 7) * 1.4;
            var c = i % 2 == 0 ? colorA : colorB;

            var brush = new SolidColorBrush(Color.FromArgb((byte)(220 * alpha), c.R, c.G, c.B));
            brush.Freeze();
            dc.DrawEllipse(brush, null, new Point(px, py), r, r);
        }
    }

    // Детерминированный рандом, тот же принцип, что в CityCanvas
    private static double Rand(int seed, int a, int b)
    {
        unchecked
        {
            uint h = (uint)seed * 2654435761u ^ (uint)a * 40503u ^ (uint)b * 9973u;
            h ^= h >> 13;
            h *= 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFF) / 65535.0;
        }
    }
}