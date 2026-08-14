namespace WinKero.IntegrationTests;

internal static class TestHarness
{
    private static readonly List<(string Name, Func<Task> Body)> Tests = [];

    public static void Add(string name, Action body) => Tests.Add((name, () => { body(); return Task.CompletedTask; }));
    public static void Add(string name, Func<Task> body) => Tests.Add((name, body));

    public static async Task<int> RunAsync()
    {
        var failures = 0;
        foreach (var (name, body) in Tests)
        {
            try { await body(); Console.WriteLine($"PASS {name}"); }
            catch (Exception ex)
            {
                failures++;
                Console.Error.WriteLine($"FAIL {name}:{Environment.NewLine}{ex}");
            }
        }
        Console.WriteLine($"{Tests.Count - failures}/{Tests.Count} passed");
        return failures == 0 ? 0 : 1;
    }
}

internal static class AssertEx
{
    public static void True(bool value, string? message = null) { if (!value) throw new InvalidOperationException(message ?? "Expected true."); }
    public static void False(bool value, string? message = null) => True(!value, message ?? "Expected false.");
    public static void Equal<T>(T expected, T actual, string? message = null) where T : notnull
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException(message ?? $"Expected '{expected}', got '{actual}'.");
    }
    public static void Contains(string expected, string actual)
    {
        if (!actual.Contains(expected, StringComparison.Ordinal)) throw new InvalidOperationException($"Expected '{actual}' to contain '{expected}'.");
    }
}
