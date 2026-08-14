using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;

namespace WinKero.Terminal.Native.Elevation;

public sealed class ElevationBroker
{
    public async Task<ElevatedTerminalConnection> CreateConnectionAsync(string elevatedHostPath, ElevatedLaunchPayload launch, CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Elevated terminals require Windows.");
        if (!launch.IsValid(out var error)) throw new ArgumentException(error, nameof(launch));
        if (!File.Exists(elevatedHostPath)) throw new FileNotFoundException("WinKero elevated host was not found.", elevatedHostPath);

        var pipeName = $"WinKero.Elevated.{Environment.ProcessId}.{Guid.NewGuid():N}";
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        Process? helper = null;
        try
        {
            var psi = new ProcessStartInfo(elevatedHostPath)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(elevatedHostPath) ?? Environment.CurrentDirectory
            };
            psi.ArgumentList.Add("--pipe"); psi.ArgumentList.Add(pipeName);
            psi.ArgumentList.Add("--server-pid"); psi.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            psi.ArgumentList.Add("--nonce"); psi.ArgumentList.Add(nonce);
            helper = Process.Start(psi) ?? throw new InvalidOperationException("Windows did not start the elevated host.");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            await server.WaitForConnectionAsync(timeout.Token).ConfigureAwait(false);
            if (!NamedPipeProcessIdentity.TryGetClientProcessId(server.SafePipeHandle, out var clientPid) || clientPid != helper.Id)
                throw new UnauthorizedAccessException("The process connected to the elevation pipe was not the UAC-approved WinKero host.");

            await ElevatedMessageCodec.WriteAsync(server, ElevatedEnvelope.Hello(nonce), timeout.Token).ConfigureAwait(false);
            var ready = await ElevatedMessageCodec.ReadAsync(server, timeout.Token).ConfigureAwait(false);
            if (ready?.Kind != ElevatedMessageKind.Ready || !CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(ready.Text ?? string.Empty), System.Text.Encoding.UTF8.GetBytes(nonce)))
                throw new UnauthorizedAccessException("The elevated host failed the WinKero handshake.");

            var result = new ElevatedTerminalConnection(server, launch, helper);
            server = null!;
            helper = null;
            return result;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException("Administrator terminal creation was cancelled at the UAC prompt.", ex, cancellationToken);
        }
        finally
        {
            server?.Dispose();
            helper?.Dispose();
        }
    }
}
