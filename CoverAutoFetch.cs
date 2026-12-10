using System.IO;
using System.Text.RegularExpressions;

namespace GameLauncher;

public static class CoverAutoFetch
{
    public static async Task<string?> TryAssignAsync(long gameId, string gameName, CancellationToken ct = default)
    {
        if (!Net.IsOnline) return null;
    	if (!SteamGridDb.HasKey) return null;

        var term = GuessTitle(gameName);
        if (term.Length == 0) return null;

        var games = await SteamGridDb.SearchAsync(term, ct);
        if (games.Count == 0) return null;

        var heroes = await SteamGridDb.HeroesAsync(games[0].Id, ct);
        if (heroes.Count == 0) return null;

        var url = heroes[0].Url;
        var bytes = await SteamGridDb.DownloadAsync(url, ct);

        var ext = Path.GetExtension(new Uri(url).AbsolutePath);
        var tmp = Path.Combine(Path.GetTempPath(), $"sdl-auto-{Guid.NewGuid():N}{ext}");
        try
        {
            await File.WriteAllBytesAsync(tmp, bytes, ct);
            var path = await Task.Run(() => Covers.Import(gameId, tmp), ct);
            Db.SetCover(gameId, path);
            return path;
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }

    private static string GuessTitle(string name)
    {
        var s = name.Replace('_', ' ').Replace('.', ' ').Replace('-', ' ');
        s = Regex.Replace(s, @"(?<=[a-zA-Z])(?=\d)", " ");
        s = Regex.Replace(s, @"(?<=[a-z])(?=[A-Z])", " ");
        return Regex.Replace(s, @"\s+", " ").Trim();
    }
}