using TelaDois.Core.Android;

namespace TelaDois.Core.Tests.Fakes;

internal sealed class FakeAdbRunner(Func<IReadOnlyList<string>, int>? exitCode = null) : IAdbRunner
{
    public List<string> Calls { get; } = [];

    public Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        lock (Calls)
        {
            Calls.Add(string.Join(' ', arguments));
        }
        return Task.FromResult(exitCode?.Invoke(arguments) ?? 0);
    }
}
