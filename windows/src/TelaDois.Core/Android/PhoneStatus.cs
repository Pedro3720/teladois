namespace TelaDois.Core.Android;

public enum PhoneState
{
    NoApp,
    OldApp,
    Installing,
    Off,
    Opening,
    On,
    Closed,
    Unauthorized,
    NoDriver,
    Error,
}

/// <summary>Estado da segunda tela num celular e, se houver, o motivo em uma frase curta.</summary>
public sealed record PhoneStatus(PhoneState State, string? Message = null);

/// <summary>Um celular no cabo como a Central e a bandeja mostram. <paramref name="Id"/> é o serial: nunca vai ao registro.</summary>
public sealed record PhoneInfo(string Id, string Model, bool SecondScreen, PhoneState State, string? Message);
