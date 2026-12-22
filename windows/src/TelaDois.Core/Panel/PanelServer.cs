using System.Net;
using System.Net.WebSockets;
using System.Text;
using TelaDois.Core.Day;
using TelaDois.Core.Media;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Core.Panel;

/// <summary>
/// Servidor do painel do Android em <c>http://localhost:{port}/</c> (só loopback; o celular chega pelo
/// <c>adb reverse</c>): arquivos de <c>webRoot</c>, a capa em <c>/media/capa?id=</c> e o WebSocket <c>/ws</c>.
/// </summary>
public sealed class PanelServer : IAsyncDisposable
{
    public const int DefaultPort = 7101;

    private const int MaxMessageBytes = 64 * 1024;
    private static readonly TimeSpan RefreshWhilePlaying = TimeSpan.FromSeconds(5);

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".webmanifest"] = "application/manifest+json",
        [".json"] = "application/json",
        [".png"] = "image/png",
        [".svg"] = "image/svg+xml",
        [".woff2"] = "font/woff2",
        [".txt"] = "text/plain; charset=utf-8",
    };

    private readonly HttpListener _listener = new();
    private readonly string _root;
    private readonly MediaHub _media;
    private readonly Action<string> _log;
    private readonly TimeProvider _time;
    private readonly DayHub? _day;
    private readonly VideoHub? _video;
    private readonly string[] _allowedOrigins;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<Task> _connections = [];
    private Task? _accepting;

    public PanelServer(int port, string webRoot, MediaHub media, Action<string> log, TimeProvider? time = null, DayHub? day = null, VideoHub? video = null)
    {
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(webRoot));
        _media = media;
        _log = log;
        _time = time ?? TimeProvider.System;
        _day = day;
        _video = video;
        _listener.Prefixes.Add($"http://localhost:{port}/");
        _allowedOrigins = [$"http://localhost:{port}", $"http://127.0.0.1:{port}"];
    }

    /// <summary>Lança <see cref="HttpListenerException"/> se a porta estiver em uso.</summary>
    public void Start()
    {
        _listener.Start();
        _accepting = AcceptLoopAsync();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }
            var task = HandleAsync(context);
            lock (_connections)
            {
                _connections.RemoveAll(t => t.IsCompleted);
                _connections.Add(task);
            }
        }
    }

    /// <summary>Nunca lança: uma conexão com problema só vai ao registro.</summary>
    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            var path = context.Request.Url?.AbsolutePath ?? "/";
            if (path == "/ws")
            {
                var origin = context.Request.Headers["Origin"];
                if (origin is not null && !_allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
                {
                    // Uma página aberta no navegador do PC não pode comandar a mídia: só o próprio painel.
                    _log($"painel: conexão recusada da origem {origin}");
                    Reply(context, 403);
                }
                else if (context.Request.IsWebSocketRequest)
                {
                    await ServeSocketAsync(context);
                }
                else
                {
                    Reply(context, 400);
                }
                return;
            }
            if (context.Request.HttpMethod is not ("GET" or "HEAD"))
            {
                Reply(context, 405);
                return;
            }
            if (path == "/media/capa")
            {
                await ServeCoverAsync(context);
                return;
            }
            await ServeFileAsync(context, path);
        }
        catch (Exception e)
        {
            _log($"painel: conexão encerrada com erro: {e.Message}");
            try
            {
                context.Response.Abort();
            }
            catch (Exception)
            {
                // A resposta já foi fechada ou virou WebSocket: nada a desfazer.
            }
        }
    }

    private async Task ServeFileAsync(HttpListenerContext context, string path)
    {
        var relative = Uri.UnescapeDataString(path).TrimStart('/');
        if (relative.Length == 0)
        {
            relative = "index.html";
        }
        var full = Path.GetFullPath(Path.Combine(_root, relative));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || !Types.TryGetValue(Path.GetExtension(full), out var type)
            || !File.Exists(full))
        {
            Reply(context, 404);
            return;
        }
        var bytes = await File.ReadAllBytesAsync(full, _cts.Token);
        var response = context.Response;
        response.StatusCode = 200;
        response.ContentType = type;
        response.Headers["Cache-Control"] = "no-cache";
        response.ContentLength64 = bytes.Length;
        if (context.Request.HttpMethod == "GET")
        {
            await response.OutputStream.WriteAsync(bytes, _cts.Token);
        }
        response.Close();
    }

    private async Task ServeCoverAsync(HttpListenerContext context)
    {
        var bytes = _media.CoverFor(context.Request.QueryString["id"] ?? "");
        if (bytes is null)
        {
            Reply(context, 404);
            return;
        }
        var response = context.Response;
        response.StatusCode = 200;
        response.ContentType = SniffImage(bytes);
        response.Headers["Cache-Control"] = "max-age=86400";
        response.ContentLength64 = bytes.Length;
        if (context.Request.HttpMethod == "GET")
        {
            await response.OutputStream.WriteAsync(bytes, _cts.Token);
        }
        response.Close();
    }

    internal static string SniffImage(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47];
        ReadOnlySpan<byte> jpeg = [0xFF, 0xD8, 0xFF];
        return bytes.StartsWith(png) ? "image/png" : bytes.StartsWith(jpeg) ? "image/jpeg" : "application/octet-stream";
    }

    private async Task ServeSocketAsync(HttpListenerContext context)
    {
        var accepted = await context.AcceptWebSocketAsync(subProtocol: null);
        using var socket = accepted.WebSocket;
        using var sendGate = new SemaphoreSlim(1, 1);
        var ct = _cts.Token;

        // O texto é montado já na vez de enviar: assim o último a sair é sempre o estado mais novo.
        async Task SendAsync(Func<string> text)
        {
            await sendGate.WaitAsync(ct);
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    await socket.SendAsync(Encoding.UTF8.GetBytes(text()), WebSocketMessageType.Text, true, ct);
                }
            }
            finally
            {
                sendGate.Release();
            }
        }

        string Current()
        {
            var (state, coverId) = _media.Snapshot();
            return PanelProtocol.Media(state, coverId, _time.GetUtcNow());
        }

        void SendLater(Func<string> text) =>
            _ = SendAsync(text).ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

        void OnChanged() => SendLater(Current);

        void OnDayChanged() => SendLater(() => PanelProtocol.Day(_day!.Snapshot()));

        void OnVideoChanged() => SendLater(() => PanelProtocol.Video(_video!.Snapshot()));

        var diffLog = new VideoDiffLog(_log, _time);

        var refresh = new PeriodicTimer(RefreshWhilePlaying, _time);
        var refreshing = Task.Run(async () =>
        {
            try
            {
                while (await refresh.WaitForNextTickAsync(ct))
                {
                    if (_media.Snapshot().State.Playback == MediaPlayback.Playing)
                    {
                        await SendAsync(Current);
                    }
                }
            }
            catch (Exception e) when (e is OperationCanceledException or WebSocketException or ObjectDisposedException)
            {
            }
        });

        _media.Changed += OnChanged;
        if (_day is not null)
        {
            _day.Changed += OnDayChanged;
        }
        if (_video is not null)
        {
            _video.Changed += OnVideoChanged;
            _video.Attach();
        }
        _log("painel: celular conectado");
        try
        {
            await SendAsync(PanelProtocol.Hello);
            await SendAsync(Current);
            if (_day is not null)
            {
                await SendAsync(() => PanelProtocol.Day(_day.Snapshot()));
                _day.RequestRefresh();
            }
            if (_video is not null)
            {
                await SendAsync(() => PanelProtocol.Video(_video.Snapshot()));
            }
            var buffer = new byte[4096];
            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var text = await ReceiveTextAsync(socket, buffer, ct);
                if (text is null)
                {
                    break;
                }
                if (PanelProtocol.ParseCommand(text) is { } command)
                {
                    await _media.SendAsync(command, ct);
                }
                else if (PanelProtocol.ParseVideoOffset(text) is { } offset)
                {
                    _video?.SetOffset(offset.Id, offset.Ms);
                }
                else if (PanelProtocol.ParseVideoDiff(text) is { } diff)
                {
                    diffLog.Add(diff);
                }
                else
                {
                    _log($"painel: mensagem ignorada: {(text.Length > 80 ? text[..80] : text)}");
                }
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException)
        {
        }
        finally
        {
            _media.Changed -= OnChanged;
            if (_day is not null)
            {
                _day.Changed -= OnDayChanged;
            }
            if (_video is not null)
            {
                _video.Changed -= OnVideoChanged;
                _video.Detach();
            }
            refresh.Dispose();
            await refreshing;
            _log("painel: celular desconectado");
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", limit.Token);
                }
                catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
                {
                }
            }
        }
    }

    /// <summary>Junta os quadros de uma mensagem; <c>null</c> quando o celular fecha ou passa do limite.</summary>
    private static async Task<string?> ReceiveTextAsync(WebSocket socket, byte[] buffer, CancellationToken ct)
    {
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }
            message.Write(buffer, 0, result.Count);
            if (message.Length > MaxMessageBytes)
            {
                return null;
            }
            if (result.EndOfMessage)
            {
                return result.MessageType == WebSocketMessageType.Text ? Encoding.UTF8.GetString(message.ToArray()) : "";
            }
        }
    }

    private static void Reply(HttpListenerContext context, int status)
    {
        context.Response.StatusCode = status;
        context.Response.ContentLength64 = 0;
        context.Response.Close();
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        try
        {
            _listener.Stop();
        }
        catch (ObjectDisposedException)
        {
        }
        _listener.Close();
        if (_accepting is not null)
        {
            await _accepting;
        }
        Task[] pending;
        lock (_connections)
        {
            pending = [.. _connections];
        }
        try
        {
            await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException)
        {
            _log("painel: conexões não terminaram em 2 s ao fechar");
        }
        _cts.Dispose();
    }
}
