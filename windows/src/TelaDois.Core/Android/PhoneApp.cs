using System.Globalization;
using System.Text.RegularExpressions;

namespace TelaDois.Core.Android;

/// <summary>O app TelaDois nos celulares: versão instalada e instalação pelo cabo.</summary>
public interface IPhoneApp
{
    /// <summary>A menor versão que serve como segunda tela.</summary>
    int RequiredVersion { get; }

    /// <summary>0 = não instalado. Lança <see cref="IOException"/> se o celular não respondeu.</summary>
    Task<int> InstalledVersionAsync(string serial, CancellationToken ct);

    /// <summary><c>null</c> = instalou; senão, o motivo para mostrar ao usuário.</summary>
    Task<string?> InstallAsync(string serial, CancellationToken ct);
}

/// <summary>
/// O APK e o <c>versao.txt</c> acompanham o TelaDois na pasta <c>android</c>. Sem eles (instalador montado sem o app), o
/// app já instalado continua servindo a partir da versão <see cref="FirstWithVideo"/>.
/// </summary>
public sealed partial class PhoneApp(IAdbRunner installer, AdbServerClient adb, string folder) : IPhoneApp
{
    /// <summary>A versão 1 foi só a prova do cabo.</summary>
    public const int FirstWithVideo = 2;

    private readonly string _apk = Path.Combine(folder, "TelaDois.apk");

    public int RequiredVersion { get; } = ReadVersion(Path.Combine(folder, "versao.txt"));

    public async Task<int> InstalledVersionAsync(string serial, CancellationToken ct)
    {
        var output = await adb.ShellAsync(serial, "pm list packages --user 0 --show-versioncode app.teladois", ct);
        if (Installed().Match(output) is { Success: true } match)
        {
            return int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
        }
        // Sem o app a saída vem vazia (ou só com outros pacotes); qualquer outro texto é erro do celular.
        return output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).All(l => l.StartsWith("package:", StringComparison.Ordinal))
            ? 0
            : throw new IOException("o celular não informou os apps instalados");
    }

    public async Task<string?> InstallAsync(string serial, CancellationToken ct)
    {
        if (!File.Exists(_apk))
        {
            return "O app não veio com esta instalação do TelaDois";
        }
        // Atualizado aberto, o Android reabre o app por conta própria e derruba a conexão que o PC acabou de fazer.
        await installer.RunAsync(["-s", serial, "shell", "am", "force-stop", "app.teladois"], ct);
        return await installer.RunAsync(["-s", serial, "install", "-r", _apk], ct) == 0
            ? null
            : "Não deu para instalar. Desbloqueie o celular, aceite a instalação e tente de novo";
    }

    private static int ReadVersion(string path)
    {
        try
        {
            return Math.Max(FirstWithVideo, int.Parse(File.ReadAllText(path).Trim(), CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or OverflowException)
        {
            return FirstWithVideo;
        }
    }

    [GeneratedRegex(@"^package:app\.teladois versionCode:(\d{1,9})\s*$", RegexOptions.Multiline)]
    private static partial Regex Installed();
}
