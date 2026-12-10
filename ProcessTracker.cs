using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GameLauncher;

/// <summary>
/// Следит за деревом процессов игры: сам запущенный .exe и все его потомки.
/// Сессия заканчивается, когда не остаётся ни одного живого процесса из дерева.
/// Опрос раз в 2 секунды через один лёгкий снимок процессов, нагрузка почти нулевая.
/// </summary>
public static class ProcessTracker
{
    private const int PollMs = 2000;

    public static async Task WaitForTreeAsync(int rootPid, DateTime startedAt)
    {
        var tracked = new HashSet<uint> { (uint)rootPid };

        while (true)
        {
            await Task.Delay(PollMs);

            var alive = await Task.Run(Snapshot); // pid -> parent pid
            if (alive.Count == 0) continue;       // снимок не удался, пробуем ещё раз

            // Добавляем новых потомков (в том числе потомков уже закрывшегося процесса)
            bool added;
            do
            {
                added = false;
                foreach (var (pid, ppid) in alive)
                {
                    if (!tracked.Contains(pid) && tracked.Contains(ppid) && StartedAfter(pid, startedAt))
                    {
                        tracked.Add(pid);
                        added = true;
                    }
                }
            } while (added);

            // Убираем закрывшиеся
            tracked.RemoveWhere(pid => !alive.ContainsKey(pid));

            if (tracked.Count == 0) return;
        }
    }

    // Защита от повторного использования PID: потомок не мог стартовать раньше игры
    private static bool StartedAfter(uint pid, DateTime t)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.StartTime >= t.AddSeconds(-2);
        }
        catch
        {
            return true;
        }
    }

    private static Dictionary<uint, uint> Snapshot()
    {
        var map = new Dictionary<uint, uint>();
        var h = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (h == IntPtr.Zero || h == new IntPtr(-1)) return map;

        try
        {
            var e = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            if (Process32FirstW(h, ref e))
            {
                do
                {
                    map[e.th32ProcessID] = e.th32ParentProcessID;
                } while (Process32NextW(h, ref e));
            }
        }
        finally
        {
            CloseHandle(h);
        }
        return map;
    }

    private const uint TH32CS_SNAPPROCESS = 0x00000002;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}
