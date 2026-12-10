using System.Windows.Media;

namespace GameLauncher;

public class GameItem
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string ExePath { get; set; } = "";
    public bool ExeMissing { get; set; } // файл игры не найден на диске
    public long TotalSeconds { get; set; }
    public DateTime? LastPlayed { get; set; }
    public string? CoverPath { get; set; } // баннер игры: копия картинки в %AppData%\GameLauncher\covers

    public bool IsFavorite { get; set; }
    public string StarText => IsFavorite ? "★" : "☆";
    public string StarTip => Loc.T(IsFavorite ? "StarTipRemove" : "StarTipAdd");
    public Brush StarBrush => IsFavorite ? Gold : Gray;

    private static readonly Brush Gold = Frozen(Color.FromRgb(255, 200, 60));
    private static readonly Brush Gray = Frozen(Color.FromRgb(138, 145, 163));

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public string HoursText => TimeFmt.Format(TotalSeconds);

    public string Subtitle =>
        ExeMissing
            ? Loc.T("SubMissing")
            : LastPlayed is null
                ? Loc.T("SubNever")
                : Loc.T("SubLast", Loc.FormatDateTime(LastPlayed.Value));

    public string Initial => Name.Length > 0 ? char.ToUpper(Name[0]).ToString() : "?";

    // Цвет аватара зависит от названия: у одной игры он всегда одинаковый
    public Brush AvatarBrush => Palette[Hash(Name) % Palette.Length];

    private static int Hash(string s)
    {
        unchecked
        {
            uint h = 17;
            foreach (var c in s) h = h * 31 + c;
            return (int)(h % 1000);
        }
    }

    private static readonly Brush[] Palette =
    {
        Grad("#5B8CFF", "#4C4CF5"), Grad("#F06595", "#C2255C"), Grad("#20C997", "#0CA678"),
        Grad("#FFA94D", "#F76707"), Grad("#9775FA", "#7048E8"), Grad("#22B8CF", "#1098AD")
    };

    private static Brush Grad(string a, string b)
    {
        var br = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(a),
            (Color)ColorConverter.ConvertFromString(b), 45);
        br.Freeze();
        return br;
    }
}
