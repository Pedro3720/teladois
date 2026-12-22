using TelaDois.Core.Android;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Android;

public sealed class PhoneAppTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("teladois-apk").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private PhoneApp Create(FakeAdbPhone phone, FakeAdbRunner? runner = null) =>
        new(runner ?? new FakeAdbRunner(), new AdbServerClient(phone.Endpoint), _folder);

    [Theory]
    [InlineData("package:app.teladois versionCode:7\n", 7)]
    [InlineData("package:app.teladois.outro versionCode:9\r\npackage:app.teladois versionCode:3\r\n", 3)]
    [InlineData("package:app.teladois.outro versionCode:9\n", 0)]
    [InlineData("", 0)]
    public async Task Le_a_versao_instalada(string output, int expected)
    {
        await using var phone = new FakeAdbPhone(_ => output);
        Assert.Equal(expected, await Create(phone).InstalledVersionAsync("SERIAL0A54", CancellationToken.None));
    }

    [Fact]
    public async Task Resposta_estranha_e_falha_e_nao_app_ausente()
    {
        await using var phone = new FakeAdbPhone(_ => "cmd: Can't find service: package\n");
        await Assert.ThrowsAsync<IOException>(() => Create(phone).InstalledVersionAsync("SERIAL0A54", CancellationToken.None));
    }

    [Theory]
    [InlineData(null, 2)]
    [InlineData("5\n", 5)]
    [InlineData("1", 2)]
    [InlineData("abc", 2)]
    public async Task Versao_exigida_vem_do_arquivo_ao_lado_do_apk(string? content, int expected)
    {
        if (content is not null)
        {
            await File.WriteAllTextAsync(Path.Combine(_folder, "versao.txt"), content);
        }
        await using var phone = new FakeAdbPhone();
        Assert.Equal(expected, Create(phone).RequiredVersion);
    }

    [Fact]
    public async Task Instala_so_no_celular_pedido()
    {
        var apk = Path.Combine(_folder, "TelaDois.apk");
        await File.WriteAllTextAsync(apk, "apk");
        await using var phone = new FakeAdbPhone();
        var runner = new FakeAdbRunner();
        Assert.Null(await Create(phone, runner).InstallAsync("SERIAL0A54", CancellationToken.None));
        Assert.Equal(["-s SERIAL0A54 shell am force-stop app.teladois", $"-s SERIAL0A54 install -r {apk}"], runner.Calls);
        Assert.StartsWith("Não deu para instalar", await Create(phone, new FakeAdbRunner(_ => 1)).InstallAsync("SERIAL0A54", CancellationToken.None));
    }

    [Fact]
    public async Task Sem_o_apk_explica_e_nao_chama_o_adb()
    {
        await using var phone = new FakeAdbPhone();
        var runner = new FakeAdbRunner();
        Assert.Equal("O app não veio com esta instalação do TelaDois", await Create(phone, runner).InstallAsync("SERIAL0A54", CancellationToken.None));
        Assert.Empty(runner.Calls);
    }
}
