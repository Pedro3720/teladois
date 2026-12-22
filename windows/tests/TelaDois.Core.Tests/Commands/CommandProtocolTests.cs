using System.Text.Json;
using TelaDois.Core.Android;
using TelaDois.Core.Commands;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Commands;

public class CommandProtocolTests
{
    private readonly FakeCommandTarget _target = new();
    private readonly List<string> _log = [];

    private JsonElement Ask(string line) => Ask(line, out _);

    private JsonElement Ask(string line, out bool quit)
    {
        var reply = CommandProtocol.Handle(line, _target, _log.Add);
        quit = reply.Quit;
        using var doc = JsonDocument.Parse(reply.Line);
        return doc.RootElement.Clone();
    }

    private static string Error(JsonElement reply) => reply.GetProperty("erro").GetString()!;

    [Fact]
    public void Estado_traz_tudo_que_a_Central_mostra()
    {
        _target.Current = new CommandState(true, "conectado", "SM_A546E", true, false, @"\\.\DISPLAY2");
        var reply = Ask("""{"cmd":"estado"}""");
        Assert.Equal("conectado", reply.GetProperty("iphone").GetString());
        Assert.Equal("conectado", reply.GetProperty("android").GetString());
        Assert.Equal("SM_A546E", reply.GetProperty("androidModelo").GetString());
        Assert.True(reply.GetProperty("monitor").GetBoolean());
        Assert.False(reply.GetProperty("telaPreta").GetBoolean());
        Assert.Equal(@"\\.\DISPLAY2", reply.GetProperty("monitorTransmitido").GetString());
    }

    [Fact]
    public void Estado_sem_modelo_e_sem_monitor_manda_null()
    {
        _target.Current = new CommandState(false, "parado", null, false, false, null);
        var reply = Ask("""{"cmd":"estado"}""");
        Assert.Equal("desconectado", reply.GetProperty("iphone").GetString());
        Assert.Equal(JsonValueKind.Null, reply.GetProperty("androidModelo").ValueKind);
        Assert.Equal(JsonValueKind.Null, reply.GetProperty("monitorTransmitido").ValueKind);
    }

    [Fact]
    public void Monitor_liga_e_devolve_o_estado_novo()
    {
        _target.Current = _target.Current with { IPhoneConnected = true };
        Assert.True(Ask("""{"cmd":"monitor","ligado":true}""").GetProperty("monitor").GetBoolean());
        Assert.Equal(["monitor True", "estado"], _target.Calls);
    }

    [Fact]
    public void Monitor_sem_iPhone_e_recusado()
    {
        Assert.Equal(CommandProtocol.NoIPhone, Error(Ask("""{"cmd":"monitor","ligado":true}""")));
    }

    [Fact]
    public void Tela_preta_so_com_o_modo_monitor()
    {
        Assert.Equal(CommandProtocol.MonitorModeOff, Error(Ask("""{"cmd":"telaPreta","ligado":true}""")));
        _target.Current = _target.Current with { IPhoneConnected = true, Monitor = true };
        Assert.True(Ask("""{"cmd":"telaPreta","ligado":true}""").GetProperty("telaPreta").GetBoolean());
    }

    [Theory]
    [InlineData("""{"cmd":"monitor"}""")]
    [InlineData("""{"cmd":"monitor","ligado":"sim"}""")]
    [InlineData("""{"cmd":"telaPreta","ligado":1}""")]
    [InlineData("""{"cmd":"escolherMonitor"}""")]
    [InlineData("""{"cmd":"segundaTela","id":"SERIAL0A54"}""")]
    [InlineData("""{"cmd":"segundaTela","ligado":true}""")]
    [InlineData("""{"cmd":"instalarApp","id":5}""")]
    [InlineData("""{"cmd":"escolherMonitor","id":""}""")]
    public void Argumento_errado_e_pedido_invalido_sem_mexer_em_nada(string line)
    {
        Assert.Equal(CommandProtocol.Invalid, Error(Ask(line)));
        Assert.Empty(_target.Calls);
    }

    [Fact]
    public void Monitores_lista_id_e_nome()
    {
        var list = Ask("""{"cmd":"monitores"}""").GetProperty("monitores");
        Assert.Equal(2, list.GetArrayLength());
        Assert.Equal(@"\\.\DISPLAY2", list[1].GetProperty("id").GetString());
        Assert.Equal("DISPLAY2 · 1366×768", list[1].GetProperty("nome").GetString());
    }

    [Fact]
    public void Escolher_monitor_existente_e_desconhecido()
    {
        Assert.Equal(@"\\.\DISPLAY2", Ask("""{"cmd":"escolherMonitor","id":"\\\\.\\DISPLAY2"}""").GetProperty("monitorTransmitido").GetString());
        Assert.Equal(CommandProtocol.MonitorNotFound, Error(Ask("""{"cmd":"escolherMonitor","id":"\\\\.\\DISPLAY9"}""")));
    }

    [Theory]
    [InlineData(PhoneState.NoApp, "semApp")]
    [InlineData(PhoneState.OldApp, "appAntigo")]
    [InlineData(PhoneState.Installing, "instalando")]
    [InlineData(PhoneState.Off, "desligado")]
    [InlineData(PhoneState.Opening, "abrindo")]
    [InlineData(PhoneState.On, "ligado")]
    [InlineData(PhoneState.Closed, "fechado")]
    [InlineData(PhoneState.Unauthorized, "semAutorizacao")]
    [InlineData(PhoneState.NoDriver, "semDriver")]
    [InlineData(PhoneState.Error, "erro")]
    public void Estado_lista_os_celulares(PhoneState state, string name)
    {
        _target.Current = _target.Current with { Phones = [new PhoneInfo("SERIAL0A54", "SM A546E", true, state, "motivo")] };
        var phone = Assert.Single(Ask("""{"cmd":"estado"}""").GetProperty("celulares").EnumerateArray().ToList());
        Assert.Equal("SERIAL0A54", phone.GetProperty("id").GetString());
        Assert.Equal("SM A546E", phone.GetProperty("modelo").GetString());
        Assert.True(phone.GetProperty("segundaTela").GetBoolean());
        Assert.Equal(name, phone.GetProperty("estado").GetString());
        Assert.Equal("motivo", phone.GetProperty("mensagem").GetString());
    }

    [Fact]
    public void Segunda_tela_e_instalacao_vao_para_o_celular_pedido()
    {
        _target.Current = _target.Current with { Phones = [new PhoneInfo("SERIAL0A54", "SM A546E", false, PhoneState.Off, null)] };
        Assert.Equal(1, Ask("""{"cmd":"segundaTela","id":"SERIAL0A54","ligado":true}""").GetProperty("celulares").GetArrayLength());
        Ask("""{"cmd":"instalarApp","id":"SERIAL0A54"}""");
        Assert.Equal(["segundaTela SERIAL0A54 True", "estado", "instalarApp SERIAL0A54", "estado"], _target.Calls);
        Assert.Equal(CommandProtocol.PhoneNotFound, Error(Ask("""{"cmd":"segundaTela","id":"OUTRO","ligado":true}""")));
        Assert.Equal(CommandProtocol.PhoneNotFound, Error(Ask("""{"cmd":"instalarApp","id":"OUTRO"}""")));
    }

    [Fact]
    public void Abrir_registro_responde_ok()
    {
        Assert.True(Ask("""{"cmd":"abrirRegistro"}""", out var quit).GetProperty("ok").GetBoolean());
        Assert.False(quit);
        Assert.Equal(["registro"], _target.Calls);
    }

    [Fact]
    public void Abrir_painel_do_celular_responde_ok()
    {
        Assert.True(Ask("""{"cmd":"abrirPainelDoCelular"}""", out var quit).GetProperty("ok").GetBoolean());
        Assert.False(quit);
        Assert.Equal(["painel do celular"], _target.Calls);
    }

    [Fact]
    public void Sair_responde_ok_e_pede_para_fechar_depois()
    {
        Assert.True(Ask("""{"cmd":"sair"}""", out var quit).GetProperty("ok").GetBoolean());
        Assert.True(quit);
        Assert.Empty(_target.Calls); // quem fecha é o servidor, depois de mandar a resposta
    }

    [Theory]
    [InlineData("isso não é json")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"cmd":5}""")]
    public void Pedido_estranho_e_invalido(string line) => Assert.Equal(CommandProtocol.Invalid, Error(Ask(line)));

    [Fact]
    public void Comando_que_nao_existe() => Assert.Equal(CommandProtocol.Unknown, Error(Ask("""{"cmd":"formatar"}""")));

    [Fact]
    public void Falha_na_bandeja_vira_erro_e_vai_ao_registro()
    {
        _target.Failure = new InvalidOperationException("janela fechando");
        Assert.Equal(CommandProtocol.Failed, Error(Ask("""{"cmd":"estado"}""")));
        Assert.Contains(_log, line => line.Contains("janela fechando"));
    }

    [Theory]
    [InlineData(AndroidLinkKind.Connected, "conectado")]
    [InlineData(AndroidLinkKind.Waiting, "desconectado")]
    [InlineData(AndroidLinkKind.NoDevice, "desconectado")]
    [InlineData(AndroidLinkKind.Unauthorized, "desconectado")]
    [InlineData(AndroidLinkKind.AdbMissing, "parado")]
    [InlineData(AndroidLinkKind.ReverseFailed, "parado")]
    public void Estado_do_Android_em_tres_palavras(AndroidLinkKind kind, string text) =>
        Assert.Equal(text, AndroidStateText.For(new AndroidStatus(kind)));

    [Fact]
    public void Painel_do_Android_parado_sem_estado() => Assert.Equal("parado", AndroidStateText.For(null));
}
