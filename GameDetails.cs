using System.Windows;
using System.Windows.Media;

namespace GameLauncher;

/// <summary>Всё, что показывает страница игры. Собирается заново при каждом обновлении.</summary>
public class GameDetails
{
    public GameItem Game { get; init; } = null!;
    public ImageSource? Cover { get; init; }
    public ImageSource? CoverBlur { get; init; }
    public bool IsRunning { get; init; }

    public Visibility CoverVisibility => Cover != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NoCoverVisibility => Cover != null ? Visibility.Collapsed : Visibility.Visible;

    public bool CanPlay => !IsRunning;
    public string PlayText => (IsRunning ? Loc.T("NowPlaying") : "▶  " + Loc.T("Play")).ToUpper(Loc.Culture);

    public string TotalText { get; init; } = "";
    public string WeekText { get; init; } = "";
    public string SessionsText { get; init; } = "0";
    public string LongestText { get; init; } = "—";
    public string EmptyText { get; init; } = "";
    public List<BarItem> Days { get; init; } = new();
    public List<BarItem> Recent { get; init; } = new();

    public static GameDetails Build(GameItem game, ImageSource? cover, ImageSource? blur, bool running)
    {
        var sessions = Db.GetGameSessions(game.Id); // новые первыми
        var today = DateTime.Now.Date;

        var weekSeconds = sessions.Where(s => s.Start.Date >= today.AddDays(-6)).Sum(s => s.Seconds);

        var days = new List<(string Label, long Seconds)>();
        for (int i = 6; i >= 0; i--)
        {
            var d = today.AddDays(-i);
            days.Add(($"{d.ToString("ddd", Loc.Culture)} {d.Day}",
                sessions.Where(s => s.Start.Date == d).Sum(s => s.Seconds)));
        }

        var recent = sessions.Take(8)
            .Select(s => (Label: Loc.FormatDateTime(s.Start), Seconds: s.Seconds))
            .ToList();

        return new GameDetails
        {
            Game = game,
            Cover = cover,
            CoverBlur = blur,
            IsRunning = running,
            TotalText = game.HoursText,
            WeekText = TimeFmt.Format(weekSeconds),
            SessionsText = sessions.Count.ToString(),
            LongestText = sessions.Count == 0 ? "—" : TimeFmt.Format(sessions.Max(s => s.Seconds)),
            EmptyText = sessions.Count == 0 ? Loc.T("NoSessionsYet") : "",
            Days = Db.MakeBars(days),
            Recent = Db.MakeBars(recent)
        };
    }
}
