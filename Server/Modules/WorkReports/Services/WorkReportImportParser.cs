using System.Globalization;
using System.Text.RegularExpressions;
using Server.Modules.WorkReports.Entities;

namespace Server.Modules.WorkReports.Services;

/// <summary>Đọc giá trị ô nhập Excel (đã thành chữ ở <see cref="WorkReportImportReader"/>). Sai định dạng → false.</summary>
public static partial class WorkReportImportParser
{
    private static readonly string[] DateFormats =
        ["dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd", "dd.MM.yyyy", "d.M.yyyy"];

    private static readonly string[] ShortDateFormats = ["dd/MM", "d/M", "dd-MM", "d-M", "dd.MM", "d.M"];

    [GeneratedRegex(@"\s*(?:–|—|~|\bđến\b|\bden\b|\s-\s)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex RangeSeparator();

    /// <summary>Số: "1200", "1200.5", "1200,5", "1.200,5" (dấu chấm nghìn khi có cả chấm và phẩy).</summary>
    public static bool TryParseNumber(string? text, out decimal value)
    {
        value = 0;
        var raw = text?.Trim().Replace(" ", string.Empty);
        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        if (raw.Contains(',') && raw.Contains('.'))
        {
            raw = raw.Replace(".", string.Empty).Replace(',', '.');
        }
        else if (raw.Contains(','))
        {
            raw = raw.Replace(',', '.');
        }

        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Phút: số phút, "30p", "8h" / "1,5h" (= số người × giờ × 60).</summary>
    public static bool TryParseMinutes(string? text, int workerCount, out decimal minutes)
    {
        minutes = 0;
        var raw = text?.Trim().ToLowerInvariant().Replace(" ", string.Empty) ?? string.Empty;
        if (raw.EndsWith("phút") || raw.EndsWith("phut"))
        {
            raw = raw[..^4];
        }
        else if (raw.EndsWith('p'))
        {
            raw = raw[..^1];
        }
        else if (raw.EndsWith('h') || raw.EndsWith("giờ") || raw.EndsWith("gio"))
        {
            raw = raw.EndsWith('h') ? raw[..^1] : raw[..^3];
            if (!TryParseNumber(raw, out var hours))
            {
                return false;
            }

            minutes = Math.Round(hours * 60 * Math.Max(1, workerCount), 2);
            return true;
        }

        if (!TryParseNumber(raw, out minutes))
        {
            return false;
        }

        minutes = Math.Round(minutes, 2);
        return true;
    }

    /// <summary>Kết quả %: "100%", "100", "0,95" (0–1 không có % → × 100).</summary>
    public static bool TryParsePercent(string? text, out decimal percent)
    {
        percent = 0;
        var raw = text?.Trim() ?? string.Empty;
        var hasPercent = raw.EndsWith('%');
        if (!TryParseNumber(hasPercent ? raw[..^1] : raw, out percent))
        {
            return false;
        }

        if (!hasPercent && percent is > 0 and < 1)
        {
            percent *= 100;
        }

        percent = Math.Round(percent, 2);
        return true;
    }

    /// <summary>1 ngày: dd/MM/yyyy, d/M (năm theo tuần), yyyy-MM-dd, số ngày Excel.</summary>
    public static bool TryParseDate(string? text, WorkWeek week, out DateOnly date)
    {
        date = default;
        var raw = text?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        if (DateOnly.TryParseExact(raw, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            return true;
        }

        // Không có năm: lấy năm làm ngày rơi vào tuần (tuần vắt năm), không thì năm của thứ 2
        if (DateTime.TryParseExact(raw, ShortDateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var shortDate))
        {
            foreach (var year in new[] { week.StartDate.Year, week.EndDate.Year })
            {
                if (shortDate.Month == 2 && shortDate.Day == 29 && !DateTime.IsLeapYear(year))
                {
                    continue;
                }

                var candidate = new DateOnly(year, shortDate.Month, shortDate.Day);
                if (candidate >= week.StartDate && candidate <= week.EndDate)
                {
                    date = candidate;
                    return true;
                }
            }

            // Ngoài tuần: vẫn trả ngày (năm của thứ 2) để bước kiểm tra báo "phải trong tuần"
            if (shortDate.Day > DateTime.DaysInMonth(week.StartDate.Year, shortDate.Month))
            {
                return false;
            }

            date = new DateOnly(week.StartDate.Year, shortDate.Month, shortDate.Day);
            return true;
        }

        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial) && serial is >= 30000 and <= 80000)
        {
            date = DateOnly.FromDateTime(DateTime.FromOADate(serial));
            return true;
        }

        return false;
    }

    /// <summary>
    /// (7) 1 ngày hoặc khoảng ngày "16/11 – 18/11/2026" / "16/11/2026 - 18/11/2026" / "16/11 đến 18/11".
    /// Ngày đầu không ghi năm thì lấy năm của ngày sau.
    /// </summary>
    public static bool TryParseDateRange(string? text, WorkWeek week, out DateOnly start, out DateOnly end)
    {
        start = end = default;
        var raw = text?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        var parts = RangeSeparator().Split(raw).Where(x => x.Length > 0).ToArray();
        if (parts.Length == 1)
        {
            if (!TryParseDate(parts[0], week, out start))
            {
                return false;
            }

            end = start;
            return true;
        }

        return parts.Length == 2
               && TryParseDate(parts[0], week, out start)
               && TryParseDate(parts[1], week, out end);
    }

    /// <summary>Chữ hiển thị của khoảng ngày giống file mẫu (để so với web).</summary>
    /// <summary>
    /// Ngày bị Excel đảo ngày/tháng: máy cài kiểu ngày tháng/ngày/năm (Mỹ) gõ "1/12/2026" thì Excel lưu 12/01/2026.
    /// Ô (7) / ngày sử dụng chứa 1 ngày hoặc khoảng ngày: ngày nào ngoài tuần mà đảo ngày ↔ tháng thì rơi vào tuần thì đổi lại.
    /// Tuần chỉ 7 ngày nên không thể đoán nhầm. Trả chữ đã sửa (dd/MM/yyyy) hoặc null khi không cần sửa.
    /// </summary>
    public static string? FixSwappedDayMonth(string? text, WorkWeek week)
    {
        var raw = text?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        var parts = RangeSeparator().Split(raw).Where(x => x.Length > 0).ToArray();
        if (parts.Length is not (1 or 2))
        {
            return null;
        }

        var dates = new DateOnly[parts.Length];
        var fixedAny = false;
        for (var i = 0; i < parts.Length; i++)
        {
            if (!TryParseDate(parts[i], week, out var date))
            {
                return null;
            }

            if ((date < week.StartDate || date > week.EndDate) && TrySwapDayMonth(date, out var swapped)
                && swapped >= week.StartDate && swapped <= week.EndDate)
            {
                date = swapped;
                fixedAny = true;
            }

            dates[i] = date;
        }

        if (!fixedAny)
        {
            return null;
        }

        return dates.Length == 1 ? FormatDateRange(dates[0], dates[0]) : FormatDateRange(dates[0], dates[1]);
    }

    private static bool TrySwapDayMonth(DateOnly date, out DateOnly swapped)
    {
        swapped = default;
        if (date.Day > 12 || date.Day == date.Month || date.Month > DateTime.DaysInMonth(date.Year, date.Day))
        {
            return false;
        }

        swapped = new DateOnly(date.Year, date.Day, date.Month);
        return true;
    }

    public static string FormatDateRange(DateOnly start, DateOnly end) =>
        start == end
            ? start.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : $"{start.ToString("dd/MM", CultureInfo.InvariantCulture)} – {end.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";

    public static string? FormatNumber(decimal? value) =>
        value?.ToString("0.##", CultureInfo.InvariantCulture);
}