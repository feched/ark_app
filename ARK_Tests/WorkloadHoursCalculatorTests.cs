using ARK_Domain.Entities;
using ARK_Domain.Services;

namespace ARK_Tests;

public class WorkloadHoursCalculatorTests
{
    [Fact]
    public void GetTotalHours_NonSubgrouped_ReturnsBaseHours()
    {
        var item = new CurriculumItem
        {
            Labs = 30,
            IsSubgrouped = false
        };
        item.SemesterLoads.Add(new SemesterLoad { SemesterNumber = 1, Hours = 30 });

        Assert.Equal(30, WorkloadHoursCalculator.GetBaseHours(item));
        Assert.Equal(30, WorkloadHoursCalculator.GetTotalHours(item));
    }

    [Fact]
    public void GetTotalHours_Subgrouped_DoublesPracticalHours()
    {
        var item = new CurriculumItem
        {
            Labs = 30,
            IsSubgrouped = true
        };
        item.SemesterLoads.Add(new SemesterLoad { SemesterNumber = 1, Hours = 30 });

        Assert.Equal(30, WorkloadHoursCalculator.GetBaseHours(item));
        Assert.Equal(60, WorkloadHoursCalculator.GetTotalHours(item));
    }

    [Fact]
    public void GetTotalHours_UsesTotalLoadAndAddsPracticalHours()
    {
        var item = new CurriculumItem
        {
            TotalLoad = 120,
            Labs = 30,
            IsSubgrouped = true
        };

        Assert.Equal(120, WorkloadHoursCalculator.GetBaseHours(item));
        Assert.Equal(150, WorkloadHoursCalculator.GetTotalHours(item));
    }

    [Fact]
    public void PlannedTypedHours_TheoryAndPracticePerSubgroup()
    {
        var item = new CurriculumItem
        {
            Theory = 20,
            Labs = 30,
            IsSubgrouped = true
        };

        Assert.Equal(20, WorkloadHoursCalculator.GetPlannedTheoryHours(item));
        Assert.Equal(30, WorkloadHoursCalculator.GetPlannedPracticeHours(item));
        Assert.Equal(60, WorkloadHoursCalculator.GetPlannedPracticeTotalHours(item));
        Assert.Equal(80, WorkloadHoursCalculator.GetPlannedTypedTotalHours(item));
    }

    [Fact]
    public void PlannedTypedHours_NonSubgroupedPractice_IsNotDoubled()
    {
        var item = new CurriculumItem
        {
            Theory = 20,
            Labs = 30,
            IsSubgrouped = false
        };

        Assert.Equal(20, WorkloadHoursCalculator.GetPlannedTheoryHours(item));
        Assert.Equal(30, WorkloadHoursCalculator.GetPlannedPracticeHours(item));
        Assert.Equal(30, WorkloadHoursCalculator.GetPlannedPracticeTotalHours(item));
        Assert.Equal(50, WorkloadHoursCalculator.GetPlannedTypedTotalHours(item));
    }

    [Fact]
    public void GetTotalHours_WithoutLabs_IsNotChangedBySubgroupFlag()
    {
        var item = new CurriculumItem
        {
            Theory = 40,
            Labs = 0,
            IsSubgrouped = true
        };
        item.SemesterLoads.Add(new SemesterLoad { SemesterNumber = 1, Hours = 40 });

        Assert.Equal(40, WorkloadHoursCalculator.GetBaseHours(item));
        Assert.Equal(40, WorkloadHoursCalculator.GetTotalHours(item));
    }
}
