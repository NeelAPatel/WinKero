namespace WinKero.Core.Tests;

internal sealed record TestCase(string Name, Func<Task> Body)
{
    public static TestCase Sync(string name, Action body) =>
        new(name, () =>
        {
            body();
            return Task.CompletedTask;
        });
}

internal static class AssertEx
{
    public static void True(bool value, string? message = null)
    {
        if (!value) throw new InvalidOperationException(message ?? "Expected true.");
    }

    public static void False(bool value, string? message = null) => True(!value, message ?? "Expected false.");

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException(message ?? $"Expected <{expected}> but was <{actual}>.");
    }

    public static void NotNull<T>(T? value, string? message = null) where T : class
    {
        if (value is null) throw new InvalidOperationException(message ?? "Expected non-null value.");
    }

    public static async Task ThrowsAsync<TException>(Func<Task> action) where TException : Exception
    {
        try { await action(); }
        catch (TException) { return; }
        throw new InvalidOperationException($"Expected exception {typeof(TException).Name}.");
    }

    public static void Throws<TException>(Action action) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        throw new InvalidOperationException($"Expected exception {typeof(TException).Name}.");
    }
}
