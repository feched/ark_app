using System;
using System.Globalization;
using System.Text;

namespace ark_app.Services;

/// <summary>
/// Маска и проверка времени в формате HH:mm для полей ввода звонков.
/// Принимает только цифры, двоеточие подставляется автоматически:
/// «0900» → «09:00». Однозначный час дополняется нулём: «9» → «09».
/// Некорректные цифры (часы 24–29, первая цифра минут 6–9) не вводятся.
/// </summary>
public static class TimeInputFormatter
{
    /// <summary>Последняя допустимая минута суток (23:59).</summary>
    public const int MaxMinutes = 23 * 60 + 59;

    /// <summary>Шаг ползунков времени урока в минутах.</summary>
    public const int SliderStepMinutes = 5;

    private const string TimeFormat = "HH:mm";

    /// <summary>
    /// Приводит произвольный ввод к маске HH:mm (или к её незавершённой части).
    /// Пустая строка допустима: поле можно очистить до сохранения.
    /// </summary>
    public static string Format(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var text = input.Trim();

        // Уже готовая строка с двоеточием («9:30», «09:30»): дополняем часы
        // нулём, а невозможное время (например, «25:00») отклоняем целиком.
        if (TryNormalizeCompleteTime(text, out var normalized))
            return normalized;

        var digits = ExtractValidDigits(text);
        if (digits.Length == 0)
            return string.Empty;
        if (digits.Length == 1)
            return digits;

        // Двоеточие ставится сразу после двух цифр часов и не удаляется,
        // пока в поле остаются цифры: «09» → «09:», «09:» → «09:».
        return digits[..2] + ":" + digits[2..];
    }

    /// <summary>Строит строку HH:mm из количества минут от полуночи.</summary>
    public static string FormatMinutes(int totalMinutes)
    {
        var clamped = Math.Clamp(totalMinutes, 0, MaxMinutes);
        return $"{clamped / 60:00}:{clamped % 60:00}";
    }

    /// <summary>Переводит время в минуты от полуночи.</summary>
    public static int ToMinutes(TimeOnly time) => time.Hour * 60 + time.Minute;

    /// <summary>Строгое время HH:mm для сохранения и отображения.</summary>
    public static string ToText(TimeOnly time) =>
        time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>Проверяет, что значение — завершённое время HH:mm в допустимых пределах.</summary>
    public static bool TryParse(string? value, out TimeOnly time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return TimeOnly.TryParseExact(value.Trim(), TimeFormat,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    /// <summary>Проверяет время HH:mm и возвращает минуты от полуночи.</summary>
    public static bool TryParseMinutes(string? value, out int totalMinutes)
    {
        if (TryParse(value, out var time))
        {
            totalMinutes = ToMinutes(time);
            return true;
        }

        totalMinutes = 0;
        return false;
    }

    /// <summary>Истина, если значение — корректное завершённое время HH:mm.</summary>
    public static bool IsValid(string? value) => TryParse(value, out _);

    /// <summary>
    /// Округляет значение ползунка к ближайшему шагу и ограничивает
    /// диапазоном суток (00:00–23:59).
    /// </summary>
    public static int SnapMinutes(double value, int step = SliderStepMinutes)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return 0;

        var clamped = Math.Clamp(value, 0, MaxMinutes);
        if (step <= 1)
            return (int)Math.Round(clamped, MidpointRounding.AwayFromZero);

        var snapped = Math.Round(clamped / step, MidpointRounding.AwayFromZero) * step;
        // Округление не должно выходить за последнюю минуту суток (23:59):
        // шаг 5 минут от 23:55 — 23:55, а не 24:00.
        if (snapped > MaxMinutes)
            snapped -= step;
        return Math.Clamp((int)snapped, 0, MaxMinutes);
    }

    /// <summary>
    /// Разбирает готовую строку «H:mm»/«HH:mm». Возвращает false, если строка
    /// не похожа на завершённое время (тогда работает обычная маска цифр).
    /// Для структурно верной, но невозможной строки («25:00») возвращает
    /// пустой результат — некорректное время целиком отклоняется.
    /// </summary>
    private static bool TryNormalizeCompleteTime(string text, out string result)
    {
        result = string.Empty;

        var colon = text.IndexOf(':');
        if (colon < 0)
            return false;

        var left = text[..colon];
        var right = text[(colon + 1)..];
        if (left.Length is < 1 or > 2 || right.Length != 2)
            return false;
        if (!IsAsciiDigits(left) || !IsAsciiDigits(right))
            return false;

        var hours = int.Parse(left, CultureInfo.InvariantCulture);
        var minutes = int.Parse(right, CultureInfo.InvariantCulture);
        if (hours > 23 || minutes > 59)
            return true;

        result = $"{hours:00}:{minutes:00}";
        return true;
    }

    private static bool IsAsciiDigits(string value)
    {
        foreach (var ch in value)
        {
            if (!char.IsAsciiDigit(ch))
                return false;
        }

        return value.Length > 0;
    }

    /// <summary>
    /// Отбирает не более четырёх цифр времени с проверкой разрядов:
    /// часы 00–23, минуты 00–59. На первом отказе разбор прекращается,
    /// чтобы вставка мусора не сдвигала уже введённые цифры.
    /// </summary>
    private static string ExtractValidDigits(string text)
    {
        var accepted = new StringBuilder(4);

        foreach (var ch in text)
        {
            if (!char.IsAsciiDigit(ch))
                continue;

            if (accepted.Length >= 4)
                break;

            if (accepted.Length == 0)
            {
                // Однозначный час 3–9 дополняется ведущим нулём: «9» → «09».
                if (ch > '2')
                    accepted.Append('0');
                accepted.Append(ch);
                continue;
            }

            if (accepted.Length == 1)
            {
                // Часы 20–23: после «2» допустимы только 0–3.
                if (accepted[0] == '2' && ch > '3')
                    break;
                accepted.Append(ch);
                continue;
            }

            if (accepted.Length == 2)
            {
                // Десятки минут: только 0–5.
                if (ch > '5')
                    break;
                accepted.Append(ch);
                continue;
            }

            // Единицы минут: любая цифра 0–9.
            accepted.Append(ch);
        }

        return accepted.ToString();
    }
}
