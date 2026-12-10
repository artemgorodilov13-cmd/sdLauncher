using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameLauncher;

/// <summary>Поиск баннера игры на SteamGridDB: название, выбор игры, галерея, клик по картинке.</summary>
public partial class BannerSearchWindow : Window
{
    private readonly GameItem _game;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _previewGate = new(4); // не заваливаем сервер запросами
    private int _generation; // ответы на устаревший поиск выбрасываем
    private bool _busy;

    /// <summary>Путь к сохранённому баннеру, если пользователь что-то выбрал.</summary>
    public string? CoverPath { get; private set; }

    public BannerSearchWindow(GameItem game)
    {
        InitializeComponent();
        _game = game;
        Title = Loc.T("FindBanner");
        SearchBox.Text = GuessTitle(game.Name);

        Loaded += async (_, _) =>
        {
            if (SteamGridDb.HasKey) await RunAsync(SearchCoreAsync);
            else ShowKeyPanel(false);
        };
        Closed += (_, _) => _cts.Cancel();
    }

    // Название из exe часто слитное: «witcher3» -> «witcher 3», «CyberPunk2077» -> «Cyber Punk 2077»
    private static string GuessTitle(string name)
    {
        var s = name.Replace('_', ' ').Replace('.', ' ').Replace('-', ' ');
        s = Regex.Replace(s, @"(?<=[a-zA-Z])(?=\d)", " ");
        s = Regex.Replace(s, @"(?<=[a-z])(?=[A-Z])", " ");
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    private void SetStatus(string text) => StatusText.Text = text;

    // ----- Ключ -----

    private void ShowKeyPanel(bool wrongKey)
    {
        KeyPanel.Visibility = Visibility.Visible;
        KeyError.Text = wrongKey ? Loc.T("SgdbBadKey") : "";
        KeyBox.Focus();
    }

    private void OpenSite_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://www.steamgriddb.com/profile/preferences/api")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось открыть сайт SteamGridDB", ex);
        }
    }

    private async void SaveKey_Click(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Text.Trim();
        if (key.Length < 8) return;

        SteamGridDb.SetKey(key);
        KeyPanel.Visibility = Visibility.Collapsed;
        await RunAsync(SearchCoreAsync);
    }

    // ----- Поиск -----

    private async void Search_Click(object sender, RoutedEventArgs e)
    {
        if (!SteamGridDb.HasKey)
        {
            ShowKeyPanel(false);
            return;
        }
        await RunAsync(SearchCoreAsync);
    }

    private async void Chip_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SgdbGame game) return;
        await RunAsync(gen => LoadHeroesAsync(game, gen));
    }

    // Общая обёртка: учитывает устаревшие ответы и переводит ошибки сети в понятный статус
    private async Task RunAsync(Func<int, Task> work)
    {
        var gen = ++_generation;
        try
        {
            await work(gen);
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            // окно закрыли
        }
        catch (SgdbKeyException)
        {
            if (gen == _generation) ShowKeyPanel(true);
        }
        catch (Exception ex)
        {
            Log.Error("SteamGridDB: запрос не удался", ex);
            if (gen == _generation) SetStatus(Loc.T("SgdbOffline", ex.Message));
        }
    }

    private async Task SearchCoreAsync(int gen)
    {
        var term = SearchBox.Text.Trim();
        if (term.Length == 0) return;

        SetStatus(Loc.T("SgdbSearching"));
        Chips.ItemsSource = null;
        Gallery.ItemsSource = null;

        var games = await SteamGridDb.SearchAsync(term, _cts.Token);
        if (gen != _generation) return;

        if (games.Count == 0)
        {
            SetStatus(Loc.T("SgdbNothing"));
            return;
        }

        Chips.ItemsSource = games.Take(8).ToList();
        await LoadHeroesAsync(games[0], gen); // первый вариант открываем сразу
    }

    private async Task LoadHeroesAsync(SgdbGame game, int gen)
    {
        SetStatus(Loc.T("SgdbSearching"));
        Gallery.ItemsSource = null;

        var heroes = await SteamGridDb.HeroesAsync(game.Id, _cts.Token);
        if (gen != _generation) return;

        if (heroes.Count == 0)
        {
            SetStatus(Loc.T("SgdbNoHeroes", game.Name));
            return;
        }

        var tiles = heroes.Select(h => new HeroTile(h)).ToList();
        Gallery.ItemsSource = tiles;
        SetStatus(Loc.T("SgdbPickHint", game.Name));

        foreach (var tile in tiles) _ = LoadPreviewAsync(tile, gen);
    }

    // Превью декодируем сразу в маленьком размере, чтобы 30 картинок не съели память
    private async Task LoadPreviewAsync(HeroTile tile, int gen)
    {
        try { await _previewGate.WaitAsync(_cts.Token); }
        catch (OperationCanceledException) { return; }

        try
        {
            if (gen != _generation) return;

            var url = SteamGridDb.IsRaster(tile.Hero.Thumb) ? tile.Hero.Thumb : tile.Hero.Url;
            var bytes = await SteamGridDb.DownloadAsync(url, _cts.Token);
            var image = await Task.Run(() => DecodePreview(bytes));
            if (gen == _generation) tile.Preview = image;
        }
        catch
        {
            // превью не загрузилось: плитка останется тёмной, её всё равно можно выбрать
        }
        finally
        {
            _previewGate.Release();
        }
    }

    private static BitmapSource DecodePreview(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.DecodePixelWidth = 360;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    // ----- Выбор баннера -----

    private async void Tile_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || (sender as FrameworkElement)?.DataContext is not HeroTile tile) return;

        _busy = true;
        Gallery.IsEnabled = false;
        SetStatus(Loc.T("SgdbDownloading"));

        string? tmp = null;
        try
        {
            var bytes = await SteamGridDb.DownloadAsync(tile.Hero.Url, _cts.Token);
            var ext = Path.GetExtension(new Uri(tile.Hero.Url).AbsolutePath);
            tmp = Path.Combine(Path.GetTempPath(), $"sdl-{Guid.NewGuid():N}{ext}");
            await File.WriteAllBytesAsync(tmp, bytes, _cts.Token);

            var source = tmp;
            CoverPath = await Task.Run(() => Covers.Import(_game.Id, source));
            DialogResult = true;
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            // окно закрыли
        }
        catch (Exception ex)
        {
            Log.Error("SteamGridDB: не удалось скачать баннер", ex);
            SetStatus(Loc.T("BannerError", ex.Message));
            Gallery.IsEnabled = true;
        }
        finally
        {
            _busy = false;
            if (tmp != null)
            {
                try { File.Delete(tmp); } catch { /* временный файл, система уберёт сама */ }
            }
        }
    }
}

/// <summary>Одна плитка галереи: баннер и его превью, которое подгружается позже.</summary>
public sealed class HeroTile : INotifyPropertyChanged
{
    private ImageSource? _preview;

    public HeroTile(SgdbHero hero) => Hero = hero;

    public SgdbHero Hero { get; }
    public string SizeText => $"{Hero.Width}×{Hero.Height}";

    public ImageSource? Preview
    {
        get => _preview;
        set
        {
            _preview = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Preview)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
