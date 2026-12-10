using System.IO;

namespace GameLauncher;

public enum TimeMode { Auto, Day, Night }

public enum WeatherMode { Auto, Clear, Cloudy, Rain, Snow, Thunder }

/// <summary>Настройки «Живого города». Хранятся в %AppData%\GameLauncher\city.txt (строки вида ключ=значение).</summary>
public static class CitySettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameLauncher", "city.txt");

    public static TimeMode Time { get; set; } = TimeMode.Auto;
    public static WeatherMode Weather { get; set; } = WeatherMode.Auto;
    public static bool Animate { get; set; } = true;

    static CitySettings()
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
                    case "time" when Enum.TryParse<TimeMode>(value, true, out var t):
                        Time = t;
                        break;
                    case "weather" when Enum.TryParse<WeatherMode>(value, true, out var w):
                        Weather = w;
                        break;
                    case "anim":
                        Animate = value != "0";
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось прочитать настройки города", ex);
        }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, new[]
            {
                $"time={Time}",
                $"weather={Weather}",
                $"anim={(Animate ? 1 : 0)}"
            });
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось сохранить настройки города", ex);
        }
    }
}
