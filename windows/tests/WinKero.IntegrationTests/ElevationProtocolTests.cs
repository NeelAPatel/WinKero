using WinKero.Terminal.Native.Elevation;

namespace WinKero.IntegrationTests;

internal static class ElevationProtocolTests
{
    public static void Register()
    {
        TestHarness.Add("Elevation codec round-trips framed JSON", async () =>
        {
            await using var stream = new MemoryStream();
            var message = ElevatedEnvelope.Input("echo hello\r");
            await ElevatedMessageCodec.WriteAsync(stream, message);
            stream.Position = 0;
            var decoded = await ElevatedMessageCodec.ReadAsync(stream);
            AssertEx.Equal(ElevatedMessageKind.Input, decoded!.Kind);
            AssertEx.Equal("echo hello\r", decoded.Text!);
        });

        TestHarness.Add("Elevation launch validation rejects empty executable", () =>
        {
            var payload = new ElevatedLaunchPayload("", [], null, new Dictionary<string, string?>(), 80, 24);
            AssertEx.False(payload.IsValid(out _));
        });

        TestHarness.Add("Elevation launch validation accepts structured arguments", () =>
        {
            var payload = new ElevatedLaunchPayload(@"C:\Program Files\PowerShell\7\pwsh.exe", ["-NoLogo"], @"C:\Code", new Dictionary<string, string?> { ["FOO"] = "bar" }, 120, 40);
            AssertEx.True(payload.IsValid(out _));
        });
    }
}
