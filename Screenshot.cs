using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameLauncher;

/// <summary>
/// Скриншоты лаунчера. Снимок главного окна кладётся в %AppData%\GameLauncher\screenshots
/// как PNG с именем вида 2026-10-15_21-04-33.png. Хранится последние N штук.
/// </summary>
public static class Screenshot
{
    private const int MaxFiles = 200; // старые удаляются, чтобы папка не пухла

    public static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GameLauncher", "screenshots");

    /// <summary>Делает снимок окна и возвращает путь к сохранённому файлу.</summary>
    public static string Capture(Window window)
    {
        Directory.CreateDirectory(Dir);

        var w = (int)Math.Ceiling(window.ActualWidth);
        var h = (int)Math.Ceiling(window.ActualHeight);
        if (w <= 0 || h <= 0) throw new InvalidOperationException("Окно ещё не отрисовано");

        var dpi = VisualTreeHelper.GetDpi(window);
        var rtb = new RenderTargetBitmap(
            (int)Math.Ceiling(w * dpi.DpiScaleX),
            (int)Math.Ceiling(h * dpi.DpiScaleY),
            96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);

        rtb.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));

        var path = Path.Combine(Dir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png");
        using (var fs = File.Create(path))
            encoder.Save(fs);

        TrimOld();
        return path;
    }

    private static void TrimOld()
    {
        try
        {
            var files = new DirectoryInfo(Dir).GetFiles("*.png");
            if (files.Length <= MaxFiles) return;

            foreach (var f in files.OrderByDescending(f => f.CreationTimeUtc).Skip(MaxFiles))
                f.Delete();
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось почистить старые скриншоты", ex);
        }
    }
}