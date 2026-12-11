using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meridian.Sim.Core;

/// <summary>
/// A calendar date in the proleptic Gregorian calendar. Immutable and comparable.
/// Internally stored as a day number (days since 0001-01-01) so arithmetic is cheap and exact.
/// </summary>
[JsonConverter(typeof(GameDateJsonConverter))]
public readonly record struct GameDate : IComparable<GameDate>
{
    private static readonly int[] DaysBeforeMonthCommon = { 0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334, 365 };
    private static readonly int[] DaysBeforeMonthLeap = { 0, 31, 60, 91, 121, 152, 182, 213, 244, 274, 305, 335, 366 };

    /// <summary>Days since 0001-01-01 (day 0).</summary>
    public int DayNumber { get; init; }

    public GameDate(int year, int month, int day)
    {
        if (year < 1 || year > 9999) throw new ArgumentOutOfRangeException(nameof(year), year, "Year must be 1..9999.");
        if (month < 1 || month > 12) throw new ArgumentOutOfRangeException(nameof(month), month, "Month must be 1..12.");
        if (day < 1 || day > DaysInMonth(year, month))
            throw new ArgumentOutOfRangeException(nameof(day), day, $"Day must be 1..{DaysInMonth(year, month)} for {year}-{month:D2}.");
        int y = year - 1;
        int daysBeforeYear = y * 365 + y / 4 - y / 100 + y / 400;
        var table = IsLeapYear(year) ? DaysBeforeMonthLeap : DaysBeforeMonthCommon;
        DayNumber = daysBeforeYear + table[month - 1] + day - 1;
    }

    private GameDate(int dayNumber, bool _) { DayNumber = dayNumber; }

    public static GameDate FromDayNumber(int dayNumber) => new(dayNumber, true);

    public static bool IsLeapYear(int year) => (year % 4 == 0 && year % 100 != 0) || year % 400 == 0;

    public static int DaysInMonth(int year, int month)
    {
        var table = IsLeapYear(year) ? DaysBeforeMonthLeap : DaysBeforeMonthCommon;
        return table[month] - table[month - 1];
    }

    public int Year { get { Decompose(out int y, out _, out _); return y; } }
    public int Month { get { Decompose(out _, out int m, out _); return m; } }
    public int Day { get { Decompose(out _, out _, out int d); return d; } }

    public void Decompose(out int year, out int month, out int day)
    {
        // Algorithm mirrors System.DateTime's: 400/100/4/1-year cycles.
        int n = DayNumber;
        int y400 = n / 146097; n -= y400 * 146097;
        int y100 = n / 36524; if (y100 == 4) y100 = 3; n -= y100 * 36524;
        int y4 = n / 1461; n -= y4 * 1461;
        int y1 = n / 365; if (y1 == 4) y1 = 3; n -= y1 * 365;
        year = y400 * 400 + y100 * 100 + y4 * 4 + y1 + 1;
        var table = IsLeapYear(year) ? DaysBeforeMonthLeap : DaysBeforeMonthCommon;
        int m = (n >> 5) + 1;
        while (n >= table[m]) m++;
        month = m;
        day = n - table[m - 1] + 1;
    }

    public GameDate AddDays(int days) => FromDayNumber(DayNumber + days);

    public int DaysUntil(GameDate other) => other.DayNumber - DayNumber;

    public int CompareTo(GameDate other) => DayNumber.CompareTo(other.DayNumber);
    public static bool operator <(GameDate a, GameDate b) => a.DayNumber < b.DayNumber;
    public static bool operator >(GameDate a, GameDate b) => a.DayNumber > b.DayNumber;
    public static bool operator <=(GameDate a, GameDate b) => a.DayNumber <= b.DayNumber;
    public static bool operator >=(GameDate a, GameDate b) => a.DayNumber >= b.DayNumber;

    public override string ToString()
    {
        Decompose(out int y, out int m, out int d);
        return string.Create(CultureInfo.InvariantCulture, $"{y:D4}-{m:D2}-{d:D2}");
    }

    /// <summary>Parses an ISO date "YYYY-MM-DD".</summary>
    public static GameDate Parse(string text)
    {
        if (!TryParse(text, out var date)) throw new FormatException($"Invalid date '{text}'. Expected YYYY-MM-DD.");
        return date;
    }

    public static bool TryParse(string? text, out GameDate date)
    {
        date = default;
        if (text is null) return false;
        var parts = text.Trim().Split('-');
        if (parts.Length != 3) return false;
        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int y)) return false;
        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int m)) return false;
        if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int d)) return false;
        if (y < 1 || y > 9999 || m < 1 || m > 12 || d < 1 || d > DaysInMonth(y, m)) return false;
        date = new GameDate(y, m, d);
        return true;
    }
}

/// <summary>Serializes <see cref="GameDate"/> as "YYYY-MM-DD".</summary>
public sealed class GameDateJsonConverter : JsonConverter<GameDate>
{
    public override GameDate Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => GameDate.Parse(reader.GetString() ?? throw new JsonException("Date must be a string."));

    public override void Write(Utf8JsonWriter writer, GameDate value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString());
}
