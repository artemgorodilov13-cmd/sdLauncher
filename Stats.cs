using System.Windows;

namespace GameLauncher;

public static class TimeFmt
{
    public static string Format(long seconds) =>
        seconds < 3600
            ? $"{seconds / 60} {Loc.T("UnitMin")}"
            : $"{(seconds / 3600.0).ToString("0.#", Loc.Culture)} {Loc.T("UnitHour")}";
}

/// <summary>Один столбик диаграммы (игра в топе или день недели).</summary>
public class BarItem
{
    public string Label { get; set; } = "";
    public long Seconds { get; set; }
    public double Fraction { get; set; } // 0..1 относительно максимума

    public string ValueText => Seconds == 0 ? "" : TimeFmt.Format(Seconds);

    // Доли для Grid: рисуем столбики без сторонних библиотек, это лёгко для слабых ПК
    public GridLength FillWidth => new(Fraction, GridUnitType.Star);
    public GridLength RestWidth => new(1 - Fraction, GridUnitType.Star);
}

public class StatsData
{
    public string TotalText { get; set; } = "";
    public string GamesText { get; set; } = "0";
    public string SessionsText { get; set; } = "0";
    public string WeekTopText { get; set; } = "—";
    public string EmptyText { get; set; } = "";
    public List<BarItem> Top { get; set; } = new();
    public List<BarItem> Days { get; set; } = new();
}
