using System;
using System.Text;

namespace ark_app.Services;

/// <summary>
/// Нормализация поиска по дисциплинам: точки, дефисы и пробелы не важны,
/// регистр игнорируется. «мдк 02 02», «МДК.02.02» и «мдк0202» равнозначны.
/// </summary>
public static class SearchText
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

    public static bool Matches(string? query, params string?[] values)
    {
        var normalizedQuery = Normalize(query);
        if (normalizedQuery.Length == 0)
            return true;

        foreach (var value in values)
        {
            if (Normalize(value).Contains(normalizedQuery, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
