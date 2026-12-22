using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TelaDois.Core.Video.Podcast;

public sealed record VideoCandidate(string Id, string ChannelId, string Title, TimeSpan Duration);

/// <summary>Decide se um vídeo do YouTube é o episódio que o PC está tocando. Na dúvida, nenhum.</summary>
public static partial class VideoMatcher
{
    public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaxDifference = TimeSpan.FromSeconds(60);
    private const double MinScore = 0.8;

    /// <summary>Palavras que aparecem em qualquer título e não dizem qual é o episódio.</summary>
    private static readonly HashSet<string> Common =
        ["com", "para", "por", "que", "uma", "dos", "das", "nos", "nas", "the", "and", "with", "podcast", "episodio", "episode"];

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
            return null;
        }
        // Cópias iguais em canais diferentes: não dá para saber qual é a do programa.
        var twin = ranked.Skip(1).Any(c => c.Video.ChannelId != ranked[0].Video.ChannelId && c.Score == ranked[0].Score
            && (c.Difference - ranked[0].Difference).Duration() <= TimeSpan.FromSeconds(2));
        return twin ? null : ranked[0].Video;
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
    private static HashSet<string> Words(string text)
    {
        var plain = string.Concat(text.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        return [.. Word().Matches(plain.ToLowerInvariant()).Select(m => m.Value).Where(w => IsNumber(w) || (w.Length > 2 && !Common.Contains(w)))];
    }
}
