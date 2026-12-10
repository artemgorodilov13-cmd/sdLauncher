using System.IO;

namespace GameLauncher;

/// <summary>Простой журнал ошибок: %AppData%\GameLauncher\log.txt (при 512 КБ старый уходит в log.old.txt).</summary>
public static class Log
{
    private static readonly object Sync = new();
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameLauncher");
    private const long MaxBytes = 512 * 1024;

    public static string FilePath { get; } = Path.Combine(Dir, "log.txt");

    public static void Error(string message, Exception? ex = null)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Dir);

                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(FilePath, Path.Combine(Dir, "log.old.txt"), true);

                var text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
                if (ex != null) text += Environment.NewLine + ex;
                File.AppendAllText(FilePath, text + Environment.NewLine + Environment.NewLine);
            }
        }
        catch
        {
            // журнал никогда не должен ронять программу
        }
    }
}
