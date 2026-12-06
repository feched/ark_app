using API_ARK.DTOs;

namespace API_ARK.Services
{
    /// <summary>Единый формат ответа о зависимостях перед удалением.</summary>
    public static class DependencyHelper
    {
        public static DependencyInfoDto Build(params (string Label, int Count)[] parts)
        {
            var meaningful = parts.Where(part => part.Count > 0).ToList();

            return new DependencyInfoDto
            {
                Count = meaningful.Sum(part => part.Count),
                Details = meaningful.Count == 0
                    ? string.Empty
                    : string.Join(", ", meaningful.Select(part => $"{part.Label}: {part.Count}"))
            };
        }
    }
}
