using TelaDois.Core.Commands;

namespace TelaDois.Core.Tests.Fakes;

/// <summary>Bandeja de mentira para o canal de comandos: guarda o estado e as chamadas (pode ser chamada de várias threads).</summary>
internal sealed class FakeCommandTarget : ICommandTarget
{
    private readonly Lock _gate = new();
    private readonly List<string> _calls = [];

    public CommandState Current { get; set; } = new(false, "desconectado", null, false, false, @"\\.\DISPLAY1");

    public List<MonitorChoice> Screens { get; } =
    [
        new(@"\\.\DISPLAY1", "DISPLAY1 · 1920×1080 (principal)"),
        new(@"\\.\DISPLAY2", "DISPLAY2 · 1366×768"),
    ];

    public Exception? Failure { get; set; }

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    private void Add(string call)
    {
        lock (_gate)
        {
            _calls.Add(call);
        }
    }

    public CommandState State()
    {
        if (Failure is not null)
        {
            throw Failure;
        }
        Add("estado");
        return Current;
    }

    public bool SetMonitor(bool on)
    {
        Add($"monitor {on}");
        if (!Current.IPhoneConnected)
        {
            return false;
        }
        Current = Current with { Monitor = on, Dark = on && Current.Dark };
        return true;
    }

    public bool SetDark(bool on)
    {
        Add($"telaPreta {on}");
        if (!Current.Monitor)
        {
            return false;
        }
        Current = Current with { Dark = on };
        return true;
    }

    public IReadOnlyList<MonitorChoice> Monitors() => Screens;

    public bool ChooseMonitor(string id)
    {
        Add($"escolher {id}");
        if (Screens.All(s => s.Id != id))
        {
            return false;
        }
        Current = Current with { StreamedMonitor = id };
        return true;
    }

    public bool SetSecondScreen(string id, bool on)
    {
        Add($"segundaTela {id} {on}");
        return Current.Phones.Any(p => p.Id == id);
    }

    public bool InstallApp(string id)
    {
        Add($"instalarApp {id}");
        return Current.Phones.Any(p => p.Id == id);
    }

    public void OpenLog() => Add("registro");

    public void OpenDayWindow() => Add("painel do celular");

    public void Quit() => Add("sair");
}
