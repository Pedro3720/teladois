using System.Text.RegularExpressions;

namespace TelaDois.Core.Day;

/// <summary>O código criado no Perfil do Zênite: <c>https://endereço/api/painel#chave</c>.</summary>
public sealed partial record ZeniteLink(Uri Address, string Key)
{
    [GeneratedRegex("^[A-Za-z0-9_-]{43}$")]
    private static partial Regex KeyPattern();

    public static ZeniteLink? Parse(string? text)
    {
        if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length > 0 || uri.AbsolutePath != "/api/painel" || uri.Query.Length > 0)
        {
            return null;
        }
        var key = uri.Fragment.TrimStart('#');
        return KeyPattern().IsMatch(key) ? new ZeniteLink(new Uri(uri.GetLeftPart(UriPartial.Path)), key) : null;
    }

    public string ToCode() => $"{Address.AbsoluteUri}#{Key}";

    /// <summary>Sem a chave: um record imprimiria tudo.</summary>
    public override string ToString() => "código do Zênite";
}
