using System.Diagnostics;
using System.Text.Json;
using System.IO.Pipes;
using Microsoft.Terminal.Wpf;

namespace WinKero.Terminal.Native.Elevation;

public sealed class ElevatedTerminalConnection : ITerminalConnection, IDisposable
{
    private readonly NamedPipeServerStream _stream;
    private readonly ElevatedLaunchPayload _launch;
    private readonly Process _helper;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _reader;
    private int _started;
    private int _closed;

    internal ElevatedTerminalConnection(NamedPipeServerStream stream, ElevatedLaunchPayload launch, Process helper)
    {
        _stream = stream;
        _launch = launch;
        _helper = helper;
        _reader = Task.Run(ReadLoopAsync);
    }

    public event EventHandler<TerminalOutputEventArgs> TerminalOutput = delegate { };
    public event EventHandler? Started;
    public event EventHandler<int?>? Exited;
    public event EventHandler<string>? Faulted;
    public int HelperProcessId => _helper.Id;
    public int? RemoteProcessId { get; private set; }

    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0) return;
        _ = SendSafeAsync(ElevatedEnvelope.LaunchShell(_launch));
    }

    public void InjectOutput(string data) => TerminalOutput(this, new TerminalOutputEventArgs(data));

    public void WriteInput(string data)
    {
        if (Volatile.Read(ref _closed) == 0 && data.Length > 0) _ = SendSafeAsync(ElevatedEnvelope.Input(data));
    }

    public void Resize(uint rows, uint columns)
    {
        if (rows == 0 || columns == 0 || Volatile.Read(ref _closed) != 0) return;
        _ = SendSafeAsync(ElevatedEnvelope.Resize(rows, columns));
    }

    public void Close()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        try { SendSafeAsync(ElevatedEnvelope.Close()).GetAwaiter().GetResult(); } catch { }
        _stop.Cancel();
        try { _stream.Dispose(); } catch { }
    }

    private async Task SendSafeAsync(ElevatedEnvelope message)
    {
        try
        {
            await _writeGate.WaitAsync(_stop.Token).ConfigureAwait(false);
            try { await ElevatedMessageCodec.WriteAsync(_stream, message, _stop.Token).ConfigureAwait(false); }
            finally { _writeGate.Release(); }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or InvalidDataException)
        {
            if (!_stop.IsCancellationRequested) Faulted?.Invoke(this, ex.Message);
        }
    }

    private async Task ReadLoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var message = await ElevatedMessageCodec.ReadAsync(_stream, _stop.Token).ConfigureAwait(false);
                if (message is null) break;
                switch (message.Kind)
                {
                    case ElevatedMessageKind.Output when message.Text is not null:
                        TerminalOutput(this, new TerminalOutputEventArgs(message.Text)); break;
                    case ElevatedMessageKind.Started: RemoteProcessId = message.ProcessId; Started?.Invoke(this, EventArgs.Empty); break;
                    case ElevatedMessageKind.Exited: Exited?.Invoke(this, message.ExitCode); break;
                    case ElevatedMessageKind.Error when message.Text is not null: Faulted?.Invoke(this, message.Text); break;
                }
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or ObjectDisposedException)
        {
            if (!_stop.IsCancellationRequested) Faulted?.Invoke(this, ex.Message);
        }
    }

    public void Dispose()
    {
        Close();
        try { _reader.GetAwaiter().GetResult(); } catch { }
        _writeGate.Dispose();
        _stop.Dispose();
        _helper.Dispose();
        GC.SuppressFinalize(this);
    }
}
