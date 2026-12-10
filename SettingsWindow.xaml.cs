using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace GameLauncher;

public partial class SettingsWindow : Window
{
    // Запоминаем язык на момент открытия: если пользователь потыкал кнопки и нажал «Отмена»,
    // вернём как было.
    private readonly string _languageOnOpen = Loc.Language;

    // Пока true — обработчики Checked не срабатывают (нужно на время загрузки значений в поля)
    private bool _loading;

    public SettingsWindow()
    {
        InitializeComponent();
        LoadFromSettings();
        UpdateLangButtons();
    }

    // ----- Загрузка текущих значений -----

    private void LoadFromSettings()
    {
        _loading = true;

        NameBox.Text = UserSettings.Name;

        if (UserSettings.Birthday is { } b)
        {
            DayBox.Text = b.Day.ToString();
            MonthBox.Text = b.Month.ToString();
            if (b.Year >= 1900) YearBox.Text = b.Year.ToString();
        }

        AutostartBox.IsChecked = IsAutostart();

        GamesFolderBox.Text = UserSettings.GamesFolder;
        RunAsAdminBox.IsChecked = UserSettings.RunAsAdmin;
        MinimizeOnStartBox.IsChecked = UserSettings.MinimizeLauncherOnGameStart;
        CloseOnStartBox.IsChecked = UserSettings.CloseLauncherOnGameStart;

        // Если оба флага каким-то образом оказались true — оставляем только «закрывать»
        if (MinimizeOnStartBox.IsChecked == true && CloseOnStartBox.IsChecked == true)
            MinimizeOnStartBox.IsChecked = false;

        _loading = false;
    }

    private void UpdateLangButtons()
    {
        BtnRu.Style = (Style)FindResource(Loc.Language == "ru" ? "AccentButton" : "GhostButton");
        BtnEn.Style = (Style)FindResource(Loc.Language == "en" ? "AccentButton" : "GhostButton");
    }

    // ----- Язык -----

    private void LangRu_Click(object sender, RoutedEventArgs e)
    {
        Loc.SetLanguage("ru");
        UpdateLangButtons();
    }

    private void LangEn_Click(object sender, RoutedEventArgs e)
    {
        Loc.SetLanguage("en");
        UpdateLangButtons();
    }

    // ----- Взаимоисключение галочек «сворачивать» и «закрывать» -----

    private void MinimizeOnStart_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (CloseOnStartBox.IsChecked == true)
            CloseOnStartBox.IsChecked = false;
    }

    private void CloseOnStart_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (MinimizeOnStartBox.IsChecked == true)
            MinimizeOnStartBox.IsChecked = false;
    }

    // ----- Сохранение -----

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseBirthday(out var birthday)) return;

        UserSettings.Name = NameBox.Text.Trim();
        UserSettings.Birthday = birthday;

        UserSettings.GamesFolder = GamesFolderBox.Text.Trim();
        UserSettings.RunAsAdmin = RunAsAdminBox.IsChecked == true;
        UserSettings.MinimizeLauncherOnGameStart = MinimizeOnStartBox.IsChecked == true;
        UserSettings.CloseLauncherOnGameStart = CloseOnStartBox.IsChecked == true;

        UserSettings.Save();

        SetAutostart(AutostartBox.IsChecked == true);

        DialogResult = true;
        Close();
    }

    private bool TryParseBirthday(out DateTime? birthday)
    {
        birthday = null;

        var dayS = DayBox.Text.Trim();
        var monthS = MonthBox.Text.Trim();
        var yearS = YearBox.Text.Trim();

        if (dayS.Length == 0 && monthS.Length == 0 && yearS.Length == 0) return true;

        if (!int.TryParse(dayS, out var day) ||
            !int.TryParse(monthS, out var month) ||
            day < 1 || day > 31 ||
            month < 1 || month > 12)
        {
            return BadDate();
        }

        int year = 1; // условный «год не задан»
        if (yearS.Length > 0)
        {
            if (!int.TryParse(yearS, out year) ||
                year < 1900 || year > DateTime.Now.Year)
            {
                return BadDate();
            }
        }

        // Проверка, что такой день существует в этом месяце (для високосных — отдельно)
        try
        {
            var probe = new DateTime(year < 1900 ? 2000 : year, month, day);
            _ = probe;
        }
        catch (ArgumentOutOfRangeException)
        {
            return BadDate();
        }

        birthday = new DateTime(year, month, day);
        return true;
    }

    private bool BadDate()
    {
        MessageBox.Show(
            Loc.T("SettingsBadDate", DateTime.Now.Year),
            Loc.T("SettingsBadDateTitle"),
            MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    // ----- Отмена -----

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        // Язык мог быть переключён во время сессии окна — вернём
        if (Loc.Language != _languageOnOpen)
            Loc.SetLanguage(_languageOnOpen);

        DialogResult = false;
        Close();
    }

    // ----- Автозапуск (дублируем логику из MainWindow.Tray.cs) -----

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "SDLauncher";

    private static bool IsAutostart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunName) != null;
    }

    private static void SetAutostart(bool on)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (key == null) return;

        if (on) key.SetValue(RunName, $"\"{Environment.ProcessPath}\" --tray");
        else key.DeleteValue(RunName, false);
    }

    // ----- Выбор папки с играми -----

    private void BrowseGamesFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = Loc.T("SettingsGamesFolderPick"),
        };

        if (Directory.Exists(UserSettings.GamesFolder))
            dlg.InitialDirectory = UserSettings.GamesFolder;

        if (dlg.ShowDialog(this) == true)
            GamesFolderBox.Text = dlg.FolderName;
    }
}