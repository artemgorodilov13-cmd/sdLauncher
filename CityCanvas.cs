using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GameLauncher;

/// <summary>
/// «Живой город». Каждая игра это здание: высота по часам, горящие окна у недавно игравшихся,
/// плющ у заброшенных, стройка с краном у ещё не запускавшихся.
///
/// Город живёт по реальному времени: день и ночь, рассвет и закат, солнце и луна, звёзды, облака,
/// дождь или снег, машины на улице, а в грозу — вспышки молний.
///
/// Чтобы это было лёгким для слабого ПК, сцена разбита на пять слоёв (DrawingVisual):
///   небо    — перерисовывается кадрами (звёзды, облака, солнце/луна, вспышка неба)
///   город   — здания и земля, перерисовывается редко (данные, масштаб, смена освещения)
///   молния  — зигзаг поверх зданий, но под осадками, перерисовывается кадрами
///   эффекты — осадки и машины, перерисовывается кадрами
///   интерфейс — подсветка и подсказка, перерисовывается при наведении
/// Анимация идёт ~15 кадров/с и только когда вкладка видна, окно не свёрнуто и анимация включена.
/// </summary>
public class CityCanvas : FrameworkElement
{
    private const double Slot = 96;          // место под одно здание вместе с промежутком
    private const double BuildW = 68;        // ширина здания
    private const double SidePad = 40;       // отступ по краям города
    private const double GroundH = 64;       // высота «земли» (под ней подписи)
    private const double MinBuildH = 46;
    private const double AbandonedDays = 30; // сколько дней без игры, чтобы здание заросло
    private const double Sunrise = 6.5;      // условные восход и закат (не зависят от сезона)
    private const double Sunset = 19.5;

    public const double MinZoom = 0.15;

    private enum Wx { Clear, Cloudy, Rain, Snow, Thunder }

    private struct Env
    {
        public double Hour;       // время суток 0..24
        public double Daylight;   // 0 = ночь, 1 = день
        public double Glow;       // свечение заката и рассвета 0..1
        public double Overcast;   // облачность 0..1
        public Wx Weather;
        public double Lightning;  // 0..1, яркость вспышки в текущем кадре
        public int LightningSeed; // seed для зигзага; 0 — молнии нет
    }

    // Цвета, зависящие от времени суток; собираются один раз при перерисовке города
    private sealed class Look
    {
        public double Day, LampOn;
        public Brush Ground = null!, Curb = null!, Lit1 = null!, Lit2 = null!, Unlit = null!;
    }

    private static readonly Typeface Face = new("Segoe UI");
    private static readonly Typeface FaceBold =
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static readonly Color BaseDark = Color.FromRgb(0x1E, 0x22, 0x2B);
    private static readonly Color[] Hues =
    {
        Color.FromRgb(0x5B, 0x8C, 0xFF), Color.FromRgb(0xF0, 0x65, 0x95), Color.FromRgb(0x20, 0xC9, 0x97),
        Color.FromRgb(0xFF, 0xA9, 0x4D), Color.FromRgb(0x97, 0x75, 0xFA), Color.FromRgb(0x22, 0xB8, 0xCF)
    };

    private static readonly Brush IvyA = Solid(Color.FromRgb(0x2F, 0x7D, 0x4F));
    private static readonly Brush IvyB = Solid(Color.FromRgb(0x1F, 0x5A, 0x39));
    private static readonly Brush GoldBrush = Solid(Color.FromRgb(255, 200, 60));
    private static readonly Brush LabelBrush = Solid(Color.FromRgb(0x8A, 0x91, 0xA3));
    private static readonly Brush HoursBrush = Solid(Color.FromRgb(0xB8, 0xC4, 0xFF));
    private static readonly Brush WhiteBrush = Solid(Colors.White);
    private static readonly Brush RedBrush = Solid(Color.FromRgb(0xFF, 0x5A, 0x5A));
    private static readonly Brush SiteBrush = Solid(Color.FromRgb(0x3A, 0x3F, 0x4B));
    private static readonly Brush CraneBrush = Solid(Color.FromRgb(0xF5, 0x9F, 0x00));
    private static readonly Brush HazardBrush = Solid(Color.FromRgb(0xF5, 0xC5, 0x18));
    private static readonly Brush PanelBrush = Solid(Color.FromArgb(240, 0x1E, 0x22, 0x2B));
    private static readonly Brush HoverFill = Solid(Color.FromArgb(28, 255, 255, 255));
    private static readonly Brush SnowBrush = Solid(Color.FromArgb(220, 255, 255, 255));
    private static readonly Brush WheelBrush = Solid(Color.FromRgb(0x0B, 0x0D, 0x12));
    private static readonly Brush HeadBrush = Solid(Color.FromRgb(0xFF, 0xF1, 0xB0));
    private static readonly Brush HeadGlow = Solid(Color.FromArgb(55, 255, 240, 170));

    private static readonly Brush[] CarBody = Hues.Select(c => (Brush)Solid(Mix(c, Colors.Black, 0.2))).ToArray();
    private static readonly Brush[] CarCabin = Hues.Select(c => (Brush)Solid(Mix(c, Colors.Black, 0.55))).ToArray();

    // 16 заранее созданных кистей разной прозрачности для мерцающих звёзд (чтобы не создавать их каждый кадр)
    private static readonly Brush[] StarBrushes = Enumerable.Range(0, 16)
        .Select(i => (Brush)Solid(Color.FromArgb((byte)(i * 17), 225, 232, 255))).ToArray();

    private static readonly Pen HoverPen = MakePen(Color.FromRgb(0x4C, 0x7B, 0xF4), 1.5);
    private static readonly Pen PanelPen = MakePen(Color.FromRgb(0x4C, 0x7B, 0xF4), 1);
    private static readonly Pen RopePen = MakePen(Color.FromRgb(0xB8, 0xBF, 0xCC), 1);
    private static readonly Pen RainPen = MakePen(Color.FromArgb(150, 170, 190, 225), 1);

    private readonly DrawingVisual _sky = new();
    private readonly DrawingVisual _city = new();
    private readonly DrawingVisual _bolt = new();
    private readonly DrawingVisual _fx = new();
    private readonly DrawingVisual _ui = new();

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private int _tick;
    private double _cityDay = -1; // с каким освещением нарисован город

    private Window? _window;
    private ScrollViewer? _scroll;

    private List<GameItem> _games = new();
    private Rect[] _hit = Array.Empty<Rect>(); // зоны наведения (в координатах города), по индексам _games
    private int _hover = -1;
    private double _zoom = 1;

    public CityCanvas()
    {
        SnapsToDevicePixels = true;
        AddVisualChild(_sky);
        AddVisualChild(_city);
        AddVisualChild(_bolt);
        AddVisualChild(_fx);
        AddVisualChild(_ui);

        _timer.Tick += OnTick;
        IsVisibleChanged += (_, _) => UpdateTimer();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window != null) _window.StateChanged += (_, _) => UpdateTimer();
            UpdateTimer();
        };
    }

    protected override int VisualChildrenCount => 5;

    protected override Visual GetVisualChild(int index) => index switch
    {
        0 => _sky,
        1 => _city,
        2 => _bolt,
        3 => _fx,
        4 => _ui,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    // ----- Публичное -----

    /// <summary>
    /// Масштаб 0.15..1. Город уменьшается целиком, как картинка: порядок и расположение зданий
    /// не меняются, никакой перестановки или пересчёта рядов нет.
    /// </summary>
    public double Zoom
    {
        get => _zoom;
        set
        {
            value = Math.Clamp(value, MinZoom, 1.0);
            if (Math.Abs(value - _zoom) < 0.0001) return;
            _zoom = value;
            _hover = -1;
            InvalidateMeasure();
            RenderAll();
        }
    }

    /// <summary>Ширина всего города при масштабе 1.</summary>
    public double ContentWidth => SidePad * 2 + Math.Max(1, _games.Count) * Slot;

    /// <summary>Масштаб, при котором весь город помещается в окно шириной viewportWidth.</summary>
    public double FitZoom(double viewportWidth) => Math.Clamp(viewportWidth / ContentWidth, MinZoom, 1.0);

    /// <summary>Нужен, чтобы осадки, облака, солнце и молния рисовались только в видимой части и «ехали» при прокрутке.</summary>
    public void AttachViewport(ScrollViewer scroll)
    {
        _scroll = scroll;
        scroll.ScrollChanged += (_, _) =>
        {
            if (_timer.IsEnabled && CitySettings.Animate) return; // перерисуется на ближайшем кадре
            RenderSky();
            RenderBolt();
            RenderFx();
        };
    }

    /// <summary>Вызывается после смены настроек времени, погоды или анимации.</summary>
    public void RefreshLook()
    {
        UpdateTimer();
        RenderAll();
    }

    /// <summary>Самые высокие здания в центре, дальше по убыванию в обе стороны.</summary>
    public void SetGames(IEnumerable<GameItem> games)
    {
        var sorted = games.OrderByDescending(g => g.TotalSeconds).ThenBy(g => g.Name).ToList();

        var left = new List<GameItem>();
        var right = new List<GameItem>();
        for (int i = 1; i < sorted.Count; i++)
            (i % 2 == 1 ? right : left).Add(sorted[i]);
        left.Reverse();

        _games = new List<GameItem>(left);
        if (sorted.Count > 0) _games.Add(sorted[0]);
        _games.AddRange(right);

        _hover = -1;
        _hit = Array.Empty<Rect>();
        InvalidateMeasure();
        RenderAll();
    }

    // ----- Размер и мышь -----

    // Ширина зависит от числа игр и масштаба: если город шире окна, его можно прокручивать
    protected override Size MeasureOverride(Size available)
    {
        var h = double.IsInfinity(available.Height) ? 420 : available.Height;
        return new Size(ContentWidth * _zoom, h);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        RenderAll();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        // из экранных координат в «городские» (город масштабирован и прижат к низу)
        var lp = new Point(p.X / _zoom, (p.Y - ActualHeight * (1 - _zoom)) / _zoom);

        var idx = -1;
        for (int i = 0; i < _hit.Length; i++)
        {
            // зона наведения шире здания на весь его слот, чтобы при отдалении было легко попасть
            if (Rect.Inflate(_hit[i], 13, 0).Contains(lp)) { idx = i; break; }
        }
        SetHover(idx);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(-1);
    }

    private void SetHover(int index)
    {
        if (index == _hover) return;
        _hover = index;
        RenderUi();
    }

    // ----- Таймер анимации -----

    private double EffectiveZoom => _games.Count == 0 ? 1.0 : _zoom;

    // Анимация идёт, только пока её видно. Если она выключена, картинка просто обновляется раз в полминуты
    // (на случай рассвета или заката).
    private void UpdateTimer()
    {
        var visible = IsVisible && _window?.WindowState != WindowState.Minimized;
        var run = visible;

        _timer.Interval = CitySettings.Animate ? TimeSpan.FromMilliseconds(66) : TimeSpan.FromSeconds(30);

        if (run && !_timer.IsEnabled) _timer.Start();
        else if (!run && _timer.IsEnabled) _timer.Stop();

        if (visible) RenderAll();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!CitySettings.Animate)
        {
            RenderAll();
            return;
        }

        RenderSky();
        RenderBolt();
        RenderFx();

        // Здания перерисовываем только когда заметно изменился свет (рассвет, закат), примерно раз в секунду
        if (++_tick % 15 == 0 && Math.Abs(GetEnv().Daylight - _cityDay) > 0.01)
            RenderCity();
    }

    private void RenderAll()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        RenderSky();
        RenderCity();
        RenderBolt();
        RenderFx();
        RenderUi();
    }

    // ----- Время суток и погода -----

    private Env GetEnv()
    {
        var now = DateTime.Now;
        var hour = CitySettings.Time switch
        {
            TimeMode.Day => 13.0,
            TimeMode.Night => 1.0,
            _ => now.Hour + now.Minute / 60.0 + now.Second / 3600.0
        };

        // Высота солнца над горизонтом: отрицательная ночью
        var sunH = Math.Sin(Math.PI * (hour - Sunrise) / (Sunset - Sunrise));
        var wx = ResolveWeather(now);
        var overcast = wx switch
        {
            Wx.Clear => 0.0,
            Wx.Cloudy => 0.5,
            Wx.Rain => 0.8,
            Wx.Snow => 0.6,
            Wx.Thunder => 0.9
        };

        // Гроза: вспышка раз в ~6 секунд, длится 0.28 сек. Детерминированно по времени,
        // чтобы перерисовка в одном кадре давала ту же молнию.
        double lightning = 0;
        int lightningSeed = 0;
        if (wx == Wx.Thunder)
        {
            var t = _clock.Elapsed.TotalSeconds;
            var slot = Math.Floor(t / 6.0);
            if (Rand((int)slot, 7, 13) < 0.55)
            {
                var offset = Rand((int)slot, 8, 21) * 5.0;
                var since = t - (slot * 6.0 + offset);
                if (since >= 0 && since < 0.28)
                {
                    var k = since / 0.28;
                    lightning = Math.Sin(k * Math.PI) * (1 - k * 0.5);
                    lightningSeed = (int)slot;
                }
            }
        }

        return new Env
        {
            Hour = hour,
            Daylight = Smooth(-0.10, 0.30, sunH),
            Glow = Math.Clamp(1 - Math.Abs(sunH - 0.02) / 0.22, 0, 1) * (1 - overcast * 0.7),
            Overcast = overcast,
            Weather = wx,
            Lightning = lightning,
            LightningSeed = lightningSeed
        };
    }

    // Авто-погода придумывается по дате: настоящей погоды лаунчер не знает (интернет ему не нужен).
    // Она не меняется в течение полудня, а завтра будет другой. Зимой осадки это снег, в остальные месяцы дождь.
    private static Wx ResolveWeather(DateTime now)
    {
        switch (CitySettings.Weather)
        {
            case WeatherMode.Clear: return Wx.Clear;
            case WeatherMode.Cloudy: return Wx.Cloudy;
            case WeatherMode.Rain: return Wx.Rain;
            case WeatherMode.Snow: return Wx.Snow;
            case WeatherMode.Thunder: return Wx.Thunder;
        }

        var seed = now.Year * 1000 + now.DayOfYear * 2 + (now.Hour >= 12 ? 1 : 0);
        var roll = Rand(seed, 11, 22);
        var winter = now.Month is 11 or 12 or 1 or 2 or 3;
        var precip = winter ? 0.28 : 0.20;

        if (roll < precip) return winter ? Wx.Snow : Wx.Rain;
        if (roll < precip + 0.30) return Wx.Cloudy;
        return Wx.Clear;
    }

    // Видимая часть города в координатах элемента
    private (double X0, double X1) View()
    {
        if (_scroll == null || _scroll.ViewportWidth <= 0) return (0, ActualWidth);
        var x0 = Math.Min(_scroll.HorizontalOffset, ActualWidth);
        return (x0, Math.Min(ActualWidth, x0 + _scroll.ViewportWidth));
    }

    // ----- Слой неба: градиент, звёзды, солнце/луна, облака, вспышка -----

    private void RenderSky()
    {
        using var dc = _sky.RenderOpen();
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var env = GetEnv();
        var s = EffectiveZoom;
        var groundScreen = h - GroundH * s;
        var (vx0, vx1) = View();
        var vw = Math.Max(1, vx1 - vx0);
        var t = _clock.Elapsed.TotalSeconds;
        var d = env.Daylight;

        // Градиент неба: ночь, день, тёплое свечение на закате и рассвете, серый цвет при облачности
        var top = Mix(C(0x0A, 0x0D, 0x14), C(0x3E, 0x7C, 0xC8), d);
        var bottom = Mix(C(0x1D, 0x23, 0x38), C(0xA9, 0xD3, 0xF2), d);
        bottom = Mix(bottom, C(0xFF, 0x8A, 0x5B), env.Glow * 0.75);
        top = Mix(top, C(0x3A, 0x2F, 0x6B), env.Glow * 0.35);
        var grey = Mix(C(0x15, 0x18, 0x20), C(0x8E, 0x99, 0xA8), d);
        top = Mix(top, grey, env.Overcast * 0.7);
        bottom = Mix(bottom, grey, env.Overcast * 0.6);

        // Гроза: небо темнее и с фиолетовым оттенком
        if (env.Weather == Wx.Thunder)
        {
            top = Mix(top, C(0x0A, 0x08, 0x18), 0.65);
            bottom = Mix(bottom, C(0x2A, 0x22, 0x40), 0.55);
        }

        var gradient = new LinearGradientBrush(top, bottom, 90);
        gradient.Freeze();
        dc.DrawRectangle(gradient, null, new Rect(0, 0, w, h)); // заодно делает весь элемент доступным для мыши

        // Звёзды: только ночью и в ясную погоду, слегка мерцают. В грозу почти не видны.
        var starVis = (1 - d) * (1 - env.Overcast * 0.85);
        if (env.Weather == Wx.Thunder) starVis *= 0.15;
        if (starVis > 0.03)
        {
            var n = (int)Math.Min(170, 60 + vw / 12);
            for (int i = 0; i < n; i++)
            {
                var x = vx0 + Rand(1, i, 1) * vw;
                var y = Rand(1, i, 2) * groundScreen * 0.72;
                var twinkle = 0.65 + 0.35 * Math.Sin(t * (0.8 + Rand(1, i, 3) * 2.2) + Rand(1, i, 4) * 6.28);
                var level = (int)(starVis * (0.35 + 0.65 * Rand(1, i, 5)) * twinkle * 15);
                if (level <= 0) continue;

                var r = 0.6 + Rand(1, i, 6) * 0.9;
                dc.DrawEllipse(StarBrushes[Math.Min(15, level)], null, new Point(x, y), r, r);
            }
        }

        // Солнце днём, луна ночью: идут по дуге через видимую часть неба
        var dayLen = Sunset - Sunrise;
        var sunUp = env.Hour >= Sunrise && env.Hour <= Sunset;
        double frac;
        if (sunUp)
        {
            frac = (env.Hour - Sunrise) / dayLen;
        }
        else
        {
            var tt = env.Hour >= Sunset ? env.Hour - Sunset : env.Hour + 24 - Sunset;
            frac = tt / (24 - dayLen);
        }
        var cx = vx0 + vw * (0.08 + 0.84 * frac);
        var cy = groundScreen - 8 - groundScreen * 0.7 * Math.Sin(Math.PI * frac);

        if (sunUp)
        {
            dc.PushOpacity(1 - env.Overcast * 0.75);
            dc.DrawEllipse(Solid(Color.FromArgb(28, 255, 220, 120)), null, new Point(cx, cy), 46, 46);
            dc.DrawEllipse(Solid(Color.FromArgb(50, 255, 220, 120)), null, new Point(cx, cy), 30, 30);
            dc.DrawEllipse(Solid(C(0xFF, 0xE6, 0x8C)), null, new Point(cx, cy), 17, 17);
            dc.Pop();
        }
        else
        {
            dc.PushOpacity(1 - env.Overcast * 0.7);
            dc.DrawEllipse(Solid(Color.FromArgb(30, 200, 215, 255)), null, new Point(cx, cy), 28, 28);
            dc.DrawEllipse(Solid(C(0xEB, 0xF0, 0xFF)), null, new Point(cx, cy), 13, 13);
            var crater = Solid(C(0xC8, 0xD0, 0xE6));
            dc.DrawEllipse(crater, null, new Point(cx - 4, cy - 3), 3, 3);
            dc.DrawEllipse(crater, null, new Point(cx + 4, cy + 4), 2.2, 2.2);
            dc.Pop();
        }

        // Облака плывут вправо и медленнее прокручиваются вместе с городом (параллакс)
        var cloudCount = env.Weather switch
        {
            Wx.Clear => 3,
            Wx.Cloudy => 8,
            Wx.Rain => 10,
            Wx.Snow => 8,
            Wx.Thunder => 11,
            _ => 8
        };
        var cloudColor = Mix(C(0x2B, 0x33, 0x4A), Colors.White, d);
        cloudColor = Mix(cloudColor, Mix(C(0x20, 0x24, 0x30), C(0x9A, 0xA3, 0xB0), d), env.Overcast * 0.8);
        var cloudBrush = Solid(cloudColor);
        var cloudAlpha = env.Weather == Wx.Clear ? 0.45 : 0.7;
        var span = vw + 400;

        for (int i = 0; i < cloudCount; i++)
        {
            var speed = 6 + Rand(2, i, 1) * 10;
            var xv = Mod(Rand(2, i, 2) * span + t * speed - vx0 * 0.3, span) - 200;
            var y = 20 + Rand(2, i, 3) * groundScreen * 0.35;
            var sc = 0.7 + Rand(2, i, 4) * 0.9;

            dc.PushOpacity(cloudAlpha); // прозрачность на всё облако целиком, чтобы овалы не темнели в местах наложения
            DrawCloud(dc, cloudBrush, vx0 + xv, y, sc);
            dc.Pop();
        }

        // Вспышка неба в грозу — поверх всего слоя неба
        if (env.Lightning > 0.01)
        {
            var flash = Solid(Color.FromArgb((byte)(env.Lightning * 210), 0xDD, 0xE6, 0xFF));
            dc.DrawRectangle(flash, null, new Rect(0, 0, w, h));
        }
    }

    private static void DrawCloud(DrawingContext dc, Brush b, double x, double y, double s)
    {
        dc.DrawEllipse(b, null, new Point(x, y), 34 * s, 11 * s);
        dc.DrawEllipse(b, null, new Point(x + 20 * s, y - 7 * s), 22 * s, 12 * s);
        dc.DrawEllipse(b, null, new Point(x - 22 * s, y + 1 * s), 22 * s, 9 * s);
        dc.DrawEllipse(b, null, new Point(x + 2 * s, y - 10 * s), 18 * s, 10 * s);
    }

    // ----- Слой города: земля, фонари, здания -----

    private void RenderCity()
    {
        using var dc = _city.RenderOpen();
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var env = GetEnv();
        _cityDay = env.Daylight;
        var look = MakeLook(env.Daylight);

        _hit = new Rect[_games.Count];

        if (_games.Count == 0)
        {
            dc.DrawRectangle(look.Ground, null, new Rect(0, h - GroundH, w, GroundH));
            dc.DrawRectangle(look.Curb, null, new Rect(0, h - GroundH, w, 2));

            var empty = Text(Loc.T("CityEmpty"), 14, LabelBrush, dpi);
            empty.MaxTextWidth = Math.Max(50, Math.Min(w - 40, 420));
            empty.TextAlignment = TextAlignment.Center;
            dc.DrawText(empty, new Point((w - empty.MaxTextWidth) / 2, h - GroundH - 80));
            return;
        }

        // Масштаб: город уменьшается целиком и прижимается к низу окна, сверху остаётся небо
        var s = _zoom;
        dc.PushTransform(new TranslateTransform(0, h * (1 - s)));
        dc.PushTransform(new ScaleTransform(s, s));

        var lw = w / s; // ширина экрана в координатах города
        var ground = h - GroundH;
        dc.DrawRectangle(look.Ground, null, new Rect(0, ground, lw, GroundH));
        dc.DrawRectangle(look.Curb, null, new Rect(0, ground, lw, 2));

        var showLabels = s >= 0.75; // при сильном отдалении подписи слишком мелкие, их заменяет подсказка
        var now = DateTime.Now;
        var maxSec = _games.Max(g => (double)g.TotalSeconds);
        var maxH = Math.Max(110, ground - 120); // сверху оставляем место под звезду и подсказку
        var startX = Math.Max(SidePad, (lw - _games.Count * Slot) / 2);

        // Уличные фонари между зданиями, горят в темноте
        Brush? lampGlow = look.LampOn > 0.02 ? Solid(Color.FromArgb((byte)(45 * look.LampOn), 255, 216, 122)) : null;
        Brush? lampBulb = look.LampOn > 0.02 ? Solid(Color.FromArgb((byte)(255 * look.LampOn), 255, 216, 122)) : null;
        for (int i = 0; i <= _games.Count; i += 2)
        {
            var lx = startX + i * Slot;
            dc.DrawRectangle(look.Curb, null, new Rect(lx - 1, ground - 20, 2, 20));
            if (lampGlow != null && lampBulb != null)
            {
                dc.DrawEllipse(lampGlow, null, new Point(lx, ground - 22), 7, 7);
                dc.DrawEllipse(lampBulb, null, new Point(lx, ground - 22), 2.5, 2.5);
            }
        }

        for (int i = 0; i < _games.Count; i++)
            DrawBuilding(dc, i, startX + i * Slot, ground, maxH, maxSec, now, dpi, showLabels, look);

        dc.Pop(); // масштаб
        dc.Pop(); // сдвиг
    }

    private static Look MakeLook(double d) => new()
    {
        Day = d,
        LampOn = 1 - Smooth(0.25, 0.6, d),
        Ground = Solid(Mix(C(0x11, 0x14, 0x1B), C(0x3B, 0x42, 0x52), d)),
        Curb = Solid(Mix(C(0x2A, 0x2F, 0x3B), C(0x5A, 0x62, 0x75), d)),
        // Днём окна отражают небо: «горящие» и «тёмные» почти не различаются, у стекла лишь лёгкий разброс оттенка
        Unlit = Solid(Mix(C(0x14, 0x17, 0x21), C(0x6E, 0x8F, 0xB8), d)),
        Lit1 = Solid(Mix(C(0xFF, 0xD8, 0x7A), C(0x86, 0xA6, 0xCC), d * 0.9)),
        Lit2 = Solid(Mix(C(0xFF, 0xB8, 0x4D), C(0x7C, 0x9C, 0xC2), d * 0.9)),
    };

    private void DrawBuilding(DrawingContext dc, int index, double slotX, double ground, double maxH,
                              double maxSec, DateTime now, double dpi, bool showLabels, Look look)
    {
        var g = _games[index];
        var x = slotX + (Slot - BuildW) / 2;
        var hash = StableHash(g.Name);

        var isNew = g.TotalSeconds == 0;
        var idle = g.LastPlayed is null ? 0 : Math.Max(0, (now - g.LastPlayed.Value).TotalDays);
        var abandoned = !isNew && idle >= AbandonedDays;

        double top;

        if (isNew)
        {
            top = DrawSite(dc, x, ground);
        }
        else
        {
            // Корень сглаживает разницу: игра на 2 часа не превращается в точку рядом с игрой на 500
            var bh = MinBuildH + (maxH - MinBuildH) * Math.Sqrt(g.TotalSeconds / maxSec);
            var bTop = ground - bh;

            var hue = Hues[hash % Hues.Length];
            var body = Mix(BaseDark, hue, abandoned ? 0.16 : 0.36);
            body = Mix(body, Mix(hue, Colors.White, abandoned ? 0.12 : 0.32), look.Day * 0.65); // днём здания светлее
            var bodyBrush = Solid(body);
            var darkBrush = Solid(Mix(body, Colors.Black, 0.4));

            dc.DrawRectangle(bodyBrush, null, new Rect(x, bTop, BuildW, bh));
            dc.DrawRectangle(darkBrush, null, new Rect(x + BuildW - 8, bTop, 8, bh)); // тень справа
            top = DrawRoof(dc, (hash >> 3) % 4, x, bTop, bodyBrush, darkBrush);

            // Окна: у недавно запускавшейся игры светятся почти все, у заброшенной почти ни одного.
            // Днём свет почти не виден, зато ночью город сияет.
            var lit = (abandoned ? 0.03 : idle < 7 ? 0.8 : 0.5) * (0.15 + 0.85 * (1 - look.Day));
            var rows = Math.Max(1, (int)((bh - 28) / 17));
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    var on = Rand(hash, r, c) < lit;
                    var brush = !on ? look.Unlit : Rand(hash, c, r + 99) < 0.5 ? look.Lit1 : look.Lit2;
                    dc.DrawRectangle(brush, null, new Rect(x + 8 + c * 14.67, bTop + 12 + r * 17, 8, 9));
                }
            }
            dc.DrawRectangle(abandoned ? look.Unlit : look.Lit2, null, new Rect(x + 24, ground - 16, 12, 16)); // дверь

            if (abandoned) DrawIvy(dc, x, ground, bh, bTop, hash, idle);
        }

        _hit[index] = new Rect(x - 3, top, BuildW + 6, ground - top);

        if (g.IsFavorite)
        {
            var star = Text("★", 18, GoldBrush, dpi);
            dc.DrawText(star, new Point(x + BuildW / 2 - star.Width / 2, top - 26));
        }

        if (!showLabels) return;

        // Подписи под зданием: название и время
        var name = Text(g.Name, 12, LabelBrush, dpi);
        name.MaxTextWidth = Slot - 8;
        name.MaxLineCount = 1;
        name.Trimming = TextTrimming.CharacterEllipsis;
        name.TextAlignment = TextAlignment.Center;
        dc.DrawText(name, new Point(slotX + 4, ground + 9));

        if (!isNew)
        {
            var time = Text(TimeFmt.Format(g.TotalSeconds), 11, HoursBrush, dpi);
            time.MaxTextWidth = Slot - 8;
            time.TextAlignment = TextAlignment.Center;
            dc.DrawText(time, new Point(slotX + 4, ground + 28));
        }
    }

    // Стройплощадка для игры, которую ещё ни разу не запускали. Возвращает верхнюю точку.
    private static double DrawSite(DrawingContext dc, double x, double ground)
    {
        const double baseH = 26;
        dc.DrawRectangle(SiteBrush, null, new Rect(x, ground - baseH, BuildW, baseH));
        for (double sx = x; sx < x + BuildW; sx += 16) // предупреждающая полоса
            dc.DrawRectangle(HazardBrush, null, new Rect(sx, ground - baseH, Math.Min(8, x + BuildW - sx), 5));

        var mastX = x + BuildW * 0.68;
        var mastTop = ground - baseH - 96;
        dc.DrawRectangle(CraneBrush, null, new Rect(mastX, mastTop, 5, 96));            // мачта
        dc.DrawRectangle(CraneBrush, null, new Rect(x + 2, mastTop, BuildW - 4, 5));    // стрела
        dc.DrawRectangle(CraneBrush, null, new Rect(mastX + 5, mastTop - 8, 12, 8));    // противовес

        var hookX = x + BuildW * 0.22;
        dc.DrawLine(RopePen, new Point(hookX, mastTop + 5), new Point(hookX, mastTop + 44));
        dc.DrawRectangle(HazardBrush, null, new Rect(hookX - 4, mastTop + 44, 8, 6));   // крюк с грузом

        return mastTop - 8;
    }

    // Четыре вида крыш, вид зависит от названия игры. Возвращает верхнюю точку.
    private static double DrawRoof(DrawingContext dc, int kind, double x, double top, Brush body, Brush dark)
    {
        var mid = x + BuildW / 2;
        switch (kind)
        {
            case 1: // антенна с красным огоньком
                dc.DrawRectangle(LabelBrush, null, new Rect(mid - 1, top - 22, 2, 22));
                dc.DrawEllipse(RedBrush, null, new Point(mid, top - 23), 2.5, 2.5);
                return top - 26;

            case 2: // двускатная крыша
                var roof = new StreamGeometry();
                using (var c = roof.Open())
                {
                    c.BeginFigure(new Point(x - 3, top), true, true);
                    c.LineTo(new Point(mid, top - 20), true, false);
                    c.LineTo(new Point(x + BuildW + 3, top), true, false);
                }
                roof.Freeze();
                dc.DrawGeometry(dark, null, roof);
                return top - 20;

            case 3: // ступенька сверху
                dc.DrawRectangle(body, null, new Rect(x + 14, top - 14, BuildW - 28, 14));
                dc.DrawRectangle(dark, null, new Rect(x + 12, top - 17, BuildW - 24, 3));
                return top - 17;

            default: // плоская крыша с парапетом
                dc.DrawRectangle(dark, null, new Rect(x - 2, top - 4, BuildW + 4, 4));
                return top - 4;
        }
    }

    // Плющ на стенах и крыше: чем дольше не играли, тем больше зелени
    private static void DrawIvy(DrawingContext dc, double x, double ground, double bh,
                                double bTop, int hash, double idleDays)
    {
        var count = (int)Math.Min(16, 5 + idleDays / 20);
        for (int k = 0; k < count; k++)
        {
            var rx = Rand(hash, k, 1);
            var ry = Rand(hash, k, 2);
            var r = 4 + Rand(hash, k, 3) * 5;

            double cx, cy;
            switch (k % 3)
            {
                case 0: // у земли
                    cx = x + rx * BuildW;
                    cy = ground - 4 - ry * Math.Min(bh, 90) * 0.35;
                    break;
                case 1: // левая стена
                    cx = x + 3 + rx * 6;
                    cy = ground - 4 - ry * Math.Min(bh, 120);
                    break;
                default: // правая стена
                    cx = x + BuildW - 3 - rx * 6;
                    cy = ground - 4 - ry * Math.Min(bh, 120);
                    break;
            }
            dc.DrawEllipse(k % 2 == 0 ? IvyA : IvyB, null, new Point(cx, cy), r, r * 0.8);
        }

        for (int k = 0; k < 3; k++) // немного зелени на крыше
        {
            var cx = x + 8 + Rand(hash, k, 7) * (BuildW - 16);
            dc.DrawEllipse(IvyA, null, new Point(cx, bTop - 1), 6, 4);
        }
    }

    // ----- Слой молнии: зигзаг поверх зданий -----

    // Молния живёт доли секунды, поэтому перерисовывается каждый кадр, пока Lightning > 0.
    private void RenderBolt()
    {
        using var dc = _bolt.RenderOpen();
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var env = GetEnv();
        if (env.Lightning <= 0.05 || env.LightningSeed == 0) return;

        var (vx0, vx1) = View();
        var vw = Math.Max(1, vx1 - vx0);

        // Начало — где-то в верхней трети видимой части неба, конец — ниже середины
        var bx = vx0 + vw * (0.3 + Rand(env.LightningSeed, 1, 1) * 0.4);
        var byEnd = h * (0.45 + Rand(env.LightningSeed, 1, 3) * 0.15);
        var ex = bx + (Rand(env.LightningSeed, 1, 2) - 0.5) * 90;

        // Затухание яркости вместе с вспышкой неба
        var alpha = (byte)(220 * env.Lightning);
        var corePen = MakePen(Color.FromArgb(alpha, 0xE8, 0xEE, 0xFF), 2.2);
        var glowPen = MakePen(Color.FromArgb((byte)(alpha / 3), 0xE8, 0xEE, 0xFF), 6);

        // Зигзаг: точки с детерминированным джиттером, затухающим к концам
        const int segments = 9;
        var pts = new List<Point>(segments + 1) { new(bx, 0) };
        for (int i = 1; i < segments; i++)
        {
            var k = i / (double)segments;
            var px = bx + (ex - bx) * k;
            var py = byEnd * k;
            var jitter = (Rand(env.LightningSeed, i, 5) - 0.5) * 44 * Math.Sin(k * Math.PI);
            pts.Add(new Point(px + jitter, py));
        }
        pts.Add(new Point(ex, byEnd));

        for (int i = 0; i < pts.Count - 1; i++)
        {
            dc.DrawLine(glowPen, pts[i], pts[i + 1]);
            dc.DrawLine(corePen, pts[i], pts[i + 1]);
        }

        // Короткая ветка от середины — чтобы зигзаг не выглядел одинокой линией
        var mid = pts[pts.Count / 2];
        var forkEnd = new Point(mid.X + (Rand(env.LightningSeed, 3, 9) - 0.5) * 70, mid.Y + 40);
        dc.DrawLine(corePen, mid, forkEnd);
    }

    // ----- Слой эффектов: машины, дождь, снег -----

    private void RenderFx()
    {
        using var dc = _fx.RenderOpen();
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var env = GetEnv();
        var t = _clock.Elapsed.TotalSeconds;
        var (vx0, vx1) = View();
        var vw = Math.Max(1, vx1 - vx0);

        // Машины едут по линии земли перед зданиями. Масштаб у них общий с городом.
        var s = EffectiveZoom;
        dc.PushTransform(new TranslateTransform(0, h * (1 - s)));
        dc.PushTransform(new ScaleTransform(s, s));

        var ground = h - GroundH;
        var lvx0 = vx0 / s;
        var lvw = vw / s;
        var carCount = (int)Math.Clamp(lvw / 280, 2, 7);
        var night = 1 - Smooth(0.2, 0.6, env.Daylight);
        var loop = lvw + 240;

        for (int i = 0; i < carCount; i++)
        {
            var dir = i % 2 == 0 ? 1 : -1;
            var speed = 26 + Rand(5, i, 1) * 34;
            var x = lvx0 + Mod(Rand(5, i, 2) * loop + dir * t * speed, loop) - 120;
            var y = ground - 9;
            var color = (int)(Rand(5, i, 3) * Hues.Length) % Hues.Length;

            dc.DrawRectangle(CarBody[color], null, new Rect(x, y + 2, 18, 5));
            dc.DrawRectangle(CarCabin[color], null, new Rect(x + 4, y, 9, 3));
            dc.DrawEllipse(WheelBrush, null, new Point(x + 4, y + 7), 2, 2);
            dc.DrawEllipse(WheelBrush, null, new Point(x + 14, y + 7), 2, 2);

            if (night > 0.3)
            {
                var front = dir > 0 ? x + 18 : x;
                var back = dir > 0 ? x : x + 18;
                dc.DrawRectangle(HeadGlow, null, new Rect(dir > 0 ? front : front - 16, y + 2, 16, 4));
                dc.DrawEllipse(HeadBrush, null, new Point(front, y + 4), 1.6, 1.6);
                dc.DrawEllipse(RedBrush, null, new Point(back, y + 4), 1.3, 1.3);
            }
        }

        dc.Pop();
        dc.Pop();

        // Осадки без масштаба: считаются от времени, поэтому не нужно хранить состояние каждой капли.
        // В грозу капель больше, они быстрее и падают под углом.
        if (env.Weather is Wx.Rain or Wx.Thunder)
        {
            var storm = env.Weather == Wx.Thunder;
            var n = storm ? (int)Math.Min(360, vw / 3.5) : (int)Math.Min(220, vw / 6);
            for (int i = 0; i < n; i++)
            {
                var speed = (storm ? 780 : 520) * (0.8 + Rand(3, i, 3) * 0.4);
                var drift = storm ? 120 : 60;
                var x = vx0 + Mod(Rand(3, i, 1) * vw - t * drift, vw);
                var y = Mod(Rand(3, i, 2) * h + t * speed, h);
                var dx = storm ? -6 : -3;
                var dy = storm ? 14 : 11;
                dc.DrawLine(RainPen, new Point(x, y), new Point(x + dx, y + dy));
            }
        }
        else if (env.Weather == Wx.Snow)
        {
            var n = (int)Math.Min(140, vw / 8);
            for (int i = 0; i < n; i++)
            {
                var sway = 18 * Math.Sin(t * 0.7 + Rand(4, i, 2) * 6.28);
                var x = vx0 + Mod(Rand(4, i, 1) * vw + sway, vw);
                var y = Mod(Rand(4, i, 3) * h + (28 + 22 * Rand(4, i, 4)) * t, h);
                var r = 1.2 + Rand(4, i, 5) * 1.6;
                dc.DrawEllipse(SnowBrush, null, new Point(x, y), r, r);
            }
        }
    }

    // ----- Слой интерфейса: подсветка и подсказка при наведении -----

    private void RenderUi()
    {
        using var dc = _ui.RenderOpen();
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (_hover < 0 || _hover >= _games.Count || _hit.Length != _games.Count) return;

        var s = EffectiveZoom;
        var r = _hit[_hover];
        var screenHit = new Rect(r.X * s, r.Y * s + h * (1 - s), r.Width * s, r.Height * s);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        dc.DrawRectangle(HoverFill, HoverPen, Rect.Inflate(screenHit, 2, 2));
        DrawInfo(dc, _games[_hover], screenHit, w, dpi, DateTime.Now);
    }

    // Подсказка рисуется без масштаба, чтобы текст оставался читаемым при любом отдалении
    private static void DrawInfo(DrawingContext dc, GameItem g, Rect hit, double w, double dpi, DateTime now)
    {
        var title = Text(g.Name, 14, WhiteBrush, dpi, bold: true);
        title.MaxTextWidth = 260;
        title.MaxLineCount = 1;
        title.Trimming = TextTrimming.CharacterEllipsis;

        string details;
        if (g.TotalSeconds == 0)
        {
            details = Loc.T("CityNew");
        }
        else
        {
            details = TimeFmt.Format(g.TotalSeconds);
            if (g.LastPlayed is { } last)
            {
                details += "\n" + Loc.T("SubLast", Loc.FormatDateTime(last));
                var idle = (int)(now - last).TotalDays;
                if (idle >= AbandonedDays) details += "\n" + Loc.T("CityAbandoned", idle);
            }
        }
        var info = Text(details, 12, HoursBrush, dpi);

        var bw = Math.Max(title.Width, info.Width) + 24;
        var bh = title.Height + info.Height + 20;
        var bx = Math.Clamp(hit.X + hit.Width / 2 - bw / 2, 6, Math.Max(6, w - bw - 6));
        var by = Math.Max(6, hit.Y - bh - 10);

        dc.DrawRoundedRectangle(PanelBrush, PanelPen, new Rect(bx, by, bw, bh), 8, 8);
        dc.DrawText(title, new Point(bx + 12, by + 8));
        dc.DrawText(info, new Point(bx + 12, by + 12 + title.Height));
    }

    // ----- Вспомогательное -----

    private static FormattedText Text(string s, double size, Brush brush, double dpi, bool bold = false) =>
        new(s, Loc.Culture, FlowDirection.LeftToRight, bold ? FaceBold : Face, size, brush, dpi);

    private static SolidColorBrush Solid(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Pen MakePen(Color c, double thickness)
    {
        var p = new Pen(Solid(c), thickness);
        p.Freeze();
        return p;
    }

    private static Color C(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t));

    // Плавный переход 0..1 между a и b
    private static double Smooth(double a, double b, double x)
    {
        var t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    // Остаток от деления, всегда неотрицательный (для зацикленного движения)
    private static double Mod(double a, double m) => a - Math.Floor(a / m) * m;

    // Одно название всегда даёт один и тот же цвет, крышу и рисунок окон
    private static int StableHash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (var c in s) h = (h ^ c) * 16777619;
            return (int)(h & 0x7FFFFFFF);
        }
    }

    // Детерминированное «случайное» число 0..1 для тройки (seed, a, b)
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