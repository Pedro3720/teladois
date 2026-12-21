using TelaDois.Core.Media;

namespace TelaDois.Core.Tests.Fakes;

internal sealed class FakeMediaSource : IMediaSource
{
    public MediaState Current { get; private set; } = MediaState.None;
    public event Action<MediaState>? Changed;
    public List<MediaCommand> Commands { get; } = [];
    public Exception? FailWith { get; set; }

    public void Raise(MediaState state)
    {
        Current = state;
        Changed?.Invoke(state);
    }

    public Task SendAsync(MediaCommand command, CancellationToken ct)
    {
        if (FailWith is not null)
        {
            return Task.FromException(FailWith);
        }
        lock (Commands)
        {
            Commands.Add(command);
        }
        return Task.CompletedTask;
    }
}
