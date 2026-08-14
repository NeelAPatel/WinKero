using System.Buffers.Binary;
using System.Text.Json;
using WinKero.Core.Models;

namespace WinKero.Terminal.Native.Elevation;

public enum ElevatedMessageKind { Hello, Ready, Launch, Input, Resize, Close, Output, Started, Exited, Error }

public sealed record ElevatedLaunchPayload(
    string ExecutablePath,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory,
    IReadOnlyDictionary<string, string?> EnvironmentOverrides,
    uint Columns,
    uint Rows)
{
    public bool IsValid(out string? error)
    {
        if (string.IsNullOrWhiteSpace(ExecutablePath)) { error = "Executable path is required."; return false; }
        if (Columns is 0 or > 1000 || Rows is 0 or > 1000) { error = "Terminal dimensions are outside the supported range."; return false; }
        if (EnvironmentOverrides.Keys.Any(k => string.IsNullOrWhiteSpace(k) || k.Contains('='))) { error = "Environment variable names must be non-empty and cannot contain '='."; return false; }
        error = null;
        return true;
    }

    public static ElevatedLaunchPayload From(TerminalLaunchRequest request, uint columns, uint rows) => new(
        request.Profile.ExecutablePath,
        request.Profile.Arguments,
        request.Profile.StartingDirectoryPolicy == StartingDirectoryPolicy.Custom ? request.Profile.CustomStartingDirectory : request.WorkingDirectory,
        request.Profile.EnvironmentOverrides,
        columns,
        rows);
}

public sealed record ElevatedEnvelope
{
    public required ElevatedMessageKind Kind { get; init; }
    public string? Text { get; init; }
    public uint Rows { get; init; }
    public uint Columns { get; init; }
    public int? ExitCode { get; init; }
    public int? ProcessId { get; init; }
    public ElevatedLaunchPayload? Launch { get; init; }

    public static ElevatedEnvelope Hello(string nonce) => new() { Kind = ElevatedMessageKind.Hello, Text = nonce };
    public static ElevatedEnvelope Ready(string nonce) => new() { Kind = ElevatedMessageKind.Ready, Text = nonce };
    public static ElevatedEnvelope LaunchShell(ElevatedLaunchPayload payload) => new() { Kind = ElevatedMessageKind.Launch, Launch = payload };
    public static ElevatedEnvelope Input(string text) => new() { Kind = ElevatedMessageKind.Input, Text = text };
    public static ElevatedEnvelope Resize(uint rows, uint columns) => new() { Kind = ElevatedMessageKind.Resize, Rows = rows, Columns = columns };
    public static ElevatedEnvelope Close() => new() { Kind = ElevatedMessageKind.Close };
    public static ElevatedEnvelope Output(string text) => new() { Kind = ElevatedMessageKind.Output, Text = text };
    public static ElevatedEnvelope Started(int? processId = null) => new() { Kind = ElevatedMessageKind.Started, ProcessId = processId };
    public static ElevatedEnvelope Exited(int? exitCode = null) => new() { Kind = ElevatedMessageKind.Exited, ExitCode = exitCode };
    public static ElevatedEnvelope Error(string message) => new() { Kind = ElevatedMessageKind.Error, Text = message };
}

public static class ElevatedMessageCodec
{
    public const int MaxMessageBytes = 4 * 1024 * 1024;

    public static async Task WriteAsync(Stream stream, ElevatedEnvelope envelope, CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(envelope, WinKeroJson.Options);
        if (payload.Length > MaxMessageBytes) throw new InvalidDataException("Elevation IPC message is too large.");
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, payload.Length);
        await stream.WriteAsync(length, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public static async Task<ElevatedEnvelope?> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var length = new byte[4];
        if (!await ReadExactlyOrEndAsync(stream, length, cancellationToken).ConfigureAwait(false)) return null;
        var count = BinaryPrimitives.ReadInt32LittleEndian(length);
        if (count <= 0 || count > MaxMessageBytes) throw new InvalidDataException("Invalid elevation IPC frame length.");
        var payload = new byte[count];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<ElevatedEnvelope>(payload, WinKeroJson.Options) ?? throw new InvalidDataException("Invalid elevation IPC payload.");
    }

    private static async Task<bool> ReadExactlyOrEndAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
            if (read == 0) return offset == 0 ? false : throw new EndOfStreamException("Elevation IPC frame was truncated.");
            offset += read;
        }
        return true;
    }
}
