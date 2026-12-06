using System;
using System.Collections.Generic;
using System.Globalization;
using Notch.Config;

namespace Notch.Services;

public readonly record struct UpcomingReminder(DateTime When, string Text);

public static class ReminderService
{
    private static readonly string[] OneTimeFormats = { "yyyy-MM-dd HH:mm", "yyyy-MM-dd H:mm", "yyyy-MM-ddTHH:mm" };
    private static readonly string[] DailyFormats = { "HH:mm", "H:mm" };

    /// <summary>Rozpoznaje "HH:mm" (codziennie) albo "yyyy-MM-dd HH:mm" (jednorazowo).</summary>
    public static bool TryParse(string? value, out DateTime oneTime, out TimeSpan? daily)
    {
        oneTime = default;
        daily = null;
        if (string.IsNullOrWhiteSpace(value)) return false;
        string v = value.Trim();

        if (DateTime.TryParseExact(v, OneTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out oneTime))
            return true;

        if (DateTime.TryParseExact(v, DailyFormats, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out var t))
        {
            daily = t.TimeOfDay;
            return true;
        }
        return false;
    }

    /// <summary>Najbliższe przypomnienie od chwili <paramref name="now"/> (włącznie z bieżącą minutą).</summary>
    public static UpcomingReminder? FindNext(IEnumerable<ReminderEntry> reminders, DateTime now)
    {
        DateTime minute = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
        UpcomingReminder? best = null;

        foreach (var r in reminders)
        {
            if (!TryParse(r.Time, out var oneTime, out var daily)) continue;

            DateTime when;
            if (daily is TimeSpan t)
            {
                when = minute.Date + t;
                if (when < minute) when = when.AddDays(1);
            }
            else
            {
                when = oneTime;
                if (when < minute) continue;
            }

            if (best is null || when < best.Value.When)
                best = new UpcomingReminder(when, string.IsNullOrWhiteSpace(r.Text) ? "(bez opisu)" : r.Text!.Trim());
        }
        return best;
    }

    /// <summary>Np. "teraz", "za 25 min", "dziś 18:00", "jutro 08:00", "pt 12.12 09:00".</summary>
    public static string Describe(DateTime when, DateTime now)
    {
        var pl = CultureInfo.GetCultureInfo("pl-PL");
        TimeSpan diff = when - new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);

        if (diff <= TimeSpan.Zero) return "teraz";
        if (diff < TimeSpan.FromHours(1)) return $"za {(int)diff.TotalMinutes} min";
        if (when.Date == now.Date) return $"dziś {when:HH:mm}";
        if (when.Date == now.Date.AddDays(1)) return $"jutro {when:HH:mm}";
        if (when.Date < now.Date.AddDays(7)) return when.ToString("ddd dd.MM HH:mm", pl);
        return when.ToString("dd.MM.yyyy HH:mm", pl);
    }
}
