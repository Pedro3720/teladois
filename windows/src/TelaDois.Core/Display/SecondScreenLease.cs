using TelaDois.Core.Link;
using TelaDois.Core.Video;

namespace TelaDois.Core.Display;

/// <summary>
/// Um dono por vez para o monitor virtual. A posse dura até o fim do descarte do vídeo, ou seja, até o monitor sair do
/// desktop. Outro dono é recusado na hora; o mesmo dono espera o próprio vídeo anterior terminar.
/// </summary>
public sealed class SecondScreenLease
{
    private readonly Lock _gate = new();
    private string? _holder;
    private TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Quanto o mesmo dono espera o vídeo anterior soltar o monitor.</summary>
    public TimeSpan Wait { get; init; } = TimeSpan.FromSeconds(15);

    public string? Holder
    {
        get
        {
            lock (_gate)
            {
                return _holder;
            }
        }
    }

    /// <summary><c>null</c> se <paramref name="open"/> não abriu ou se o monitor está com outro (que vai para <paramref name="busy"/>).</summary>
    public async Task<IVideoFeed?> OpenAsync(string owner, Func<CancellationToken, Task<IVideoFeed?>> open, Action<string> busy, CancellationToken ct)
    {
        if (await AcquireAsync(owner, ct) is { } other)
        {
            busy(other);
            return null;
        }
        IVideoFeed? feed = null;
        try
        {
            feed = await open(ct);
            return feed is null ? null : new LeasedFeed(feed, Release);
        }
        finally
        {
            if (feed is null)
            {
                Release();
            }
        }
    }

    /// <summary><c>null</c> = conseguiu; senão, com quem o monitor está.</summary>
    private async Task<string?> AcquireAsync(string owner, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Wait);
        while (true)
        {
            Task released;
            lock (_gate)
            {
                if (_holder is null)
                {
                    _holder = owner;
                    return null;
                }
                if (_holder != owner)
                {
                    return _holder;
                }
                released = _released.Task;
            }
            try
            {
                await released.WaitAsync(limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return owner;
            }
        }
    }

    private void Release()
    {
        TaskCompletionSource released;
        lock (_gate)
        {
            _holder = null;
            released = _released;
            _released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        released.TrySetResult();
    }

    private sealed class LeasedFeed(IVideoFeed inner, Action release) : IVideoFeed
    {
        private int _disposed;

        public VideoConfig Config => inner.Config;

        public VideoKind Kind => inner.Kind;

        public VideoMeters? Meters => inner.Meters;

        public Task<AccessUnit> NextAsync(CancellationToken ct) => inner.NextAsync(ct);

        public void FirstFrameMissed() => inner.FirstFrameMissed();

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }
            try
            {
                await inner.DisposeAsync();
            }
            finally
            {
                release();
            }
        }
    }
}
