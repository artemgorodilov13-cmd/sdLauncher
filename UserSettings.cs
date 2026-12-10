using System.Globalization;
using System.IO;

namespace GameLauncher;

/// <summary>
/// Личные настройки пользователя (не игры): имя, дата рождения, флаг «уже поздравили».
/// Хранятся в %AppData%\GameLauncher\profile.txt, строки вида ключ=значение.
/// </summary>
public static class UserSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GameLauncher", "profile.txt");

    /// <summary>Имя для поздравления. Пусто — поздравляем без имени.</summary>
    public static string Name { get; set; } = "";

    /// <summary>
    /// Дата рождения. Год может быть 1 (условный), если пользователь не хочет его указывать —
    /// тогда возраст не считается. null — дата не задана вообще.
    /// </summary>
    public static DateTime? Birthday { get; set; }

    /// <summary>Показывать ли праздничную тему и окно в день рождения.</summary>
    public static bool BirthdayTheme { get; set; } = true;

    /// <summary>Дата (yyyy-MM-dd), в которую поздравление уже показывали. Чтобы не повторять при перезапуске.</summary>
    public static string? BirthdayShownOn { get; set; }

    // --- Общие ---
    public static bool CloseLauncherOnGameStart { get; set; } = false;
    public static bool MinimizeLauncherOnGameStart { get; set; } = true;

    // --- Игры ---
    public static string GamesFolder { get; set; } = "";
    public static bool RunAsAdmin { get; set; } = false;

    static UserSettings() => Load();

    // ----- Производные свойства -----

    public static bool IsBirthdayToday
    {
        get
        {
            if (Birthday is not { } b) return false;
            var now = DateTime.Now;
            return b.Month == now.Month && b.Day == now.Day;
        }
    }

    public static bool BirthdayAlreadyShownToday =>
        BirthdayShownOn == DateTime.Now.ToString("yyyy-MM-dd");

    /// <summary>Возраст, если год указан. null — год неизвестен или не задан.</summary>
    public static int? AgeToday
    {
        get
        {
            if (Birthday is not { } b || b.Year < 1900) return null;
            var now = DateTime.Now;
            var age = now.Year - b.Year;
            if (now < b.AddYears(age)) age--;
            return age;
        }
    }

    /// <summary>Имя для обращения. Если пусто — «друг»/«friend», локализовано в Loc.</summary>
    public static string DisplayName =>
        string.IsNullOrWhiteSpace(Name) ? Loc.T("BirthdayFriend") : Name.Trim();

    // ----- Действия -----

    public static void MarkBirthdayShown()
    {
        BirthdayShownOn = DateTime.Now.ToString("yyyy-MM-dd");
        Save();
    }

    // ----- Чтение и запись -----

    private static void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;

            foreach (var line in File.ReadAllLines(FilePath))
            {
                var parts = line.Split('=', 2);
                if (parts.Length != 2) continue;
                var key = parts[0].Trim().ToLowerInvariant();
                var value = parts[1].Trim();

                switch (key)
                {
                    case "name":
                        Name = value;
                        break;
                    case "birthday":
                        Birthday = ParseBirthday(value);
                        break;
                    case "birthday_theme":
                        BirthdayTheme = value != "0";
                        break;
                    case "birthday_shown":
                        BirthdayShownOn = value;
                        break;
                    case "close_on_start":
                        CloseLauncherOnGameStart = value != "0";
                        break;
                    case "minimize_on_start":
                        MinimizeLauncherOnGameStart = value != "0";
                        break;
                    case "games_folder":
                        GamesFolder = value;
                        break;
                    case "run_as_admin":
                        RunAsAdmin = value != "0";
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось прочитать профиль пользователя", ex);
        }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, new[]
            {
                $"name={Name}",
                $"birthday={FormatBirthday(Birthday)}",
                $"birthday_theme={(BirthdayTheme ? 1 : 0)}",
                $"birthday_shown={BirthdayShownOn ?? ""}",
                $"close_on_start={(CloseLauncherOnGameStart ? 1 : 0)}",
                $"minimize_on_start={(MinimizeLauncherOnGameStart ? 1 : 0)}",
                $"games_folder={GamesFolder}",
                $"run_as_admin={(RunAsAdmin ? 1 : 0)}"
            });
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось сохранить профиль пользователя", ex);
        }
    }

    private static string FormatBirthday(DateTime? d) =>
        d is not { } b ? "" : b.Year < 1900 ? b.ToString("MM-dd") : b.ToString("yyyy-MM-dd");

    private static DateTime? ParseBirthday(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (DateTime.TryParseExact(s, "MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var md))
            return new DateTime(1, md.Month, md.Day);
        if (DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ymd))
            return ymd;
        return null;
    }
}