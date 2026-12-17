using System.Text;

namespace ARK_Domain.Services;

/// <summary>
/// Нормализация поисковых запросов по дисциплинам. Точки, дефисы и пробелы
/// не важны: «мдк 02 02», «МДК.02.02» и «мдк0202» дают одинаковый результат.
/// </summary>
public static class SearchNormalizer
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch) || ch is '.' or '-' or '–' or '—')
                continue;

            builder.Append(char.ToLowerInvariant(ch));
        }

        return builder.ToString();
    }

    public static bool Matches(string? value, string? query)
    {
        var normalizedQuery = Normalize(query);
        if (normalizedQuery.Length == 0)
            return true;

        return Normalize(value).Contains(normalizedQuery, System.StringComparison.Ordinal);
    }
}
