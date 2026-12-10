using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GameLauncher;

/// <summary>
/// Всплывающая плашка в правом нижнем углу: миниатюра + подпись.
/// Сама убирается через несколько секунд, анимация как в Steam.
/// </summary>
public static class ToastOverlay
{
    private const double SlideDistance = 40; // на сколько выезжает справа

    public static void ShowScreenshot(Window host, string imagePath, string title)
    {
        BitmapImage? preview = null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(imagePath);
            bmp.DecodePixelWidth = 320; // маленькая копия — не тянем в память полный PNG
            bmp.EndInit();
            bmp.Freeze();
            preview = bmp;
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось загрузить превью скриншота", ex);
        }

        var root = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x1E, 0x22, 0x2B)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0x7B, 0xF4)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 18, 18),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            MaxWidth = 340,
            RenderTransform = new TranslateTransform(SlideDistance, 0),
            Opacity = 0,
            IsHitTestVisible = false
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        if (preview != null)
        {
            var img = new Image
            {
                Source = preview,
                Width = 120,
                Stretch = Stretch.UniformToFill,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(img, 0);
            grid.Children.Add(img);
        }

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = Brushes.White,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        text.Children.Add(new TextBlock
        {
            Text = imagePath,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x91, 0xA3)),
            FontSize = 11,
            Margin = new Thickness(0, 4, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = imagePath
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        root.Child = grid;

        // Кладём поверх всего окна
        var layer = host.Content as Grid;
        if (layer == null) return;
        Panel.SetZIndex(root, 9999);
        layer.Children.Add(root);

        // Анимация: выезд + проявление, пауза, уход
        var slide = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var fadeIn = new DoubleAnimation(1, TimeSpan.FromMilliseconds(180));
        ((TranslateTransform)root.RenderTransform).BeginAnimation(TranslateTransform.XProperty, slide);
        root.BeginAnimation(UIElement.OpacityProperty, fadeIn);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();

            var outSlide = new DoubleAnimation(SlideDistance, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(260));
            fadeOut.Completed += (_, _) =>
            {
                if (layer.Children.Contains(root)) layer.Children.Remove(root);
            };
            ((TranslateTransform)root.RenderTransform).BeginAnimation(TranslateTransform.XProperty, outSlide);
            root.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        };
        timer.Start();
    }
}