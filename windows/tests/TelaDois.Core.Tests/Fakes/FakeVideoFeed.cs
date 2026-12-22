using TelaDois.Core.Link;
using TelaDois.Core.Video;

namespace TelaDois.Core.Tests.Fakes;

/// <summary>Vídeo de mentira: entrega uma imagem e fica parado até <see cref="End"/> ou o descarte, que pode ser segurado.</summary>
internal sealed class FakeVideoFeed : IVideoFeed
{
    private readonly TaskCompletionSource _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _frames;

    public VideoConfig Config { get; } = new(1338, 618, 60);

    public VideoKind Kind => VideoKind.Extend;

    /// <summary>O descarte só termina quando esta tarefa completa (o monitor ainda saindo do desktop).</summary>
    public Task ReleaseWhen { get; init; } = Task.CompletedTask;

    public bool Disposed { get; private set; }

    public void End() => _end.TrySetResult();

    public async Task<AccessUnit> NextAsync(CancellationToken ct)
    {
        if (Interlocked.Increment(ref _frames) == 1)
        {
            return new AccessUnit([0, 0, 0, 1, 0x65], true);
        }
        await _end.Task.WaitAsync(ct);
        throw new OperationCanceledException();
    }

    public async ValueTask DisposeAsync()
    {
        _end.TrySetResult();
        await ReleaseWhen;
        Disposed = true;
    }
}
