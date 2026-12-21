using System.Security.Cryptography;

namespace TelaDois.Core.Media;

/// <summary>
/// Guarda o último estado da mídia e a capa (com um id curto que muda quando a capa muda) para o painel do Android, e
/// encaminha os comandos. Capas acima de <see cref="MaxCoverBytes"/> não são entregues.
/// </summary>
public sealed class MediaHub
{
    public const int MaxCoverBytes = 2 * 1024 * 1024;

    private readonly IMediaSource _source;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private MediaState _state = MediaState.None;
    private string _coverId = "";
    private byte[]? _cover;

    public MediaHub(IMediaSource source, Action<string> log)
    {
        _source = source;
        _log = log;
        Apply(source.Current);
        source.Changed += Apply;
    }

    /// <summary>Chega na thread da fonte, fora da trava.</summary>
    public event Action? Changed;

    public (MediaState State, string CoverId) Snapshot()
    {
        lock (_gate)
        {
            return (_state, _coverId);
        }
    }

    public byte[]? CoverFor(string id)
    {
        lock (_gate)
        {
            return id.Length > 0 && id == _coverId ? _cover : null;
        }
    }

    /// <summary>Nunca lança por falha da fonte (só por cancelamento): o motivo vai ao registro.</summary>
    public async Task SendAsync(MediaCommand command, CancellationToken ct)
    {
        try
        {
            await _source.SendAsync(command, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log($"mídia: comando {command} falhou: {e.Message}");
        }
    }

    private void Apply(MediaState state)
    {
        lock (_gate)
        {
            _state = state;
            if (state.Cover is { Length: > 0 and <= MaxCoverBytes } cover)
            {
                if (!ReferenceEquals(cover, _cover))
                {
                    _cover = cover;
                    _coverId = Convert.ToHexStringLower(SHA256.HashData(cover))[..12];
                }
            }
            else
            {
                _cover = null;
                _coverId = "";
            }
        }
        Changed?.Invoke();
    }
}
