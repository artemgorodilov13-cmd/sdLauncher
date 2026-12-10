using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Markup;

namespace GameLauncher;

/// <summary>
/// Локализация без внешних библиотек: одна таблица ru/en и индексатор, на который привязывается XAML.
/// Язык хранится в %AppData%\GameLauncher\lang.txt. При первом запуске берётся из языка Windows
/// (русский, если система русская, иначе английский).
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameLauncher", "lang.txt");

    private static readonly CultureInfo RuCulture = new("ru-RU");
    private static readonly CultureInfo EnCulture = new("en-US");

    private static string _lang = LoadLanguage();

    public static Loc Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Срабатывает после смены языка: окно перечитывает тексты, которые задаются из кода.</summary>
    public static event Action? LanguageChanged;

    private Loc() { }

    public static string Language => _lang;

    public static CultureInfo Culture => _lang == "ru" ? RuCulture : EnCulture;

    public static string T(string key)
    {
        if (!Table.TryGetValue(key, out var v)) return key;
        return _lang == "ru" ? v.Ru : v.En;
    }

    public static string T(string key, params object[] args) => string.Format(Culture, T(key), args);

    /// <summary>Индексатор для привязок из XAML: {local:Tr Ключ}.</summary>
    public string this[string key] => T(key);

    public static string FormatDateTime(DateTime dt) =>
        _lang == "ru" ? dt.ToString("dd.MM.yyyy HH:mm", RuCulture) : dt.ToString("g", EnCulture);

    public static void SetLanguage(string lang)
    {
        if (lang is not ("ru" or "en") || lang == _lang) return;
        _lang = lang;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, lang);
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось сохранить язык интерфейса", ex);
        }

        // "Item[]" обновляет сразу все привязки к индексатору
        Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs("Item[]"));
        LanguageChanged?.Invoke();
    }

    private static string LoadLanguage()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var saved = File.ReadAllText(SettingsPath).Trim();
                if (saved is "ru" or "en") return saved;
            }
        }
        catch
        {
            // не получилось прочитать, берём язык системы
        }
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? "ru" : "en";
    }

    private static readonly Dictionary<string, (string Ru, string En)> Table = new()
    {
        // ----- Главное окно -----
        ["AddGame"] = ("+ Добавить игру", "+ Add game"),
        ["Favorites"] = ("Избранное", "Favorites"),
        ["Library"] = ("Библиотека", "Library"),
        ["Statistics"] = ("Статистика", "Statistics"),
        ["Play"] = ("Играть", "Play"),
        ["Rename"] = ("Переименовать", "Rename"),
        ["RemoveFromLibrary"] = ("Удалить из библиотеки", "Remove from library"),
        ["TotalPlayed"] = ("Всего сыграно", "Total played"),
        ["GamesInLibrary"] = ("Игр в библиотеке", "Games in library"),
        ["Sessions"] = ("Сессий", "Sessions"),
        ["GameOfWeek"] = ("Игра недели", "Game of the week"),
        ["TopGames"] = ("Топ игр", "Top games"),
        ["Last7Days"] = ("Последние 7 дней", "Last 7 days"),

        // ----- Город игр -----
        ["City"] = ("Город", "City"),
        ["CityLegend"] = ("Высота здания: сколько часов сыграно  ·  Горят окна: играл недавно  ·  Плющ: больше месяца без игры  ·  Кран: игра ещё не запускалась  ·  ★ избранное",
                         "Building height: hours played  ·  Lit windows: played recently  ·  Ivy: over a month without playing  ·  Crane: not played yet  ·  ★ favorite"),
        ["CityEmpty"] = ("Пока пусто. Добавь игру в библиотеку, и здесь начнётся стройка.",
                         "Nothing here yet. Add a game to your library and construction begins."),
        ["CityNew"] = ("Стройплощадка: игра ещё не запускалась", "Construction site: not played yet"),
        ["CityAbandoned"] = ("Заброшена: {0} дн. без игры", "Abandoned: {0} days without play"),
        ["CityZoom"] = ("Масштаб", "Zoom"),
        ["CityFit"] = ("Вместить всё", "Fit all"),
        ["CityTimeAuto"] = ("Время: авто", "Time: auto"),
        ["CityTimeDay"] = ("Время: день", "Time: day"),
        ["CityTimeNight"] = ("Время: ночь", "Time: night"),
        ["CityWxAuto"] = ("Погода: авто", "Weather: auto"),
        ["CityWxClear"] = ("Погода: ясно", "Weather: clear"),
        ["CityWxCloudy"] = ("Погода: облачно", "Weather: cloudy"),
        ["CityWxRain"] = ("Погода: дождь", "Weather: rain"),
        ["CityWxSnow"] = ("Погода: снег", "Weather: snow"),
        ["CityWxThunder"] = ("Погода: гроза", "Weather: thunder"),
        ["CityAnimOn"] = ("Анимация: вкл", "Animation: on"),
        ["CityAnimOff"] = ("Анимация: выкл", "Animation: off"),

        // ----- Карточки и статистика -----
        ["StarTipRemove"] = ("Убрать из избранного", "Remove from favorites"),
        ["StarTipAdd"] = ("Добавить в избранное", "Add to favorites"),
        ["SubMissing"] = ("⚠ Файл игры не найден. Нажми «Играть», чтобы указать новый путь",
                          "⚠ Game file not found. Click “Play” to set a new path"),
        ["SubNever"] = ("Ещё не запускалась", "Never played"),
        ["SubLast"] = ("Последний запуск: {0}", "Last played: {0}"),
        ["UnitMin"] = ("мин", "min"),
        ["UnitHour"] = ("ч", "h"),
        ["StatsEmpty"] = ("Пока нет данных. Запусти игру через лаунчер, и здесь появится статистика.",
                          "No data yet. Launch a game through the launcher and your statistics will appear here."),

        // ----- Диалоги и статус -----
        ["OpenFilter"] = ("Игры (*.exe)|*.exe", "Games (*.exe)|*.exe"),
        ["PickExeTitle"] = ("Выбери .exe файл игры", "Select the game's .exe file"),
        ["AlreadyInLibrary"] = ("Эта игра уже есть в библиотеке.", "This game is already in your library."),
        ["AlreadyAddedTitle"] = ("Уже добавлена", "Already added"),
        ["CantDeleteRunning"] = ("Эта игра сейчас запущена. Закрой её и попробуй снова.",
                                 "This game is running right now. Close it and try again."),
        ["CantDeleteTitle"] = ("Нельзя удалить", "Can't remove"),
        ["DeleteConfirm"] = ("Удалить «{0}» из библиотеки?\nСтатистика по этой игре тоже удалится. Сами файлы игры не затрагиваются.",
                             "Remove “{0}” from the library?\nIts statistics will be deleted too. The game files themselves are not touched."),
        ["DeleteTitle"] = ("Удаление", "Remove"),
        ["FavEmpty"] = ("В избранном пока пусто: нажми ☆ на карточке игры.",
                        "No favorites yet: click ☆ on a game card."),
        ["GameNotFoundPrompt"] = ("Файл игры не найден:\n{0}\n\nУказать новый путь к .exe?",
                                  "Game file not found:\n{0}\n\nChoose a new path to the .exe?"),
        ["GameNotFoundTitle"] = ("Игра не найдена", "Game not found"),
        ["WhereNow"] = ("Где теперь «{0}»?", "Where is “{0}” now?"),
        ["PathTaken"] = ("Этот файл уже привязан к другой игре в библиотеке.",
                         "This file is already linked to another game in the library."),
        ["PathTakenTitle"] = ("Путь занят", "Path in use"),
        ["LaunchFailed"] = ("Не удалось запустить игру.", "Couldn't start the game."),
        ["Playing"] = ("Идёт игра: {0}", "Now playing: {0}"),
        ["SessionSaved"] = ("Сессия записана: {0} мин", "Session saved: {0} min"),
        ["LaunchCancelled"] = ("Запуск отменён.", "Launch cancelled."),
        ["LaunchErrorTitle"] = ("Ошибка запуска", "Launch error"),
        ["DbReset"] = ("База данных была повреждена, поэтому создана новая. Старый файл сохранён рядом с ней, в папке %AppData%\\GameLauncher. Игры придётся добавить заново.",
                       "The database was corrupted, so a new one was created. The old file was saved next to it in %AppData%\\GameLauncher. You'll need to add your games again."),
        ["Recovered"] = ("Восстановлено прерванных сессий: {0}", "Recovered interrupted sessions: {0}"),

        // ----- Страница игры -----
        ["GameBack"] = ("← Библиотека", "← Library"),
        ["NowPlaying"] = ("В игре", "Playing"),
        ["ThisWeek"] = ("За 7 дней", "Last 7 days"),
        ["LongestSession"] = ("Самая долгая сессия", "Longest session"),
        ["RecentSessions"] = ("Недавние сессии", "Recent sessions"),
        ["NoSessionsYet"] = ("Сессий пока нет. Нажми «Играть», и они появятся здесь.",
                             "No sessions yet. Press Play and they will show up here."),
        ["ChangeBanner"] = ("Сменить баннер", "Change banner"),
        ["RemoveBanner"] = ("Убрать баннер", "Remove banner"),
        ["AddBanner"] = ("+ Добавить баннер", "+ Add banner"),
        ["ImageFilter"] = ("Картинки|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|Все файлы|*.*",
                           "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files|*.*"),
        ["PickBannerTitle"] = ("Выбери картинку для баннера", "Choose a banner image"),
        ["BannerError"] = ("Не удалось загрузить картинку: {0}", "Couldn't load the image: {0}"),
        ["BannerErrorTitle"] = ("Баннер", "Banner"),
        ["FindBanner"] = ("Найти баннер", "Find banner"),
        ["PickBannerFile"] = ("Выбрать файл", "Choose file"),
        ["Save"] = ("Сохранить", "Save"),
        ["Search"] = ("Искать", "Search"),
        ["SgdbKeyHelp"] = ("Для поиска нужен бесплатный ключ SteamGridDB. Открой сайт, зайди в профиль → Preferences → API, скопируй ключ и вставь сюда. Ключ хранится только на этом компьютере.",
                           "Searching needs a free SteamGridDB API key. Open the site, go to your profile → Preferences → API, copy the key and paste it here. The key is stored only on this computer."),
        ["SgdbOpenSite"] = ("Открыть сайт", "Open site"),
        ["SgdbBadKey"] = ("SteamGridDB не принял ключ. Проверь, что он вставлен целиком.",
                          "SteamGridDB didn't accept the key. Check that it was pasted in full."),
        ["SgdbSearching"] = ("Ищу…", "Searching…"),
        ["SgdbNothing"] = ("Ничего не найдено. Попробуй другое название.", "Nothing found. Try a different title."),
        ["SgdbNoHeroes"] = ("Для «{0}» нет подходящих баннеров. Выбери другой вариант выше или файл вручную.",
                            "No suitable banners for “{0}”. Pick another match above or choose a file manually."),
        ["SgdbPickHint"] = ("Найдено для «{0}». Кликни по баннеру, чтобы выбрать. Если игра не та, выбери другую выше.",
                            "Results for “{0}”. Click a banner to choose it. If it's the wrong game, pick another one above."),
        ["SgdbDownloading"] = ("Скачиваю…", "Downloading…"),
        ["SgdbOffline"] = ("Не удалось связаться с SteamGridDB: {0}", "Couldn't reach SteamGridDB: {0}"),
        ["BannerFetching"] = ("Ищу баннер…", "Looking for a banner…"),
        ["BannerFetched"] = ("Баннер найден", "Banner found"),
        ["NoInternet"] = ("Нет интернета — баннер не загружен", "No internet — banner not loaded"),
        ["YearWrapped"] = ("📊 Итоги года", "📊 Year wrapped"),

        ["TrayOpen"] = ("Открыть", "Open"),
        ["TrayAutostart"] = ("Запускать с Windows", "Start with Windows"),
        ["TrayExit"] = ("Выход", "Exit"),
        ["TrayHint"] = ("Лаунчер работает в трее. Выход: правый клик по иконке.",
                        "The launcher keeps running in the tray. To exit, right-click the icon."),
        ["ExitGameRunning"] = ("Сейчас идёт игра. Время сессии сохранится до этого момента, но после выхода лаунчер её уже не отслеживает. Выйти?",
                               "A game is running. The session time will be saved up to this moment, but the launcher will no longer track it after you exit. Exit anyway?"),
        ["ExitTitle"] = ("Выход", "Exit"),

        ["ErrUnhandled"] = ("Что-то пошло не так: {0}\n\nПодробности записаны в журнал:\n{1}",
                            "Something went wrong: {0}\n\nDetails were written to the log:\n{1}"),
        ["ErrStartup"] = ("Лаунчер не смог запуститься: {0}\n\nПодробности записаны в журнал:\n{1}",
                          "The launcher couldn't start: {0}\n\nDetails were written to the log:\n{1}"),

        // ----- Настройки -----
        ["Settings"] = ("Настройки", "Settings"),
        ["SettingsProfile"] = ("Профиль", "Profile"),
        ["SettingsInterface"] = ("Интерфейс", "Interface"),
        ["SettingsName"] = ("Имя", "Name"),
        ["SettingsBirthday"] = ("Дата рождения", "Birthday"),
        ["SettingsBirthdayDay"] = ("День", "Day"),
        ["SettingsBirthdayMonth"] = ("Месяц", "Month"),
        ["SettingsBirthdayYear"] = ("Год", "Year"),
        ["SettingsLanguage"] = ("Язык", "Language"),
        ["SettingsAutostart"] = ("Запускать с Windows", "Start with Windows"),
        ["SettingsSave"] = ("Сохранить", "Save"),
        ["SettingsCancel"] = ("Отмена", "Cancel"),
        ["SettingsBadDate"] = ("Проверь дату: день 1–31, месяц 1–12, год 1900–{0} или пусто.",
                                     "Check the date: day 1–31, month 1–12, year 1900–{0} or empty."),
        ["SettingsBadDateTitle"] = ("Дата рождения", "Birthday"),
        ["BirthdayFriend"] = ("друг", "friend"),
        ["SettingsTheme"] = ("Тема", "Theme"),
        ["SettingsThemeDark"] = ("Тёмная", "Dark"),
        ["SettingsThemeLight"] = ("Светлая", "Light"),
        ["SettingsGames"] = ("Игры", "Games"),
        ["SettingsGamesFolder"] = ("Папка с играми по умолчанию", "Default games folder"),
        ["SettingsGamesFolderPick"] = ("Выбери папку с играми", "Choose the games folder"),
        ["SettingsRunAsAdmin"] = ("Запускать игры от имени администратора", "Run games as administrator"),
        ["SettingsMinimizeOnStart"] = ("Сворачивать лаунчер при запуске игры", "Minimize launcher when game starts"),
        ["SettingsCloseOnStart"] = ("Закрывать лаунчер при запуске игры", "Close launcher when game starts"),
        ["TipGamesFolder"] = ("Папка, из которой лаунчер будет открывать диалог при добавлении новой игры.",
                      "The folder the launcher will open when you add a new game."),
        ["TipRunAsAdmin"] = ("Запускать игру с правами администратора. Windows покажет запрос UAC при каждом запуске.",
                     "Run the game as administrator. Windows will show a UAC prompt on each launch."),
        ["TipMinimizeOnStart"] = ("Лаунчер свернётся, когда игра запустится.",
                          "The launcher will minimize when the game starts."),
        ["TipCloseOnStart"] = ("Лаунчер закроется, когда игра запустится. Сессия сохранится, но дальше лаунчер игру не отслеживает.",
                       "The launcher will close when the game starts. The session is saved, but the launcher won't track the game afterwards."),

        // ----- День рождения -----
        ["BirthdayTitle"] = ("С днём рождения!", "Happy birthday!"),
        ["BirthdayTitleNamed"] = ("С днём рождения, {0}!", "Happy birthday, {0}!"),
        ["BirthdayContinue"] = ("Продолжить", "Continue"),

        // ----- Скриншот -----
        ["ScreenshotSaved"] = ("Скриншот сохранён", "Screenshot saved"),
    };
}

public class TrExtension : MarkupExtension
{
    [ConstructorArgument("key")]
    public string Key { get; set; }

    public TrExtension(string key) => Key = key;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new System.Windows.Data.Binding($"[{Key}]")
        {
            Source = Loc.Instance,
            Mode = System.Windows.Data.BindingMode.OneWay
        };
        return binding.ProvideValue(serviceProvider);
    }
}