using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using TelaDois.Core.Day;
using TelaDois.Core.Media;
using TelaDois.Core.Panel;
using TelaDois.Core.Tests.Day;
using TelaDois.Core.Tests.Fakes;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Core.Tests.Panel;

public sealed class PanelServerTests : IAsyncLifetime
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "teladois-panel-" + Guid.NewGuid().ToString("N"));
    private readonly FakeMediaSource _source = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly List<string> _log = [];
    private readonly HttpClient _http = new();
    private int _port;
    private PanelServer _server = null!;
    private MediaHub _hub = null!;

    public Task InitializeAsync()
    {
        var web = Path.Combine(_dir, "web");
        Directory.CreateDirectory(Path.Combine(web, "js"));
        File.WriteAllText(Path.Combine(web, "index.html"), "<!doctype html><title>TelaDois</title>");
        File.WriteAllText(Path.Combine(web, "js", "main.js"), "export {};");
        File.WriteAllText(Path.Combine(web, "programa.exe"), "MZ");
        File.WriteAllText(Path.Combine(_dir, "segredo.txt"), "não pode sair");
        _port = FreePort();
        _hub = new MediaHub(_source, _ => { });
        _server = new PanelServer(_port, web, _hub, line => { lock (_log) { _log.Add(line); } }, _time);
        _server.Start();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        _http.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private string Url(string path) => $"http://localhost:{_port}{path}";

    private async Task<ClientWebSocket> ConnectAsync()
    {
        var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri($"ws://localhost:{_port}/ws"), CancellationToken.None);
        return socket;
    }

    private static async Task<JsonElement> ReceiveAsync(ClientWebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, timeout.Token);
            message.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);
        return JsonDocument.Parse(message.ToArray()).RootElement.Clone();
    }

    private static Task SendAsync(ClientWebSocket socket, string text) =>
        socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None);

    private MediaState Playing(byte[]? cover = null) =>
        new(MediaPlayback.Playing, "Maré Alta", "Trio Litoral", "Spotify", TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), _time.GetUtcNow(), cover);

    [Fact]
    public async Task Serve_a_pagina_inicial_sem_cache()
    {
        var response = await _http.GetAsync(Url("/"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
        Assert.Contains("TelaDois", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Serve_modulos_js_com_o_tipo_certo()
    {
        var response = await _http.GetAsync(Url("/js/main.js"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/nao-existe.html")]
    [InlineData("/programa.exe")]
    [InlineData("/..%5csegredo.txt")]
    [InlineData("/js/..%5c..%5csegredo.txt")]
    public async Task Recusa_o_que_nao_e_do_painel(string path)
    {
        // O http.sys já recusa alguns caminhos com 403 antes de chegarem ao servidor; o resto o servidor recusa com 404.
        var response = await _http.GetAsync(Url(path));
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
        Assert.DoesNotContain("não pode sair", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Entrega_a_capa_atual_pelo_id()
    {
        _source.Raise(Playing(Png));
        var id = _hub.Snapshot().CoverId;
        var response = await _http.GetAsync(Url($"/media/capa?id={id}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync(Url("/media/capa?id=outro"))).StatusCode);
    }

    [Fact]
    public async Task WebSocket_manda_hello_e_o_estado_atual()
    {
        _source.Raise(Playing());
        using var socket = await ConnectAsync();
        Assert.Equal("hello", (await ReceiveAsync(socket)).GetProperty("type").GetString());
        var media = await ReceiveAsync(socket);
        Assert.Equal("media", media.GetProperty("type").GetString());
        Assert.Equal("playing", media.GetProperty("state").GetString());
        Assert.Equal("Maré Alta", media.GetProperty("title").GetString());
    }

    [Fact]
    public async Task WebSocket_avisa_mudancas()
    {
        using var socket = await ConnectAsync();
        await ReceiveAsync(socket);
        Assert.Equal("none", (await ReceiveAsync(socket)).GetProperty("state").GetString());
        _source.Raise(Playing());
        Assert.Equal("playing", (await ReceiveAsync(socket)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task WebSocket_reenvia_a_cada_5_segundos_enquanto_toca()
    {
        _source.Raise(Playing());
        using var socket = await ConnectAsync();
        await ReceiveAsync(socket);
        var first = (await ReceiveAsync(socket)).GetProperty("positionMs").GetInt64();
        _time.Advance(TimeSpan.FromSeconds(5));
        var second = (await ReceiveAsync(socket)).GetProperty("positionMs").GetInt64();
        Assert.Equal(first + 5000, second);
    }

    [Fact]
    public async Task WebSocket_encaminha_comandos_e_ignora_mensagens_invalidas()
    {
        using var socket = await ConnectAsync();
        await ReceiveAsync(socket);
        await ReceiveAsync(socket);
        await SendAsync(socket, """{"type":"cmd","action":"shutdown"}""");
        await SendAsync(socket, "lixo");
        await SendAsync(socket, """{"type":"cmd","action":"next"}""");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_source.Commands.Count == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }
        Assert.Equal([MediaCommand.Next], _source.Commands);
        lock (_log)
        {
            Assert.Equal(2, _log.Count(l => l.Contains("mensagem ignorada")));
        }
    }

    [Fact]
    public async Task WebSocket_recusa_sites_de_outra_origem()
    {
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Origin", "https://site-qualquer.com");
        await Assert.ThrowsAnyAsync<WebSocketException>(() => socket.ConnectAsync(new Uri($"ws://localhost:{_port}/ws"), CancellationToken.None));
    }

    [Fact]
    public async Task WebSocket_aceita_a_origem_do_proprio_painel()
    {
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Origin", $"http://localhost:{_port}");
        await socket.ConnectAsync(new Uri($"ws://localhost:{_port}/ws"), CancellationToken.None);
        Assert.Equal("hello", (await ReceiveAsync(socket)).GetProperty("type").GetString());
    }

    [Fact]
    public async Task Porta_ocupada_lanca_ao_iniciar()
    {
        await using var second = new PanelServer(_port, _dir, _hub, _ => { }, _time);
        Assert.Throws<HttpListenerException>(second.Start);
    }

    [Fact]
    public async Task O_dia_do_Zenite_chega_ao_conectar_e_quando_muda_sem_a_chave()
    {
        const string code = "https://exemplo.test/api/painel#AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
        var source = new FakeSource();
        var day = new DayHub(source, new MemoryStore(), _ => { }, _time);
        var port = FreePort();
        await using var server = new PanelServer(port, Path.Combine(_dir, "web"), _hub, _ => { }, _time, day);
        server.Start();
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri($"ws://localhost:{port}/ws"), CancellationToken.None);
        Assert.Equal("hello", (await ReceiveAsync(socket)).GetProperty("type").GetString());
        Assert.Equal("media", (await ReceiveAsync(socket)).GetProperty("type").GetString());
        Assert.Equal("none", (await ReceiveAsync(socket)).GetProperty("state").GetString());

        source.Next = new ZeniteReply(ZeniteOutcome.Ok, new DayData("2026-12-20", [], [new DayTask("Tarefa", "low", null)], 1));
        Assert.Equal(ConnectResult.Ok, await day.ConnectAsync(code, CancellationToken.None));
        var changed = await ReceiveAsync(socket);
        Assert.Equal(("day", "ok"), (changed.GetProperty("type").GetString(), changed.GetProperty("state").GetString()));
        Assert.DoesNotContain("AAAA", changed.GetRawText());
    }

    private sealed class OneVideo : IVideoSearch, IVideoSettings
    {
        public bool Enabled => true;
        public string? Key => "chave-inventada";

        public Task<SearchReply> SearchAsync(string key, string title, CancellationToken ct) =>
            Task.FromResult(new SearchReply(SearchOutcome.Ok, [new VideoCandidate("aaaaaaaaaaa", "canal", title, TimeSpan.FromHours(1))]));
    }

    [Fact]
    public async Task O_video_chega_quando_e_achado_e_o_ajuste_volta_a_todos()
    {
        using var stop = new CancellationTokenSource();
        var one = new OneVideo();
        var video = new VideoHub(_hub, one, one, new VideoMemory(null, _ => { }), _ => { });
        var port = FreePort();
        await using var server = new PanelServer(port, Path.Combine(_dir, "web"), _hub, line => { lock (_log) { _log.Add(line); } }, _time, video: video);
        server.Start();
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri($"ws://localhost:{port}/ws"), CancellationToken.None);
        Assert.Equal("hello", (await ReceiveAsync(socket)).GetProperty("type").GetString());
        Assert.Equal("media", (await ReceiveAsync(socket)).GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.Null, (await ReceiveAsync(socket)).GetProperty("id").ValueKind);

        var running = video.RunAsync(stop.Token);
        _source.Raise(new MediaState(MediaPlayback.Paused, "Ciência e Café", "", "", TimeSpan.Zero, TimeSpan.FromHours(1), DateTimeOffset.MinValue, null));
        Assert.Equal("media", (await ReceiveAsync(socket)).GetProperty("type").GetString());
        Assert.Equal("aaaaaaaaaaa", (await ReceiveAsync(socket)).GetProperty("id").GetString());

        foreach (var text in new[] { """{"type":"videoDiff","ms":-120}""", """{"type":"videoOffset","id":"aaaaaaaaaaa","ms":500}""" })
        {
            await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        Assert.Equal(500, (await ReceiveAsync(socket)).GetProperty("offsetMs").GetInt32());
        lock (_log)
        {
            Assert.Contains("painel: vídeo a -120 ms do som", _log);
        }
        await stop.CancelAsync();
        await running;
    }
}
