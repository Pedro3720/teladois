using System.Collections.Concurrent;
using TelaDois.Core.Android;
using TelaDois.Core.Display;
using TelaDois.Core.Link;
using TelaDois.Core.Tests.Fakes;
using TelaDois.Core.Video;

namespace TelaDois.Core.Tests.Android;

public class AndroidScreenSessionTests
{
    private static readonly AdbDevice A54 = new("SERIAL0A54", AdbDeviceState.Device, "SM A546E");
    private static readonly LinkSessionOptions Fast = new(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(800));

    private readonly ConcurrentQueue<string> _log = new();
    private readonly ConcurrentQueue<PhoneStatus> _reports = new();
    private readonly ConcurrentQueue<HelloInfo> _opened = new();
    private readonly SecondScreenLease _lease = new();
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(15));

    private AndroidScreenSession Create(FakeAdbPhone phone, Func<VideoTarget, IVideoFeed?>? video = null) =>
        new(new AdbServerClient(phone.Endpoint), _lease, (hello, target, _) =>
        {
            _opened.Enqueue(hello);
            return Task.FromResult(video is null ? new FakeVideoFeed() : video(target));
        }, Fast, _log.Enqueue)
        {
            OpenLimit = TimeSpan.FromMilliseconds(600),
            UnlockHint = TimeSpan.FromMilliseconds(100),
            Retry = TimeSpan.FromMilliseconds(20),
        };

    private Task<PhoneStatus> RunAsync(AndroidScreenSession session) => session.RunAsync(A54, _reports.Enqueue, _cts.Token);

    /// <summary>App completo: código, visível, HELLO e PONG; termina com BYE depois da 1ª imagem, se pedido.</summary>
    private static Func<Stream, byte[], CancellationToken, Task> App(bool byeAfterVideo = false, bool silent = false) => async (stream, code, ct) =>
    {
        await stream.WriteAsync(code, ct);
        await stream.WriteAsync(new byte[] { 1 }, ct);
        await stream.WriteAsync(LinkMessages.Hello(2340, 1080).Encode(), ct);
        var reader = new LinkFrameReader(stream);
        while (await reader.NextAsync(ct) is { } frame)
        {
            if (!silent && LinkMessages.TryReadTimestamp(frame, out var sent))
            {
                await stream.WriteAsync(LinkMessages.Pong(sent).Encode(), ct);
            }
            if (byeAfterVideo && frame.MessageType == LinkMessageType.Video)
            {
                await stream.WriteAsync(LinkMessages.Bye().Encode(), ct);
                return;
            }
        }
    };

    [Fact]
    public async Task Liga_e_fechar_o_app_vira_fechado()
    {
        await using var phone = new FakeAdbPhone(app: App(byeAfterVideo: true));
        Assert.Equal(new PhoneStatus(PhoneState.Closed), await RunAsync(Create(phone)));
        Assert.Equal([PhoneState.Opening, PhoneState.On], _reports.Select(r => r.State).Distinct());
        Assert.Equal(new HelloInfo(1, 2340, 1080), Assert.Single(_opened));
        Assert.Null(_lease.Holder);
    }

    [Fact]
    public async Task Nem_serial_nem_codigo_vao_ao_registro()
    {
        var hex = "";
        await using var phone = new FakeAdbPhone(command =>
        {
            hex = command.Split(' ')[^1];
            return "";
        }, App(byeAfterVideo: true));
        await RunAsync(Create(phone));
        Assert.Equal(32, hex.Length);
        Assert.NotEmpty(_log);
        Assert.DoesNotContain(_log, line => line.Contains(A54.Serial) || line.Contains(hex, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Codigo_errado_nao_recebe_nem_um_byte()
    {
        var received = new ConcurrentQueue<int>();
        await using var phone = new FakeAdbPhone(app: async (stream, _, ct) =>
        {
            await stream.WriteAsync(new byte[17], ct);
            await stream.WriteAsync(LinkMessages.Hello(2340, 1080).Encode(), ct);
            int read;
            try
            {
                read = await stream.ReadAsync(new byte[64], ct);
            }
            catch (IOException)
            {
                read = 0;
            }
            received.Enqueue(read);
        });
        Assert.Equal(PhoneState.Error, (await RunAsync(Create(phone))).State);
        Assert.Empty(_opened);
        Assert.NotEmpty(received);
        Assert.All(received, read => Assert.Equal(0, read));
        Assert.Single(_log, line => line.Contains("não confere"));
    }

    [Fact]
    public async Task Codigo_de_uma_abertura_anterior_e_tentado_de_novo()
    {
        var attempts = 0;
        var app = App(byeAfterVideo: true);
        await using var phone = new FakeAdbPhone(app: (stream, code, ct) =>
            app(stream, Interlocked.Increment(ref attempts) == 1 ? new byte[16] : code, ct));
        Assert.Equal(PhoneState.Closed, (await RunAsync(Create(phone))).State);
    }

    [Fact]
    public async Task Bloqueado_pede_para_desbloquear_e_nao_abre_o_monitor()
    {
        await using var phone = new FakeAdbPhone(app: async (stream, code, ct) =>
        {
            await stream.WriteAsync(code, ct);
            await Task.Delay(Timeout.Infinite, ct);
        });
        Assert.Equal(new PhoneStatus(PhoneState.Error, "Desbloqueie o celular e tente de novo"), await RunAsync(Create(phone)));
        Assert.Contains(new PhoneStatus(PhoneState.Opening, "Desbloqueie o celular"), _reports);
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task App_que_nao_abre_ou_nao_responde()
    {
        await using (var missing = new FakeAdbPhone(_ => "Error type 3\nError: Activity class does not exist.\n"))
        {
            Assert.Equal("O app não abriu no celular", (await RunAsync(Create(missing))).Message);
        }
        await using var mute = new FakeAdbPhone();
        Assert.StartsWith("O app não respondeu", (await RunAsync(Create(mute))).Message);
    }

    [Fact]
    public async Task Sem_o_driver_e_monitor_em_uso_tem_estado_proprio()
    {
        await using var phone = new FakeAdbPhone(app: App());
        Assert.Equal(PhoneState.NoDriver, (await RunAsync(Create(phone, target =>
        {
            target.DriverMissing!();
            return null;
        }))).State);

        await using var iphone = await _lease.OpenAsync("iPhone", _ => Task.FromResult<IVideoFeed?>(new FakeVideoFeed()), _ => { }, _cts.Token);
        Assert.Equal("A segunda tela está em uso no iPhone", (await RunAsync(Create(phone))).Message);
        Assert.Equal("iPhone", _lease.Holder);
    }

    [Fact]
    public async Task Video_que_para_encerra_com_erro()
    {
        await using var phone = new FakeAdbPhone(app: App());
        var feed = new FakeVideoFeed();
        feed.End();
        Assert.StartsWith("A imagem parou", (await RunAsync(Create(phone, _ => feed))).Message);
        Assert.True(feed.Disposed);
        Assert.Null(_lease.Holder);
    }

    [Fact]
    public async Task Celular_mudo_vira_erro()
    {
        await using var phone = new FakeAdbPhone(app: App(silent: true));
        Assert.Equal("O celular parou de responder", (await RunAsync(Create(phone))).Message);
    }

    [Fact]
    public async Task Cancelar_solta_o_monitor_antes_de_sair()
    {
        await using var phone = new FakeAdbPhone(app: App());
        var feed = new FakeVideoFeed();
        using var stop = new CancellationTokenSource();
        var running = Create(phone, _ => feed).RunAsync(A54, status =>
        {
            if (status.State == PhoneState.On)
            {
                stop.Cancel();
            }
        }, stop.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(feed.Disposed);
        Assert.Null(_lease.Holder);
    }

    [Fact]
    public async Task Video_que_nunca_comeca_nao_diz_que_parou()
    {
        await using var phone = new FakeAdbPhone(app: App());
        Assert.StartsWith("A imagem não começou", (await RunAsync(Create(phone, _ => null))).Message);
    }

    [Fact]
    public async Task App_que_cai_sem_se_despedir_e_erro_e_nao_app_fechado()
    {
        await using var phone = new FakeAdbPhone(app: async (stream, code, ct) =>
        {
            await stream.WriteAsync(code, ct);
            await stream.WriteAsync(new byte[] { 1 }, ct);
            await stream.WriteAsync(LinkMessages.Hello(2340, 1080).Encode(), ct);
            var reader = new LinkFrameReader(stream);
            while (await reader.NextAsync(ct) is { } frame && frame.MessageType != LinkMessageType.Video)
            {
            }
        });
        Assert.Equal(new PhoneStatus(PhoneState.Error, "O app parou no celular. Desligue e ligue de novo"), await RunAsync(Create(phone)));
    }

    [Fact]
    public async Task Pedido_de_desbloqueio_sai_assim_que_desbloqueia()
    {
        var app = App(byeAfterVideo: true);
        await using var phone = new FakeAdbPhone(app: async (stream, code, ct) =>
        {
            await stream.WriteAsync(code, ct);
            await Task.Delay(300, ct);
            await app(stream, [], ct);
        });
        await RunAsync(Create(phone));
        Assert.Equal([null, "Desbloqueie o celular", null], _reports.Where(r => r.State == PhoneState.Opening).Select(r => r.Message));
    }

    [Fact]
    public async Task Celular_que_nao_responde_ao_abrir_o_app_tem_prazo()
    {
        await using var phone = new FakeAdbPhone(_ =>
        {
            Thread.Sleep(2000);
            return "";
        });
        Assert.Equal("O celular não respondeu", (await RunAsync(Create(phone))).Message);
    }

    [Fact]
    public async Task Monitor_ainda_saindo_nao_diz_que_esta_em_uso_no_proprio_Android()
    {
        var lease = new SecondScreenLease { Wait = TimeSpan.FromMilliseconds(50) };
        await using var stuck = await lease.OpenAsync(AndroidScreenSession.Owner, _ => Task.FromResult<IVideoFeed?>(new FakeVideoFeed()), _ => { }, _cts.Token);
        await using var phone = new FakeAdbPhone(app: App());
        var session = new AndroidScreenSession(new AdbServerClient(phone.Endpoint), lease, (_, _, _) => throw new InvalidOperationException("abriu"), Fast, _log.Enqueue);
        Assert.Equal("O monitor anterior ainda está desligando. Tente de novo", (await RunAsync(session)).Message);
        Assert.Contains(_log, line => line.Contains("não soltou o monitor"));
    }
}
