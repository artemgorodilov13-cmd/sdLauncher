using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;

namespace GameLauncher;

public static class Db
{
    private static readonly string DbPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GameLauncher", "data.db");

    private static string ConnStr => $"Data Source={DbPath}";

    /// <summary>Готовит базу. Возвращает true, если база была повреждена и создана заново.</summary>
    public static bool Init()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);

        var reset = false;
        if (File.Exists(DbPath) && !IsHealthy())
        {
            SqliteConnection.ClearAllPools();
            var backup = $"{DbPath}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(DbPath, backup);
            Log.Error($"База данных повреждена. Старый файл сохранён: {backup}");
            reset = true;
        }

        CreateSchema();
        return reset;
    }

    // Быстрая проверка целостности. Занятую базу (код 5) повреждённой не считаем.
    private static bool IsHealthy()
    {
        try
        {
            using var conn = new SqliteConnection(ConnStr);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA quick_check";
            return (cmd.ExecuteScalar() as string) == "ok";
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is 11 or 26) // CORRUPT / NOTADB
        {
            return false;
        }
    }

    private static void CreateSchema()
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS games(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                exe_path TEXT NOT NULL UNIQUE
            );
            CREATE TABLE IF NOT EXISTS sessions(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                game_id INTEGER NOT NULL,
                start_time TEXT NOT NULL,
                end_time TEXT NOT NULL,
                seconds INTEGER NOT NULL,
                FOREIGN KEY(game_id) REFERENCES games(id) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS active_sessions(
                game_id INTEGER PRIMARY KEY,
                start_time TEXT NOT NULL,
                elapsed_seconds INTEGER NOT NULL DEFAULT 0
            );
            """;
        cmd.ExecuteNonQuery();

        // Миграция: колонка «избранное» для баз, созданных прошлыми версиями
        using var chk = conn.CreateCommand();
        chk.CommandText = "SELECT COUNT(*) FROM pragma_table_info('games') WHERE name = 'is_favorite'";
        if ((long)chk.ExecuteScalar()! == 0)
        {
            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE games ADD COLUMN is_favorite INTEGER NOT NULL DEFAULT 0";
            alter.ExecuteNonQuery();
        }

        AddColumnIfMissing(conn, "cover_path", "TEXT");
    }

    private static void AddColumnIfMissing(SqliteConnection conn, string column, string definition)
    {
        using var chk = conn.CreateCommand();
        chk.CommandText = "SELECT COUNT(*) FROM pragma_table_info('games') WHERE name = $c";
        chk.Parameters.AddWithValue("$c", column);
        if ((long)chk.ExecuteScalar()! != 0) return;

        using var alter = conn.CreateCommand();
        alter.CommandText = $"ALTER TABLE games ADD COLUMN {column} {definition}";
        alter.ExecuteNonQuery();
    }

    /// <summary>Добавляет игру. false, если такой путь уже есть в библиотеке (без учёта регистра).</summary>
    public static bool AddGame(string name, string exePath)
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO games(name, exe_path)
            SELECT $n, $p
            WHERE NOT EXISTS (SELECT 1 FROM games WHERE exe_path = $p COLLATE NOCASE)
            """;
        cmd.Parameters.AddWithValue("$n", name);
        cmd.Parameters.AddWithValue("$p", exePath);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>Меняет путь к .exe. false, если такой путь уже занят другой игрой.</summary>
    public static bool UpdateExePath(long gameId, string newPath)
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE games SET exe_path = $p
            WHERE id = $id
              AND NOT EXISTS (SELECT 1 FROM games WHERE exe_path = $p COLLATE NOCASE AND id <> $id)
            """;
        cmd.Parameters.AddWithValue("$p", newPath);
        cmd.Parameters.AddWithValue("$id", gameId);
        return cmd.ExecuteNonQuery() > 0;
    }

    // ----- Сессии: запись о старте создаётся сразу, чтобы выход или сбой не стоил статистики -----

    public static void BeginSession(long gameId, DateTime start)
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO active_sessions(game_id, start_time, elapsed_seconds)
            VALUES($g, $s, 0)
            """;
        cmd.Parameters.AddWithValue("$g", gameId);
        cmd.Parameters.AddWithValue("$s", start.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Периодически сохраняет, сколько уже длится сессия (на случай аварийного завершения).</summary>
    public static void Heartbeat(long gameId, long elapsedSeconds)
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE active_sessions SET elapsed_seconds = $e WHERE game_id = $g";
        cmd.Parameters.AddWithValue("$e", elapsedSeconds);
        cmd.Parameters.AddWithValue("$g", gameId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Превращает активную сессию в обычную. Безопасно вызывать повторно:
    /// если активной записи уже нет, ничего не пишется и возвращается false.
    /// </summary>
    public static bool FinishSession(long gameId, DateTime end, long seconds)
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var tx = conn.BeginTransaction();

        string? start;
        using (var sel = conn.CreateCommand())
        {
            sel.Transaction = tx;
            sel.CommandText = "SELECT start_time FROM active_sessions WHERE game_id = $g";
            sel.Parameters.AddWithValue("$g", gameId);
            start = sel.ExecuteScalar() as string;
        }
        if (start is null) return false;

        using (var ins = conn.CreateCommand())
        {
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO sessions(game_id, start_time, end_time, seconds)
                VALUES($g, $s, $e, $sec)
                """;
            ins.Parameters.AddWithValue("$g", gameId);
            ins.Parameters.AddWithValue("$s", start);
            ins.Parameters.AddWithValue("$e", end.ToString("o"));
            ins.Parameters.AddWithValue("$sec", Math.Max(0, seconds));
            ins.ExecuteNonQuery();
        }

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM active_sessions WHERE game_id = $g";
            del.Parameters.AddWithValue("$g", gameId);
            del.ExecuteNonQuery();
        }

        tx.Commit();
        return true;
    }

    /// <summary>
    /// На старте: сессии, оборванные сбоем или выключением, записываются по последнему сохранённому
    /// времени. Слишком короткие (меньше 10 сек) отбрасываются. Возвращает число восстановленных.
    /// </summary>
    public static int RecoverSessions()
    {
        var pending = new List<(long GameId, string Start, long Seconds)>();

        using var conn = new SqliteConnection(ConnStr);
        conn.Open();

        using (var sel = conn.CreateCommand())
        {
            sel.CommandText = "SELECT game_id, start_time, elapsed_seconds FROM active_sessions";
            using var r = sel.ExecuteReader();
            while (r.Read()) pending.Add((r.GetInt64(0), r.GetString(1), r.GetInt64(2)));
        }
        if (pending.Count == 0) return 0;

        var recovered = 0;
        using var tx = conn.BeginTransaction();

        foreach (var (gameId, start, seconds) in pending)
        {
            if (seconds < 10) continue;

            var startTime = DateTime.Parse(start, null, DateTimeStyles.RoundtripKind);
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO sessions(game_id, start_time, end_time, seconds)
                SELECT $g, $s, $e, $sec
                WHERE EXISTS (SELECT 1 FROM games WHERE id = $g)
                """;
            ins.Parameters.AddWithValue("$g", gameId);
            ins.Parameters.AddWithValue("$s", start);
            ins.Parameters.AddWithValue("$e", startTime.AddSeconds(seconds).ToString("o"));
            ins.Parameters.AddWithValue("$sec", seconds);
            recovered += ins.ExecuteNonQuery();
        }

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM active_sessions";
            del.ExecuteNonQuery();
        }

        tx.Commit();
        return recovered;
    }

    public static void SetFavorite(long gameId, bool value)
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE games SET is_favorite = $f WHERE id = $id";
        cmd.Parameters.AddWithValue("$f", value ? 1 : 0);
        cmd.Parameters.AddWithValue("$id", gameId);
        cmd.ExecuteNonQuery();
    }

    public static void SetCover(long gameId, string? path)
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE games SET cover_path = $c WHERE id = $id";
        cmd.Parameters.AddWithValue("$c", (object?)path ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$id", gameId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Все сессии одной игры, новые первыми (для страницы игры).</summary>
    public static List<(DateTime Start, long Seconds)> GetGameSessions(long gameId)
    {
        var list = new List<(DateTime Start, long Seconds)>();
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT start_time, seconds FROM sessions WHERE game_id = $id";
        cmd.Parameters.AddWithValue("$id", gameId);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add((DateTime.Parse(r.GetString(0), null, DateTimeStyles.RoundtripKind), r.GetInt64(1)));
        }
        list.Sort((a, b) => b.Start.CompareTo(a.Start));
        return list;
    }

    public static void RenameGame(long gameId, string newName)
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE games SET name = $n WHERE id = $id";
        cmd.Parameters.AddWithValue("$n", newName);
        cmd.Parameters.AddWithValue("$id", gameId);
        cmd.ExecuteNonQuery();
    }

    public static void DeleteGame(long gameId)
    {
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var tx = conn.BeginTransaction();

        foreach (var sql in new[]
        {
            "DELETE FROM active_sessions WHERE game_id = $id",
            "DELETE FROM sessions WHERE game_id = $id",
            "DELETE FROM games WHERE id = $id"
        })
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$id", gameId);
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public static List<GameItem> GetGames()
    {
        var list = new List<GameItem>();
        using var conn = new SqliteConnection(ConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT g.id, g.name, g.exe_path,
                   COALESCE(SUM(s.seconds), 0),
                   MAX(s.start_time),
                   g.is_favorite,
                   g.cover_path
            FROM games g
            LEFT JOIN sessions s ON s.game_id = g.id
            GROUP BY g.id
            ORDER BY g.is_favorite DESC, MAX(s.start_time) DESC, g.name
            """;
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var path = r.GetString(2);
            list.Add(new GameItem
            {
                Id = r.GetInt64(0),
                Name = r.GetString(1),
                ExePath = path,
                ExeMissing = !File.Exists(path),
                TotalSeconds = r.GetInt64(3),
                LastPlayed = r.IsDBNull(4)
                    ? null
                    : DateTime.Parse(r.GetString(4), null, DateTimeStyles.RoundtripKind),
                IsFavorite = r.GetInt64(5) != 0,
                CoverPath = r.IsDBNull(6) ? null : r.GetString(6)
            });
        }
        return list;
    }

    public static StatsData GetStats()
    {
        var rows = new List<(string Name, DateTime Start, long Seconds)>();
        long gameCount;

        using (var conn = new SqliteConnection(ConnStr))
        {
            conn.Open();

            using (var c1 = conn.CreateCommand())
            {
                c1.CommandText = "SELECT COUNT(*) FROM games";
                gameCount = (long)c1.ExecuteScalar()!;
            }

            using var c2 = conn.CreateCommand();
            c2.CommandText = """
                SELECT g.name, s.start_time, s.seconds
                FROM sessions s
                JOIN games g ON g.id = s.game_id
                """;
            using var r = c2.ExecuteReader();
            while (r.Read())
            {
                rows.Add((
                    r.GetString(0),
                    DateTime.Parse(r.GetString(1), null, DateTimeStyles.RoundtripKind),
                    r.GetInt64(2)));
            }
        }

        var stats = new StatsData
        {
            TotalText = TimeFmt.Format(rows.Sum(x => x.Seconds)),
            GamesText = gameCount.ToString(),
            SessionsText = rows.Count.ToString()
        };

        if (rows.Count == 0)
        {
            stats.EmptyText = Loc.T("StatsEmpty");
        }

        // Топ-5 игр за всё время
        var top = rows
            .GroupBy(x => x.Name)
            .Select(g => (Label: g.Key, Seconds: g.Sum(x => x.Seconds)))
            .OrderByDescending(x => x.Seconds)
            .Take(5)
            .ToList();
        stats.Top = MakeBars(top);

        // Активность за последние 7 дней
        var today = DateTime.Now.Date;
        var ru = Loc.Culture;
        var days = new List<(string Label, long Seconds)>();
        for (int i = 6; i >= 0; i--)
        {
            var d = today.AddDays(-i);
            var sum = rows.Where(x => x.Start.Date == d).Sum(x => x.Seconds);
            days.Add(($"{d.ToString("ddd", ru)} {d.Day}", sum));
        }
        stats.Days = MakeBars(days);

        // Игра недели
        var week = rows
            .Where(x => x.Start.Date >= today.AddDays(-6))
            .GroupBy(x => x.Name)
            .Select(g => new { Name = g.Key, Seconds = g.Sum(x => x.Seconds) })
            .OrderByDescending(x => x.Seconds)
            .FirstOrDefault();
        if (week is not null)
        {
            stats.WeekTopText = $"{week.Name} · {TimeFmt.Format(week.Seconds)}";
        }

        return stats;
    }

    /// <summary>Собирает итоги года по сессиям. Если сессий за год нет — IsEmpty = true.</summary>
    public static YearWrapped GetWrapped(int year)
    {
        var rows = new List<(long GameId, string Name, string? Cover, DateTime Start, long Seconds)>();

        using (var conn = new SqliteConnection(ConnStr))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT g.id, g.name, g.cover_path, s.start_time, s.seconds
                FROM sessions s
                JOIN games g ON g.id = s.game_id
                WHERE s.start_time >= $from AND s.start_time < $to
                """;
            cmd.Parameters.AddWithValue("$from", new DateTime(year, 1, 1).ToString("o"));
            cmd.Parameters.AddWithValue("$to", new DateTime(year + 1, 1, 1).ToString("o"));

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                rows.Add((
                    r.GetInt64(0),
                    r.GetString(1),
                    r.IsDBNull(2) ? null : r.GetString(2),
                    DateTime.Parse(r.GetString(3), null, DateTimeStyles.RoundtripKind),
                    r.GetInt64(4)));
            }
        }

        if (rows.Count == 0)
            return new YearWrapped { Year = year };

        // Топ игра года
        var topGroup = rows
            .GroupBy(x => new { x.GameId, x.Name, x.Cover })
            .Select(g => new { g.Key.Name, g.Key.Cover, Seconds = g.Sum(x => x.Seconds) })
            .OrderByDescending(x => x.Seconds)
            .First();

        // Самая долгая сессия
        var longest = rows.OrderByDescending(x => x.Seconds).First();

        // Месяц-марафон
        var byMonth = rows
            .GroupBy(x => x.Start.Month)
            .Select(g => new { Month = g.Key, Seconds = g.Sum(x => x.Seconds) })
            .OrderByDescending(x => x.Seconds)
            .First();

        // Любимый день недели и час
        var favDay = rows.GroupBy(x => x.Start.DayOfWeek).OrderByDescending(g => g.Sum(x => x.Seconds)).First().Key;
        var favHour = rows.GroupBy(x => x.Start.Hour).OrderByDescending(g => g.Sum(x => x.Seconds)).First().Key;

        // Серия дней подряд
        var days = rows.Select(x => x.Start.Date).Distinct().OrderBy(d => d).ToList();
        int streak = 1, bestStreak = 1;
        for (int i = 1; i < days.Count; i++)
        {
            if ((days[i] - days[i - 1]).TotalDays == 1) { streak++; bestStreak = Math.Max(bestStreak, streak); }
            else streak = 1;
        }

        // Топ-5 игр
        var top5 = rows
            .GroupBy(x => new { x.GameId, x.Name, x.Cover })
            .Select(g => (g.Key.Name, g.Sum(x => x.Seconds), g.Key.Cover))
            .OrderByDescending(x => x.Item2)
            .Take(5)
            .ToList();

        return new YearWrapped
        {
            Year = year,
            TotalSeconds = rows.Sum(x => x.Seconds),
            GamesPlayed = rows.Select(x => x.GameId).Distinct().Count(),
            SessionsCount = rows.Count,
            TopGameName = topGroup.Name,
            TopGameSeconds = topGroup.Seconds,
            TopGameCover = topGroup.Cover,
            LongestSessionGame = longest.Name,
            LongestSessionSeconds = longest.Seconds,
            LongestSessionDate = longest.Start,
            MonthChampionName = new DateTime(year, byMonth.Month, 1).ToString("MMMM", Loc.Culture),
            MonthChampionSeconds = byMonth.Seconds,
            MonthChampionIndex = byMonth.Month,
            FavoriteDay = favDay,
            FavoriteHour = favHour,
            StreakDays = bestStreak,
            Top5 = top5
        };
    }

    internal static List<BarItem> MakeBars(List<(string Label, long Seconds)> items)
    {
        var max = items.Count == 0 ? 0 : items.Max(i => i.Seconds);
        return items.Select(i => new BarItem
        {
            Label = i.Label,
            Seconds = i.Seconds,
            Fraction = max == 0
                ? 0
                : Math.Max(i.Seconds > 0 ? 0.03 : 0, (double)i.Seconds / max)
        }).ToList();
    }
}