using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;

namespace Server.Modules.WorkReports.Services;

/// <summary>Phút công việc của 1 dòng báo cáo cùng khoảng ngày làm.</summary>
public readonly record struct AttendanceWork(DateOnly Start, DateOnly End, decimal Minutes);

/// <summary>
/// So nhân lực quy đổi với số người có mặt (01/12/2026).
/// - Công ngày: HC = giờ công tuần ÷ 6 (450 = 7,5 × 60), KIP = ÷ 7 (≈ 352,49). Ngày làm: HC thứ 2 → thứ 7, KIP mọi ngày.
/// - Phút của ngày: dòng nhiều ngày chia đều cho các ngày làm trong khoảng của dòng (dòng chỉ có Chủ nhật của tổ HC: tính
///   vào Chủ nhật).
/// - Có mặt ngày = quân số − vắng; khoảng nhiều ngày: quân số − lượt vắng ÷ số ngày làm.
/// - Vượt: quy đổi (làm tròn 2 số) &gt; có mặt. Chưa có quân số thì không cảnh báo.
/// </summary>
public static class WorkAttendanceCalculator
{
    public static bool IsShift(string laborType) => laborType == LaborTypes.Shift;

    public static bool IsWorkday(DateOnly day, bool isShift) => isShift || day.DayOfWeek != DayOfWeek.Sunday;

    /// <summary>Công ngày (phút) theo loại giờ công.</summary>
    public static decimal DailyCapacity(decimal weeklyCapacity, string laborType) =>
        weeklyCapacity / (IsShift(laborType) ? 7 : 6);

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
    /// rangeManpower: nhân lực quy đổi của khoảng như cột Tổng hợp (null = tính từ phút trong khoảng).
    /// </summary>
    public static WorkAttendanceDto ForUnit(
        WeeklyForm form,
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<WorkReportAbsence> absences,
        IEnumerable<AttendanceWork> works,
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
            return new WorkAttendanceDayDto
            {
                Date = day,
                IsWorkday = IsWorkday(day, isShift),
                Absent = absent,
                Present = present,
                Minutes = minutes,
                Manpower = manpower,
                IsOverloaded = present is { } p && minutes > 0 && manpower > p,
            };
        }).ToList();

        var workdays = days.Where(x => x.IsWorkday).ToList();
        var workdayCount = Math.Max(workdays.Count, 1);
        var absenceCount = workdays.Sum(x => x.Absent);
        var averageAbsent = Math.Round((decimal)absenceCount / workdayCount, 2);
        var averagePresent = memberCount is { } members ? Math.Round(members - averageAbsent, 2) : (decimal?)null;
        var manpowerTotal = rangeManpower
                            ?? (daily > 0 ? Math.Round(days.Sum(x => x.Minutes) / (daily * workdayCount), 2) : 0);

        return new WorkAttendanceDto
        {
            MemberCount = memberCount,
            AbsenceCount = absenceCount,
            WorkdayCount = workdayCount,
            AverageAbsent = averageAbsent,
            AveragePresent = averagePresent,
            Manpower = manpowerTotal,
            // 03/12/2026: chỉ so cả khoảng đang xem (1 ngày → ngày đó; cả tuần → quy đổi tuần > có mặt bình quân).
            // Không cảnh báo khoảng chỉ vì 1 ngày bên trong vượt: muốn xem ngày đó thì chọn lọc đúng ngày.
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
                // So với có mặt: chỉ cộng quy đổi của tổ/kíp có quân số
                var countedManpower = counted.Sum(u => u.Days.FirstOrDefault(d => d.Date == group.Key)?.Manpower ?? 0);
                return new WorkAttendanceDayDto
                {
                    Date = group.Key,
                    IsWorkday = group.Any(x => x.IsWorkday),
                    Absent = group.Sum(x => x.Absent),
                    Present = present,
                    Minutes = group.Sum(x => x.Minutes),
                    Manpower = manpower,
                    IsOverloaded = present is { } p && countedManpower > 0 && Math.Round(countedManpower, 2) > p,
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