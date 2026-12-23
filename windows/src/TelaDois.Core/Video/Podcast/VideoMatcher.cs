using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TelaDois.Core.Video.Podcast;

public sealed record VideoCandidate(string Id, string ChannelId, string Title, TimeSpan Duration, string Channel = "");

/// <summary>Decide se um vídeo do YouTube é o episódio que o PC está tocando. Na dúvida, nenhum.</summary>
public static partial class VideoMatcher
{
    public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaxDifference = TimeSpan.FromSeconds(60);

    /// <summary>Com o título igual, a versão do YouTube pode ter uma abertura que o tocador não tem (medido: 12min41s).</summary>
    public static readonly TimeSpan MaxOpening = TimeSpan.FromMinutes(20);
    private const double MinScore = 0.8;

    /// <summary>Palavras que aparecem em qualquer título e não dizem qual é o episódio.</summary>
    private static readonly HashSet<string> Common =
        ["com", "para", "por", "que", "uma", "dos", "das", "nos", "nas", "the", "and", "with", "podcast", "episodio", "episode"];

    private static readonly HashSet<string> Roman = ["i", "ii", "iv", "v", "vi", "ix", "x"];

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();

    public static VideoCandidate? Pick(string title, TimeSpan duration, IReadOnlyList<VideoCandidate> candidates)
    {
        if (duration < MinDuration)
        {
            return null;
        }
        var wanted = Words(title);
        var ranked = candidates
            .Select(c => (Video: c, Score: Score(wanted, Words(c.Title)), Difference: (c.Duration - duration).Duration()))
            .Where(c => c.Score >= MinScore && c.Difference <= MaxDifference)
            .OrderByDescending(c => c.Score).ThenBy(c => c.Difference)
            .ToList();
        if (ranked.Count == 0)
        {
            return SameTitle(title, duration, candidates);
        }
        // Cópias iguais em canais diferentes: não dá para saber qual é a do programa.
        var twin = ranked.Skip(1).Any(c => c.Video.ChannelId != ranked[0].Video.ChannelId && c.Score == ranked[0].Score
            && (c.Difference - ranked[0].Difference).Duration() <= TimeSpan.FromSeconds(2));
        return twin ? null : ranked[0].Video;
    }

    /// <summary>Quanto o vídeo está à frente, supondo que toda a sobra fica na abertura; zero nas durações parecidas.</summary>
    public static int OpeningMs(TimeSpan duration, VideoCandidate video)
    {
        var extra = video.Duration - duration;
        return extra.Duration() <= MaxDifference ? 0 : (int)Math.Round(extra.TotalSeconds * 2) * 500;
    }

    /// <summary>Duração bem diferente só passa com as mesmas palavras e números, e se for o único assim: programa que repete o título todo dia fica na dúvida.
    /// O nome do canal não conta: muitos programas o repetem no título.</summary>
    private static VideoCandidate? SameTitle(string title, TimeSpan duration, IReadOnlyList<VideoCandidate> candidates)
    {
        var wanted = Words(title, roman: true);
        var same = candidates
            .Where(c => wanted.Count >= 3 && c.Duration >= MinDuration && (c.Duration - duration).Duration() <= MaxOpening && SameWords(wanted, c))
            .ToList();
        return same.Count == 1 ? same[0] : null;
    }

    private static bool SameWords(HashSet<string> wanted, VideoCandidate video)
    {
        var channel = Words(video.Channel).Where(w => !IsNumber(w)).ToHashSet();
        var ours = wanted.Except(channel).ToHashSet();
        return ours.Count >= 2 && ours.SetEquals(Words(video.Title, roman: true).Except(channel));
    }

    /// <summary>Parte das palavras do episódio que está no vídeo; números que não combinam (episódio, data) zeram.</summary>
    private static double Score(HashSet<string> wanted, HashSet<string> found)
    {
        var ours = wanted.Where(IsNumber).ToHashSet();
        var theirs = found.Where(IsNumber).ToHashSet();
        if (wanted.Count < 2 || !(ours.IsSubsetOf(theirs) || theirs.IsSubsetOf(ours)))
        {
            return 0;
        }
        return (double)wanted.Count(found.Contains) / wanted.Count;
    }

    private static bool IsNumber(string word) => word.All(char.IsAsciiDigit);

    /// <summary>Sem acento, em minúsculas; palavras de uma ou duas letras não contam, números contam.</summary>
    /// <param name="roman">Conta também "parte I" e "parte II".</param>
    private static HashSet<string> Words(string text, bool roman = false)
    {
        var plain = string.Concat(text.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        return [.. Word().Matches(plain.ToLowerInvariant()).Select(m => m.Value).Where(w => IsNumber(w) || (roman && Roman.Contains(w)) || (w.Length > 2 && !Common.Contains(w)))];
    }
}
