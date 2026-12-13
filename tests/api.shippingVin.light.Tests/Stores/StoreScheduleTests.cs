using api.shippingVin.light.Stores;
using shared.shippingVin.light.Contracts.Stores;

namespace api.shippingVin.light.Tests.Stores;

public class StoreScheduleTests
{
    private static readonly TimeZoneInfo Douala = TimeZoneInfo.FindSystemTimeZoneById("Africa/Douala");
    private static readonly TimeSpan DoualaOffset = TimeSpan.FromHours(1);

    // Semaine de référence : lundi 14 décembre 2026 → dimanche 20 décembre 2026 (le lundi suivant = .AddDays(7)).
    private static DateTimeOffset At(DayOfWeek day, int hour, int minute = 0)
    {
        var monday = new DateTime(2026, 12, 14);
        var offset = ((int)day + 6) % 7; // lundi = 0 … dimanche = 6
        return new DateTimeOffset(monday.AddDays(offset).AddHours(hour).AddMinutes(minute), DoualaOffset);
    }

    private static List<OpeningHoursDto> EveryDay(int opens, int closes) =>
        Enum.GetValues<DayOfWeek>().Select(d => Hours(d, opens, closes)).ToList();

    private static OpeningHoursDto Hours(DayOfWeek day, int opens, int closes, bool closed = false) =>
        new(day, new TimeOnly(opens, 0), new TimeOnly(closes, 0), closed);

    private static List<OpeningHoursDto> With(List<OpeningHoursDto> week, params OpeningHoursDto[] overrides) =>
        week.Select(h => overrides.FirstOrDefault(o => o.DayOfWeek == h.DayOfWeek) ?? h).ToList();

    [Fact]
    public void Open_during_hours_reports_closing_time()
    {
        var status = StoreSchedule.Compute(EveryDay(9, 21), true, At(DayOfWeek.Monday, 10), Douala);

        Assert.True(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Monday, 21), status.ClosesAt);
        Assert.Null(status.NextOpeningAt);
    }

    [Fact]
    public void Before_opening_reports_opening_time_same_day()
    {
        var status = StoreSchedule.Compute(EveryDay(9, 21), true, At(DayOfWeek.Monday, 8, 30), Douala);

        Assert.False(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Monday, 9), status.NextOpeningAt);
    }

    [Fact]
    public void Closing_time_is_exclusive()
    {
        var status = StoreSchedule.Compute(EveryDay(9, 21), true, At(DayOfWeek.Monday, 21), Douala);

        Assert.False(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Tuesday, 9), status.NextOpeningAt);
    }

    [Fact]
    public void Closed_day_is_skipped_for_next_opening()
    {
        var week = With(EveryDay(9, 21), Hours(DayOfWeek.Sunday, 9, 21, closed: true));

        var status = StoreSchedule.Compute(week, true, At(DayOfWeek.Saturday, 22), Douala);

        Assert.False(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Monday, 9).AddDays(7), status.NextOpeningAt);
    }

    [Fact]
    public void Closed_day_is_closed_all_day()
    {
        var week = With(EveryDay(9, 21), Hours(DayOfWeek.Wednesday, 9, 21, closed: true));

        var status = StoreSchedule.Compute(week, true, At(DayOfWeek.Wednesday, 12), Douala);

        Assert.False(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Thursday, 9), status.NextOpeningAt);
    }

    [Fact]
    public void Overnight_slot_is_open_before_midnight()
    {
        var week = With(EveryDay(9, 21), Hours(DayOfWeek.Saturday, 18, 2));

        var status = StoreSchedule.Compute(week, true, At(DayOfWeek.Saturday, 23, 30), Douala);

        Assert.True(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Sunday, 2), status.ClosesAt);
    }

    [Fact]
    public void Overnight_slot_stays_open_after_midnight_even_if_next_day_is_closed()
    {
        var week = With(EveryDay(9, 21),
            Hours(DayOfWeek.Saturday, 18, 2),
            Hours(DayOfWeek.Sunday, 9, 21, closed: true));

        var status = StoreSchedule.Compute(week, true, At(DayOfWeek.Sunday, 1), Douala);

        Assert.True(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Sunday, 2), status.ClosesAt);
    }

    [Fact]
    public void Overnight_slot_is_closed_once_it_ends()
    {
        var week = With(EveryDay(9, 21),
            Hours(DayOfWeek.Saturday, 18, 2),
            Hours(DayOfWeek.Sunday, 9, 21, closed: true));

        var status = StoreSchedule.Compute(week, true, At(DayOfWeek.Sunday, 2), Douala);

        Assert.False(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Monday, 9).AddDays(7), status.NextOpeningAt);
    }

    [Fact]
    public void Closing_at_midnight_ends_at_start_of_next_day()
    {
        var status = StoreSchedule.Compute(EveryDay(9, 0), true, At(DayOfWeek.Friday, 23, 59), Douala);

        Assert.True(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Saturday, 0), status.ClosesAt);
    }

    [Fact]
    public void Temporarily_closed_store_is_closed_with_no_next_opening()
    {
        var status = StoreSchedule.Compute(EveryDay(9, 21), false, At(DayOfWeek.Monday, 10), Douala);

        Assert.False(status.IsOpenNow);
        Assert.False(status.IsAcceptingOrders);
        Assert.Null(status.ClosesAt);
        Assert.Null(status.NextOpeningAt);
    }

    [Fact]
    public void Store_closed_every_day_never_opens()
    {
        var week = Enum.GetValues<DayOfWeek>().Select(d => Hours(d, 9, 21, closed: true)).ToList();

        var status = StoreSchedule.Compute(week, true, At(DayOfWeek.Monday, 10), Douala);

        Assert.False(status.IsOpenNow);
        Assert.Null(status.NextOpeningAt);
    }

    [Fact]
    public void Current_time_is_converted_to_the_city_time_zone()
    {
        // 08:30 UTC = 09:30 à Douala (UTC+1) : ouvert.
        var nowUtc = new DateTimeOffset(2026, 12, 14, 8, 30, 0, TimeSpan.Zero);

        var status = StoreSchedule.Compute(EveryDay(9, 21), true, nowUtc, Douala);

        Assert.True(status.IsOpenNow);
        Assert.Equal(At(DayOfWeek.Monday, 21), status.ClosesAt);
        Assert.Equal(DoualaOffset, status.ClosesAt!.Value.Offset);
    }
}
