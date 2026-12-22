using System.Diagnostics;
using TelaDois.Core.Display;
using TelaDois.Core.Link;

namespace TelaDois.Core.Video;

/// <summary>
/// Ao ligar o vídeo de uma sessão: acha o FFmpeg; ativa o dispositivo do monitor virtual, liga-o com a resolução do
/// iPhone ÷ 1,75 (<see cref="VirtualMonitorSize"/>, para a escala 100%) e captura ele (Estender); sem driver, ou se ativar/ligar/achar o monitor falhar, captura um monitor existente
/// (Duplicar). Toda falha depois de ativar desliga e desativa o monitor (o Windows só o lista enquanto está em uso).
/// Só mexe em monitores pelo <see cref="IVirtualMonitor"/>.
/// </summary>
public sealed class VideoFeedFactory(
    string? ffmpegPath,
    IProcessRunner runner,
    Func<IReadOnlyList<DisplayOutput>> displays,
    Func<string?> preferredMonitor,
    Action<string> log,
    IVirtualMonitor? virtualMonitor = null)
{
    public const ushort Fps = 60;

    private readonly EncoderProbe? _probe = ffmpegPath is null ? null : new EncoderProbe(runner, ffmpegPath, log);

    public event Action? FfmpegMissing;

    /// <summary>O monitor virtual não respondeu: a Segunda Tela duplica um monitor existente.</summary>
    public event Action? DriverMissing;

    /// <summary>
    /// O driver está instalado, mas sem as tarefas do Windows que ativam/desativam o dispositivo (instalação antiga): a
    /// Segunda Tela estende, mas o Windows continua listando o monitor virtual quando ele não está em uso.
    /// </summary>
    public event Action? DeviceSwitchMissing;

    /// <summary>
    /// O monitor virtual ligou com escala diferente de 100% (o valor vem em %, ex.: 175): programas antigos sem DPI por
    /// monitor ficam presos num monitor quando o Windows mistura escalas. O TelaDois não muda a escala sozinho. Avisa a
    /// cada abertura; quem assina decide se repete. Um assinante que lança não atrapalha a Segunda Tela.
    /// </summary>
    public event Action<int>? ScaleNotNative;

    /// <summary>
    /// O driver do monitor virtual não tem o modo ÷ 1,75 (instalador de antes da Etapa 5d): a Segunda Tela estende no
    /// tamanho do iPhone, como antes. Avisa a cada abertura; um assinante que lança não atrapalha a Segunda Tela.
    /// </summary>
    public event Action? DriverModesOutdated;

    /// <summary>Quanto esperar o monitor recém-ligado aparecer na DXGI (o IddCx pode levar segundos).</summary>
    public TimeSpan OutputWait { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// A captura, ou <c>null</c> sem FFmpeg, sem monitor ou com qualquer falha (registrada no log): o vídeo nunca
    /// derruba o túnel. Só o cancelamento de <c>ct</c> sai como exceção.
    /// </summary>
    public Task<IVideoFeed?> OpenAsync(HelloInfo hello, CancellationToken ct) => OpenAsync(hello, VideoTarget.IPhone, ct);

    /// <inheritdoc cref="OpenAsync(HelloInfo, CancellationToken)"/>
    public async Task<IVideoFeed?> OpenAsync(HelloInfo hello, VideoTarget target, CancellationToken ct)
    {
        try
        {
            return await TryOpenAsync(hello, target, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log($"Segunda Tela indisponível: {e.Message}");
            return null;
        }
    }

    private async Task<IVideoFeed?> TryOpenAsync(HelloInfo hello, VideoTarget target, CancellationToken ct)
    {
        if (ffmpegPath is null || _probe is null)
        {
            log("FFmpeg não encontrado: rode o instalador do TelaDois de novo (ou instale com 'winget install Gyan.FFmpeg')");
            FfmpegMissing?.Invoke();
            return null;
        }
        if (virtualMonitor is not null)
        {
            // Desativado, o driver nem responde ao pipe: primeiro tenta ativar; "sem driver" só quando nada responde.
            var (poweredOn, canPowerOff) = await PowerOnCleaningUpAsync(virtualMonitor, ct);
            if (poweredOn)
            {
                if (!canPowerOff)
                {
                    DeviceSwitchMissing?.Invoke();
                }
                if (await TryExtendAsync(virtualMonitor, _probe, ffmpegPath, hello, target, ct) is { } extended)
                {
                    return extended;
                }
            }
            else if (canPowerOff)
            {
                // A tarefa que ativa já rodou: o dispositivo pode ativar depois da espera, então desativa para o
                // Windows não listar o monitor sem uso.
                log($"o monitor virtual não ativou: {target.Fallback}");
                await PowerOffQuietlyAsync(virtualMonitor);
            }
            else if (await virtualMonitor.IsInstalledAsync(ct))
            {
                log($"o driver do monitor virtual responde, mas o monitor não aparece no Windows: {target.Fallback}");
            }
            else
            {
                log($@"monitor virtual não instalado: {target.Fallback} (para estender, rode o instalador do TelaDois de novo, ou tools\vdd\instalar-vdd.ps1 como administrador)");
                (target.DriverMissing ?? DriverMissing)?.Invoke();
            }
        }
        if (!target.CanMirror)
        {
            return null;
        }
        // Duplicar nunca escolhe o monitor virtual (pode ter ficado ligado se o Detach falhou).
        var output = DisplayCatalog.Choose(displays(), preferredMonitor(), virtualMonitor?.Find());
        if (output is null)
        {
            log("nenhum monitor para transmitir");
            return null;
        }
        var profile = await _probe.ChooseAsync(output.OutputIndex, ct);
        log($"duplicando {output.DeviceName} ({output.Width}×{output.Height}) com {profile.Id} para o {target.Name} {hello.Width}×{hello.Height}");
        return Capture(_probe, ffmpegPath, profile, output);
    }

    /// <summary>
    /// A captura de <paramref name="output"/>. Se ela terminar sem nenhuma imagem (a sondagem passou, mas a linha real
    /// falha nesta saída), o perfil guardado é esquecido: a próxima abertura sonda de novo. O CONFIG leva o tamanho
    /// codificado (par, se o perfil corta), não o do monitor.
    /// </summary>
    private FfmpegCapture Capture(EncoderProbe probe, string ffmpeg, EncoderProfile profile, DisplayOutput output,
        Func<IReadOnlyList<string>?>? restartArguments = null, int? giveUpAfter = null)
    {
        var (width, height) = profile.EncodedSize(output.Width, output.Height);
        return new(runner, ffmpeg, FfmpegArguments.ForMonitor(profile, output.OutputIndex, Fps),
            new VideoConfig((uint)width, (uint)height, Fps), log,
            endedWithoutFrames: () =>
            {
                if (probe.Forget(profile))
                {
                    log($"a captura com {profile.Id} terminou sem nenhuma imagem: a próxima conexão testa as compressões de novo");
                }
            },
            restartArguments: restartArguments, giveUpAfter: giveUpAfter);
    }

    /// <summary>
    /// O número do monitor na DXGI muda quando outro liga ou desliga: reiniciar com o antigo mostraria outro monitor. Se o
    /// monitor virtual não está na lista, não captura nada.
    /// </summary>
    private IReadOnlyList<string>? ArgumentsFor(EncoderProfile profile, string device)
    {
        if (FindOutput(device) is { } output)
        {
            return FfmpegArguments.ForMonitor(profile, output.OutputIndex, Fps);
        }
        log($"o monitor virtual {device} não está na DXGI: nada foi capturado");
        return null;
    }

    private DisplayOutput? FindOutput(string device) =>
        displays().FirstOrDefault(o => string.Equals(o.DeviceName, device, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Liga o monitor virtual (já ativado) e captura ele; <c>null</c> para cair em Duplicar (motivo no log). Em qualquer
    /// falha, inclusive o cancelamento, tira o monitor do desktop e desativa o dispositivo antes de sair.
    /// </summary>
    private async Task<IVideoFeed?> TryExtendAsync(IVirtualMonitor monitor, EncoderProbe probe, string ffmpeg, HelloInfo hello, VideoTarget target, CancellationToken ct)
    {
        string device;
        DisplayModeInfo mode;
        int width, height;
        try
        {
            (width, height) = AttachSize(monitor, hello, target);
            (device, mode) = monitor.Attach(width, height);
        }
        catch (Exception e) when (e is DisplayChangeException or InvalidOperationException)
        {
            log($"não deu para ligar o monitor virtual: {e.Message}; {target.Fallback}");
            await PowerOffQuietlyAsync(monitor);
            return null;
        }
        catch
        {
            // Exceção inesperada: desativa o dispositivo e deixa a fábrica registrar/propagar como sempre.
            await PowerOffQuietlyAsync(monitor);
            throw;
        }
        try
        {
            if (mode.Width != width || mode.Height != height)
            {
                log($"o monitor virtual não tem {width}×{height}: usando {mode.Width}×{mode.Height}");
            }
            var waited = Stopwatch.StartNew();
            var output = await WaitForOutputAsync(device, ct);
            if (output is null)
            {
                // Distingue os dois casos para o diagnóstico no aparelho: mexer no adaptador (<gpu> do XML) só ajuda no 2º.
                log(monitor.IsAttached(device)
                    ? $"monitor virtual {device} no desktop, mas fora do adaptador 0 da DXGI em {OutputWait.TotalSeconds:0} s (o ddagrab não o enxerga): {target.Fallback}"
                    : $"o Windows aceitou ligar o monitor virtual {device}, mas ele não entrou no desktop em {OutputWait.TotalSeconds:0} s (mesmo gravando no registro): {target.Fallback}");
                VirtualMonitorFeed.DetachAndVerify(monitor, device, log);
                await PowerOffQuietlyAsync(monitor);
                return null;
            }
            log($"monitor virtual {device} na DXGI em {waited.ElapsedMilliseconds} ms (saída {output.OutputIndex})");
            ReportScale(monitor, device, target);
            var profile = await probe.ChooseAsync(output.OutputIndex, ct);
            log($"estendendo para o {target.Name}: {device} ({output.Width}×{output.Height}) com {profile.Id}");
            return new VirtualMonitorFeed(Capture(probe, ffmpeg, profile, output, () => ArgumentsFor(profile, device), target.GiveUpAfter), monitor, device, log);
        }
        catch
        {
            VirtualMonitorFeed.DetachAndVerify(monitor, device, log);
            await PowerOffQuietlyAsync(monitor);
            throw;
        }
    }

    /// <summary>
    /// <see cref="IVirtualMonitor.PowerOnAsync"/> e depois <see cref="IVirtualMonitor.CanPowerOffAsync"/>; se um dos dois
    /// lançar (inclusive cancelamento, com o cabo saindo durante a espera ou a consulta), a tarefa que ativa pode ter
    /// rodado: desativa o dispositivo e relança.
    /// </summary>
    private async Task<(bool PoweredOn, bool CanPowerOff)> PowerOnCleaningUpAsync(IVirtualMonitor monitor, CancellationToken ct)
    {
        try
        {
            var poweredOn = await monitor.PowerOnAsync(ct);
            return (poweredOn, await monitor.CanPowerOffAsync(ct));
        }
        catch
        {
            await PowerOffQuietlyAsync(monitor);
            throw;
        }
    }

    /// <summary>
    /// Etapa 5d: o tamanho do iPhone ÷ 1,75 (<see cref="VirtualMonitorSize"/>), para o monitor em escala 100% (o iPhone
    /// amplia a imagem). Se o driver informa modos e esse não está entre eles (instalador antigo), pedir o novo cairia na
    /// proporção mais perto (2796×1290 para 1460×674), pior que antes: liga no tamanho do iPhone, como antes da 5d, e
    /// dispara <see cref="DriverModesOutdated"/>. Lista vazia (o Windows não respondeu) não prova nada: pede o novo.
    /// </summary>
    private (int Width, int Height) AttachSize(IVirtualMonitor monitor, HelloInfo hello, VideoTarget target)
    {
        var phone = ((int)Math.Min(hello.Width, int.MaxValue), (int)Math.Min(hello.Height, int.MaxValue));
        var (width, height) = target.MonitorSize(phone.Item1, phone.Item2);
        var modes = monitor.Modes();
        if (modes.Count == 0 || modes.Any(m => m.Width == width && m.Height == height))
        {
            return (width, height);
        }
        log($"o driver do monitor virtual não tem {width}×{height} (instalação antiga): ligando em {phone.Item1}×{phone.Item2} como antes; " +
            @"para a escala 100%, rode o instalador do TelaDois de novo (ou tools\vdd\instalar-vdd.ps1 como administrador)");
        try
        {
            DriverModesOutdated?.Invoke();
        }
        catch (Exception e)
        {
            log($"o aviso do instalador antigo falhou: {e.Message}");
        }
        return phone;
    }

    /// <summary>Registra a escala efetiva do monitor virtual recém-ligado (96 DPI = 100%) e avisa se não for 100%. Nunca lança.</summary>
    private void ReportScale(IVirtualMonitor monitor, string device, VideoTarget target)
    {
        int? dpi;
        try
        {
            dpi = monitor.EffectiveDpi(device);
        }
        catch (Exception e)
        {
            log($"não deu para ler a escala do monitor virtual {device}: {e.Message}");
            return;
        }
        if (dpi is not { } value)
        {
            log($"não deu para ler a escala do monitor virtual {device}");
            return;
        }
        var percent = (int)Math.Round(value * 100.0 / NativeDpi);
        if (value == NativeDpi)
        {
            log($"escala do monitor virtual {device}: 100%");
            return;
        }
        log($"escala do monitor virtual {device}: {percent}% ({value} DPI); deixe em 100% para programas antigos andarem por todas as telas " +
            $"(Configurações → Tela → monitor do {target.Name} → Escala)");
        try
        {
            ScaleNotNative?.Invoke(percent);
        }
        catch (Exception e)
        {
            log($"o aviso da escala falhou: {e.Message}");
        }
    }

    /// <summary>DPI da escala 100% no Windows.</summary>
    private const int NativeDpi = 96;

    // Sem o ct da sessão: também roda depois do cancelamento.
    private Task PowerOffQuietlyAsync(IVirtualMonitor monitor) => VirtualMonitorFeed.PowerOffQuietlyAsync(monitor, log);

    private async Task<DisplayOutput?> WaitForOutputAsync(string device, CancellationToken ct)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            if (FindOutput(device) is { } output)
            {
                return output;
            }
            if (waited.Elapsed >= OutputWait)
            {
                return null;
            }
            await Task.Delay(100, ct);
        }
    }
}
