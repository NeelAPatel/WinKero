using System.Text;

namespace WinKero.Terminal.Native;

/// <summary>Streaming parser for the OSC metadata WinKero relies on (title and OSC 7 cwd).</summary>
public sealed class TerminalMetadataParser
{
    private readonly StringBuilder _osc = new(256);
    private bool _escape;
    private bool _oscMode;
    private bool _oscEscape;

    public string? LastTitle { get; private set; }
    public string? LastCurrentDirectory { get; private set; }
    public event EventHandler<string>? TitleChanged;
    public event EventHandler<string>? CurrentDirectoryChanged;

    public void Push(ReadOnlySpan<char> text)
    {
        foreach (var ch in text)
        {
            if (!_oscMode)
            {
                if (_escape)
                {
                    _escape = false;
                    if (ch == ']') { _oscMode = true; _osc.Clear(); }
                    continue;
                }
                if (ch == '\u001b') _escape = true;
                continue;
            }

            if (_oscEscape)
            {
                _oscEscape = false;
                if (ch == '\\') { CompleteOsc(); continue; }
                AppendOsc('\u001b');
                AppendOsc(ch);
                continue;
            }
            if (ch == '\a') { CompleteOsc(); continue; }
            if (ch == '\u001b') { _oscEscape = true; continue; }
            AppendOsc(ch);
        }
    }

    private void AppendOsc(char ch)
    {
        if (_osc.Length < 16_384) _osc.Append(ch);
        else ResetOsc();
    }

    private void CompleteOsc()
    {
        var record = _osc.ToString();
        ResetOsc();
        var separator = record.IndexOf(';');
        if (separator <= 0 || !int.TryParse(record.AsSpan(0, separator), out var code)) return;
        var payload = record[(separator + 1)..];
        if (code is 0 or 2)
        {
            if (payload == LastTitle) return;
            LastTitle = payload;
            TitleChanged?.Invoke(this, payload);
        }
        else if (code == 7 && TryDecodeCwd(payload, out var cwd) && cwd != LastCurrentDirectory)
        {
            LastCurrentDirectory = cwd;
            CurrentDirectoryChanged?.Invoke(this, cwd);
        }
    }

    private void ResetOsc()
    {
        _oscMode = false;
        _oscEscape = false;
        _osc.Clear();
    }

    internal static bool TryDecodeCwd(string payload, out string cwd)
    {
        cwd = string.Empty;
        if (!Uri.TryCreate(payload, UriKind.Absolute, out var uri) || !uri.Scheme.Equals("file", StringComparison.OrdinalIgnoreCase)) return false;
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        if (path.Length >= 3 && path[0] == '/' && char.IsAsciiLetter(path[1]) && path[2] == ':')
        {
            cwd = path[1..].Replace('/', '\\');
            return true;
        }
        cwd = path;
        return path.Length > 0;
    }
}
