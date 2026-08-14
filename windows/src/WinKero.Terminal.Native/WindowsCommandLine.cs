using System.Text;

namespace WinKero.Terminal.Native;

/// <summary>Builds a CreateProcess-compatible command line using CommandLineToArgvW escaping rules.</summary>
public static class WindowsCommandLine
{
    public static string Build(string executable, IEnumerable<string> arguments)
    {
        if (string.IsNullOrWhiteSpace(executable)) throw new ArgumentException("Executable is required.", nameof(executable));
        return string.Join(' ', new[] { Quote(executable) }.Concat(arguments.Select(Quote)));
    }

    public static string Quote(string argument)
    {
        ArgumentNullException.ThrowIfNull(argument);
        if (argument.Length > 0 && argument.All(c => !char.IsWhiteSpace(c) && c != '"')) return argument;

        var result = new StringBuilder(argument.Length + 2).Append('"');
        var backslashes = 0;
        foreach (var ch in argument)
        {
            if (ch == '\\') { backslashes++; continue; }
            if (ch == '"')
            {
                result.Append('\\', backslashes * 2 + 1).Append('"');
                backslashes = 0;
                continue;
            }
            result.Append('\\', backslashes).Append(ch);
            backslashes = 0;
        }
        result.Append('\\', backslashes * 2).Append('"');
        return result.ToString();
    }
}
