using ark_app.ViewModels;
using NSubstitute;
using ark_app.Services;

namespace ARK_Tests;

public class CabinetNumberInputTests
{
    [Theory]
    [InlineData("2-4", "2-4")]
    [InlineData("204а", "204а")]
    [InlineData("12 / 3", "12 / 3")]
    [InlineData("каб. № 2-4", "каб. № 2-4")]
    [InlineData("2#4", "24")]
    [InlineData("", "")]
    public void Sanitize_KeepsLettersDigitsAndSeparators(string input, string expected)
    {
        Assert.Equal(expected, CabinetNumberInput.Sanitize(input));
    }

    [Fact]
    public void CabinetsViewModel_KeepsHyphenInNumber()
    {
        var api = Substitute.For<IApiClient>();
        var viewModel = new CabinetsViewModel(api);

        viewModel.NewNumCab = "2-4";

        Assert.Equal("2-4", viewModel.NewNumCab);
    }

    [Fact]
    public void InfrastructureViewModel_KeepsHyphenInNumber()
    {
        var api = Substitute.For<IApiClient>();
        var viewModel = new InfrastructureViewModel(api);

        viewModel.CabinetNumber = "2-4";

        Assert.Equal("2-4", viewModel.CabinetNumber);
    }
}
