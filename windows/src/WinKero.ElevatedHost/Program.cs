using System.IO.Pipes;
using System.Threading.Channels;
using EasyWindowsTerminalControl;
using Microsoft.Terminal.Wpf;
using WinKero.Terminal.Native;
using WinKero.Terminal.Native.Elevation;

namespace WinKero.ElevatedHost;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            var options = Options.Parse(args);
            await using var pipe = new NamedPipeClientStream(".", options.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            await pipe.ConnectAsync(timeout.Token);
            if (!ServerIdentity.TryGetServerProcessId(pipe.SafePipeHandle, out var serverPid) || serverPid != options.ServerPid)
                return 12;

            var hello = await ElevatedMessageCodec.ReadAsync(pipe, timeout.Token);
            if (hello?.Kind != ElevatedMessageKind.Hello || !string.Equals(hello.Text, options.Nonce, StringComparison.Ordinal)) return 13;
            await ElevatedMessageCodec.WriteAsync(pipe, ElevatedEnvelope.Ready(options.Nonce), timeout.Token);

            var outgoing = Channel.CreateBounded<ElevatedEnvelope>(new BoundedChannelOptions(2048) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = false });
            using var stop = new CancellationTokenSource();
            var writer = WriteLoopAsync(pipe, outgoing.Reader, stop.Token);
            TermPTY? terminal = null;
            Task? terminalTask = null;

            try
            {
                while (!stop.IsCancellationRequested)
                {
                    var message = await ElevatedMessageCodec.ReadAsync(pipe, stop.Token);
                    if (message is null) break;
                    switch (message.Kind)
                    {
                        case ElevatedMessageKind.Launch when terminal is null:
                        {
                            var launch = message.Launch;
                            if (launch is null)
                            {
                                await outgoing.Writer.WriteAsync(ElevatedEnvelope.Error("Invalid launch request."));
                                break;
                            }

                            if (!launch.IsValid(out var error))
                            {
                                await outgoing.Writer.WriteAsync(ElevatedEnvelope.Error(error ?? "Invalid launch request."));
                                break;
                            }
                            terminal = new TermPTY();
                            terminal.TerminalOutput += (_, e) => outgoing.Writer.TryWrite(ElevatedEnvelope.Output(e.Data));
                            terminal.TermReady += (_, _) => outgoing.Writer.TryWrite(ElevatedEnvelope.Started(terminal.Process is EasyWindowsTerminalControl.Internals.ProcessFactory.WrappedProcess wrapped ? wrapped.Pid : null));
                            foreach (var (key, value) in launch.EnvironmentOverrides) Environment.SetEnvironmentVariable(key, value);
                            var command = WindowsCommandLine.Build(launch.ExecutablePath, launch.Arguments);
                            terminalTask = Task.Run(() =>
                            {
                                try { terminal.Start(command, checked((int)launch.Columns), checked((int)launch.Rows), false, null, launch.WorkingDirectory); outgoing.Writer.TryWrite(ElevatedEnvelope.Exited()); }
                                catch (Exception ex) { outgoing.Writer.TryWrite(ElevatedEnvelope.Error(ex.Message)); }
                            });
                            break;
                        }
                        case ElevatedMessageKind.Input when terminal is not null && message.Text is not null: terminal.WriteToTerm(message.Text.AsSpan()); break;
                        case ElevatedMessageKind.Resize when terminal is not null && message.Rows > 0 && message.Columns > 0: terminal.Resize(checked((int)message.Columns), checked((int)message.Rows)); break;
                        case ElevatedMessageKind.Close:
                            stop.Cancel();
                            try { terminal?.CloseStdinToApp(); } catch { }
                            try { terminal?.StopExternalTermOnly(); } catch { }
                            break;
                    }
                }
            }
            finally
            {
                try { terminal?.CloseStdinToApp(); } catch { }
                try { terminal?.StopExternalTermOnly(); } catch { }
                if (terminalTask is not null) { try { await terminalTask.WaitAsync(TimeSpan.FromSeconds(5)); } catch { } }
                outgoing.Writer.TryComplete();
                try { await writer; } catch { }
            }
            return 0;
        }
        catch (OperationCanceledException) { return 10; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static async Task WriteLoopAsync(Stream pipe, ChannelReader<ElevatedEnvelope> messages, CancellationToken cancellationToken)
    {
        await foreach (var message in messages.ReadAllAsync(cancellationToken))
            await ElevatedMessageCodec.WriteAsync(pipe, message, cancellationToken);
    }

    private sealed record Options(string PipeName, int ServerPid, string Nonce)
    {
        public static Options Parse(string[] args)
        {
            static string Value(string[] values, string name)
            {
                var index = Array.IndexOf(values, name);
                if (index < 0 || index + 1 >= values.Length || string.IsNullOrWhiteSpace(values[index + 1])) throw new ArgumentException($"Missing {name}.");
                return values[index + 1];
            }
            var pipe = Value(args, "--pipe");
            if (!int.TryParse(Value(args, "--server-pid"), out var pid) || pid <= 0) throw new ArgumentException("Invalid --server-pid.");
            var nonce = Value(args, "--nonce");
            if (nonce.Length < 32) throw new ArgumentException("Invalid --nonce.");
            return new(pipe, pid, nonce);
        }
    }
}
