using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using TelaDois.Core.Android;

namespace TelaDois.LatencyBench;

internal sealed record CableResult(double MedianMs, double P95Ms, double MegabitsPerSecond);

/// <summary>
/// <c>--cabo</c>: em cada Android autorizado, abre o app da prova com um código sorteado, conecta em
/// <c>localabstract:teladois</c>, confere o código e mede ida e volta e velocidade. Mostra só o modelo, nunca o serial.
/// </summary>
internal static class CableProbe
{
    public const string Usage = "uso: TelaDois.LatencyBench --cabo";

    private const int CodeLength = 16;
    private const int BlockSize = 64 * 1024;
    private static readonly TimeSpan OpenWait = TimeSpan.FromSeconds(15);
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public static async Task<int> RunAsync(CancellationToken ct)
    {
        if (AdbLocator.Find(null) is not { } adb)
        {
            Console.Error.WriteLine("adb.exe não está no PATH");
            return 1;
        }
        var runner = new SystemAdbRunner(adb);
        await runner.RunAsync(["start-server"], ct);
        var client = new AdbServerClient(AdbServerClient.DefaultEndpoint);
        var phones = (await FirstListAsync(client, ct)).Where(d => d.State == AdbDeviceState.Device).ToList();
        Console.WriteLine($"celulares autorizados: {phones.Count}");
        var failed = phones.Count == 0;
        foreach (var phone in phones)
        {
            try
            {
                var r = await ProbeAsync(runner, client, phone.Serial, ct);
                Console.WriteLine(string.Create(Pt, $"{phone.Model}: código confere; ida e volta mediana {r.MedianMs:0.00} ms, p95 {r.P95Ms:0.00} ms; {r.MegabitsPerSecond:0} Mbps"));
            }
            catch (Exception e) when (e is IOException or SocketException or InvalidOperationException or TimeoutException)
            {
                failed = true;
                Console.WriteLine($"{phone.Model}: FALHOU: {e.Message}");
            }
        }
        return failed ? 1 : 0;
    }

    private static async Task<IReadOnlyList<AdbDevice>> FirstListAsync(AdbServerClient client, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        IReadOnlyList<AdbDevice> first = [];
        try
        {
            await client.TrackDevicesAsync(list =>
            {
                first = list;
                stop.Cancel();
                return Task.CompletedTask;
            }, stop.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
        }
        return first;
    }

    private static async Task<CableResult> ProbeAsync(SystemAdbRunner runner, AdbServerClient client, string serial, CancellationToken ct)
    {
        var code = RandomNumberGenerator.GetBytes(CodeLength);
        if (await runner.RunAsync(["-s", serial, "shell", "am", "start", "-n", "app.teladois/.MainActivity", "--es", "codigo", Convert.ToHexString(code)], ct) != 0)
        {
            throw new InvalidOperationException("o app não abriu (está instalado?)");
        }
        // O app leva um instante para escutar: até lá o adb recusa o canal.
        var watch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                await using var stream = await client.OpenServiceAsync(serial, "localabstract:teladois", ct);
                return await MeasureAsync(stream, code, echoes: 500, megabytes: 64, ct);
            }
            catch (IOException) when (watch.Elapsed < OpenWait)
            {
                await Task.Delay(200, ct);
            }
        }
    }

    public static async Task<CableResult> MeasureAsync(Stream stream, byte[] code, int echoes, int megabytes, CancellationToken ct)
    {
        var received = new byte[CodeLength];
        await stream.ReadExactlyAsync(received, ct);
        if (!CryptographicOperations.FixedTimeEquals(received, code))
        {
            throw new InvalidOperationException("o código do app não confere");
        }

        var small = Message('E', 64);
        var reply = new byte[64];
        var times = new List<double>(echoes);
        for (var i = 0; i < echoes; i++)
        {
            var start = Stopwatch.GetTimestamp();
            await stream.WriteAsync(small, ct);
            await stream.ReadExactlyAsync(reply, ct);
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        times.Sort();

        var block = Message('S', BlockSize);
        var blocks = megabytes * 1024 * 1024 / BlockSize;
        var watch = Stopwatch.StartNew();
        // Lê as confirmações em paralelo: a velocidade não fica presa à ida e volta de cada bloco.
        var confirmations = stream.ReadExactlyAsync(new byte[blocks], ct).AsTask();
        for (var i = 0; i < blocks; i++)
        {
            await stream.WriteAsync(block, ct);
        }
        await confirmations;
        var megabits = blocks * (double)BlockSize * 8 / 1_000_000;
        return new CableResult(times[times.Count / 2], times[(int)Math.Ceiling(times.Count * 0.95) - 1], megabits / watch.Elapsed.TotalSeconds);
    }

    private static byte[] Message(char kind, int size)
    {
        var message = new byte[5 + size];
        message[0] = (byte)kind;
        BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(1), size);
        return message;
    }
}
