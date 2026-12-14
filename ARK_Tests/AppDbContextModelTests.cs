using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

public class AppDbContextModelTests
{
    [Fact]
    public async Task SemesterLoad_IsMappedToRenamedTable_WithAttestationFlags()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var entity = db.Model.FindEntityType(typeof(SemesterLoad));

        Assert.NotNull(entity);
        Assert.Equal("curriculum_semester_load", entity!.GetTableName());
        Assert.NotNull(entity.FindProperty(nameof(SemesterLoad.IsExam)));
        Assert.NotNull(entity.FindProperty(nameof(SemesterLoad.IsTest)));
        Assert.NotNull(entity.FindProperty(nameof(SemesterLoad.IsDiffTest)));
    }
}
