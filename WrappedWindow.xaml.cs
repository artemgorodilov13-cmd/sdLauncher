using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameLauncher;

public partial class WrappedWindow : Window
{
    private readonly YearWrapped _data;
    private readonly List<UIElement> _slides = new();
    private readonly List<Border> _dots = new();
    private int _index;

    public WrappedWindow(YearWrapped data)
    {
        InitializeComponent();
        _data = data;

        HeaderText.Text = $"Итоги {data.Year}";

        BuildSlides();
        BuildDots();

        if (_slides.Count == 0)
        {
            // нечего показывать
            SlideHost.Content = MakeText("В этом году ты ещё ничего не запускал.", 20, subtle: true);
            PrevBtn.IsEnabled = NextBtn.IsEnabled = false;
            return;
        }

        ShowSlide(0);
    }

    // ----- Слайды -----

    private void BuildSlides()
    {
        if (_data.IsEmpty) return;

        // 1. Всего часов
        _slides.Add(MakeHero(
            Number(_data.TotalSeconds),
            "часов за год",
            HumanTime(_data.TotalSeconds)));

        // 2. Игр запущено
        _slides.Add(MakeHero(
            _data.GamesPlayed.ToString(),
            _data.GamesPlayed == 1 ? "игра" : "игр",
            $"{_data.SessionsCount} сессий за год"));

        // 3. Игра года
        _slides.Add(MakeGameSlide(
            "Игра года",
            _data.TopGameName,
            _data.TopGameCover,
            Number(_data.TopGameSeconds) + " часов"));

        // 4. Самая долгая сессия
        _slides.Add(MakeGameSlide(
            "Самая долгая сессия",
            _data.LongestSessionGame,
            null,
            $"{Number(_data.LongestSessionSeconds)} часов · {_data.LongestSessionDate:dd MMMM}"));

        // 5. Серия дней
        _slides.Add(MakeHero(
            _data.StreakDays.ToString(),
            _data.StreakDays == 1 ? "день подряд" : "дней подряд",
            $"Любимый день: {DayRu(_data.FavoriteDay)}"));

        // 6. Топ-5
        _slides.Add(MakeTop5());
    }

    private UIElement MakeHero(string big, string caption, string sub)
    {
        var panel = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        panel.Children.Add(MakeText(big, 96, bold: true));
        panel.Children.Add(MakeText(caption, 22, subtle: true));
        panel.Children.Add(MakeText(sub, 14, subtle: true, margin: new Thickness(0, 18, 0, 0)));
        return panel;
    }

    private UIElement MakeGameSlide(string header, string title, string? cover, string sub)
    {
        var panel = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        panel.Children.Add(MakeText(header, 14, subtle: true));

        if (!string.IsNullOrEmpty(cover) && System.IO.File.Exists(cover))
        {
            var img = new Image
            {
                Source = LoadBitmap(cover!),
                Height = 160,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 14, 0, 14)
            };
            panel.Children.Add(img);
        }

        panel.Children.Add(MakeText(title, 32, bold: true));
        panel.Children.Add(MakeText(sub, 16, subtle: true, margin: new Thickness(0, 8, 0, 0)));
        return panel;
    }

    private UIElement MakeTop5()
    {
        var panel = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            MinWidth = 420
        };

        panel.Children.Add(MakeText("Топ-5 игр", 16, subtle: true, margin: new Thickness(0, 0, 0, 18)));

        foreach (var (name, seconds, _) in _data.Top5)
        {
            var row = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = MakeText(name, 18);
            Grid.SetColumn(title, 0);
            row.Children.Add(title);

            var time = MakeText(Number(seconds) + " ч", 16, subtle: true);
            Grid.SetColumn(time, 1);
            row.Children.Add(time);

            panel.Children.Add(row);
        }

        return panel;
    }

    private static TextBlock MakeText(string text, double size, bool bold = false, bool subtle = false,
                                      Thickness? margin = null)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = new SolidColorBrush(subtle
                ? Color.FromRgb(0x8A, 0x93, 0xA6)
                : Color.FromRgb(0xE8, 0xEA, 0xF0)),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = margin ?? new Thickness(0)
        };
    }

    private static BitmapImage? LoadBitmap(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    // ----- Точки-индикаторы -----

    private void BuildDots()
    {
        for (int i = 0; i < _slides.Count; i++)
        {
            var dot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x40, 0x50)),
                Margin = new Thickness(4, 0, 4, 0),
                Cursor = Cursors.Hand,
                Tag = i
            };
            dot.MouseLeftButtonDown += (s, _) => ShowSlide((int)((Border)s).Tag);
            _dots.Add(dot);
            DotsPanel.Children.Add(dot);
        }
    }

    private void ShowSlide(int index)
    {
        if (index < 0 || index >= _slides.Count) return;
        _index = index;
        SlideHost.Content = _slides[index];

        PrevBtn.IsEnabled = index > 0;
        NextBtn.IsEnabled = index < _slides.Count - 1;

        for (int i = 0; i < _dots.Count; i++)
        {
            _dots[i].Background = new SolidColorBrush(i == index
                ? Color.FromRgb(0x5B, 0x8C, 0xFF)
                : Color.FromRgb(0x3A, 0x40, 0x50));
        }
    }

    private void Prev_Click(object sender, RoutedEventArgs e) => ShowSlide(_index - 1);
    private void Next_Click(object sender, RoutedEventArgs e) => ShowSlide(_index + 1);

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    // ----- Помощники -----

    private static string Number(long seconds)
    {
        var hours = seconds / 3600.0;
        if (hours >= 100) return Math.Round(hours).ToString("0");
        if (hours >= 10)  return Math.Round(hours).ToString("0");
        return hours.ToString("0.#");
    }

    private static string HumanTime(long seconds)
    {
        var h = seconds / 3600;
        if (h >= 24) return $"это больше {h / 24} суток";
        return TimeFmt.Format(seconds);
    }

    private static string DayRu(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday    => "понедельник",
        DayOfWeek.Tuesday   => "вторник",
        DayOfWeek.Wednesday => "среда",
        DayOfWeek.Thursday  => "четверг",
        DayOfWeek.Friday    => "пятница",
        DayOfWeek.Saturday  => "суббота",
        _                   => "воскресенье"
    };
}