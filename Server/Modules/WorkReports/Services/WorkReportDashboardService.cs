using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Exceptions;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Trang công khai: lưới việc trong 1 ngày (tab "Hôm nay") và phân tích kế hoạch – thực hiện của 1 tuần (tab "Phân tích")
/// của các xưởng công khai. Gọi sau IWorkReportScopeService.UsePublicViewAsync (phạm vi = xưởng công khai, chỉ xem).
/// Dùng lại lưới của từng xưởng (đã lọc quyền, map DTO) rồi lọc / cộng dồn.
/// </summary>
public class WorkReportDashboardService(
    IWorkReportScopeService scopeService,
    IWorkPlanService planService,
    IWorkReportService reportService,
    IWorkPlanMaterialRepository planMaterialRepository,
    IWorkReportMaterialRepository reportMaterialRepository,
    IWorkWeekRepository weekRepository,
    IWorkWeekService weekService,
    IWeeklyFormService formService) : IWorkReportDashboardService
{
    public Task<DailyWorkDto<WeeklyReportFormDto>> GetDailyReportAsync(DateOnly date, CancellationToken cancellationToken) =>
        GetDailyAsync<WeeklyReportFormDto>(
            date,
            WorkReportPhases.Report,
            reportService.GetGridAsync,
            form =>
            {
                var items = form.Items.Where(x => Covers(x, date)).ToList();
                form.Items = items;
                form.ItemCount = items.Count;
                form.TotalPlannedMinutes = items.Sum(x => x.PlannedMinutes ?? 0);
                form.TotalActualMinutes = items.Sum(x => x.EffectiveActualMinutes);
                return items.Count;
            },
            cancellationToken);

    public Task<DailyWorkDto<WeeklyPlanFormDto>> GetDailyPlanAsync(DateOnly date, CancellationToken cancellationToken) =>
        GetDailyAsync<WeeklyPlanFormDto>(
            date,
            WorkReportPhases.Plan,
            planService.GetGridAsync,
            form =>
            {
                var items = form.Items.Where(x => Covers(x, date)).ToList();
                var total = items.Sum(x => x.PlannedMinutes ?? 0);
                form.Items = items;
                form.ItemCount = items.Count;
                form.TotalPlannedMinutes = total;
                form.TotalActualMinutes = total;
                return items.Count;
            },
            cancellationToken);

    public async Task<WorkReportDashboardDto> GetDashboardAsync(
        WorkReportDashboardRequest request, CancellationToken cancellationToken)
    {
        var period = (request.Period ?? DashboardPeriods.Week).Trim().ToUpperInvariant();
        var (weeks, from, to, label, referenceWeek) = period switch
        {
            DashboardPeriods.Day => await ResolveDayAsync(request.Date ?? DateOnly.FromDateTime(DateTime.Today), cancellationToken),
            DashboardPeriods.Month => await ResolveMonthAsync(request.Date ?? DateOnly.FromDateTime(DateTime.Today), cancellationToken),
            _ => await ResolveWeekAsync(request.WeekId, cancellationToken),
        };
        if (period is not (DashboardPeriods.Day or DashboardPeriods.Month))
        {
            period = DashboardPeriods.Week;
        }

        // Xem theo ngày: chỉ dòng có khoảng ngày làm phủ ngày đó, giờ công chia đều theo số ngày của dòng
        DateOnly? day = period == DashboardPeriods.Day ? from : null;

        var categories = new Dictionary<int, WorkCategoryDto>();
        var workshops = new List<DashboardWorkshopDto>();
        foreach (var workshop in await GetWorkshopsAsync(cancellationToken))
        {
            var planItems = new List<WorkPlanItemDto>();
            var reportItems = new List<WorkReportItemDto>();
            var planMaterials = new List<SummaryMaterial>();
            var reportMaterials = new List<SummaryMaterial>();
            // Xưởng nhập 5S bằng số phút (08/12/2026): phút 5S cộng vào giờ công và đầu mục 5S như tab Tổng hợp
            var fiveSInMinutes = false;

            foreach (var week in weeks)
            {
                var gridRequest = new WorkReportGridRequest { WorkshopId = workshop.WorkshopId, WeekId = week.Id };

                // Kế hoạch: form kế hoạch của tuần (kể cả dòng chưa đưa vào báo cáo)
                var planGrid = await planService.GetGridAsync(gridRequest, cancellationToken);
                fiveSInMinutes |= planGrid.Forms.Any(x => x.FiveSInMinutes);
                var weekPlanItems = planGrid.Forms.SelectMany(x => x.Items)
                    .Where(x => day is null || Covers(x, day.Value)).ToList();
                planItems.AddRange(weekPlanItems);
                var planItemIds = weekPlanItems.Select(x => x.Id).ToHashSet();
                planMaterials.AddRange(
                    (await planMaterialRepository.GetByFormIdsAsync(
                        planGrid.Forms.Select(x => x.FormId).ToList(), cancellationToken))
                    .Where(x => day is null || planItemIds.Contains(x.WorkPlanItemId))
                    .Select(x => new SummaryMaterial(x.WeeklyFormId, x.MaterialCode, x.MaterialName)));

                // Thực hiện: form báo cáo (gồm dòng phát sinh); việc không làm = (12) trống → giờ thực tế 0
                var reportGrid = await reportService.GetGridAsync(gridRequest, cancellationToken);
                reportGrid.Categories.ToList().ForEach(x => categories.TryAdd(x.Id, x));
                var weekReportItems = reportGrid.Forms.SelectMany(x => x.Items)
                    .Where(x => day is null || Covers(x, day.Value)).ToList();
                reportItems.AddRange(weekReportItems);
                var reportItemIds = weekReportItems.Select(x => x.Id).ToHashSet();
                reportMaterials.AddRange(
                    (await reportMaterialRepository.GetByFormIdsAsync(
                        reportGrid.Forms.Select(x => x.FormId).ToList(), cancellationToken))
                    // Chỉ vật tư của dòng trong ngày đang xem
                    .Where(x => reportItemIds.Contains(x.WorkReportItemId))
                    // Số lượng thực tế trống = bằng kế hoạch; = 0 nghĩa là dự kiến nhưng không dùng → không đếm
                    .Where(x => (x.ActualQuantity ?? x.PlannedQuantity) != 0)
                    .Select(x => new SummaryMaterial(x.WeeklyFormId, x.MaterialCode, x.MaterialName)));
            }

            var fiveSCategoryId = fiveSInMinutes
                ? categories.Values.FirstOrDefault(x =>
                    string.Equals(x.Code.Trim(), WorkItemMapper.FiveSCategoryCode, StringComparison.OrdinalIgnoreCase))?.Id
                : null;
            decimal PlanFiveS(WorkPlanItemDto x) =>
                fiveSCategoryId is null ? 0 : Share(WorkItemMapper.FiveSMinutes(x.FiveS), x, day);
            // Báo cáo: 5S của dòng đã nhập (12)
            decimal ReportFiveS(WorkReportItemDto x) =>
                fiveSCategoryId is null || x.ActualMinutes is null ? 0 : Share(WorkItemMapper.FiveSMinutes(x.FiveS), x, day);

            var plannedMinutes = planItems.Sum(x => Share(x.PlannedMinutes ?? 0, x, day) + PlanFiveS(x));
            var actualMinutes = reportItems.Sum(x => Share(x.EffectiveActualMinutes, x, day) + ReportFiveS(x));

            workshops.Add(new DashboardWorkshopDto
            {
                WorkshopId = workshop.WorkshopId,
                WorkshopName = workshop.WorkshopName,
                PlannedItemCount = planItems.Count,
                ActualItemCount = reportItems.Count,
                UnplannedItemCount = reportItems.Count(x => x.IsUnplanned),
                // Mã khác nhau trong cả kỳ (tháng: không cộng số mã từng tuần)
                PlannedMaterialCodeCount = WeeklyFormService.CountMaterialCodes(planMaterials),
                ActualMaterialCodeCount = WeeklyFormService.CountMaterialCodes(reportMaterials),
                PlannedMinutes = Math.Round(plannedMinutes, 2),
                ActualMinutes = Math.Round(actualMinutes, 2),
                CompletionPercent = plannedMinutes > 0 ? Math.Round(actualMinutes / plannedMinutes * 100, 1) : null,
                Categories = reportItems
                    .Select(x => (CategoryId: x.WorkCategoryId, Minutes: Share(x.EffectiveActualMinutes, x, day)))
                    .Concat(fiveSCategoryId is { } fiveSId
                        ? reportItems.Select(x => (CategoryId: fiveSId, Minutes: ReportFiveS(x)))
                        : [])
                    .GroupBy(x => x.CategoryId)
                    .Select(g =>
                    {
                        var minutes = g.Sum(x => x.Minutes);
                        return new DashboardCategoryMinutesDto
                        {
                            CategoryId = g.Key,
                            Minutes = Math.Round(minutes, 2),
                            Percent = actualMinutes > 0 ? Math.Round(minutes / actualMinutes * 100, 1) : 0,
                        };
                    })
                    .Where(x => x.Minutes > 0)
                    .ToList(),
            });
        }

        var usedCategoryIds = workshops
            .SelectMany(x => x.Categories)
            .Select(x => x.CategoryId)
            .ToHashSet();

        return new WorkReportDashboardDto
        {
            Period = period,
            From = from,
            To = to,
            Label = label,
            Week = referenceWeek,
            WeekCount = weeks.Count,
            Categories = categories.Values
                .Where(x => usedCategoryIds.Contains(x.Id))
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
                .ToList(),
            Workshops = workshops,
        };
    }

    /// <summary>Giờ công của dòng trong kỳ: xem theo ngày thì chia đều cho số ngày của khoảng ngày làm.</summary>
    private static decimal Share(decimal minutes, WorkItemDtoBase item, DateOnly? day)
    {
        if (day is null)
        {
            return minutes;
        }

        var days = item.EndDate.DayNumber - item.StartDate.DayNumber + 1;
        return days > 1 ? minutes / days : minutes;
    }

    private sealed record DashboardRange(
        IReadOnlyList<WorkWeek> Weeks, DateOnly From, DateOnly To, string Label, WorkWeekDto? ReferenceWeek);

    /// <summary>Tuần weekId (trống = tuần đang nhập báo cáo).</summary>
    private async Task<DashboardRange> ResolveWeekAsync(int? weekId, CancellationToken cancellationToken)
    {
        var dto = weekId is { } id
            ? await weekService.GetByIdAsync(id, null, cancellationToken)
            : (await weekService.GetWorkingWeeksAsync(null, cancellationToken)).ReportWeek;
        var week = await weekRepository.GetByIdAsync(dto.Id, cancellationToken)
                   ?? throw new NotFoundException("Không tìm thấy kỳ tuần.");
        return new DashboardRange([week], dto.StartDate, dto.EndDate,
            $"Tuần {dto.IsoWeek:D2} · Tháng {dto.LabelMonth:D2}/{dto.LabelYear} ({dto.StartDate:dd/MM} – {dto.EndDate:dd/MM/yyyy})",
            dto);
    }

    /// <summary>Ngày date: tuần chứa ngày đó (chưa có kỳ tuần thì không có số liệu).</summary>
    private async Task<DashboardRange> ResolveDayAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var week = await FindWeekAsync(date, cancellationToken);
        return new DashboardRange(
            week is null ? Array.Empty<WorkWeek>() : new[] { week }, date, date, $"Ngày {date:dd/MM/yyyy}",
            week is null ? null : await weekService.GetByIdAsync(week.Id, null, cancellationToken));
    }

    /// <summary>
    /// Tháng của date: các tuần có ngày thứ 2 thuộc tháng (giống nhãn "Tuần 48 · Tháng 11/2026"; tuần vắt tháng tính
    /// cho tháng của ngày thứ 2).
    /// </summary>
    private async Task<DashboardRange> ResolveMonthAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var firstDay = new DateOnly(date.Year, date.Month, 1);
        var lastDay = firstDay.AddMonths(1).AddDays(-1);
        var weeks = (await weekRepository.GetByStartDateRangeAsync(firstDay, lastDay, cancellationToken))
            .Where(x => x.LabelMonth == date.Month && x.LabelYear == date.Year)
            .OrderBy(x => x.StartDate)
            .ToList();
        var from = weeks.Count > 0 ? weeks[0].StartDate : firstDay;
        var to = weeks.Count > 0 ? weeks[^1].EndDate : lastDay;
        return new DashboardRange(
            weeks, from, to, $"Tháng {date.Month:D2}/{date.Year} ({from:dd/MM} – {to:dd/MM/yyyy})",
            weeks.Count > 0 ? await weekService.GetByIdAsync(weeks[0].Id, null, cancellationToken) : null);
    }

    /// <summary>
    /// Lưới từng xưởng của tuần chứa date; keepDayItems lọc dòng của form về ngày date (tính lại số dòng, tổng phút)
    /// và trả số dòng còn lại. Bỏ tổ/kíp không có việc trong ngày.
    /// </summary>
    private async Task<DailyWorkDto<TForm>> GetDailyAsync<TForm>(
        DateOnly date,
        string phase,
        Func<WorkReportGridRequest, CancellationToken, Task<WorkGridDto<TForm>>> getGrid,
        Func<TForm, int> keepDayItems,
        CancellationToken cancellationToken)
        where TForm : WeeklyFormDto
    {
        var week = await FindWeekAsync(date, cancellationToken);
        if (week is null)
        {
            return new DailyWorkDto<TForm> { Date = date, Phase = phase };
        }

        var result = new List<DailyWorkshopDto<TForm>>();
        foreach (var workshop in await GetWorkshopsAsync(cancellationToken))
        {
            var grid = await getGrid(
                new WorkReportGridRequest { WorkshopId = workshop.WorkshopId, WeekId = week.Id }, cancellationToken);
            var forms = grid.Forms.Where(form => keepDayItems(form) > 0).ToList();

            result.Add(new DailyWorkshopDto<TForm>
            {
                WorkshopId = workshop.WorkshopId,
                WorkshopName = workshop.WorkshopName,
                ItemCount = forms.Sum(x => x.ItemCount),
                Grid = new WorkGridDto<TForm>
                {
                    WorkshopId = grid.WorkshopId,
                    WorkshopName = grid.WorkshopName,
                    Phase = grid.Phase,
                    Title = grid.Title,
                    Week = grid.Week,
                    Categories = grid.Categories,
                    Forms = forms,
                },
            });
        }

        return new DailyWorkDto<TForm>
        {
            Date = date,
            Phase = phase,
            Week = await weekService.GetByIdAsync(week.Id, null, cancellationToken),
            Workshops = result,
        };
    }

    /// <summary>Khoảng ngày làm phủ ngày đang xem (việc kéo dài nhiều ngày vẫn hiện).</summary>
    private static bool Covers(WorkItemDtoBase item, DateOnly date) =>
        item.StartDate <= date && date <= item.EndDate;

    /// <summary>Xưởng công khai (theo thứ tự sơ đồ).</summary>
    private async Task<IReadOnlyList<WorkReportScopeWorkshopDto>> GetWorkshopsAsync(CancellationToken cancellationToken)
    {
        var scope = await scopeService.GetScopeAsync(cancellationToken);
        if (!scope.CanViewFactory)
        {
            throw new ForbiddenException("Chỉ dùng cho trang công khai.");
        }

        // Nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): chỉ xem ở tab chi tiết tuần, không vào công việc hằng ngày,
        // kế hoạch ngày mai, dashboard / tổng nhà máy
        var personalIds = await formService.GetPersonalWorkshopIdsAsync(cancellationToken);
        return (await scopeService.GetMyScopeAsync(cancellationToken)).Workshops
            .Where(x => !personalIds.Contains(x.WorkshopId))
            .ToList();
    }

    private async Task<WorkWeek?> FindWeekAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var monday = WorkWeekCalculator.GetMonday(date);
        return (await weekRepository.GetByStartDateRangeAsync(monday, monday, cancellationToken)).FirstOrDefault();
    }
}