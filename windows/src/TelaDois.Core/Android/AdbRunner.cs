using System.ComponentModel;
using System.Diagnostics;

namespace TelaDois.Core.Android;

public interface IAdbRunner
{
    /// <summary>Código de saída do adb, ou -1 se não abriu ou passou do limite.</summary>
    Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct);
}

/// <summary>
/// Roda o adb sem redirecionar nada: o <c>adb start-server</c> deixa o servidor rodando com as saídas herdadas, então
/// esperar por elas travaria. Estourando o tempo ou cancelado, encerra só o comando (encerrar a árvore derrubaria o servidor).
/// </summary>
public sealed class SystemAdbRunner(string adbPath, TimeSpan? limit = null) : IAdbRunner
{
    private readonly TimeSpan _limit = limit ?? TimeSpan.FromSeconds(15);

    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var info = new ProcessStartInfo(adbPath) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }
        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return -1;
            }
            using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct);
            waiting.CancelAfter(_limit);
            try
            {
                await process.WaitForExitAsync(waiting.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                throw;
            }
            return process.ExitCode;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return -1;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return -1;
        }
    }
}
