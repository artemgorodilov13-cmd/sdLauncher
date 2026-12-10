using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GameLauncher;

public partial class MainWindow : Window
{
    // Активная игровая сессия: длительность считаем Stopwatch'ем, он не зависит от смены системных часов
    private sealed class ActiveSession
    {
        public DateTime StartLocal;
        public readonly Stopwatch Sw = new();
    }

    private readonly Dictionary<long, ActiveSession> _sessions = new();
    private readonly DispatcherTimer _heartbeat = new() { Interval = TimeSpan.FromSeconds(30) };
    private bool _onlyFavorites;

    // ----- Глобальный хоткей F12 (скриншот) -----

    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_ID = 0x5C12;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_F12 = 0x7B;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public MainWindow()
    {
        InitializeComponent();

        City.AttachViewport(CityScroll);
        UpdateCityButtons();

        var dbWasReset = Db.Init();
        if (dbWasReset)
        {
            MessageBox.Show(Loc.T("DbReset"), "Game Launcher",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        var recovered = 0;
        try { recovered = Db.RecoverSessions(); }
        catch (Exception ex) { Log.Error("Не удалось восстановить прерванные сессии", ex); }

        UpdateFavFilterText();
        Refresh();
        SetTab(Tab.Library);
        InitTray();

        // Если сегодня день рождения и мы ещё не поздравляли — показать окно один раз за день
        if (UserSettings.BirthdayTheme && UserSettings.IsBirthdayToday && !UserSettings.BirthdayAlreadyShownToday)
        {
            Loaded += (_, _) =>
            {
                var win = new BirthdayWindow { Owner = this };
                win.ShowDialog();
                UserSettings.MarkBirthdayShown();
            };
        }

        if (recovered > 0)
            StatusText.Text = Loc.T("Recovered", recovered);

        Loc.LanguageChanged += OnLanguageChanged;

        // Колесо листает город по горизонтали, Ctrl + колесо меняет масштаб
        CityScroll.PreviewMouseWheel += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                var factor = e.Delta > 0 ? 1.15 : 1 / 1.15;
                SetCityZoom(City.Zoom * factor, e.GetPosition(CityScroll).X);
            }
            else
            {
                CityScroll.ScrollToHorizontalOffset(CityScroll.HorizontalOffset - e.Delta);
            }
            e.Handled = true;
        };

        // Раз в 30 секунд запоминаем длительность идущих сессий. Если ничего не запущено, ничего не делаем.
        _heartbeat.Tick += (_, _) => Heartbeat();
        _heartbeat.Start();

        // Хук оконных сообщений — нужен для глобального хоткея F12
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)?.AddHook(WndProc);
            RegisterHotKey(handle, HOTKEY_ID, MOD_NOREPEAT, VK_F12);
        };
    }

    // ----- Хоткей и скриншот -----

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
        {
            TakeScreenshot();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void TakeScreenshot()
    {
        try
        {
            var path = Screenshot.Capture(this);
            ToastOverlay.ShowScreenshot(this, path, Loc.T("ScreenshotSaved"));
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось сделать скриншот", ex);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        UnregisterHotKey(handle, HOTKEY_ID);
        base.OnClosed(e);
    }

    // Подписи в XAML обновляются сами через привязки, здесь то, что задаётся из кода
    private void OnLanguageChanged()
    {
        UpdateFavFilterText();
        Refresh(); // карточки и статистика пересчитывают тексты на новом языке
        UpdateTrayTexts();
        UpdateCityButtons();
        if (_sessions.Count == 0) StatusText.Text = "";
    }

    private void UpdateFavFilterText() =>
        FavFilterButton.Content = (_onlyFavorites ? "★ " : "☆ ") + Loc.T("Favorites");

    private void Heartbeat()
    {
        foreach (var (id, session) in _sessions)
        {
            try { Db.Heartbeat(id, (long)session.Sw.Elapsed.TotalSeconds); }
            catch (Exception ex) { Log.Error("Не удалось сохранить прогресс сессии", ex); }
        }
    }

    // Записывает сессию в историю. false, если она уже была записана (например, при выходе из лаунчера).
    private static bool SaveSession(long gameId, ActiveSession session)
    {
        try { return Db.FinishSession(gameId, DateTime.Now, (long)session.Sw.Elapsed.TotalSeconds); }
        catch (Exception ex)
        {
            // Запись об активной сессии осталась в базе, при следующем старте она восстановится
            Log.Error("Не удалось записать сессию", ex);
            return false;
        }
    }

    // Сохраняет все идущие сессии на момент «сейчас» (выход из лаунчера, выключение Windows)
    private void FlushSessions()
    {
        foreach (var (id, session) in _sessions)
        {
            session.Sw.Stop();
            SaveSession(id, session);
        }
    }

    private void Refresh()
    {
        var games = Db.GetGames();
        if (_onlyFavorites) games = games.Where(g => g.IsFavorite).ToList();
        GamesList.ItemsSource = games;
        if (StatsView.Visibility == Visibility.Visible) RefreshStats();
        if (CityView.Visibility == Visibility.Visible) RefreshCity();
        if (GameView.Visibility == Visibility.Visible) RefreshGamePage();
    }

    private void RefreshStats() => StatsView.DataContext = Db.GetStats();

    private void ShowWrapped_Click(object sender, RoutedEventArgs e)
    {
        var year = DateTime.Now.Year;
        var data = Db.GetWrapped(year);

        if (data.IsEmpty)
        {
            MessageBox.Show(
                Loc.Language == "ru"
                    ? $"За {year} год пока нет ни одной сессии. Запусти игру через лаунчер — и итоги появятся."
                    : $"No sessions in {year} yet. Launch a game through the launcher and your wrapped will appear.",
                Loc.T("YearWrapped"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var win = new WrappedWindow(data) { Owner = this };
        win.ShowDialog();
    }

    private enum Tab { Library, Stats, City }

    private void SetTab(Tab tab)
    {
        CloseGamePage(); // страница игры закрывается при переходе на любую вкладку
        LibraryView.Visibility = tab == Tab.Library ? Visibility.Visible : Visibility.Collapsed;
        StatsView.Visibility = tab == Tab.Stats ? Visibility.Visible : Visibility.Collapsed;
        CityView.Visibility = tab == Tab.City ? Visibility.Visible : Visibility.Collapsed;
        AddButton.Visibility = tab == Tab.Library ? Visibility.Visible : Visibility.Collapsed;
        FavFilterButton.Visibility = AddButton.Visibility;

        BtnLibrary.Style = (Style)FindResource(tab == Tab.Library ? "AccentButton" : "GhostButton");
        BtnStats.Style = (Style)FindResource(tab == Tab.Stats ? "AccentButton" : "GhostButton");
        BtnCity.Style = (Style)FindResource(tab == Tab.City ? "AccentButton" : "GhostButton");

        if (tab == Tab.Stats) RefreshStats();
        if (tab == Tab.City) RefreshCity();
    }

    // Город показывает все игры, фильтр «Избранное» на него не влияет
    private void RefreshCity() => City.SetGames(Db.GetGames());

    // ----- Масштаб города -----

    private bool _syncingZoom;

    // Меняет масштаб и оставляет на месте ту точку города, что сейчас под anchorX (координата в окне просмотра)
    private void SetCityZoom(double zoom, double anchorX)
    {
        zoom = Math.Clamp(zoom, CityCanvas.MinZoom, 1.0);
        var old = City.Zoom;
        if (Math.Abs(zoom - old) < 0.0001) return;

        var logicalX = (CityScroll.HorizontalOffset + anchorX) / old;
        City.Zoom = zoom;
        CityScroll.UpdateLayout(); // чтобы ширина прокрутки уже соответствовала новому масштабу
        CityScroll.ScrollToHorizontalOffset(logicalX * zoom - anchorX);

        _syncingZoom = true;
        ZoomSlider.Value = City.Zoom;
        _syncingZoom = false;
    }

    private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || _syncingZoom) return;
        SetCityZoom(e.NewValue, CityScroll.ViewportWidth / 2);
    }

    private void CityFit_Click(object sender, RoutedEventArgs e)
    {
        SetCityZoom(City.FitZoom(CityScroll.ViewportWidth), CityScroll.ViewportWidth / 2);
        CityScroll.ScrollToHorizontalOffset(0);
    }

    // ----- Время суток, погода и анимация города -----

    private void UpdateCityButtons()
    {
        BtnCityTime.Content = Loc.T(CitySettings.Time switch
        {
            TimeMode.Day => "CityTimeDay",
            TimeMode.Night => "CityTimeNight",
            _ => "CityTimeAuto"
        });
        BtnCityWeather.Content = Loc.T(CitySettings.Weather switch
        {
            WeatherMode.Clear => "CityWxClear",
            WeatherMode.Cloudy => "CityWxCloudy",
            WeatherMode.Rain => "CityWxRain",
            WeatherMode.Snow => "CityWxSnow",
            WeatherMode.Thunder => "CityWxThunder",
            _ => "CityWxAuto"
        });
        BtnCityAnim.Content = Loc.T(CitySettings.Animate ? "CityAnimOn" : "CityAnimOff");
    }

    private void ApplyCitySettings()
    {
        CitySettings.Save();
        UpdateCityButtons();
        City.RefreshLook();
    }

    private void CityTime_Click(object sender, RoutedEventArgs e)
    {
        CitySettings.Time = (TimeMode)(((int)CitySettings.Time + 1) % 3);
        ApplyCitySettings();
    }

    private void CityWeather_Click(object sender, RoutedEventArgs e)
    {
        CitySettings.Weather = (WeatherMode)(((int)CitySettings.Weather + 1) % 6);
        ApplyCitySettings();
    }

    private void CityAnim_Click(object sender, RoutedEventArgs e)
    {
        CitySettings.Animate = !CitySettings.Animate;
        ApplyCitySettings();
    }

    private void Tab_Library_Click(object sender, RoutedEventArgs e) => SetTab(Tab.Library);

    private void Tab_Stats_Click(object sender, RoutedEventArgs e) => SetTab(Tab.Stats);

    private void Tab_City_Click(object sender, RoutedEventArgs e) => SetTab(Tab.City);

    // ----- Настройки -----

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow { Owner = this };
        win.ShowDialog();

        // Язык и автозапуск уже применены внутри окна,
        // но тексты, которые задаются из кода, надо перечитать
        UpdateFavFilterText();
        UpdateCityButtons();
        Refresh();
    }

    // ----- Библиотека -----

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = Loc.T("OpenFilter"),
            Title = Loc.T("PickExeTitle")
        };
        if (dlg.ShowDialog() != true) return;

        var name = Path.GetFileNameWithoutExtension(dlg.FileName);
        if (!Db.AddGame(name, dlg.FileName))
        {
            MessageBox.Show(Loc.T("AlreadyInLibrary"), Loc.T("AlreadyAddedTitle"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        Refresh();

        var game = Db.GetGames().FirstOrDefault(g =>
            g.ExePath.Equals(dlg.FileName, StringComparison.OrdinalIgnoreCase));
        if (game is null) return;

        if (!Net.IsOnline)
        {
            StatusText.Text = Loc.T("NoInternet");
            Refresh();
            return;
        }

        StatusText.Text = Loc.T("BannerFetching");
        try
        {
            var cover = await CoverAutoFetch.TryAssignAsync(game.Id, game.Name);
            StatusText.Text = cover is not null ? Loc.T("BannerFetched") : "";
        }
        catch (Exception ex)
        {
            Log.Error($"Не удалось подтянуть баннер для «{game.Name}»", ex);
            StatusText.Text = "";
        }
        Refresh();
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not GameItem game) return;

        var dlg = new RenameWindow(game.Name) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        Db.RenameGame(game.Id, dlg.NewName);
        Refresh();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not GameItem game) return;

        if (_sessions.ContainsKey(game.Id))
        {
            MessageBox.Show(Loc.T("CantDeleteRunning"), Loc.T("CantDeleteTitle"));
            return;
        }

        var answer = MessageBox.Show(
            Loc.T("DeleteConfirm", game.Name),
            Loc.T("DeleteTitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        Db.DeleteGame(game.Id);
        Covers.Delete(game.CoverPath);
        if (_openGameId == game.Id) SetTab(Tab.Library); // удалили игру, открытую на странице
        Refresh();
    }

    private void Favorite_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not GameItem game) return;

        Db.SetFavorite(game.Id, !game.IsFavorite);
        Refresh();
    }

    private void FavFilter_Click(object sender, RoutedEventArgs e)
    {
        _onlyFavorites = !_onlyFavorites;
        FavFilterButton.Style = (Style)FindResource(_onlyFavorites ? "AccentButton" : "GhostButton");
        UpdateFavFilterText();
        Refresh();

        StatusText.Text = _onlyFavorites && GamesList.Items.Count == 0
            ? Loc.T("FavEmpty")
            : "";
    }

    // Игру перенесли или удалили: предлагаем указать новый путь
    private bool TryRelocate(GameItem game)
    {
        var answer = MessageBox.Show(
            Loc.T("GameNotFoundPrompt", game.ExePath),
            Loc.T("GameNotFoundTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return false;

        var dlg = new OpenFileDialog
        {
            Filter = Loc.T("OpenFilter"),
            Title = Loc.T("WhereNow", game.Name)
        };
        if (dlg.ShowDialog() != true) return false;

        if (!Db.UpdateExePath(game.Id, dlg.FileName))
        {
            MessageBox.Show(Loc.T("PathTaken"), Loc.T("PathTakenTitle"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        game.ExePath = dlg.FileName;
        game.ExeMissing = false;
        return true;
    }

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not GameItem game) return;
        if (_sessions.ContainsKey(game.Id)) return; // уже запущена

        if (!File.Exists(game.ExePath) && !TryRelocate(game)) return;

        var session = new ActiveSession();
        _sessions[game.Id] = session;

        try
        {
            var psi = new ProcessStartInfo(game.ExePath)
            {
                WorkingDirectory = Path.GetDirectoryName(game.ExePath)!,
                UseShellExecute = true
            };

            if (UserSettings.RunAsAdmin)
                psi.Verb = "runas";

            session.StartLocal = DateTime.Now;
            using var proc = Process.Start(psi);
            if (proc == null)
            {
                StatusText.Text = Loc.T("LaunchFailed");
                return;
            }

            session.Sw.Start();
            Db.BeginSession(game.Id, session.StartLocal);

            StatusText.Text = Loc.T("Playing", game.Name);
            if (_openGameId == game.Id) RefreshGamePage();

            if (UserSettings.CloseLauncherOnGameStart)
            {
                RequestExit();
                return;
            }

            if (UserSettings.MinimizeLauncherOnGameStart)
                WindowState = WindowState.Minimized;

            await ProcessTracker.WaitForTreeAsync(proc.Id, session.StartLocal);

            session.Sw.Stop();
            if (SaveSession(game.Id, session))
                StatusText.Text = Loc.T("SessionSaved", session.Sw.Elapsed.TotalMinutes.ToString("0"));
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            StatusText.Text = Loc.T("LaunchCancelled");
        }
        catch (Exception ex)
        {
            Log.Error($"Ошибка запуска игры «{game.Name}»", ex);
            MessageBox.Show(ex.Message, Loc.T("LaunchErrorTitle"));
            StatusText.Text = "";
        }
        finally
        {
            // Если что-то пошло не так посреди сессии, не теряем уже набежавшее время
            if (session.Sw.IsRunning)
            {
                session.Sw.Stop();
                SaveSession(game.Id, session);
            }

            _sessions.Remove(game.Id);
            Refresh();
        }
    }
}