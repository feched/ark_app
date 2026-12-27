using System.Net;
using System.Net.Http.Json;
using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

/// <summary>
/// Маска времени уроков в инфраструктуре: только цифры, двоеточие ставится
/// автоматически, удалить его нельзя; ползунки синхронизированы с полями;
/// сохранение проверяет пустые поля и порядок времени.
/// </summary>
public class LessonTimeInputTests
{
    // --- Маска TimeInputFormatter ---

    [Theory]
    [InlineData("0900", "09:00")]
    [InlineData("09:00", "09:00")]
    [InlineData("9:00", "09:00")]
    [InlineData("0", "0")]
    [InlineData("09", "09:")]
    [InlineData("090", "09:0")]
    [InlineData("0945", "09:45")]
    [InlineData("2359", "23:59")]
    [InlineData("9", "09:")]
    [InlineData("930", "09:30")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Format_MasksDigitsIntoTime(string? input, string expected)
    {
        Assert.Equal(expected, TimeInputFormatter.Format(input));
    }

    [Theory]
    [InlineData("0900xyz", "09:00")]
    [InlineData("1a2b3c4d", "12:34")]
    [InlineData("  0930  ", "09:30")]
    [InlineData("12:30:45", "12:30")]
    public void Format_IgnoresNonDigitCharacters(string input, string expected)
    {
        Assert.Equal(expected, TimeInputFormatter.Format(input));
    }

    [Fact]
    public void Format_ColonCannotBeDeletedWhileDigitsRemain()
    {
        // Пользователь стёр двоеточие из «09:00» — маска возвращает его обратно.
        Assert.Equal("09:00", TimeInputFormatter.Format("0900"));
        Assert.Equal("09:00", TimeInputFormatter.Format("09;00"));
    }

    [Theory]
    [InlineData("2400", "2")]      // часы 24 невозможны: вторая цифра не вводится
    [InlineData("25", "2")]        // 25 не набирается
    [InlineData("2", "2")]
    [InlineData("23", "23:")]
    [InlineData("2060", "20:")]    // «6» в десятках минут не вводится
    [InlineData("09:6", "09:")]    // «6» в десятках минут отбрасывается
    public void Format_RejectsImpossibleDigits(string input, string expected)
    {
        Assert.Equal(expected, TimeInputFormatter.Format(input));
    }

    [Theory]
    [InlineData("25:00", "")]
    [InlineData("24:59", "")]
    [InlineData("12:60", "")]
    [InlineData("99:99", "")]
    public void Format_RejectsInvalidCompleteTime(string input, string expected)
    {
        Assert.Equal(expected, TimeInputFormatter.Format(input));
    }

    [Fact]
    public void Format_KeepsColonWhileTypingMinutes()
    {
        // Посимвольный ввод 09:05 не теряет двоеточие и цифры минут.
        var value = "";
        foreach (var ch in "0905")
            value = TimeInputFormatter.Format(value + ch);

        Assert.Equal("09:05", value);
    }

    [Fact]
    public void Format_BackspaceDeletesLastDigitAndKeepsMask()
    {
        // «09:00» -> Backspace -> «09:0» -> Backspace -> «09:» -> «0» -> «»
        Assert.Equal("09:0", TimeInputFormatter.Format("09:0"));
        Assert.Equal("09:", TimeInputFormatter.Format("09:"));
        Assert.Equal("0", TimeInputFormatter.Format("0"));
        Assert.Equal("", TimeInputFormatter.Format(""));
    }

    [Theory]
    [InlineData("09:00", true)]
    [InlineData("23:59", true)]
    [InlineData("00:00", true)]
    [InlineData("24:00", false)]
    [InlineData("09:60", false)]
    [InlineData("9:00", false)]
    [InlineData("09", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TryParse_ValidatesCompleteTime(string? input, bool expected)
    {
        Assert.Equal(expected, TimeInputFormatter.IsValid(input));
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(540, "09:00")]
    [InlineData(585, "09:45")]
    [InlineData(1435, "23:55")]
    [InlineData(-10, "00:00")]
    [InlineData(2000, "23:59")]
    public void FormatMinutes_FormatsAndClamps(int minutes, string expected)
    {
        Assert.Equal(expected, TimeInputFormatter.FormatMinutes(minutes));
    }

    [Theory]
    [InlineData(542.0, 540)]
    [InlineData(543.0, 545)]
    [InlineData(0.0, 0)]
    [InlineData(1434.0, 1435)]
    [InlineData(9999.0, 1435)]
    [InlineData(-5.0, 0)]
    public void SnapMinutes_RoundsToFiveMinuteStep(double input, int expected)
    {
        Assert.Equal(expected, TimeInputFormatter.SnapMinutes(input));
    }

    // --- Инфраструктура: маска в ViewModel ---

    [Fact]
    public void InfrastructureEditor_MasksLessonTimeOnInput()
    {
        var vm = new InfrastructureViewModel(Substitute.For<IApiClient>());

        vm.LessonStart = "0900";
        vm.LessonEnd = "0945";

        Assert.Equal("09:00", vm.LessonStart);
        Assert.Equal("09:45", vm.LessonEnd);
    }

    [Fact]
    public void InfrastructureEditor_AllowsEmptyTimeBeforeSave()
    {
        var vm = new InfrastructureViewModel(Substitute.For<IApiClient>());

        vm.LessonStart = "";
        vm.LessonEnd = "";

        Assert.Equal("", vm.LessonStart);
        Assert.Equal("", vm.LessonEnd);
        Assert.Equal("—", vm.LessonStartLabel);
        Assert.Equal("—", vm.LessonEndLabel);
    }

    [Fact]
    public void InfrastructureEditor_TypingStartUpdatesSlider()
    {
        var vm = new InfrastructureViewModel(Substitute.For<IApiClient>());

        vm.LessonStart = "1030";

        Assert.Equal("10:30", vm.LessonStart);
        Assert.Equal(630d, vm.LessonStartMinutes);
    }

    [Fact]
    public void InfrastructureEditor_MovingSliderUpdatesText()
    {
        var vm = new InfrastructureViewModel(Substitute.For<IApiClient>());

        vm.LessonStartMinutes = 617; // 10:17 -> округляется до 10:15

        Assert.Equal("10:15", vm.LessonStart);
        Assert.Equal(615d, vm.LessonStartMinutes);
        Assert.Equal("10:15", vm.LessonStartLabel);
    }

    [Fact]
    public void InfrastructureEditor_EndSliderUpdatesEndText()
    {
        var vm = new InfrastructureViewModel(Substitute.For<IApiClient>());

        vm.LessonEndMinutes = 705; // 11:45

        Assert.Equal("11:45", vm.LessonEnd);
        Assert.Equal(705d, vm.LessonEndMinutes);
    }

    [Fact]
    public void InfrastructureEditor_PartialTextDoesNotMoveSlider()
    {
        var vm = new InfrastructureViewModel(Substitute.For<IApiClient>());
        vm.LessonStart = "09:00";
        var before = vm.LessonStartMinutes;

        vm.LessonStart = "15:3";

        Assert.Equal("15:3", vm.LessonStart);
        Assert.Equal(before, vm.LessonStartMinutes);
    }

    [Fact]
    public void InfrastructureEditor_ReportsDurationAndInvalidOrder()
    {
        var vm = new InfrastructureViewModel(Substitute.For<IApiClient>());
        vm.LessonStart = "0900";
        vm.LessonEnd = "0945";

        Assert.Equal("Длительность: 45 мин", vm.LessonDurationLabel);
        Assert.False(vm.HasInvalidLessonDuration);

        vm.LessonEnd = "0830";

        Assert.True(vm.HasInvalidLessonDuration);
        Assert.Equal("Окончание должно быть позже начала", vm.LessonDurationLabel);
    }

    // --- Сохранение: валидация в ViewModel ---

    [Fact]
    public async Task SaveLesson_RejectsEmptyStart()
    {
        var api = Substitute.For<IApiClient>();
        var vm = new InfrastructureViewModel(api);
        vm.LessonBuilding = new BuildingDto { Id = 1, NameCorpus = "Главный" };
        vm.LessonNumber = "1";
        vm.LessonStart = "";
        vm.LessonEnd = "09:45";

        await vm.SaveLessonCommand.ExecuteAsync(null);

        Assert.Equal("Укажите время начала урока", vm.ErrorMessage);
        await api.DidNotReceive().CreateLessonTimeAsync(Arg.Any<LessonTimeRequest>());
    }

    [Fact]
    public async Task SaveLesson_RejectsEmptyEnd()
    {
        var api = Substitute.For<IApiClient>();
        var vm = new InfrastructureViewModel(api);
        vm.LessonBuilding = new BuildingDto { Id = 1, NameCorpus = "Главный" };
        vm.LessonNumber = "1";
        vm.LessonStart = "09:00";
        vm.LessonEnd = "";

        await vm.SaveLessonCommand.ExecuteAsync(null);

        Assert.Equal("Укажите время окончания урока", vm.ErrorMessage);
        await api.DidNotReceive().CreateLessonTimeAsync(Arg.Any<LessonTimeRequest>());
    }

    [Fact]
    public async Task SaveLesson_RejectsEndNotAfterStart()
    {
        var api = Substitute.For<IApiClient>();
        var vm = new InfrastructureViewModel(api);
        vm.LessonBuilding = new BuildingDto { Id = 1, NameCorpus = "Главный" };
        vm.LessonNumber = "1";
        vm.LessonStart = "09:45";
        vm.LessonEnd = "09:45";

        await vm.SaveLessonCommand.ExecuteAsync(null);

        Assert.Equal("Окончание урока должно быть позже начала", vm.ErrorMessage);
        await api.DidNotReceive().CreateLessonTimeAsync(Arg.Any<LessonTimeRequest>());
    }

    [Fact]
    public async Task SaveLesson_SendsNormalizedTime()
    {
        LessonTimeRequest? sent = null;
        var api = Substitute.For<IApiClient>();
        api.CreateLessonTimeAsync(Arg.Do<LessonTimeRequest>(r => sent = r))
            .Returns(ApiResult.Ok());
        api.GetBuildingsAsync().Returns(new List<BuildingDto>());
        api.GetCabinetsAsync().Returns(new List<CabinetDto>());
        api.GetLessonTimesAsync().Returns(new List<LessonTimeDto>());
        api.GetCabinetTypesAsync().Returns(new List<CabinetTypeDto>());

        var vm = new InfrastructureViewModel(api);
        vm.LessonBuilding = new BuildingDto { Id = 1, NameCorpus = "Главный" };
        vm.LessonNumber = "1";
        vm.LessonStart = "9:00";
        vm.LessonEnd = "0945";

        await vm.SaveLessonCommand.ExecuteAsync(null);

        Assert.Null(vm.ErrorMessage);
        Assert.NotNull(sent);
        Assert.Equal("09:00", sent!.TimeStart);
        Assert.Equal("09:45", sent.TimeEnd);
        Assert.Equal(1, sent.CorpusId);
        Assert.Equal("1", sent.NumberLesson);
    }

    // --- Серверная валидация ---

    [Fact]
    public async Task Api_RejectsInvalidLessonTime()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var ids = await ApiTestHelpers.GetLookupIdsAsync(client);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var badFormat = await client.PostAsJsonAsync("api/lessontimes", new
        {
            CorpusId = ids.CorpusId,
            NumberLesson = "7",
            TimeStart = "9-00",
            TimeEnd = "09:45"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badFormat.StatusCode);

        var badOrder = await client.PostAsJsonAsync("api/lessontimes", new
        {
            CorpusId = ids.CorpusId,
            NumberLesson = "7",
            TimeStart = "10:00",
            TimeEnd = "09:45"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badOrder.StatusCode);

        var valid = await client.PostAsJsonAsync("api/lessontimes", new
        {
            CorpusId = ids.CorpusId,
            NumberLesson = "7",
            TimeStart = "09:00",
            TimeEnd = "09:45"
        });
        Assert.Equal(HttpStatusCode.Created, valid.StatusCode);
    }
}
