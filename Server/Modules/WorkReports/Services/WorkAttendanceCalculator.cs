using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;

namespace Server.Modules.WorkReports.Services;

/// <summary>Phút công việc của 1 dòng báo cáo cùng khoảng ngày làm.</summary>
public readonly record struct AttendanceWork(DateOnly Start, DateOnly End, decimal Minutes);

/// <summary>
/// So nhân lực quy đổi với số người có mặt (01/12/2026; kíp đổi 04/12/2026 theo Server/Docs/HUONG_DAN_GIO_CONG_KIP.md).
/// - Công ngày: HC = giờ công tuần ÷ 6 (450 = 7,5 × 60), ngày làm thứ 2 → thứ 7. KIP = công 1 ca 600 phút
///   (<see cref="WorkReportDefaults.ShiftMinutesPerShift"/>), mọi ngày; chỉ tính <b>ngày có việc</b> (có dòng phút &gt; 0
///   phủ ngày đó) vì kíp làm 12 giờ nghỉ 24 giờ, ngày nghỉ ca không khai giờ.
/// - Phút của ngày: dòng nhiều ngày chia đều cho các ngày làm trong khoảng của dòng (dòng chỉ có Chủ nhật của tổ HC: tính
///   vào Chủ nhật).
/// - Cả tuần (không lọc ngày): quy đổi = tổng phút ÷ giờ công tuần của form (HC 2.700, KIP 2.467,44), so có mặt bình quân
///   các ngày làm. Lọc ngày: HC ÷ (450 × số ngày làm); KIP ÷ (600 × số ngày có việc), so có mặt bình quân các ngày có việc.
/// - Có mặt ngày = quân số − vắng; khoảng nhiều ngày: quân số − lượt vắng ÷ số ngày tính bình quân.
/// - Vượt: quy đổi (làm tròn 2 số) &gt; có mặt, xét riêng từng ngày và riêng cả khoảng (ngày lẻ vượt không làm đỏ cả
///   khoảng). Chưa có quân số thì không cảnh báo.
/// - Chủ nhật tổ HC (06/12/2026, Server/Docs/HUONG_DAN_CHU_NHAT_HC.md): tính riêng. Ô ngày Chủ nhật vẫn hiện phút và quy
///   đổi (÷ 450) nhưng không cảnh báo vượt (không đánh vắng Chủ nhật được); quy đổi cả tuần / khoảng chỉ lấy phút T2 → T7.
/// </summary>
public static class WorkAttendanceCalculator
{
    public static bool IsShift(string laborType) => laborType == LaborTypes.Shift;

    public static bool IsWorkday(DateOnly day, bool isShift) => isShift || day.DayOfWeek != DayOfWeek.Sunday;

    /// <summary>Dòng đúng 1 ngày Chủ nhật (tổ HC chỉ nhập được Chủ nhật dạng CN → CN).</summary>
    public static bool IsSundayOnly(DateOnly start, DateOnly end) =>
        start.DayOfWeek == DayOfWeek.Sunday && (end == start || end == default);

    /// <summary>Công ngày (phút/người) theo loại giờ công: HC = tuần ÷ 6, KIP = 1 ca 600 phút.</summary>
    public static decimal DailyCapacity(decimal weeklyCapacity, string laborType) =>
        IsShift(laborType) ? WorkReportDefaults.ShiftMinutesPerShift : weeklyCapacity / 6;

    /// <summary>
    /// Số ngày có việc của kíp trong [from, to]: ngày được ít nhất 1 dòng có phút &gt; 0 phủ (từ ngày bắt đầu → kết thúc).
    /// </summary>
    public static int CountWorkedDays(IEnumerable<AttendanceWork> works, DateOnly from, DateOnly to) =>
        works
            .Where(x => x.Minutes > 0)
            .SelectMany(x => DaysOf(x.Start, x.End < x.Start ? x.Start : x.End))
            .Where(x => x >= from && x <= to)
            .Distinct()
            .Count();

    /// <summary>Các ngày của khoảng [start, end].</summary>
    public static IEnumerable<DateOnly> DaysOf(DateOnly start, DateOnly end)
    {
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            yield return day;
        }
    }

    /// <summary>
    /// Ngày cần xét của 1 khoảng: ngày làm trong khoảng; khoảng không có ngày làm (HC chỉ Chủ nhật) thì mọi ngày.
    /// </summary>
    public static IReadOnlyList<DateOnly> RelevantDays(DateOnly start, DateOnly end, bool isShift)
    {
        var all = DaysOf(start, end).ToList();
        var workdays = all.Where(x => IsWorkday(x, isShift)).ToList();
        return workdays.Count > 0 ? workdays : all;
    }

    /// <summary>
    /// Người vắng mọi ngày cần xét của khoảng [start, end] (vắng 1 ngày trong khoảng nhiều ngày vẫn làm được ngày khác).
    /// </summary>
    public static bool IsAbsentWholeRange(
        IReadOnlySet<DateOnly> absentDates, DateOnly start, DateOnly end, bool isShift) =>
        absentDates.Count > 0 && RelevantDays(start, end, isShift).All(absentDates.Contains);

    /// <summary>Phút công việc theo ngày (chỉ ngày trong [from, to]).</summary>
    public static Dictionary<DateOnly, decimal> MinutesByDay(
        IEnumerable<AttendanceWork> works, bool isShift, DateOnly from, DateOnly to)
    {
        var result = new Dictionary<DateOnly, decimal>();
        foreach (var work in works)
        {
            if (work.Minutes <= 0)
            {
                continue;
            }

            var end = work.End < work.Start ? work.Start : work.End;
            var days = RelevantDays(work.Start, end, isShift);
            var perDay = work.Minutes / days.Count;
            foreach (var day in days.Where(x => x >= from && x <= to))
            {
                result[day] = result.GetValueOrDefault(day) + perDay;
            }
        }

        return result;
    }

    /// <summary>
    /// Có mặt / quy đổi của 1 tổ/kíp trong [from, to] (đã cắt theo tuần).
    /// isWholeWeek: xem cả tuần, không lọc ngày (quy đổi theo giờ công tuần; chọn đủ 7 ngày ở bộ lọc vẫn là lọc ngày).
    /// rangeManpower: nhân lực quy đổi của khoảng như cột Tổng hợp (null = tính từ phút trong khoảng).
    /// </summary>
    public static WorkAttendanceDto ForUnit(
        WeeklyForm form,
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<WorkReportAbsence> absences,
        IEnumerable<AttendanceWork> works,
        bool isWholeWeek,
        decimal? rangeManpower = null)
    {
        var isShift = IsShift(form.LaborType);
        var daily = DailyCapacity(form.CapacityMinutes, form.LaborType);
        var memberCount = form.MemberCount is > 0 ? form.MemberCount : null;
        var minutesByDay = MinutesByDay(works, isShift, from, to);
        var absentByDay = absences
            .Where(x => x.AbsenceDate >= from && x.AbsenceDate <= to)
            .GroupBy(x => x.AbsenceDate)
            .ToDictionary(x => x.Key, x => x.Select(a => a.EmployeeId).Distinct().Count());

        var days = DaysOf(from, to).Select(day =>
        {
            var absent = absentByDay.GetValueOrDefault(day);
            var minutes = Math.Round(minutesByDay.GetValueOrDefault(day), 2);
            var manpower = daily > 0 ? Math.Round(minutes / daily, 2) : 0;
            var present = memberCount is { } count ? Math.Max(count - absent, 0) : (int?)null;
            var isWorkday = IsWorkday(day, isShift);
            return new WorkAttendanceDayDto
            {
                Date = day,
                IsWorkday = isWorkday,
                Absent = absent,
                Present = present,
                Minutes = minutes,
                Manpower = manpower,
                // Chủ nhật tổ HC: tính riêng, không cảnh báo
                IsOverloaded = isWorkday && present is { } p && minutes > 0 && manpower > p,
            };
        }).ToList();

        // Ngày tính bình quân có mặt: HC và KIP cả tuần = ngày làm; KIP lọc ngày = ngày có việc (ngày nghỉ ca bỏ qua)
        var workdays = days.Where(x => x.IsWorkday).ToList();
        var averageDays = isShift && !isWholeWeek ? days.Where(x => x.Minutes > 0).ToList() : workdays;
        // KIP lọc vào khoảng không có việc (nghỉ ca / chưa nhập): quy đổi 0, có mặt bình quân theo mọi ngày của khoảng
        var hasNoWorkedDay = averageDays.Count == 0;
        if (hasNoWorkedDay)
        {
            averageDays = workdays;
        }

        var workdayCount = Math.Max(averageDays.Count, 1);
        var absenceCount = averageDays.Sum(x => x.Absent);
        var averageAbsent = Math.Round((decimal)absenceCount / workdayCount, 2);
        var averagePresent = memberCount is { } members ? Math.Round(members - averageAbsent, 2) : (decimal?)null;
        // Tổ HC: chỉ phút T2 → T7 (Chủ nhật tính riêng); KIP: mọi ngày là ngày làm
        var totalMinutes = workdays.Sum(x => x.Minutes);
        var manpowerTotal = rangeManpower
                            ?? (isWholeWeek
                                ? (form.CapacityMinutes > 0 ? Math.Round(totalMinutes / form.CapacityMinutes, 2) : 0)
                                : (daily > 0 && !(isShift && hasNoWorkedDay)
                                    ? Math.Round(totalMinutes / (daily * workdayCount), 2)
                                    : 0));

        return new WorkAttendanceDto
        {
            MemberCount = memberCount,
            AbsenceCount = absenceCount,
            WorkdayCount = workdayCount,
            AverageAbsent = averageAbsent,
            AveragePresent = averagePresent,
            Manpower = manpowerTotal,
            // 03/12/2026 (giữ cho cả KIP, 04/12/2026): chỉ so cả khoảng đang xem (1 ngày → ngày đó; nhiều ngày / cả tuần →
            // quy đổi > có mặt bình quân). Ngày lẻ vượt chỉ đỏ ở ô ngày đó (Days[].IsOverloaded), không làm đỏ cả khoảng.
            IsOverloaded = averagePresent is { } avg && manpowerTotal > 0 && Math.Round(manpowerTotal, 2) > avg,
            Days = days,
        };
    }

    /// <summary>
    /// Tổng xưởng: cộng quân số, lượt vắng, có mặt bình quân, quy đổi của các tổ/kíp có quân số; theo ngày cộng có mặt và
    /// quy đổi. totalManpower: quy đổi của dòng Tổng cộng (null = cộng các tổ/kíp).
    /// </summary>
    public static WorkAttendanceDto Total(IReadOnlyCollection<WorkAttendanceDto> units, decimal? totalManpower = null)
    {
        var counted = units.Where(x => x.MemberCount is not null).ToList();
        var days = units
            .SelectMany(x => x.Days)
            .GroupBy(x => x.Date)
            .OrderBy(x => x.Key)
            .Select(group =>
            {
                var present = counted.Count > 0
                    ? counted.Sum(u => u.Days.FirstOrDefault(d => d.Date == group.Key)?.Present ?? 0)
                    : (int?)null;
                var manpower = group.Sum(x => x.Manpower);
                // So với có mặt: chỉ cộng quy đổi / có mặt của tổ/kíp có quân số và ngày đó là ngày làm (Chủ nhật tổ HC tính
                // riêng, không đưa vào cảnh báo)
                var workdayUnits = counted
                    .Select(u => u.Days.FirstOrDefault(d => d.Date == group.Key))
                    .Where(d => d is { IsWorkday: true })
                    .ToList();
                var countedManpower = workdayUnits.Sum(d => d!.Manpower);
                var countedPresent = workdayUnits.Sum(d => d!.Present ?? 0);
                return new WorkAttendanceDayDto
                {
                    Date = group.Key,
                    IsWorkday = group.Any(x => x.IsWorkday),
                    Absent = group.Sum(x => x.Absent),
                    Present = present,
                    Minutes = group.Sum(x => x.Minutes),
                    Manpower = manpower,
                    IsOverloaded = workdayUnits.Count > 0 && countedManpower > 0
                                   && Math.Round(countedManpower, 2) > countedPresent,
                };
            })
            .ToList();

        var memberCount = counted.Count > 0 ? counted.Sum(x => x.MemberCount!.Value) : (int?)null;
        var averagePresent = counted.Count > 0 ? counted.Sum(x => x.AveragePresent ?? 0) : (decimal?)null;
        var manpowerTotal = totalManpower ?? units.Sum(x => x.Manpower);
        var countedManpowerTotal = counted.Sum(x => x.Manpower);
        return new WorkAttendanceDto
        {
            MemberCount = memberCount,
            AbsenceCount = units.Sum(x => x.AbsenceCount),
            WorkdayCount = units.Count > 0 ? units.Max(x => x.WorkdayCount) : 1,
            AverageAbsent = units.Sum(x => x.AverageAbsent),
            AveragePresent = averagePresent,
            Manpower = manpowerTotal,
            // Như ForUnit: chỉ so cả khoảng, không vì 1 ngày bên trong vượt
            IsOverloaded = averagePresent is { } avg
                           && countedManpowerTotal > 0 && Math.Round(countedManpowerTotal, 2) > avg,
            Days = days,
        };
    }
}