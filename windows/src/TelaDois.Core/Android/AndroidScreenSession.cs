using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Cryptography;
using TelaDois.Core.Display;
using TelaDois.Core.Link;
using TelaDois.Core.Video;

namespace TelaDois.Core.Android;

/// <summary>
/// Uma sessão de segunda tela num celular: abre o app com um código sorteado, conecta pelo adb, confere o código, espera a
/// tela ficar visível e conduz a <see cref="LinkSession"/>. Só termina depois de soltar o vídeo. O registro usa o modelo:
/// nem o serial nem o código aparecem nele.
/// </summary>
public sealed class AndroidScreenSession(
    AdbServerClient adb,
    SecondScreenLease lease,
    Func<HelloInfo, VideoTarget, CancellationToken, Task<IVideoFeed?>> openVideo,
    LinkSessionOptions options,
    Action<string> log)
{
    public const string Owner = "Android";
    public const string Service = "localabstract:teladois";
    private const int CodeLength = 16;
    private const byte Ready = 1;

    /// <summary>Quanto esperar o app responder e, depois, o usuário desbloquear o celular.</summary>
    public TimeSpan OpenLimit { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Quanto esperar antes de pedir para desbloquear.</summary>
    public TimeSpan UnlockHint { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan Retry { get; init; } = TimeSpan.FromMilliseconds(200);

    /// <summary>Devolve como terminou. Lança só o cancelamento de <paramref name="ct"/>.</summary>
    public async Task<PhoneStatus> RunAsync(AdbDevice device, Action<PhoneStatus> report, CancellationToken ct)
    {
        var name = device.Model ?? "celular";
        PhoneStatus end;
        try
        {
            end = await RunCoreAsync(device.Serial, name, report, ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is IOException or SocketException or InvalidDataException or OperationCanceledException)
        {
            log($"segunda tela no {name}: {e.Message}");
            end = new PhoneStatus(PhoneState.Error, "O celular não respondeu");
        }
        ct.ThrowIfCancellationRequested();
        log($"segunda tela no {name} terminou: {end.Message ?? end.State.ToString()}");
        return end;
    }

    private async Task<PhoneStatus> RunCoreAsync(string serial, string name, Action<PhoneStatus> report, CancellationToken ct)
    {
        report(new PhoneStatus(PhoneState.Opening));
        var code = RandomNumberGenerator.GetBytes(CodeLength);
        string started;
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            limit.CancelAfter(OpenLimit);
            started = await adb.ShellAsync(serial, $"am start -n app.teladois/.MainActivity --es codigo {Convert.ToHexString(code)}", limit.Token);
        }
        if (started.Contains("Error", StringComparison.Ordinal))
        {
            return new PhoneStatus(PhoneState.Error, "O app não abriu no celular");
        }
        await using var stream = await ConnectAsync(serial, code, ct);
        if (stream is null)
        {
            return new PhoneStatus(PhoneState.Error, "O app não respondeu. Abra o TelaDois no celular e tente de novo");
        }
        if (!await WaitVisibleAsync(stream, report, ct))
        {
            return new PhoneStatus(PhoneState.Error, "Desbloqueie o celular e tente de novo");
        }
        log($"segunda tela no {name}: app conectado");

        using var session = CancellationTokenSource.CreateLinkedTokenSource(ct);
        PhoneStatus? failure = null;
        var shown = false;
        var target = VideoTarget.Android(() => failure = new PhoneStatus(PhoneState.NoDriver));
        var video = new AlwaysOn(() =>
        {
            failure ??= new PhoneStatus(PhoneState.Error, shown
                ? "A imagem parou. Desligue e ligue de novo"
                : "A imagem não começou. Veja se a tela do PC está acesa e tente de novo");
            session.Cancel();
        });
        var reason = await LinkSession.RunAsync(
            stream,
            status =>
            {
                if (status.Video is not null)
                {
                    shown = true;
                    report(new PhoneStatus(PhoneState.On));
                }
            },
            options,
            session.Token,
            (hello, token) => lease.OpenAsync(
                Owner,
                open => openVideo(hello, target, open),
                other =>
                {
                    if (other == Owner)
                    {
                        log($"segunda tela no {name}: o vídeo anterior não soltou o monitor em {lease.Wait.TotalSeconds:0} s");
                    }
                    failure = new PhoneStatus(PhoneState.Error, other == Owner
                        ? "O monitor anterior ainda está desligando. Tente de novo"
                        : $"A segunda tela está em uso no {other}");
                },
                token),
            video,
            log);
        // Ao sair da tela o app se despede (BYE); conexão fechada sem isso é falha dele.
        return failure ?? reason switch
        {
            LinkEndReason.Timeout => new PhoneStatus(PhoneState.Error, "O celular parou de responder"),
            LinkEndReason.Closed => new PhoneStatus(PhoneState.Error, "O app parou no celular. Desligue e ligue de novo"),
            _ => new PhoneStatus(PhoneState.Closed),
        };
    }

    /// <summary>
    /// Tenta até o app escutar e mandar o código desta abertura. Um código diferente (de uma abertura anterior ou de outro
    /// programa no celular) fecha o canal sem enviar nada. <c>null</c> = o prazo acabou.
    /// </summary>
    private async Task<NetworkStream?> ConnectAsync(string serial, byte[] code, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(OpenLimit);
        var wrongCode = false;
        while (true)
        {
            NetworkStream? stream = null;
            var accepted = false;
            try
            {
                stream = await adb.OpenServiceAsync(serial, Service, limit.Token);
                var received = new byte[CodeLength];
                await stream.ReadExactlyAsync(received, limit.Token);
                accepted = CryptographicOperations.FixedTimeEquals(received, code);
                if (accepted)
                {
                    return stream;
                }
                if (!wrongCode)
                {
                    wrongCode = true;
                    log("segunda tela: o código do celular não confere; nada foi enviado");
                }
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                // O app ainda não escuta (o adb recusa) ou ainda não recebeu o código (fecha a conexão).
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return null;
            }
            finally
            {
                if (!accepted && stream is not null)
                {
                    await stream.DisposeAsync();
                }
            }
            try
            {
                await Task.Delay(Retry, limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return null;
            }
        }
    }

    /// <summary>O app manda um byte quando a tela dele está visível e o celular desbloqueado.</summary>
    private async Task<bool> WaitVisibleAsync(NetworkStream stream, Action<PhoneStatus> report, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(OpenLimit);
        var ready = new byte[1];
        var reading = stream.ReadExactlyAsync(ready, limit.Token).AsTask();
        var asked = await Task.WhenAny(reading, Task.Delay(UnlockHint, ct)) != reading;
        if (asked)
        {
            report(new PhoneStatus(PhoneState.Opening, "Desbloqueie o celular"));
        }
        try
        {
            await reading;
            if (ready[0] != Ready)
            {
                throw new InvalidDataException("resposta inesperada do app");
            }
            if (asked)
            {
                report(new PhoneStatus(PhoneState.Opening));
            }
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>No Android o vídeo fica ligado a sessão inteira; se ele parar, a sessão acaba.</summary>
    private sealed class AlwaysOn(Action ended) : IVideoSwitch
    {
        public bool WantsVideo => true;

        public Task WaitForChangeAsync(bool seen, CancellationToken ct) => Task.Delay(Timeout.Infinite, ct);

        public void VideoEnded() => ended();
    }
}
