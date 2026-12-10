using System.Net.NetworkInformation;

namespace GameLauncher;

public static class Net
{
    private static DateTime _lastCheck = DateTime.MinValue;
    private static bool _lastResult = true;
    private static readonly TimeSpan Cache = TimeSpan.FromSeconds(5);

    /// <summary>true — интернет есть. Результат запоминается на 5 секунд.</summary>
    public static bool IsOnline
    {
        get
        {
            if (DateTime.UtcNow - _lastCheck < Cache) return _lastResult;
            _lastCheck = DateTime.UtcNow;

            try
            {
                if (!NetworkInterface.GetIsNetworkAvailable())
                    return _lastResult = false;

                using var ping = new Ping();
                var reply = ping.Send("1.1.1.1", 1500);
                return _lastResult = reply.Status == IPStatus.Success;
            }
            catch
            {
                return _lastResult = false;
            }
        }
    }
}