using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace GameLauncher;

public sealed record SgdbGame(long Id, string Name);

public sealed record SgdbHero(long Id, string Url, string Thumb, int Width, int Height);

/// <summary>SteamGridDB не принял ключ (неверный или отозванный).</summary>
public sealed class SgdbKeyException : Exception { }

/// <summary>
/// Поиск баннеров на SteamGridDB (API v2). Нужен бесплатный личный ключ, он хранится в %AppData%\GameLauncher\sgdb.txt.
/// К сети лаунчер обращается только при поиске баннера; скачанная картинка потом лежит на диске.
/// </summary>
public static class SteamGridDb
{
    private const string Api = "https://www.steamgriddb.com/api/v2/";

    private static readonly string KeyPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameLauncher", "sgdb.txt");

    private static readonly HttpClient Http = CreateClient();
    private static string? _key = LoadKey();

    public static bool HasKey => !string.IsNullOrWhiteSpace(_key);

    public static void SetKey(string key)
    {
        _key = key.Trim();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(KeyPath)!);
            File.WriteAllText(KeyPath, _key);
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось сохранить ключ SteamGridDB", ex); // сам ключ в журнал не пишем
        }
    }

    private static string? LoadKey()
    {
        try { return File.Exists(KeyPath) ? File.ReadAllText(KeyPath).Trim() : null; }
        catch { return null; }
    }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        };

        var c = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) GameLauncher/1.0");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return c;
    }

    // ----- Запросы -----

    public static async Task<List<SgdbGame>> SearchAsync(string term, CancellationToken ct)
    {
        var root = await GetJsonAsync($"search/autocomplete/{Uri.EscapeDataString(term.Replace('/', ' '))}", ct);

        var list = new List<SgdbGame>();
        foreach (var it in DataItems(root))
        {
            if (it.TryGetProperty("id", out var id) && id.TryGetInt64(out var idValue))
            {
                var name = Str(it, "name");
                if (name.Length > 0) list.Add(new SgdbGame(idValue, name));
            }
        }
        return list;
    }

    /// <summary>Широкие баннеры игры. Берём только PNG/JPEG (WebP в WPF без кодека не открыть).</summary>
    public static async Task<List<SgdbHero>> HeroesAsync(long gameId, CancellationToken ct)
    {
        var root = await GetJsonAsync($"heroes/game/{gameId}?nsfw=false", ct);

        var list = new List<SgdbHero>();
        foreach (var it in DataItems(root))
        {
            if (!it.TryGetProperty("id", out var idEl) || !idEl.TryGetInt64(out var id)) continue;

            var url = Str(it, "url");
            var thumb = Str(it, "thumb");
            int w = Int(it, "width"), h = Int(it, "height");

            if (!IsRaster(url)) continue;
            if (h <= 0 || (double)w / h < 2.3) continue; // нужны именно широкие картинки

            list.Add(new SgdbHero(id, url, thumb, w, h));
            if (list.Count >= 30) break;
        }
        return list;
    }

    public static bool IsRaster(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return false;
        var ext = Path.GetExtension(u.AbsolutePath).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg";
    }

    public static async Task<byte[]> DownloadAsync(string url, CancellationToken ct)
    {
        // Качаем только с серверов самого SteamGridDB
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps ||
            !(u.Host == "steamgriddb.com" || u.Host.EndsWith(".steamgriddb.com", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Unexpected image address");

        using var resp = await Http.GetAsync(u, ct); // ключ в картинки не отправляем
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    // ----- Внутреннее -----

    private static async Task<JsonElement?> GetJsonAsync(string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Api + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);

        using var resp = await Http.SendAsync(req, ct);
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new SgdbKeyException();
        if (resp.StatusCode == HttpStatusCode.NotFound)
            return null;
        resp.EnsureSuccessStatusCode();

        var text = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    private static IEnumerable<JsonElement> DataItems(JsonElement? root)
    {
        if (root is not { } r || !r.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            yield break;
        foreach (var item in data.EnumerateArray()) yield return item;
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.TryGetInt32(out var n) ? n : 0;
}
