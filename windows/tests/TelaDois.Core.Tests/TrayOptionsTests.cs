namespace TelaDois.Core.Tests;

public class TrayOptionsTests
{
    [Fact]
    public void Sem_argumentos_mostra_o_icone() => Assert.True(TrayOptions.Parse([]).ShowIcon);

    [Theory]
    [InlineData("--sem-icone")]
    [InlineData("--SEM-ICONE")]
    public void Sem_icone_esconde_o_icone(string arg) => Assert.False(TrayOptions.Parse([arg]).ShowIcon);

    [Fact]
    public void Argumento_desconhecido_e_ignorado() => Assert.True(TrayOptions.Parse(["--outra-coisa"]).ShowIcon);
}
