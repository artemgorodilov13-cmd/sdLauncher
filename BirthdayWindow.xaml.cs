using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace GameLauncher;

public partial class BirthdayWindow : Window
{
    public BirthdayWindow()
    {
        InitializeComponent();

        TitleText.Text = BuildTitle();
        AgeText.Text = BuildAge();
        BuildCandles();

        // Мягкое «дыхание» свечения
        var pulse = new DoubleAnimation(0.85, 1.0, TimeSpan.FromSeconds(3))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        Glow.BeginAnimation(OpacityProperty, pulse);

        // Появление торта: чуть-чуть увеличивается
        CakeGrid.RenderTransformOrigin = new Point(0.5, 1.0);
        CakeGrid.RenderTransform = new ScaleTransform(0.9, 0.9);
        var grow = new DoubleAnimation(0.9, 1.0, TimeSpan.FromMilliseconds(600))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 }
        };
        ((ScaleTransform)CakeGrid.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        ((ScaleTransform)CakeGrid.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    private string BuildTitle()
    {
        var name = UserSettings.Name?.Trim();
        if (string.IsNullOrEmpty(name))
            return Loc.T("BirthdayTitle");
        return Loc.T("BirthdayTitleNamed", name);
    }

    private string BuildAge()
    {
        if (UserSettings.AgeToday is not { } age) return "";
        return age.ToString();
    }

    // Свечи рисуем на канвасе: количество = возраст, но не больше 10.
    // Если год не указан — просто 5 для вида.
    private void BuildCandles()
    {
        int count = UserSettings.AgeToday is { } age ? Math.Min(10, Math.Max(1, age)) : 5;

        // Ширина канваса 120, свечи расставляем равномерно
        double spacing = 120.0 / (count + 1);
        var rand = new Random();

        for (int i = 0; i < count; i++)
        {
            double x = spacing * (i + 1);

            // Свеча
            var candle = new Rectangle
            {
                Width = 5,
                Height = 26,
                RadiusX = 2,
                RadiusY = 2,
                Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xF1, 0xD8))
            };
            Canvas.SetLeft(candle, x - 2.5);
            Canvas.SetTop(candle, 24);
            CandlesCanvas.Children.Add(candle);

            // Огонёк: тёплый эллипс + свечение
            var glow = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = new RadialGradientBrush(
                    Color.FromArgb(120, 0xFF, 0xC8, 0x70),
                    Color.FromArgb(0, 0xFF, 0xC8, 0x70)),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(glow, x - 7);
            Canvas.SetTop(glow, 10);
            CandlesCanvas.Children.Add(glow);

            var flame = new Ellipse
            {
                Width = 6,
                Height = 9,
                Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x70))
            };
            Canvas.SetLeft(flame, x - 3);
            Canvas.SetTop(flame, 15);
            CandlesCanvas.Children.Add(flame);

            // Мерцание: у каждой свечи своя фаза
            var flicker = new DoubleAnimation(0.7, 1.0, TimeSpan.FromMilliseconds(600 + rand.Next(400)))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            flame.BeginAnimation(OpacityProperty, flicker);
            glow.BeginAnimation(OpacityProperty, flicker);
        }
    }

    private void Continue_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape) Close();
    }
}