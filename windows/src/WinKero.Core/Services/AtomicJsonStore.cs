using System.Text;
using WinKero.Core.Models;

namespace WinKero.Core.Services;

public sealed class AtomicJsonStore<T>(string path, Func<T> defaultFactory, Func<T, T>? migrateAndValidate = null)
{
    private readonly string _path = System.IO.Path.GetFullPath(path);
    private readonly string _backupPath = System.IO.Path.GetFullPath(path) + ".bak";
    private readonly Func<T> _defaultFactory = defaultFactory ?? throw new ArgumentNullException(nameof(defaultFactory));
    private readonly Func<T, T>? _migrateAndValidate = migrateAndValidate;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public string Path => _path;
    public string BackupPath => _backupPath;

    public async Task<T> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (TryLoad(_path, out var primary)) return Validate(primary!);
            if (TryLoad(_backupPath, out var backup)) return Validate(backup!);
            return Validate(_defaultFactory());
        }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(T value, CancellationToken cancellationToken = default)
    {
        var validated = Validate(value);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? temp = null;
        try
        {
            var directory = System.IO.Path.GetDirectoryName(_path);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);

            temp = _path + ".tmp." + Guid.NewGuid().ToString("N");
            var bytes = Encoding.UTF8.GetBytes(WinKeroJson.Serialize(validated));
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(_path))
            {
                try
                {
                    File.Replace(temp, _path, _backupPath, ignoreMetadataErrors: true);
                    temp = null;
                }
                catch (PlatformNotSupportedException)
                {
                    FallbackReplace(temp!);
                    temp = null;
                }
                catch (IOException)
                {
                    FallbackReplace(temp!);
                    temp = null;
                }
            }
            else
            {
                File.Move(temp, _path);
                temp = null;
            }
        }
        finally
        {
            if (temp is not null)
            {
                try { File.Delete(temp); } catch { }
            }
            _gate.Release();
        }
    }

    private void FallbackReplace(string temp)
    {
        if (File.Exists(_path)) File.Copy(_path, _backupPath, overwrite: true);
        File.Move(temp, _path, overwrite: true);
    }

    private bool TryLoad(string candidate, out T? value)
    {
        value = default;
        if (!File.Exists(candidate)) return false;
        try
        {
            var text = File.ReadAllText(candidate, Encoding.UTF8);
            value = WinKeroJson.Deserialize<T>(text);
            return value is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or NotSupportedException or InvalidDataException)
        {
            return false;
        }
    }

    private T Validate(T value) => _migrateAndValidate is null ? value : _migrateAndValidate(value);
}
