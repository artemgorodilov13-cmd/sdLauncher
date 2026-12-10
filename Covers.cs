using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameLauncher;

/// <summary>
/// Баннеры игр. Выбранная картинка копируется в %AppData%\GameLauncher\covers (JPEG, не шире 1600 px),
/// так что оригинал можно спокойно удалить или перенести, а баннер не станет тяжёлым.
/// </summary>
public static class Covers
{
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameLauncher", "covers");

    private const int MaxWidth = 1600;

    /// <summary>Сохраняет картинку как баннер игры и возвращает путь к копии.</summary>
    public static string Import(long gameId, string source)
    {
        Directory.CreateDirectory(Dir);

        int srcWidth;
        using (var fs = File.OpenRead(source))
        {
            srcWidth = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.None).Frames[0].PixelWidth;
        }

        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad; // файл читается целиком и сразу освобождается
        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bmp.UriSource = new Uri(source);
        if (srcWidth > MaxWidth) bmp.DecodePixelWidth = MaxWidth;
        bmp.EndInit();
        bmp.Freeze();

        var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bmp, PixelFormats.Bgr32, null, 0)));

        // Имя каждый раз новое, чтобы не спорить с кэшем и не зависеть от старого файла
        var path = Path.Combine(Dir, $"{gameId}-{DateTime.UtcNow.Ticks}.jpg");
        try
        {
            using var outStream = File.Create(path);
            encoder.Save(outStream);
        }
        catch
        {
            Delete(path);
            throw;
        }
        return path;
    }

    /// <summary>Загружает баннер. decodeWidth &gt; 0 декодирует сразу в уменьшенном виде (для размытого слоя).</summary>
    public static BitmapSource? Load(string? path, int decodeWidth = 0)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path);
            if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception ex)
        {
            Log.Error($"Не удалось загрузить баннер {path}", ex);
            return null;
        }
    }

    /// <summary>Удаляет файл баннера. Трогает только файлы внутри папки covers.</summary>
    public static void Delete(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            var full = Path.GetFullPath(path);
            if (full.StartsWith(Dir, StringComparison.OrdinalIgnoreCase)) File.Delete(full);
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось удалить файл баннера", ex);
        }
    }
}
