using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace GameLauncher;

/// <summary>Страница игры: баннер, кнопка «Играть», цифры и график по одной игре.</summary>
public partial class MainWindow
{
    private long? _openGameId;

    // Баннер держим в памяти только пока страница открыта, и перечитываем, только если картинка сменилась
    private string? _coverKey;
    private ImageSource? _cover, _coverBlur;

    // ----- Открытие и закрытие -----

    private void Card_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement card || card.DataContext is not GameItem game) return;
        if (IsInsideButton(e.OriginalSource as DependencyObject, card)) return; // клик по ★, ✎, ✕ или «Играть»

        OpenGamePage(game);
    }

    private static bool IsInsideButton(DependencyObject? d, DependencyObject stop)
    {
        while (d != null && d != stop)
        {
            if (d is ButtonBase) return true;
            d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    private void OpenGamePage(GameItem game)
    {
        SetTab(Tab.Library); // сбрасывает всё остальное и подсвечивает «Библиотеку»
        _openGameId = game.Id;

        LibraryView.Visibility = Visibility.Collapsed;
        AddButton.Visibility = Visibility.Collapsed;
        FavFilterButton.Visibility = Visibility.Collapsed;
        GameView.Visibility = Visibility.Visible;

        RefreshGamePage();
        GameView.ScrollToTop();
    }

    // Вызывается из SetTab: любая вкладка закрывает страницу игры и освобождает картинки
    private void CloseGamePage()
    {
        _openGameId = null;
        GameView.Visibility = Visibility.Collapsed;
        GameView.DataContext = null;
        _coverKey = null;
        _cover = _coverBlur = null;
    }

    private void RefreshGamePage()
    {
        if (_openGameId is not long id) return;

        var game = Db.GetGames().FirstOrDefault(g => g.Id == id);
        if (game is null) // игру удалили
        {
            SetTab(Tab.Library);
            return;
        }

        if (game.CoverPath != _coverKey || (game.CoverPath != null && _cover == null))
        {
            _coverKey = game.CoverPath;
            _cover = Covers.Load(game.CoverPath);
            _coverBlur = _cover == null ? null : Covers.Load(game.CoverPath, 80);
        }

        GameView.DataContext = GameDetails.Build(game, _cover, _coverBlur, _sessions.ContainsKey(id));
    }

    private void GameBack_Click(object sender, RoutedEventArgs e) => SetTab(Tab.Library);

    // Esc возвращает в библиотеку
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _openGameId != null && Keyboard.FocusedElement is not TextBox)
        {
            SetTab(Tab.Library);
            e.Handled = true;
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    // Скругляем верхние углы баннера
    private void Hero_SizeChanged(object sender, SizeChangedEventArgs e) =>
        Hero.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 18, 18);

    // ----- Баннер -----

    private void ChangeCover_Click(object sender, RoutedEventArgs e)
    {
        if (_openGameId is not long id) return;

        var dlg = new OpenFileDialog
        {
            Filter = Loc.T("ImageFilter"),
            Title = Loc.T("PickBannerTitle")
        };
        if (dlg.ShowDialog() != true) return;

        var old = (GameView.DataContext as GameDetails)?.Game.CoverPath;
        try
        {
            var path = Covers.Import(id, dlg.FileName);
            Db.SetCover(id, path);
            Covers.Delete(old);
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось загрузить баннер", ex);
            MessageBox.Show(Loc.T("BannerError", ex.Message), Loc.T("BannerErrorTitle"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        RefreshGamePage();
    }

    // Поиск баннера на SteamGridDB: интернет нужен только на этот момент, дальше картинка лежит на диске
    private void FindBanner_Click(object sender, RoutedEventArgs e)
    {
        if (_openGameId is not long id || GameView.DataContext is not GameDetails details) return;

        var dlg = new BannerSearchWindow(details.Game) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.CoverPath is null) return;

        try
        {
            Db.SetCover(id, dlg.CoverPath);
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось сохранить баннер", ex);
            Covers.Delete(dlg.CoverPath);
            MessageBox.Show(Loc.T("BannerError", ex.Message), Loc.T("BannerErrorTitle"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Covers.Delete(details.Game.CoverPath);
        RefreshGamePage();
    }

    private void RemoveCover_Click(object sender, RoutedEventArgs e)
    {
        if (_openGameId is not long id) return;

        var old = (GameView.DataContext as GameDetails)?.Game.CoverPath;
        Db.SetCover(id, null);
        Covers.Delete(old);
        RefreshGamePage();
    }
}
