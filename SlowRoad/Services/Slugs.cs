using System.Text;

namespace SlowRoad.Services;

// Slugs are the web address of an item (/destinations/{slug}). They are stored
// lowercase, because DestinationsController lowercases the incoming slug and
// Postgres compares case-sensitively.
public static class Slugs
{
    // "  Lake Sevan (north shore) " → "lake-sevan-north-shore"
    public static string From(string? text)
    {
        var sb = new StringBuilder();
        foreach (var c in (text ?? "").Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c))
                sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-')
                sb.Append('-');
        }
        return sb.ToString().TrimEnd('-');
    }
}
