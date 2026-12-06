using ARK_Domain.Services;

namespace ARK_Tests;

public class CurriculumValidationServiceTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(5, 10)]
    [InlineData(27, 54)]
    public void CalculateScheduledHours_UsesTwoHoursPerLesson(int lessons, int expectedHours)
    {
        Assert.Equal(
            expectedHours,
            CurriculumValidationService.CalculateScheduledHours(lessons));
    }

    [Theory]
    [InlineData(108, 27, 54)]
    [InlineData(108, 54, 0)]
    [InlineData(108, 60, -12)]
    public void CalculateRemainingHours_SubtractsScheduledHours(
        int planned,
        int lessons,
        int expectedRemaining)
    {
        Assert.Equal(
            expectedRemaining,
            CurriculumValidationService.CalculateRemainingHours(planned, lessons));
    }

    [Theory]
    [InlineData(108, 54, 0)]
    [InlineData(108, 53, 1)]
    [InlineData(2, 1, 0)]
    public void CalculateRemainingLessons_ReturnsWholeLessons(
        int planned,
        int lessons,
        int expectedRemainingLessons)
    {
        Assert.Equal(
            expectedRemainingLessons,
            CurriculumValidationService.CalculateRemainingLessons(planned, lessons));
    }

    [Theory]
    [InlineData(4, 1, false)]
    [InlineData(4, 2, true)]
    [InlineData(2, 1, true)]
    [InlineData(0, 0, true)]
    public void ExceedsLimit_ComparesPlannedAndNextLesson(
        int planned,
        int scheduledLessons,
        bool expected)
    {
        Assert.Equal(
            expected,
            CurriculumValidationService.ExceedsLimit(planned, scheduledLessons));
    }
}
