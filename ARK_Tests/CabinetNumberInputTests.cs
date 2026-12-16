using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

/// <summary>
/// Номера кабинетов бывают не только числовыми: «2-4», «12а», «1/2».
/// Поле ввода не должно вычищать тире и буквы.
/// </summary>
public class CabinetNumberInputTests
{
    [Theory]
    [InlineData("2-4", "2-4")]
    [InlineData("204а", "204а")]
    [InlineData("12 / 3", "12 / 3")]
    [InlineData("каб. № 2-4", "каб. № 2-4")]
    [InlineData("2–4", "2-4")]
    [InlineData("2#4", "24")]
    [InlineData("", "")]
    public void Sanitize_KeepsLettersDigitsAndSeparators(string input, string expected)
    {
        Assert.Equal(expected, CabinetNumberInput.Sanitize(input));
    }

    [Theory]
    [InlineData("2-4", "2-4")]
    [InlineData("2–4", "2-4")]
    [InlineData("12а", "12а")]
    [InlineData("1/2", "1/2")]
    [InlineData("305", "305")]
    public void InfrastructureEditor_KeepsDashAndLetters(string input, string expected)
    {
        var vm = new InfrastructureViewModel(Substitute.For<IApiClient>());

        vm.CabinetNumber = input;

        Assert.Equal(expected, vm.CabinetNumber);
    }

    [Theory]
    [InlineData("2-4", "2-4")]
    [InlineData("2–4", "2-4")]
    [InlineData("12а", "12а")]
    public void CabinetsPage_KeepsDashAndLetters(string input, string expected)
    {
        var vm = new CabinetsViewModel(Substitute.For<IApiClient>());

        vm.NewNumCab = input;

        Assert.Equal(expected, vm.NewNumCab);
    }
}
