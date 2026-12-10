namespace GameLauncher;

public sealed class YearWrapped
{
    public int Year { get; init; }

    public long TotalSeconds { get; init; }
    public int GamesPlayed { get; init; }
    public int SessionsCount { get; init; }

    public string TopGameName { get; init; } = "";
    public long TopGameSeconds { get; init; }
    public string? TopGameCover { get; init; }

    public string LongestSessionGame { get; init; } = "";
    public long LongestSessionSeconds { get; init; }
    public DateTime LongestSessionDate { get; init; }

    public string MonthChampionName { get; init; } = "";
    public long MonthChampionSeconds { get; init; }
    public int MonthChampionIndex { get; init; }

    public DayOfWeek FavoriteDay { get; init; }
    public int FavoriteHour { get; init; }

    public int StreakDays { get; init; }

    public List<(string Name, long Seconds, string? Cover)> Top5 { get; init; } = new();

    public bool IsEmpty => SessionsCount == 0;
}