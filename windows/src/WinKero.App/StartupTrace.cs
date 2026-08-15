using System.Diagnostics;

namespace WinKero.App;

internal static class StartupTrace
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly object Gate = new();

    public static void Mark(string message)
    {
        try
        {
            var line =
                $"{Clock.Elapsed.TotalMilliseconds,10:F1} ms  " +
                $"T{Environment.CurrentManagedThreadId,2}  " +
                $"{message}{Environment.NewLine}";

            lock (Gate)
            {
                File.AppendAllText(
                    Path.Combine(Path.GetTempPath(), "winkero-startup.log"),
                    line);
            }
        }
        catch
        {
        }
    }
}
