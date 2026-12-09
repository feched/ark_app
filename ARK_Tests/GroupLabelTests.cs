using ark_app.Models;

namespace ARK_Tests;

public class GroupLabelTests
{
    [Fact]
    public void GroupDto_ComposesShortAndFullLabels()
    {
        var group = new GroupDto
        {
            NumberGroup = "102",
            ShortName = "РУПО",
            YearAdmission = new DateTime(2026, 9, 1)
        };

        Assert.Equal("102", group.ShortDisplayName);
        Assert.Equal("102 РУПО-26", group.DisplayName);
    }

    [Fact]
    public void GroupDto_FallsBackToNumberAndYear_WhenShortNameMissing()
    {
        var group = new GroupDto
        {
            NumberGroup = "102",
            YearAdmission = new DateTime(2027, 9, 1)
        };

        Assert.Equal("102-27", group.DisplayName);
    }

    [Fact]
    public void GroupDto_WithoutAdmissionYear_ShowsOnlyNumber()
    {
        var group = new GroupDto { NumberGroup = "Все группы" };

        Assert.Equal("Все группы", group.DisplayName);
    }
}
