using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using TelaDois.Core.Commands;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Commands;

public sealed class CommandServerTests : IAsyncLifetime
{
    private readonly string _name = "teladois-teste-" + Guid.NewGuid().ToString("N");
    private readonly FakeCommandTarget _target = new();
    private CommandServer _server = null!;

    public Task InitializeAsync()
    {
        _server = new CommandServer(_name, _target, _ => { }) { ReadTimeout = TimeSpan.FromMilliseconds(300) };
        _server.Start();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _server.DisposeAsync();

    private async Task<string> SendAsync(string payload)
    {
        await using var pipe = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(2000);
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(payload));
        using var reader = new StreamReader(pipe, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private static string? Field(string reply, string name)
    {
        using var doc = JsonDocument.Parse(reply);
        return doc.RootElement.TryGetProperty(name, out var value) ? value.ToString() : null;
    }

    [Fact]
    public async Task Responde_uma_linha_e_fecha_a_conexao()
    {
        var reply = await SendAsync("{\"cmd\":\"estado\"}\n");
        Assert.EndsWith("\n", reply);
        Assert.Equal("desconectado", Field(reply, "iphone"));
    }

    [Fact]
    public async Task Atende_pedidos_seguidos()
    {
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal("desconectado", Field(await SendAsync("{\"cmd\":\"estado\"}\n"), "iphone"));
        }
    }

    [Fact]
    public async Task Atende_pedidos_ao_mesmo_tempo()
    {
        var replies = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => SendAsync("{\"cmd\":\"estado\"}\n")));
        Assert.All(replies, reply => Assert.Equal("desconectado", Field(reply, "iphone")));
    }

    [Fact]
    public async Task Sair_responde_e_so_depois_fecha_o_TelaDois()
    {
        Assert.Equal("True", Field(await SendAsync("{\"cmd\":\"sair\"}\n"), "ok"));
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!_target.Calls.Contains("sair") && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }
        Assert.Contains("sair", _target.Calls);
    }

    [Fact]
    public async Task Linha_grande_demais_e_recusada()
    {
        var reply = await SendAsync(new string('a', CommandProtocol.MaxLineLength + 100) + "\n");
        Assert.Equal(CommandProtocol.Invalid, Field(reply, "erro"));
    }

    [Fact]
    public async Task Cliente_calado_e_desligado_sem_resposta()
    {
        await using var pipe = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(2000);
        using var reader = new StreamReader(pipe, Encoding.UTF8);
        var reply = await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("", reply);
    }

    [Fact]
    public async Task Clientes_que_nao_leem_a_resposta_nao_travam_o_canal()
    {
        var silent = new List<NamedPipeClientStream>();
        try
        {
            for (var i = 0; i < 4; i++)
            {
                var pipe = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous);
                silent.Add(pipe);
                await pipe.ConnectAsync(2000);
                await pipe.WriteAsync(Encoding.UTF8.GetBytes("{\"cmd\":\"estado\"}\n"));
            }
            var reply = await SendAsync("{\"cmd\":\"estado\"}\n").WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal("desconectado", Field(reply, "iphone"));
        }
        finally
        {
            foreach (var pipe in silent)
            {
                await pipe.DisposeAsync();
            }
        }
    }

    [Fact]
    public void So_o_usuario_atual_tem_acesso()
    {
        if (OperatingSystem.IsWindows())
        {
            using var pipe = _server.NewPipe();
            // CurrentUserOnly dá o pipe ao dono do token: o próprio usuário, ou o grupo Administradores quando o
            // processo roda elevado (como no GitHub Actions). Nunca a Todos nem a Usuários.
            var me = WindowsIdentity.GetCurrent().Owner;
            var rules = pipe.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<PipeAccessRule>().ToList();
            Assert.NotEmpty(rules);
            foreach (var rule in rules)
            {
                Assert.Equal(me, rule.IdentityReference);
            }
        }
    }

    [Fact]
    public async Task Depois_de_fechar_ninguem_conecta()
    {
        await _server.DisposeAsync();
        await using var pipe = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Assert.ThrowsAsync<TimeoutException>(() => pipe.ConnectAsync(300));
    }
}
