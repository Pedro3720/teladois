using System.IO.Pipes;
using System.Text;

namespace TelaDois.Core.Commands;

/// <summary>
/// Canal de comandos da Central do Celular: named pipe <c>\\.\pipe\TelaDois.Comandos</c>, só para o usuário atual
/// (<see cref="PipeOptions.CurrentUserOnly"/>: a ACL do pipe tem uma regra só, a do usuário que abriu o TelaDois).
/// Uma conexão por pedido: chega uma linha JSON, volta uma linha JSON e o TelaDois fecha a conexão. Até 4 conexões ao
/// mesmo tempo; um cliente calado é desligado depois de <see cref="ReadTimeout"/>.
/// </summary>
public sealed class CommandServer(string name, ICommandTarget target, Action<string> log) : IAsyncDisposable
{
    public const string DefaultName = "TelaDois.Comandos";
    private const int MaxInstances = 4;

    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;
    private int _disposed;

    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Cria a primeira instância do pipe aqui mesmo (lança se não der) e atende em segundo plano.</summary>
    public void Start()
    {
        var first = NewPipe();
        _loop = Task.Run(() => AcceptLoopAsync(first, _cts.Token));
    }

    internal NamedPipeServerStream NewPipe() =>
        // Buffer de entrada do dobro do limite: um pedido grande demais cabe inteiro e ganha a resposta de recusa.
        new(name, PipeDirection.InOut, MaxInstances, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, BufferSize, BufferSize);

    private const int BufferSize = CommandProtocol.MaxLineLength * 2;

    private async Task AcceptLoopAsync(NamedPipeServerStream? pipe, CancellationToken ct)
    {
        while (pipe is not null)
        {
            try
            {
                await pipe.WaitForConnectionAsync(ct);
            }
            catch (OperationCanceledException)
            {
                await pipe.DisposeAsync();
                return;
            }
            catch (IOException e)
            {
                log($"canal de comandos: conexão falhou: {e.Message}");
                await pipe.DisposeAsync();
                pipe = await NextPipeAsync(ct);
                continue;
            }
            _ = ServeAsync(pipe, ct);
            // Logo a seguir, a próxima instância: o próximo pedido acha o pipe livre enquanto este é atendido.
            pipe = await NextPipeAsync(ct);
        }
    }

    private async Task<NamedPipeServerStream?> NextPipeAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                return NewPipe();
            }
            catch (IOException)
            {
                // As 4 instâncias estão em uso: espera uma terminar.
            }
            try
            {
                await Task.Delay(100, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
        return null;
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        await using (pipe)
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(ReadTimeout);
                var line = await ReadLineAsync(pipe, limit.Token);
                var reply = line is null ? CommandProtocol.InvalidReply : CommandProtocol.Handle(line, target, log);
                await pipe.WriteAsync(Encoding.UTF8.GetBytes(reply.Line + "\n"), limit.Token);
                await pipe.FlushAsync(limit.Token);
                // Sem WaitForPipeDrain: ele espera sem limite o cliente ler, e um cliente que não lê travaria esta
                // instância. Fechar o handle (sem DisconnectNamedPipe) deixa a resposta no pipe para o cliente ler.
                if (reply.Quit)
                {
                    target.Quit();
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
            {
                // O cliente saiu antes da resposta ou ficou calado além do limite: só fecha a conexão.
            }
            catch (Exception e)
            {
                log($"canal de comandos: {e.Message}");
            }
        }
    }

    /// <summary>Uma linha (sem o <c>\n</c>), ou null se passar de <see cref="CommandProtocol.MaxLineLength"/> bytes ou vier vazia.</summary>
    internal static async Task<string?> ReadLineAsync(Stream stream, CancellationToken ct)
    {
        var buffer = new byte[CommandProtocol.MaxLineLength + 1];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length, buffer.Length - length), ct);
            if (read == 0)
            {
                break;
            }
            var newline = Array.IndexOf(buffer, (byte)'\n', length, read);
            length += read;
            if (newline >= 0)
            {
                return Encoding.UTF8.GetString(buffer, 0, newline);
            }
        }
        return length is > 0 and <= CommandProtocol.MaxLineLength ? Encoding.UTF8.GetString(buffer, 0, length) : null;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }
        _cts.Cancel();
        if (_loop is not null)
        {
            try
            {
                await _loop;
            }
            catch (Exception e)
            {
                log($"canal de comandos: {e.Message}");
            }
        }
        _cts.Dispose();
    }
}
