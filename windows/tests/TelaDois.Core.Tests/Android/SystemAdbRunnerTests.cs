using TelaDois.Core.Android;

namespace TelaDois.Core.Tests.Android;

public sealed class SystemAdbRunnerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("teladois-adb").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Uma instalação que passou do limite não pode terminar depois de a tela já ter dito que falhou.</summary>
    [Fact]
    public async Task Passar_do_limite_encerra_o_comando()
    {
        var done = Path.Combine(_folder, "feito.txt");
        var script = Path.Combine(_folder, "demora.cmd");
        await File.WriteAllTextAsync(script, "@waitfor /t 2 TelaDoisTeste >nul 2>&1\r\n@echo x>\"%~dp0feito.txt\"\r\n");
        var runner = new SystemAdbRunner(Path.Combine(Environment.SystemDirectory, "cmd.exe"), TimeSpan.FromMilliseconds(300));

        Assert.Equal(-1, await runner.RunAsync(["/c", script], CancellationToken.None));
        await Task.Delay(3000);
        Assert.False(File.Exists(done));
    }
}
