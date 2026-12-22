namespace TelaDois.Core;

/// <summary>
/// Opções da linha de comando do <c>TelaDois.exe</c>. <c>--sem-icone</c>: a Central do Celular abre o TelaDois por
/// dentro dela, sem o ícone próprio na bandeja; o resto funciona igual (atalhos, túnel, painel do Android, canal).
/// </summary>
public sealed record TrayOptions(bool ShowIcon)
{
    public const string NoIconArgument = "--sem-icone";

    public static TrayOptions Parse(IReadOnlyList<string> args) =>
        new(!args.Any(a => string.Equals(a, NoIconArgument, StringComparison.OrdinalIgnoreCase)));
}
