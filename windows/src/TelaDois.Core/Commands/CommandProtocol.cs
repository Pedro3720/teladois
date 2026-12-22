using System.Text.Json;
using System.Text.Json.Nodes;
using TelaDois.Core.Android;

namespace TelaDois.Core.Commands;

/// <summary>O que a Central do Celular vê do TelaDois no comando <c>estado</c>.</summary>
public sealed record CommandState(
    bool IPhoneConnected, string Android, string? AndroidModel, bool Monitor, bool Dark, string? StreamedMonitor)
{
    /// <summary>Os Androids no cabo.</summary>
    public IReadOnlyList<PhoneInfo> Phones { get; init; } = [];
}

/// <summary>Um monitor que pode ser transmitido: o nome do dispositivo (<c>\\.\DISPLAY1</c>) e o texto do menu.</summary>
public sealed record MonitorChoice(string Id, string Name);

/// <summary>O lado do TelaDois que o canal de comandos usa (implementado pela bandeja).</summary>
public interface ICommandTarget
{
    CommandState State();

    /// <summary>false = nenhum iPhone conectado (nada muda).</summary>
    bool SetMonitor(bool on);

    /// <summary>false = o modo monitor está desligado (nada muda).</summary>
    bool SetDark(bool on);

    IReadOnlyList<MonitorChoice> Monitors();

    /// <summary>false = esse monitor não está mais ligado.</summary>
    bool ChooseMonitor(string id);

    /// <summary>Segunda tela num Android; ligar um desliga o outro. false = esse celular não está no cabo.</summary>
    bool SetSecondScreen(string id, bool on);

    /// <summary>Instala ou atualiza o app em segundo plano. false = esse celular não está no cabo.</summary>
    bool InstallApp(string id);

    void OpenLog();

    /// <summary>Abre a janela que conecta o Zênite, para a página Meu dia.</summary>
    void OpenDayWindow();

    /// <summary>Fecha o TelaDois; chamado pelo servidor depois de mandar a resposta do <c>sair</c>.</summary>
    void Quit();
}

/// <summary>A linha JSON de resposta e se o TelaDois deve fechar depois de mandá-la.</summary>
public sealed record CommandReply(string Line, bool Quit);

/// <summary>Pedidos e respostas do canal de comandos da Central do Celular: uma linha JSON cada.</summary>
public static class CommandProtocol
{
    public const int MaxLineLength = 4096;
    public const string Unknown = "comando desconhecido";
    public const string Invalid = "pedido inválido";
    public const string NoIPhone = "sem iPhone conectado";
    public const string MonitorModeOff = "modo monitor desligado";
    public const string MonitorNotFound = "monitor não encontrado";
    public const string PhoneNotFound = "celular não encontrado";
    public const string Failed = "falha no TelaDois";

    public static CommandReply InvalidReply => Reply(Error(Invalid));

    /// <summary>Nunca lança: falha da bandeja vira <c>{"erro":"falha no TelaDois"}</c> e o motivo vai para <paramref name="log"/>.</summary>
    public static CommandReply Handle(string line, ICommandTarget target, Action<string> log)
    {
        JsonObject? request;
        try
        {
            request = JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            request = null;
        }
        if (request?["cmd"] is not JsonValue cmdValue || !cmdValue.TryGetValue(out string? cmd))
        {
            return InvalidReply;
        }
        try
        {
            return cmd switch
            {
                "estado" => Reply(StateJson(target.State())),
                "monitor" => Switch(request, target.SetMonitor, NoIPhone, target),
                "telaPreta" => Switch(request, target.SetDark, MonitorModeOff, target),
                "monitores" => Reply(MonitorsJson(target.Monitors())),
                "escolherMonitor" => WithId(request, target.ChooseMonitor, MonitorNotFound, target),
                "segundaTela" => request["ligado"] is JsonValue flag && flag.TryGetValue(out bool on)
                    ? WithId(request, id => target.SetSecondScreen(id, on), PhoneNotFound, target)
                    : InvalidReply,
                "instalarApp" => WithId(request, target.InstallApp, PhoneNotFound, target),
                "abrirRegistro" => Ok(target.OpenLog),
                "abrirPainelDoCelular" => Ok(target.OpenDayWindow),
                "sair" => new CommandReply(OkJson(), Quit: true),
                _ => Reply(Error(Unknown)),
            };
        }
        catch (Exception e)
        {
            log($"canal de comandos: \"{cmd}\" falhou: {e.Message}");
            return Reply(Error(Failed));
        }
    }

    private static CommandReply Switch(JsonObject request, Func<bool, bool> apply, string refused, ICommandTarget target)
    {
        if (request["ligado"] is not JsonValue value || !value.TryGetValue(out bool on))
        {
            return InvalidReply;
        }
        return Reply(apply(on) ? StateJson(target.State()) : Error(refused));
    }

    private static CommandReply WithId(JsonObject request, Func<string, bool> apply, string refused, ICommandTarget target)
    {
        if (request["id"] is not JsonValue value || !value.TryGetValue(out string? id) || string.IsNullOrEmpty(id))
        {
            return InvalidReply;
        }
        return Reply(apply(id) ? StateJson(target.State()) : Error(refused));
    }

    private static CommandReply Ok(Action action)
    {
        action();
        return Reply(OkJson());
    }

    private static CommandReply Reply(string json) => new(json, Quit: false);

    private static string OkJson() => new JsonObject { ["ok"] = true }.ToJsonString();

    private static string Error(string message) => new JsonObject { ["erro"] = message }.ToJsonString();

    private static string StateJson(CommandState state) => new JsonObject
    {
        ["iphone"] = state.IPhoneConnected ? "conectado" : "desconectado",
        ["android"] = state.Android,
        ["androidModelo"] = state.AndroidModel,
        ["monitor"] = state.Monitor,
        ["telaPreta"] = state.Dark,
        ["monitorTransmitido"] = state.StreamedMonitor,
        ["celulares"] = new JsonArray([.. state.Phones.Select(PhoneJson)]),
    }.ToJsonString();

    private static JsonNode PhoneJson(PhoneInfo phone) => new JsonObject
    {
        ["id"] = phone.Id,
        ["modelo"] = phone.Model,
        ["segundaTela"] = phone.SecondScreen,
        ["estado"] = PhoneStateName(phone.State),
        ["mensagem"] = phone.Message,
    };

    private static string PhoneStateName(PhoneState state) => state switch
    {
        PhoneState.NoApp => "semApp",
        PhoneState.OldApp => "appAntigo",
        PhoneState.Installing => "instalando",
        PhoneState.Off => "desligado",
        PhoneState.Opening => "abrindo",
        PhoneState.On => "ligado",
        PhoneState.Closed => "fechado",
        PhoneState.Unauthorized => "semAutorizacao",
        PhoneState.NoDriver => "semDriver",
        _ => "erro",
    };

    private static string MonitorsJson(IReadOnlyList<MonitorChoice> monitors)
    {
        var list = new JsonArray();
        foreach (var monitor in monitors)
        {
            list.Add(new JsonObject { ["id"] = monitor.Id, ["nome"] = monitor.Name });
        }
        return new JsonObject { ["monitores"] = list }.ToJsonString();
    }
}

/// <summary>O painel do Android em três palavras para a Central: conectado, desconectado ou parado.</summary>
public static class AndroidStateText
{
    /// <summary><paramref name="status"/> null = o painel do Android parou (porta em uso ou erro).</summary>
    public static string For(AndroidStatus? status) => status?.Kind switch
    {
        AndroidLinkKind.Connected => "conectado",
        AndroidLinkKind.Waiting or AndroidLinkKind.NoDevice or AndroidLinkKind.Unauthorized => "desconectado",
        _ => "parado",
    };
}
