using System.Windows;

namespace GameLauncher;

/// <summary>
/// Подменяет цветовую тему приложения: словарь цветов в App.Resources.MergedDictionaries.
/// Стили (AccentButton, GhostButton и т.п.) остаются на месте, но ссылаются на ключи
/// через DynamicResource — поэтому смена темы применяется мгновенно.
/// </summary>
public static class ThemeManager
{
    public const string Default = "Default";
    public const string Birthday = "Birthday";

    private static string _current = Default;

    public static string Current => _current;

    /// <summary>Применяет тему по имени. Неизвестное имя → Default.</summary>
    public static void Apply(string name)
    {
        if (name != Birthday) name = Default;
        if (name == _current && AlreadyLoaded()) return;

        var uri = new Uri($"Themes/Theme{name}.xaml", UriKind.Relative);
        var dict = (ResourceDictionary)Application.LoadComponent(uri);

        // Первый словарь в MergedDictionaries — это наша тема, остальные (если есть) не трогаем.
        // Ищем по маркеру: у темы есть ключ "WindowBackground", больше ни у кого его нет.
        var merged = Application.Current.Resources.MergedDictionaries;
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            if (merged[i].Contains("WindowBackground"))
            {
                merged.RemoveAt(i);
            }
        }
        merged.Insert(0, dict);

        _current = name;
    }

    // Проверка, что тема уже стоит и второй раз грузить не нужно
    private static bool AlreadyLoaded() =>
        Application.Current.Resources.MergedDictionaries.Count > 0 &&
        Application.Current.Resources.MergedDictionaries[0].Contains("WindowBackground");

    /// <summary>Тема, которую надо применить при старте, с учётом дня рождения.</summary>
    public static string ThemeForToday()
    {
        if (UserSettings.BirthdayTheme && UserSettings.IsBirthdayToday)
            return Birthday;
        return Default;
    }
}