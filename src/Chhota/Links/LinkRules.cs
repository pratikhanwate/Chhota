using System.Text.RegularExpressions;

namespace Chhota.Links;

/// <summary>Validation for user input. Each method returns an error message, or null if valid.</summary>
public static partial class LinkRules
{
    public const int MaxUrlLength = 2048;

    private static readonly HashSet<string> Reserved =
        new(StringComparer.OrdinalIgnoreCase) { "api", "health", "admin", "login" };

    [GeneratedRegex("^[A-Za-z0-9_-]{3,20}\\z")]
    private static partial Regex AliasPattern();

    public static string? CheckUrl(string? input, string ownHost, out string normalized)
    {
        normalized = "";

        if (!Uri.TryCreate(input?.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return "Enter a full link starting with http:// or https://.";

        // https://bank.com@evil.com goes to evil.com, a common phishing trick.
        if (uri.UserInfo.Length > 0)
            return "Links containing a username or password can't be shortened.";

        if (string.Equals(uri.Host, ownHost, StringComparison.OrdinalIgnoreCase))
            return "That link already points to this site.";

        if (uri.AbsoluteUri.Length > MaxUrlLength)
            return $"Links can be up to {MaxUrlLength} characters.";

        normalized = uri.AbsoluteUri;
        return null;
    }

    public static string? CheckAlias(string alias)
    {
        if (!AliasPattern().IsMatch(alias))
            return "Use 3 to 20 letters, numbers, hyphens or underscores.";

        if (Reserved.Contains(alias))
            return "That name is reserved. Try another.";

        // Generated codes are always 7 letters or digits. Keeping aliases out of
        // that space means a generated code can never collide with one.
        if (alias.Length == ShortCode.Length && alias.All(char.IsAsciiLetterOrDigit))
            return $"A {ShortCode.Length}-character name needs a hyphen or underscore.";

        return null;
    }
}
