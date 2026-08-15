using System.Text.RegularExpressions;

namespace WinKero.Core.Editor;

public enum SyntaxTokenKind { Plain, Keyword, String, Comment, Number, Property, Heading, Tag, Attribute, Operator }
public sealed record SyntaxToken(int Start, int Length, SyntaxTokenKind Kind, string Text);

public static class SyntaxHighlighter
{
    private static readonly Regex CLike = new("(?<comment>//.*$|/\\*.*?\\*/)|(?<string>\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*')|(?<keyword>\\b(?:class|struct|record|interface|enum|namespace|using|public|private|protected|internal|static|readonly|sealed|partial|async|await|return|if|else|switch|case|for|foreach|while|try|catch|finally|throw|new|var|void|string|int|bool|double|decimal|null|true|false|this|base|override|virtual|abstract|required|init|get|set)\\b)|(?<number>\\b\\d+(?:\\.\\d+)?\\b)", RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.Singleline);
    private static readonly Regex Json = new("(?<property>\"(?:\\\\.|[^\"\\\\])*\"(?=\\s*:))|(?<string>\"(?:\\\\.|[^\"\\\\])*\")|(?<number>-?\\b\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?\\b)|(?<keyword>\\b(?:true|false|null)\\b)", RegexOptions.Compiled);
    private static readonly Regex Markdown = new("(?<heading>^#{1,6}\\s+.*$)|(?<string>`[^`]+`)|(?<keyword>\\*\\*[^*]+\\*\\*|__[^_]+__)", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex Xml = new("(?<comment><!--.*?-->)|(?<tag></?[A-Za-z_:][^>]*?>)|(?<string>\"[^\"]*\"|'[^']*')", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex Script = new("(?<comment>#.*$)|(?<string>\"(?:\\\\.|[^\"])*\"|'[^']*')|(?<keyword>\\b(?:function|param|if|else|foreach|for|while|return|throw|try|catch|finally|class|switch|case|do|until|in|then|fi|export|local)\\b)|(?<number>\\b\\d+(?:\\.\\d+)?\\b)", RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.IgnoreCase);
    // #Highlight Python is intentionally basic, but must not share shell syntax rules.
    private static readonly Regex Python = new(
        "(?<comment>#.*$)|" +
        "(?<string>\"\"\"[\\s\\S]*?\"\"\"|'''[\\s\\S]*?'''|\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*')|" +
        "(?<keyword>\\b(?:and|as|assert|async|await|break|case|class|continue|def|del|elif|else|except|False|finally|for|from|global|if|import|in|is|lambda|match|None|nonlocal|not|or|pass|raise|return|True|try|while|with|yield)\\b)|" +
        "(?<number>\\b(?:0[xX][0-9A-Fa-f]+|\\d+(?:\\.\\d+)?)\\b)",
        RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex YamlToml = new("(?<comment>#.*$)|(?<property>^[ \\t]*[A-Za-z0-9_.-]+(?=\\s*[:=]))|(?<string>\"(?:\\\\.|[^\"])*\"|'[^']*')|(?<number>\\b\\d+(?:\\.\\d+)?\\b)|(?<keyword>\\b(?:true|false|null)\\b)", RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.IgnoreCase);

    public static IReadOnlyList<SyntaxToken> Tokenize(string path, string text, CancellationToken cancellationToken = default)
    {
        text ??= string.Empty;
        if (text.Length == 0) return [];
        cancellationToken.ThrowIfCancellationRequested();
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var file = Path.GetFileName(path).ToLowerInvariant();
        var regex = extension switch
        {
            ".cs" or ".js" or ".jsx" or ".ts" or ".tsx" or ".java" or ".kt" or ".css" or ".sql" => CLike,
            ".json" or ".jsonc" => Json,
            ".md" or ".markdown" => Markdown,
            ".xaml" or ".xml" or ".html" or ".htm" => Xml,
            ".ps1" or ".psm1" or ".sh" or ".bash" => Script,
            ".yaml" or ".yml" or ".toml" => YamlToml,
            ".py" or ".pyw" => Python,
            _ when file is "dockerfile" => Script,
            _ => null
        };
        if (regex is null) return [];

        var output = new List<SyntaxToken>();
        foreach (Match match in regex.Matches(text))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!match.Success || match.Length == 0) continue;
            var (kind, value) = Classify(match);
            output.Add(new SyntaxToken(match.Index, match.Length, kind, value));
        }
        return output;
    }

    private static (SyntaxTokenKind kind, string text) Classify(Match match)
    {
        foreach (var item in new[]
        {
            ("comment", SyntaxTokenKind.Comment), ("property", SyntaxTokenKind.Property), ("heading", SyntaxTokenKind.Heading),
            ("tag", SyntaxTokenKind.Tag), ("attribute", SyntaxTokenKind.Attribute), ("string", SyntaxTokenKind.String),
            ("keyword", SyntaxTokenKind.Keyword), ("number", SyntaxTokenKind.Number), ("operator", SyntaxTokenKind.Operator)
        })
        {
            if (match.Groups[item.Item1].Success) return (item.Item2, match.Groups[item.Item1].Value);
        }
        return (SyntaxTokenKind.Plain, match.Value);
    }
}

