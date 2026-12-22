using System.Collections.Concurrent;
using TelaDois.Core.Display;
using TelaDois.Core.Link;
using TelaDois.Core.Tests.Fakes;
using TelaDois.Core.Video;

namespace TelaDois.Core.Tests;

public class LinkSessionTests
{
    // Fast: PINGs rápidos e tempo-limite curto, só para os testes que provam o próprio tempo-limite.
    // Patient: PINGs igualmente rápidos, mas um tempo-limite que uma pausa do agendador (CI com
    // 2 núcleos, testes em paralelo) não alcança. Com o tempo-limite de 400 ms, uma pausa dessas fazia a sessão acabar
    // sozinha (Timeout + BYE) e o teste, que não fecha o socket, ficava lendo até o limite de 10 s e falhava com
    // OperationCanceledException sem dizer por quê.
    private static readonly LinkSessionOptions Fast = new(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(400));
    private static readonly LinkSessionOptions Patient = new(TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(30));
    // Guarded: para os testes que provam que o laço da sessão não fica parado durante uma abertura/descarte lento (2 s):
    // bloquear o laço de envio deixa o iPhone 2 s sem nada (> 1 s, falha na medição), e bloquear o processamento dos
    // PONGs faz a sessão acabar em Timeout + BYE dentro dos 2 s. O 1 s dá folga a pausas do agendador (o 400 ms do Fast não).
    private static readonly LinkSessionOptions Guarded = new(TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(1));

    [Fact]
    public async Task ReportsHelloThenRoundTrip()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = FakePhone.RespondAsync(phone, cts.Token);
        var statuses = new ConcurrentQueue<LinkStatus>();
        var measured = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var run = LinkSession.RunAsync(pc, status =>
        {
            statuses.Enqueue(status);
            if (status.RoundTrip is not null)
            {
                measured.TrySetResult();
            }
        }, Patient, cts.Token);

        await measured.Task.WaitAsync(cts.Token);
        Assert.True(statuses.TryPeek(out var first));
        Assert.Equal(new LinkStatus(new HelloInfo(1, 2556, 1179), null), first);
        cts.Cancel();
        Assert.Equal(LinkEndReason.Cancelled, await run);
    }

    [Fact]
    public async Task EndsWithByeFromPhone()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode().Concat(LinkMessages.Bye().Encode()).ToArray());
        Assert.Equal(LinkEndReason.Bye, await LinkSession.RunAsync(pc, _ => { }, Patient, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task EndsWhenPhoneClosesTheSocket()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode());
        await phone.DisposeAsync();
        Assert.Equal(LinkEndReason.Closed, await LinkSession.RunAsync(pc, _ => { }, Patient, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task TimesOutWhenPhoneGoesSilent()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = FakePhone.SilentAfterHelloAsync(phone, cts.Token);
        Assert.Equal(LinkEndReason.Timeout, await LinkSession.RunAsync(pc, _ => { }, Fast, CancellationToken.None).WaitAsync(cts.Token));
    }

    [Fact]
    public async Task TimesOutWithoutHello()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        Assert.Equal(LinkEndReason.Timeout, await LinkSession.RunAsync(pc, _ => { }, Fast, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task RejectsFirstMessageThatIsNotHello()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        await phone.WriteAsync(LinkMessages.Ping(1).Encode());
        await Assert.ThrowsAsync<InvalidDataException>(() => LinkSession.RunAsync(pc, _ => { }, Patient, CancellationToken.None));
    }

    private sealed class FixedFeed(VideoConfig config, IEnumerable<AccessUnit> frames) : IVideoFeed
    {
        private readonly Queue<AccessUnit> _frames = new(frames);
        public bool Disposed { get; private set; }
        public VideoConfig Config => config;

        public async Task<AccessUnit> NextAsync(CancellationToken ct)
        {
            lock (_frames)
            {
                if (_frames.TryDequeue(out var frame))
                {
                    return frame;
                }
            }
            await Task.Delay(Timeout.Infinite, ct);
            throw new OperationCanceledException(ct);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task SendsConfigThenVideoAndDisposesFeed()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var feed = new FixedFeed(new VideoConfig(1366, 768, 60), [new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x65], true), new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x41], false)]);
        var withVideo = new TaskCompletionSource<LinkStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = LinkSession.RunAsync(pc, s =>
        {
            if (s.Video is not null)
            {
                withVideo.TrySetResult(s);
            }
        }, Patient, cts.Token, (_, _) => Task.FromResult<IVideoFeed?>(feed));

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var frames = new List<LinkFrame>();
        while (frames.Count(f => f.MessageType == LinkMessageType.Video) < 2)
        {
            frames.Add((await reader.NextAsync(cts.Token))!);
        }
        var first = frames.First(f => f.MessageType != LinkMessageType.Ping);
        Assert.True(LinkMessages.TryParseConfig(first, out var config));
        Assert.Equal(new VideoConfig(1366, 768, 60), config);
        var videos = frames.Where(f => f.MessageType == LinkMessageType.Video).ToList();
        Assert.True(LinkMessages.TryParseVideo(videos[0], out var key0, out _, out _));
        Assert.True(LinkMessages.TryParseVideo(videos[1], out var key1, out _, out _));
        Assert.True(key0);
        Assert.False(key1);
        Assert.Equal(new VideoConfig(1366, 768, 60), (await withVideo.Task.WaitAsync(cts.Token)).Video);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
        Assert.True(feed.Disposed);
    }

    [Fact]
    public async Task WithoutFeedBehavesLikeBefore()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode().Concat(LinkMessages.Bye().Encode()).ToArray());
        Assert.Equal(LinkEndReason.Bye, await LinkSession.RunAsync(pc, _ => { }, Patient, CancellationToken.None, (_, _) => Task.FromResult<IVideoFeed?>(null)).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    /// <summary>Imagens do tamanho dado, sem fim e sem espera.</summary>
    private sealed class EndlessFeed(VideoConfig config, int frameSize) : IVideoFeed
    {
        private readonly byte[] _frame = new byte[frameSize];
        public bool Disposed { get; private set; }
        public VideoConfig Config => config;

        public Task<AccessUnit> NextAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new AccessUnit(_frame, true));
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// Lado do iPhone: lê mensagens (anotando o tipo em <c>seen</c> e, se pedido, a hora de chegada em ms em <c>arrivals</c>
    /// e os bytes de cada SCREEN em <c>screens</c>) e responde PING com PONG até <c>done</c>.
    /// </summary>
    private static async Task AnswerUntilAsync(Stream phone, LinkFrameReader reader, Func<bool> done, List<LinkMessageType> seen, CancellationToken ct, List<long>? arrivals = null, List<string>? screens = null)
    {
        while (!done())
        {
            var frame = await reader.NextAsync(ct) ?? throw new IOException("o PC fechou o socket");
            arrivals?.Add(Environment.TickCount64);
            if (frame.MessageType == LinkMessageType.Screen)
            {
                screens?.Add(Convert.ToHexString(frame.Encode()));
            }
            seen.Add(frame.MessageType ?? throw new InvalidDataException($"tipo desconhecido: {frame.Type}"));
            if (frame.MessageType == LinkMessageType.Bye && !done())
            {
                // A sessão acabou antes do esperado; sem isto o teste esperaria o socket (que ninguém fecha) até o limite.
                throw new InvalidOperationException($"o PC encerrou a sessão (BYE) antes do esperado; recebido: {string.Join(", ", seen)}");
            }
            if (frame.MessageType == LinkMessageType.Ping && LinkMessages.TryReadTimestamp(frame, out var sent))
            {
                await phone.WriteAsync(LinkMessages.Pong(sent).Encode(), ct);
            }
        }
    }

    [Fact]
    public async Task PingsRightAfterHelloWhileVideoIsStillOpening()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var feed = new FixedFeed(new VideoConfig(1366, 768, 60), [new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x65], true)]);
        var statuses = new ConcurrentQueue<LinkStatus>();
        var videoStatuses = 0;
        var run = LinkSession.RunAsync(pc, s =>
        {
            statuses.Enqueue(s);
            if (s.Video is not null)
            {
                Interlocked.Increment(ref videoStatuses);
            }
        }, Guarded, cts.Token, async (_, token) =>
        {
            await gate.Task.WaitAsync(token);
            return feed;
        });

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        // 30 PINGs a cada 50 ms (1,5 s) passam do tempo-limite de 1 s: a sessão segue viva enquanto o vídeo não abre.
        await AnswerUntilAsync(phone, reader, () => seen.Count(t => t == LinkMessageType.Ping) >= 30, seen, cts.Token);
        Assert.False(run.IsCompleted);
        Assert.DoesNotContain(LinkMessageType.Config, seen);
        Assert.All(statuses, s => Assert.Null(s.Video));

        gate.SetResult();
        // Depois do CONFIG, as medições de latência seguintes continuam com o vídeo no status.
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Video) && Volatile.Read(ref videoStatuses) >= 3, seen, cts.Token);
        Assert.Equal(LinkMessageType.Ping, seen[0]);
        var config = seen.IndexOf(LinkMessageType.Config);
        Assert.True(config > 0);
        Assert.True(config < seen.IndexOf(LinkMessageType.Video));
        Assert.True(statuses.TryPeek(out var first));
        Assert.Equal(new LinkStatus(new HelloInfo(1, 2556, 1179), null), first);
        var ordered = statuses.ToList();
        var firstVideo = ordered.FindIndex(s => s.Video is not null);
        Assert.All(ordered.Skip(firstVideo), s => Assert.Equal(new VideoConfig(1366, 768, 60), s.Video));
        Assert.Contains(ordered.Skip(firstVideo + 1), s => s.RoundTrip is not null);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
        Assert.True(feed.Disposed);
    }

    [Fact]
    public async Task DisposesFeedThatArrivesAfterSessionEnded()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var feed = new FixedFeed(new VideoConfig(1366, 768, 60), []);
        var run = LinkSession.RunAsync(pc, _ => { }, Patient, CancellationToken.None, async (_, token) =>
        {
            opening.TrySetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            catch (OperationCanceledException)
            {
            }
            return feed; // termina mesmo cancelado, como uma abertura que não conseguiu parar a tempo
        });

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode());
        await opening.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await phone.WriteAsync(LinkMessages.Bye().Encode());
        Assert.Equal(LinkEndReason.Bye, await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(feed.Disposed);
    }

    [Fact]
    public async Task KeepsSessionWithoutVideoWhenOpeningFails()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var measured = new TaskCompletionSource<LinkStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = LinkSession.RunAsync(pc, s =>
        {
            if (s.RoundTrip is not null)
            {
                measured.TrySetResult(s);
            }
        }, Patient, cts.Token, (_, _) => throw new InvalidOperationException("nenhuma compressão H.264 funcionou neste PC"));

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, new LinkFrameReader(phone), () => measured.Task.IsCompleted, seen, cts.Token);
        Assert.Null((await measured.Task).Video);
        Assert.DoesNotContain(LinkMessageType.Config, seen);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run.WaitAsync(cts.Token));
    }

    [Fact]
    public async Task DisposesFeedAndSaysByeWhenPhoneSendsInvalidData()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var feed = new FixedFeed(new VideoConfig(1366, 768, 60), [new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x65], true)]);
        var run = LinkSession.RunAsync(pc, _ => { }, Patient, cts.Token, (_, _) => Task.FromResult<IVideoFeed?>(feed));

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        while ((await reader.NextAsync(cts.Token) ?? throw new IOException("o PC fechou o socket")).MessageType != LinkMessageType.Config)
        {
        }
        // Cabeçalho de uma mensagem acima do limite de 16 MB.
        await phone.WriteAsync(new byte[] { (byte)LinkMessageType.Ping, 0x7F, 0xFF, 0xFF, 0xFF }, cts.Token);
        await Assert.ThrowsAsync<InvalidDataException>(() => run.WaitAsync(cts.Token));
        Assert.True(feed.Disposed);
        LinkFrame? frame;
        do
        {
            frame = await reader.NextAsync(cts.Token);
        }
        while (frame is not null && frame.MessageType != LinkMessageType.Bye);
        Assert.Equal(LinkMessageType.Bye, frame?.MessageType);
    }

    [Fact]
    public async Task TimesOutWhenPhoneStopsReading()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        var feed = new EndlessFeed(new VideoConfig(1920, 1080, 60), 1024 * 1024);
        // O iPhone manda HELLO e nunca mais lê o socket (sem fechar): as escritas do PC acabam travando.
        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode());
        var run = LinkSession.RunAsync(pc, _ => { }, Fast, CancellationToken.None, (_, _) => Task.FromResult<IVideoFeed?>(feed));
        Assert.Equal(LinkEndReason.Timeout, await run.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(feed.Disposed);
    }

    /// <summary>Feed cuja 1ª imagem só sai quando <see cref="Release"/> completar; depois manda imagens a cada 20 ms.</summary>
    private sealed class GatedFeed(VideoConfig config, VideoKind kind = VideoKind.Mirror) : IVideoFeed
    {
        private int _sent;
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _missed;
        public bool Disposed { get; private set; }
        public int FirstFrameMisses => Volatile.Read(ref _missed);
        public VideoConfig Config => config;
        public VideoKind Kind => kind;

        public void FirstFrameMissed() => Interlocked.Increment(ref _missed);

        public async Task<AccessUnit> NextAsync(CancellationToken ct)
        {
            await Release.Task.WaitAsync(ct);
            if (Interlocked.Increment(ref _sent) == 1)
            {
                return new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x65], true);
            }
            await Task.Delay(20, ct);
            return new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x41], false);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// Uma imagem e depois para sozinho (como o monitor virtual que saiu do desktop) ou, com <c>failure</c>, falha
    /// (como uma captura que quebrou).
    /// </summary>
    private sealed class OneFrameThenStopsFeed(Exception? failure = null) : IVideoFeed
    {
        private int _calls;
        public bool Disposed { get; private set; }
        public VideoConfig Config => new(1366, 768, 60);

        public Task<AccessUnit> NextAsync(CancellationToken ct) =>
            Interlocked.Increment(ref _calls) == 1
                ? Task.FromResult(new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x65], true))
                : Task.FromException<AccessUnit>(failure ?? new OperationCanceledException("o monitor virtual saiu do desktop"));

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task ConfigWaitsForTheFirstFrame()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var feed = new GatedFeed(new VideoConfig(1366, 768, 60));
        var run = LinkSession.RunAsync(pc, _ => { }, Patient, cts.Token, (_, _) => Task.FromResult<IVideoFeed?>(feed));

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        // Feed aberto mas sem imagem: nada de CONFIG (o iPhone ficaria preto esperando).
        await AnswerUntilAsync(phone, reader, () => seen.Count(t => t == LinkMessageType.Ping) >= 6, seen, cts.Token);
        Assert.DoesNotContain(LinkMessageType.Config, seen);

        feed.Release.SetResult();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Video), seen, cts.Token);
        var config = seen.IndexOf(LinkMessageType.Config);
        Assert.True(config >= 0);
        Assert.Equal(LinkMessageType.Video, seen.Skip(config + 1).First(t => t != LinkMessageType.Ping));

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task SwitchOffSendsVideoEndAndSwitchOnOpensANewFeed()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feeds = new ConcurrentQueue<GatedFeed>();
        var statuses = new ConcurrentQueue<LinkStatus>();
        var run = LinkSession.RunAsync(pc, statuses.Enqueue, Patient, cts.Token, (_, _) =>
        {
            var feed = new GatedFeed(new VideoConfig(2556, 1179, 60), VideoKind.Extend);
            feed.Release.SetResult();
            feeds.Enqueue(feed);
            return Task.FromResult<IVideoFeed?>(feed);
        }, mode);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Video), seen, cts.Token);
        Assert.Contains(statuses, s => s.Kind == VideoKind.Extend && s.Video == new VideoConfig(2556, 1179, 60));

        Assert.Equal(ToggleResult.TurnedOff, mode.Toggle());
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.VideoEnd), seen, cts.Token);
        var afterEnd = seen.Count;
        // O descarte do feed corre em paralelo ao VIDEO_END: espera com o prazo do teste (cts), sem afirmar na hora.
        await AnswerUntilAsync(phone, reader, () => seen.Skip(afterEnd).Count(t => t == LinkMessageType.Ping) >= 4 && Assert.Single(feeds).Disposed, seen, cts.Token);
        Assert.DoesNotContain(LinkMessageType.Video, seen.Skip(afterEnd));
        Assert.False(run.IsCompleted);
        Assert.Null(statuses.Last().Video);

        Assert.Equal(ToggleResult.TurnedOn, mode.Toggle());
        await AnswerUntilAsync(phone, reader, () => seen.Skip(afterEnd).Contains(LinkMessageType.Video), seen, cts.Token);
        Assert.Equal(LinkMessageType.Config, seen.Skip(afterEnd).First(t => t != LinkMessageType.Ping));
        Assert.Equal(2, feeds.Count);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
        Assert.All(feeds, f => Assert.True(f.Disposed));
    }

    [Fact]
    public async Task FeedThatStopsByItselfSendsVideoEndAndTurnsTheSwitchOff()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feed = new OneFrameThenStopsFeed();
        var run = LinkSession.RunAsync(pc, _ => { }, Patient, cts.Token, (_, _) => Task.FromResult<IVideoFeed?>(feed), mode);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.VideoEnd), seen, cts.Token);

        // O laço do PC chama VideoEnded() depois de mandar o VIDEO_END, e o feed é descartado em paralelo: espera os
        // dois (com o prazo do teste, cts) junto com os PINGs seguintes, em vez de afirmar logo depois do VIDEO_END.
        var afterEnd = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Skip(afterEnd).Count(t => t == LinkMessageType.Ping) >= 3 && feed.Disposed && !mode.WantsVideo, seen, cts.Token);
        Assert.True(mode.IsConnected);
        Assert.False(run.IsCompleted);
        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task SwitchOffBeforeTheFirstFrameSendsNoVideoEnd()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feed = new GatedFeed(new VideoConfig(1366, 768, 60)); // nunca libera a 1ª imagem
        var run = LinkSession.RunAsync(pc, _ => { }, Patient, cts.Token, (_, _) => Task.FromResult<IVideoFeed?>(feed), mode);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, reader, () => seen.Count(t => t == LinkMessageType.Ping) >= 2, seen, cts.Token);
        mode.Toggle();
        await AnswerUntilAsync(phone, reader, () => feed.Disposed && seen.Count(t => t == LinkMessageType.Ping) >= 6, seen, cts.Token);
        Assert.DoesNotContain(LinkMessageType.Config, seen);
        Assert.DoesNotContain(LinkMessageType.VideoEnd, seen);
        // O usuário desligou: o feed não "faltou" a 1ª imagem (o perfil de compressão não deve ser esquecido).
        Assert.Equal(0, feed.FirstFrameMisses);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task FeedWithoutAFirstFrameInTimeIsDisposedAndTurnsTheSwitchOff()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feed = new GatedFeed(new VideoConfig(2556, 1179, 60), VideoKind.Extend); // nunca libera a 1ª imagem
        var log = new ConcurrentQueue<string>();
        var options = Guarded with { FirstFrameTimeout = TimeSpan.FromSeconds(2) };
        var run = LinkSession.RunAsync(pc, _ => { }, options, cts.Token, (_, _) => Task.FromResult<IVideoFeed?>(feed), mode, log.Enqueue);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        var arrivals = new List<long> { Environment.TickCount64 };
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Bye) || (!mode.WantsVideo && feed.Disposed), seen, cts.Token, arrivals);
        var afterOff = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Skip(afterOff).Count(t => t == LinkMessageType.Ping) >= 4, seen, cts.Token, arrivals);
        Assert.DoesNotContain(LinkMessageType.Bye, seen);
        Assert.False(run.IsCompleted);
        Assert.True(mode.IsConnected);
        AssertNoSilenceLongerThanTimeout(arrivals, options);
        // Sem imagem o iPhone nunca recebeu CONFIG: nada de VIDEO_END.
        Assert.DoesNotContain(LinkMessageType.Config, seen);
        Assert.DoesNotContain(LinkMessageType.VideoEnd, seen);
        Assert.Contains("nenhuma imagem do vídeo em 2 s: Segunda Tela desligada", log);
        Assert.Equal(1, feed.FirstFrameMisses); // o prazo estourou: o feed é avisado (esquece a compressão)

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public void FirstFrameTimeoutDefaultsToTenSeconds() =>
        Assert.Equal(TimeSpan.FromSeconds(10), LinkSessionOptions.Default.FirstFrameTimeout);

    [Fact]
    public async Task VideoThatDoesNotOpenTurnsTheSwitchOff()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var run = LinkSession.RunAsync(pc, _ => { }, Patient, cts.Token, (_, _) => Task.FromResult<IVideoFeed?>(null), mode);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, new LinkFrameReader(phone), () => !mode.WantsVideo && seen.Count(t => t == LinkMessageType.Ping) >= 3, seen, cts.Token);
        Assert.True(mode.IsConnected);
        Assert.DoesNotContain(LinkMessageType.VideoEnd, seen);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task VideoThatThrowsWhileOpeningTurnsTheSwitchOffAndKeepsTheSession()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var run = LinkSession.RunAsync(pc, _ => { }, Patient, cts.Token, (_, _) => throw new InvalidOperationException("nenhuma compressão H.264 funcionou neste PC"), mode);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, new LinkFrameReader(phone), () => !mode.WantsVideo && seen.Count(t => t == LinkMessageType.Ping) >= 3, seen, cts.Token);
        Assert.True(mode.IsConnected);
        Assert.False(run.IsCompleted);
        Assert.DoesNotContain(LinkMessageType.Config, seen);
        Assert.DoesNotContain(LinkMessageType.VideoEnd, seen);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    /// <summary>Imagens a cada 20 ms, sem fim; o descarte demora <c>disposeDelay</c> e conta as chamadas.</summary>
    private sealed class SlowToDisposeFeed(TimeSpan disposeDelay) : IVideoFeed
    {
        private int _disposals;
        private int _disposed;
        public int Disposals => Volatile.Read(ref _disposals);
        public bool Disposed => Volatile.Read(ref _disposed) == 1;
        public VideoConfig Config => new(2556, 1179, 60);
        public VideoKind Kind => VideoKind.Extend;

        public async Task<AccessUnit> NextAsync(CancellationToken ct)
        {
            await Task.Delay(20, ct);
            return new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x65], true);
        }

        public async ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref _disposals);
            await Task.Delay(disposeDelay); // como o FFmpeg que leva segundos para sair
            Volatile.Write(ref _disposed, 1);
        }
    }

    /// <summary>O iPhone desconecta depois do tempo-limite sem receber nada: nenhum intervalo entre mensagens pode chegar a ele.</summary>
    private static void AssertNoSilenceLongerThanTimeout(List<long> arrivals, LinkSessionOptions options)
    {
        var longest = arrivals.Zip(arrivals.Skip(1), (a, b) => b - a).DefaultIfEmpty(0).Max();
        Assert.True(longest < options.Timeout.TotalMilliseconds, $"o iPhone ficou {longest} ms sem receber nada");
    }

    [Fact]
    public async Task SwitchOffWhileVideoIsStillOpeningKeepsPingingAndDisposesTheLateFeedOnce()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var feed = new SlowToDisposeFeed(TimeSpan.Zero);
        var run = LinkSession.RunAsync(pc, _ => { }, Guarded, cts.Token, async (_, _) =>
        {
            started.TrySetResult();
            await Task.Delay(TimeSpan.FromSeconds(2)); // ignora o token, como a sondagem do FFmpeg que não para a tempo
            return feed;
        }, mode);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, reader, () => started.Task.IsCompleted && seen.Count(t => t == LinkMessageType.Ping) >= 2, seen, cts.Token);

        Assert.Equal(ToggleResult.TurnedOff, mode.Toggle());
        var afterOff = seen.Count;
        var arrivals = new List<long> { Environment.TickCount64 };
        await AnswerUntilAsync(phone, reader, () =>
            seen.Contains(LinkMessageType.Bye) || (feed.Disposed && seen.Skip(afterOff).Count(t => t == LinkMessageType.Ping) >= 4), seen, cts.Token, arrivals);
        Assert.DoesNotContain(LinkMessageType.Bye, seen);
        Assert.False(run.IsCompleted);
        AssertNoSilenceLongerThanTimeout(arrivals, Guarded);
        Assert.Equal(1, feed.Disposals);
        Assert.DoesNotContain(LinkMessageType.Config, seen);
        Assert.DoesNotContain(LinkMessageType.VideoEnd, seen);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
        Assert.Equal(1, feed.Disposals);
    }

    [Fact]
    public async Task SwitchOffWithAFeedThatIsSlowToDisposeKeepsPingingAndTurnsOnAgainAfterTheDisposal()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feeds = new ConcurrentQueue<SlowToDisposeFeed>();
        // Para cada abertura: os feeds anteriores já tinham terminado o descarte? (o monitor virtual é o mesmo nos dois)
        var openedAfterDisposal = new ConcurrentQueue<bool>();
        var run = LinkSession.RunAsync(pc, _ => { }, Guarded, cts.Token, (_, _) =>
        {
            openedAfterDisposal.Enqueue(feeds.All(f => f.Disposed));
            var feed = new SlowToDisposeFeed(TimeSpan.FromSeconds(2));
            feeds.Enqueue(feed);
            return Task.FromResult<IVideoFeed?>(feed);
        }, mode);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Video), seen, cts.Token);
        Assert.True(feeds.TryPeek(out var first));

        Assert.Equal(ToggleResult.TurnedOff, mode.Toggle());
        var afterOff = seen.Count;
        var arrivals = new List<long> { Environment.TickCount64 };
        await AnswerUntilAsync(phone, reader, () =>
            seen.Contains(LinkMessageType.Bye)
            || (first.Disposed && seen.Contains(LinkMessageType.VideoEnd) && seen.Skip(afterOff).Count(t => t == LinkMessageType.Ping) >= 4), seen, cts.Token, arrivals);
        Assert.DoesNotContain(LinkMessageType.Bye, seen);
        Assert.False(run.IsCompleted);
        AssertNoSilenceLongerThanTimeout(arrivals, Guarded);
        Assert.Equal(1, first.Disposals);
        var end = seen.IndexOf(LinkMessageType.VideoEnd);
        Assert.DoesNotContain(LinkMessageType.Video, seen.Skip(end));

        // Ligar e, enquanto o 2º feed descarta devagar, desligar e religar: o feed novo só abre depois do descarte do
        // anterior (o monitor virtual é o mesmo; o Detach atrasado tiraria o monitor do feed novo) e os PINGs não param.
        Assert.Equal(ToggleResult.TurnedOn, mode.Toggle());
        var afterOn = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Bye) || seen.Skip(afterOn).Contains(LinkMessageType.Video), seen, cts.Token);
        Assert.Equal(2, feeds.Count);
        Assert.Equal(ToggleResult.TurnedOff, mode.Toggle());
        var afterSecondOff = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Bye) || seen.Skip(afterSecondOff).Contains(LinkMessageType.VideoEnd), seen, cts.Token);
        Assert.False(feeds.Last().Disposed); // o descarte do 2º leva 2 s: ainda em andamento
        Assert.Equal(ToggleResult.TurnedOn, mode.Toggle());
        var afterAgain = seen.Count;
        arrivals = [Environment.TickCount64];
        await AnswerUntilAsync(phone, reader, () =>
            seen.Contains(LinkMessageType.Bye) || seen.Skip(afterAgain).Contains(LinkMessageType.Video), seen, cts.Token, arrivals);
        Assert.DoesNotContain(LinkMessageType.Bye, seen);
        AssertNoSilenceLongerThanTimeout(arrivals, Guarded);
        Assert.Equal(LinkMessageType.Config, seen.Skip(afterOn).First(t => t != LinkMessageType.Ping));
        Assert.Equal(3, feeds.Count);
        Assert.All(openedAfterDisposal, Assert.True);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
        Assert.All(feeds, f => Assert.Equal(1, f.Disposals));
        Assert.All(feeds, f => Assert.True(f.Disposed));
    }

    [Fact]
    public async Task TurningOnAgainWhileTheOldFeedDetachesKeepsTheSameVirtualMonitorOn()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var monitor = new FakeVirtualMonitor();
        var order = new ConcurrentQueue<string>();
        var feeds = new ConcurrentQueue<IVideoFeed>();
        // Os dois feeds usam o mesmo monitor virtual; o descarte do FFmpeg leva 1 s antes do Detach.
        var run = LinkSession.RunAsync(pc, _ => { }, Guarded, cts.Token, (_, _) =>
        {
            monitor.Attach(2556, 1179);
            order.Enqueue("attach");
            var feed = new VirtualMonitorFeed(new SlowToDisposeFeed(TimeSpan.FromSeconds(1)), new OrderedMonitor(monitor, order), monitor.Device, _ => { }, TimeSpan.FromMilliseconds(50));
            feeds.Enqueue(feed);
            return Task.FromResult<IVideoFeed?>(feed);
        }, mode);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Video), seen, cts.Token);

        Assert.Equal(ToggleResult.TurnedOff, mode.Toggle());
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Bye) || seen.Contains(LinkMessageType.VideoEnd), seen, cts.Token);
        Assert.Equal(ToggleResult.TurnedOn, mode.Toggle()); // religa durante o descarte (1 s) do 1º feed
        var afterOn = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Bye) || seen.Skip(afterOn).Contains(LinkMessageType.Video), seen, cts.Token);
        // Mais de 1 s de vídeo do 2º feed: um Detach atrasado do 1º já teria tirado o monitor (o watch confere a cada 50 ms).
        var streaming = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Bye) || seen.Skip(streaming).Count(t => t == LinkMessageType.Ping) >= 30, seen, cts.Token);
        Assert.DoesNotContain(LinkMessageType.Bye, seen);
        Assert.DoesNotContain(LinkMessageType.VideoEnd, seen.Skip(afterOn));
        Assert.True(mode.WantsVideo);
        Assert.True(monitor.Attached);
        Assert.Equal(new[] { "attach", "detach", "attach" }, order.ToArray());

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
        Assert.False(monitor.Attached);
    }

    /// <summary>Anota cada Detach na ordem compartilhada com as aberturas.</summary>
    private sealed class OrderedMonitor(FakeVirtualMonitor inner, ConcurrentQueue<string> order) : IVirtualMonitor
    {
        public Task<bool> IsInstalledAsync(CancellationToken ct) => inner.IsInstalledAsync(ct);
        public Task<bool> PowerOnAsync(CancellationToken ct) => inner.PowerOnAsync(ct);
        public Task PowerOffAsync(CancellationToken ct) => inner.PowerOffAsync(ct);
        public Task<bool> CanPowerOffAsync(CancellationToken ct) => inner.CanPowerOffAsync(ct);
        public string? Find() => inner.Find();
        public (string DeviceName, DisplayModeInfo Mode) Attach(int width, int height) => inner.Attach(width, height);
        public bool IsAttached(string deviceName) => inner.IsAttached(deviceName);
        public int? EffectiveDpi(string deviceName) => inner.EffectiveDpi(deviceName);
        public IReadOnlyList<DisplayModeInfo> Modes() => inner.Modes();

        public void Detach(string deviceName)
        {
            order.Enqueue("detach");
            inner.Detach(deviceName);
        }
    }

    [Theory]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(IOException))]
    public async Task FeedThatFailsSendsVideoEndAndKeepsTheSession(Type failure)
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feed = new OneFrameThenStopsFeed((Exception)Activator.CreateInstance(failure, "a captura quebrou")!);
        var run = LinkSession.RunAsync(pc, _ => { }, Patient, cts.Token, (_, _) => Task.FromResult<IVideoFeed?>(feed), mode);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.VideoEnd) || seen.Contains(LinkMessageType.Bye), seen, cts.Token);
        Assert.DoesNotContain(LinkMessageType.Bye, seen);
        Assert.Contains(LinkMessageType.VideoEnd, seen);

        // Como no teste acima: VideoEnded() e o descarte vêm depois do VIDEO_END; espera-os com o prazo do teste (cts).
        var afterEnd = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Skip(afterEnd).Count(t => t == LinkMessageType.Ping) >= 3 && feed.Disposed && !mode.WantsVideo, seen, cts.Token);
        Assert.True(mode.IsConnected);
        Assert.False(run.IsCompleted);
        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task LogsOneStatsLinePerIntervalWithThePhoneSide()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var feed = new FixedFeed(new VideoConfig(1366, 768, 60), [new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x65], true), new AccessUnit([0, 0, 0, 1, 9, 0xF0, 0, 0, 0, 1, 0x41], false)]);
        var log = new ConcurrentQueue<string>();
        var options = Patient with { StatsInterval = TimeSpan.FromMilliseconds(100) };
        var run = LinkSession.RunAsync(pc, _ => { }, options, cts.Token, (_, _) => Task.FromResult<IVideoFeed?>(feed), log: log.Enqueue);
        var phoneStats = LinkMessages.Stats(new LinkStats(60, 58, 2, 387_500, 2_000, 40_000, 1_000, 9_000, 1)).Encode();

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        bool HasPhoneLine() => log.Any(l => l.Contains(" | celular: recebidas 60 · "));
        while (!HasPhoneLine())
        {
            var frame = await reader.NextAsync(cts.Token) ?? throw new IOException("o PC fechou o socket");
            if (frame.MessageType == LinkMessageType.Ping && LinkMessages.TryReadTimestamp(frame, out var sent))
            {
                await phone.WriteAsync(LinkMessages.Pong(sent).Encode(), cts.Token);
                await phone.WriteAsync(phoneStats, cts.Token);
            }
        }

        var lines = log.Where(l => l.StartsWith("vídeo/s: ", StringComparison.Ordinal)).ToList();
        Assert.Contains(lines, l => l.StartsWith("vídeo/s: lidas 0 · enviadas 2 · ", StringComparison.Ordinal));
        var withPhone = lines.First(l => l.Contains(" | celular: recebidas 60 · "));
        Assert.EndsWith(
            " | celular: recebidas 60 · 3,1 Mbit/s · na tela 58 · descartadas 2 · falhas 1 · fila principal méd 2 / máx 40 ms · receber→decodificar méd 1 / máx 9 ms",
            withPhone);
        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task MalformedStatsIsIgnoredAndThereAreNoStatsLinesWithoutVideo()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var log = new ConcurrentQueue<string>();
        var options = Patient with { StatsInterval = TimeSpan.FromMilliseconds(50) };
        var run = LinkSession.RunAsync(pc, _ => { }, options, cts.Token, log: log.Enqueue);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        await phone.WriteAsync(new LinkFrame(LinkMessageType.Stats, [1, 2, 3]).Encode(), cts.Token);
        await phone.WriteAsync(LinkMessages.Stats(new LinkStats(1, 2, 3, 4, 5, 6, 7, 8, 9)).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        await AnswerUntilAsync(phone, reader, () => seen.Count(t => t == LinkMessageType.Ping) >= 6, seen, cts.Token);
        Assert.False(run.IsCompleted);
        Assert.DoesNotContain(log, l => l.StartsWith("vídeo/s: ", StringComparison.Ordinal));
        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    /// <summary>Sessão com o mesmo <see cref="MonitorMode"/> como chave do vídeo e da tela preta; o feed manda imagens a cada 20 ms.</summary>
    private static Task<LinkEndReason> RunWithScreenAsync(Stream pc, MonitorMode mode, GatedFeed feed, CancellationToken ct) =>
        LinkSession.RunAsync(pc, _ => { }, Patient, ct, (_, _) => Task.FromResult<IVideoFeed?>(feed), mode, screenSwitch: mode);

    [Fact]
    public async Task ToggleDarkWithTheVideoOnSendsScreenToThePhone()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feed = new GatedFeed(new VideoConfig(2556, 1179, 60), VideoKind.Extend);
        feed.Release.SetResult();
        var run = RunWithScreenAsync(pc, mode, feed, cts.Token);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        var arrivals = new List<long> { Environment.TickCount64 };
        var screens = new List<string>();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Video), seen, cts.Token, arrivals, screens);
        Assert.Empty(screens);

        Assert.Equal(DarkToggleResult.TurnedDark, mode.ToggleDark());
        await AnswerUntilAsync(phone, reader, () => screens.Count >= 1, seen, cts.Token, arrivals, screens);
        Assert.Equal("0A0000000101", screens[0]);

        Assert.Equal(DarkToggleResult.TurnedLit, mode.ToggleDark());
        await AnswerUntilAsync(phone, reader, () => screens.Count >= 2, seen, cts.Token, arrivals, screens);
        Assert.Equal("0A0000000100", screens[1]);

        // Nada repetido e os PINGs seguem: o iPhone nunca fica sem notícia.
        var afterScreens = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Skip(afterScreens).Count(t => t == LinkMessageType.Ping) >= 4, seen, cts.Token, arrivals, screens);
        Assert.Equal(2, screens.Count);
        AssertNoSilenceLongerThanTimeout(arrivals, Guarded);
        Assert.False(run.IsCompleted);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task TwoQuickToggleDarksNeverLeaveThePhoneDark()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feed = new GatedFeed(new VideoConfig(2556, 1179, 60), VideoKind.Extend);
        feed.Release.SetResult();
        var run = RunWithScreenAsync(pc, mode, feed, cts.Token);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        var screens = new List<string>();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Video), seen, cts.Token, screens: screens);

        Assert.Equal(DarkToggleResult.TurnedDark, mode.ToggleDark());
        Assert.Equal(DarkToggleResult.TurnedLit, mode.ToggleDark());

        // A sessão pode ver as duas mudanças ou nenhuma, mas nunca termina com o iPhone preto nem manda fora de ordem.
        var after = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Skip(after).Count(t => t == LinkMessageType.Ping) >= 6, seen, cts.Token, screens: screens);
        Assert.True(screens.Count == 0 || screens.SequenceEqual(["0A0000000101", "0A0000000100"]), string.Join(", ", screens));
        Assert.False(run.IsCompleted);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task ToggleDarkBeforeTheFirstFrameSendsScreenRightAfterConfig()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feed = new GatedFeed(new VideoConfig(2556, 1179, 60), VideoKind.Extend);
        var run = RunWithScreenAsync(pc, mode, feed, cts.Token);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        var screens = new List<string>();
        await AnswerUntilAsync(phone, reader, () => seen.Count(t => t == LinkMessageType.Ping) >= 2, seen, cts.Token, screens: screens);
        Assert.Equal(DarkToggleResult.TurnedDark, mode.ToggleDark());
        // Sem CONFIG o iPhone ainda está no relógio (e ignoraria o SCREEN): nada sai antes da 1ª imagem.
        await AnswerUntilAsync(phone, reader, () => seen.Count(t => t == LinkMessageType.Ping) >= 6, seen, cts.Token, screens: screens);
        Assert.Empty(screens);

        feed.Release.SetResult();
        await AnswerUntilAsync(phone, reader, () => screens.Count >= 1 && seen.Contains(LinkMessageType.Video), seen, cts.Token, screens: screens);
        var config = seen.IndexOf(LinkMessageType.Config);
        Assert.True(config >= 0);
        Assert.Equal(LinkMessageType.Screen, seen.Skip(config + 1).First(t => t != LinkMessageType.Ping));
        Assert.Equal(["0A0000000101"], screens);

        var afterScreen = seen.Count;
        await AnswerUntilAsync(phone, reader, () => seen.Skip(afterScreen).Count(t => t == LinkMessageType.Ping) >= 4, seen, cts.Token, screens: screens);
        Assert.Single(screens);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task PhoneThatWakesItsScreenLightsTheModeWithoutAnAnswer()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feed = new GatedFeed(new VideoConfig(2556, 1179, 60), VideoKind.Extend);
        feed.Release.SetResult();
        var run = RunWithScreenAsync(pc, mode, feed, cts.Token);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        var screens = new List<string>();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Video), seen, cts.Token, screens: screens);
        mode.ToggleDark();
        await AnswerUntilAsync(phone, reader, () => screens.Count >= 1, seen, cts.Token, screens: screens);

        // 1 toque no iPhone: ele acende sozinho e avisa o PC, que só anota.
        await phone.WriteAsync(LinkMessages.Screen(false).Encode(), cts.Token);
        var afterWake = seen.Count;
        await AnswerUntilAsync(phone, reader, () => !mode.WantsDark && seen.Skip(afterWake).Count(t => t == LinkMessageType.Ping) >= 6, seen, cts.Token, screens: screens);
        Assert.Equal(["0A0000000101"], screens);
        Assert.True(mode.WantsVideo);
        Assert.False(run.IsCompleted);

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }

    [Fact]
    public async Task SwitchingTheVideoOffWhileDarkSendsVideoEndAndNoScreenAfterIt()
    {
        var (pc, phone) = await Loopback.CreatePairAsync();
        await using var _pc = pc;
        await using var _phone = phone;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mode = new MonitorMode();
        mode.SessionStarted();
        var feed = new GatedFeed(new VideoConfig(2556, 1179, 60), VideoKind.Extend);
        feed.Release.SetResult();
        var run = RunWithScreenAsync(pc, mode, feed, cts.Token);

        await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
        var reader = new LinkFrameReader(phone);
        var seen = new List<LinkMessageType>();
        var arrivals = new List<long> { Environment.TickCount64 };
        var screens = new List<string>();
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.Video), seen, cts.Token, arrivals, screens);
        mode.ToggleDark();
        await AnswerUntilAsync(phone, reader, () => screens.Count >= 1, seen, cts.Token, arrivals, screens);

        Assert.Equal(ToggleResult.TurnedOff, mode.Toggle());
        Assert.False(mode.WantsDark);
        await AnswerUntilAsync(phone, reader, () => seen.Contains(LinkMessageType.VideoEnd), seen, cts.Token, arrivals, screens);
        var videoEnd = seen.IndexOf(LinkMessageType.VideoEnd);
        await AnswerUntilAsync(phone, reader, () => feed.Disposed && seen.Skip(videoEnd + 1).Count(t => t == LinkMessageType.Ping) >= 6, seen, cts.Token, arrivals, screens);
        Assert.DoesNotContain(LinkMessageType.Screen, seen.Skip(videoEnd + 1));
        Assert.DoesNotContain(LinkMessageType.Video, seen.Skip(videoEnd + 1));
        Assert.False(mode.WantsDark);
        AssertNoSilenceLongerThanTimeout(arrivals, Guarded);

        // Ligado de novo, a tela começa acesa: nenhum SCREEN junto do CONFIG novo.
        var afterOff = seen.Count;
        Assert.Equal(ToggleResult.TurnedOn, mode.Toggle());
        await AnswerUntilAsync(phone, reader, () => seen.Skip(afterOff).Contains(LinkMessageType.Video) && seen.Skip(afterOff).Count(t => t == LinkMessageType.Ping) >= 4, seen, cts.Token, arrivals, screens);
        Assert.DoesNotContain(LinkMessageType.Screen, seen.Skip(afterOff));

        await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
        Assert.Equal(LinkEndReason.Bye, await run);
    }
}
