using ark_app.Services;

namespace ARK_Tests;

/// <summary>
/// Клиентская нормализация поиска должна совпадать с серверной:
/// «мдк 02 02», «МДК.02.02» и «мдк0202» находят один и тот же индекс.
/// </summary>
public class SearchTextTests
{
    [Theory]
    [InlineData("МДК.02.02", "мдк0202")]
    [InlineData("мдк 02 02", "мдк0202")]
    [InlineData(" мдк-02-02 ", "мдк0202")]
    [InlineData("МДК – 02 — 02", "мдк0202")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normalize_RemovesSeparatorsAndLowercases(string? input, string expected) =>
        Assert.Equal(expected, SearchText.Normalize(input));

    [Fact]
    public void Matches_ByIndex_IgnoresDotsAndSpaces()
    {
        Assert.True(SearchText.Matches("мдк 02 02", "Разработка программных модулей", "МДК.02.02"));
        Assert.True(SearchText.Matches("МДК.02.02", "Разработка программных модулей", "МДК.02.02"));
        Assert.True(SearchText.Matches("мдк0202", "Разработка программных модулей", "МДК.02.02"));
    }

    [Fact]
    public void Matches_ByPartialName_IsCaseInsensitive()
    {
        Assert.True(SearchText.Matches("разработ", "Разработка программных модулей", "МДК.02.02"));
        Assert.True(SearchText.Matches("ПРОГРАММ", "Разработка программных модулей", "МДК.02.02"));
    }

    [Fact]
    public void Matches_UnknownQuery_ReturnsFalse()
    {
        Assert.False(SearchText.Matches("физика", "Разработка программных модулей", "МДК.02.02"));
    }

    [Fact]
    public void Matches_EmptyQuery_ReturnsTrue()
    {
        Assert.True(SearchText.Matches("", "Математика", "ЕН.01"));
    }
}
