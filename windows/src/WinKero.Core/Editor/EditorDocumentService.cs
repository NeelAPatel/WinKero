using System.Security.Cryptography;
using System.Text;

namespace WinKero.Core.Editor;

public sealed class EditorDocumentService(long maxFileBytes = 8L * 1024 * 1024)
{
    public long MaxFileBytes { get; } = Math.Max(1024, maxFileBytes);

    public async Task<EditorBuffer> OpenAsync(string path, CancellationToken ct = default)
    {
        var full = Path.GetFullPath(path);
        var info = new FileInfo(full);
        if (!info.Exists) throw new FileNotFoundException("File does not exist.", full);
        if (info.Length > MaxFileBytes) throw new FileTooLargeException(full, info.Length, MaxFileBytes);
        var text = await File.ReadAllTextAsync(full, Encoding.UTF8, ct).ConfigureAwait(false);
        info.Refresh();
        return new EditorBuffer
        {
            Path = full,
            Text = text,
            LastKnownDiskHash = Hash(text),
            LastKnownWriteUtc = info.LastWriteTimeUtc,
            IsDirty = false,
            ExternalChange = ExternalChangeState.None
        };
    }

    public EditorBuffer UpdateText(EditorBuffer buffer, string text)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        text ??= string.Empty;
        return buffer with { Text = text, IsDirty = Hash(text) != buffer.LastKnownDiskHash, ExternalChange = buffer.ExternalChange == ExternalChangeState.Missing ? ExternalChangeState.Missing : ExternalChangeState.None, ExternalText = null };
    }

    public async Task<EditorBuffer> RefreshExternalStateAsync(EditorBuffer buffer, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (!File.Exists(buffer.Path)) return buffer with { ExternalChange = ExternalChangeState.Missing, ExternalText = null };
        var info = new FileInfo(buffer.Path);
        if (info.Length > MaxFileBytes) return buffer with { ExternalChange = buffer.IsDirty ? ExternalChangeState.Conflict : ExternalChangeState.None };
        var diskText = await File.ReadAllTextAsync(buffer.Path, Encoding.UTF8, ct).ConfigureAwait(false);
        var diskHash = Hash(diskText);
        if (diskHash == buffer.LastKnownDiskHash) return buffer with { ExternalChange = ExternalChangeState.None, ExternalText = null };

        info.Refresh();
        if (buffer.IsDirty)
            return buffer with { ExternalChange = ExternalChangeState.Conflict, ExternalText = diskText };

        return buffer with
        {
            Text = diskText,
            LastKnownDiskHash = diskHash,
            LastKnownWriteUtc = info.LastWriteTimeUtc,
            IsDirty = false,
            ExternalChange = ExternalChangeState.None,
            ExternalText = null
        };
    }

    public async Task<EditorBuffer> SaveAsync(EditorBuffer buffer, bool overwriteExternal = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        var full = Path.GetFullPath(buffer.Path);
        if (File.Exists(full) && !overwriteExternal)
        {
            var current = await File.ReadAllTextAsync(full, Encoding.UTF8, ct).ConfigureAwait(false);
            if (Hash(current) != buffer.LastKnownDiskHash && buffer.IsDirty) throw new ExternalFileConflictException(full);
        }

        var directory = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(directory);
        var temp = full + ".winkero-save-" + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllTextAsync(temp, buffer.Text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct).ConfigureAwait(false);
            File.Move(temp, full, overwrite: true);
        }
        finally { if (File.Exists(temp)) try { File.Delete(temp); } catch { } }
        var info = new FileInfo(full);
        return buffer with
        {
            LastKnownDiskHash = Hash(buffer.Text),
            LastKnownWriteUtc = info.LastWriteTimeUtc,
            IsDirty = false,
            ExternalChange = ExternalChangeState.None,
            ExternalText = null
        };
    }

    public EditorBuffer ReloadExternal(EditorBuffer buffer)
    {
        if (buffer.ExternalChange != ExternalChangeState.Conflict || buffer.ExternalText is null)
            return buffer;
        var text = buffer.ExternalText;
        return buffer with { Text = text, LastKnownDiskHash = Hash(text), IsDirty = false, ExternalChange = ExternalChangeState.None, ExternalText = null };
    }

    public EditorBuffer KeepMine(EditorBuffer buffer) => buffer with { ExternalChange = ExternalChangeState.None, ExternalText = null };

    public static string Hash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes);
    }
}
