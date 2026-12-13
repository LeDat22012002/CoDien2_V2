using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Exceptions;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Xuất Excel theo xưởng: lấy dữ liệu qua đúng các service của lưới, Tổng hợp, Vật tư xưởng (đã lọc theo phạm vi
/// người gọi: chỉ tổ/kíp xem được) nên file khớp với màn hình; dựng file bằng <see cref="WorkReportExcelBuilder"/>.
/// </summary>
public class WorkReportExportService(
    IWorkPlanService planService,
    IWorkReportService reportService,
    IWorkPlanMaterialService planMaterialService,
    IWorkReportMaterialService reportMaterialService,
    IWeeklyFormService formService,
    IWorkWeekRepository weekRepository) : IWorkReportExportService
{
    public async Task<WorkReportExportFile> ExportAsync(
        WorkReportExportRequest request, CancellationToken cancellationToken)
    {
        var phase = request.Phase?.Trim().ToUpperInvariant();
        if (phase is not (WorkReportPhases.Plan or WorkReportPhases.Report) || request.WorkshopId <= 0 || request.WeekId <= 0)
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["phase"] = ["Chọn xưởng, tuần và giai đoạn (PLAN | REPORT)."],
            });
        }

        // Nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): file theo mẫu KHTH (báo cáo tuần N + kế hoạch tuần N+1 + tổng hợp)
        if ((await formService.GetPersonalWorkshopIdsAsync(cancellationToken)).Contains(request.WorkshopId))
        {
            return await ExportPersonalAsync(request.WorkshopId, request.WeekId, phase, cancellationToken);
        }

        var gridRequest = new WorkReportGridRequest { WorkshopId = request.WorkshopId, WeekId = request.WeekId };
        var materialFilter = new WorkshopMaterialFilterRequest { WorkshopId = request.WorkshopId, WeekId = request.WeekId };

        WorkReportExportData data;
        if (phase == WorkReportPhases.Plan)
        {
            var grid = await planService.GetGridAsync(gridRequest, cancellationToken);
            data = new WorkReportExportData(
                phase,
                grid.WorkshopName,
                grid.Week,
                grid.Categories,
                grid.Forms.Select(x => new WorkReportExportForm(x, x.Items)).ToList(),
                await planService.GetSummaryAsync(gridRequest, cancellationToken),
                await planMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken));
        }
        else
        {
            var grid = await reportService.GetGridAsync(gridRequest, cancellationToken);
            data = new WorkReportExportData(
                phase,
                grid.WorkshopName,
                grid.Week,
                grid.Categories,
                grid.Forms.Select(x => new WorkReportExportForm(x, x.Items)).ToList(),
                await reportService.GetSummaryAsync(gridRequest, cancellationToken),
                await reportMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken));
        }

        if (data.Forms.Count == 0)
        {
            throw new BusinessException("Không có tổ/kíp nào của xưởng trong tuần này để xuất.");
        }

        return new WorkReportExportFile(
            WorkReportExcelBuilder.BuildFileName(phase, data.WorkshopName, data.Week),
            WorkReportExcelBuilder.Build(data));
    }

    /// <summary>
    /// Form cá nhân: đang xem Báo cáo tuần N → báo cáo N + kế hoạch N+1; đang xem Kế hoạch tuần M → báo cáo M−1 + kế hoạch M
    /// (giống file mẫu "Báo cáo tuần KHTH": A. báo cáo tuần, B. kế hoạch tuần tiếp theo). Dữ liệu qua đúng service của lưới
    /// (đã lọc theo phạm vi người gọi).
    /// </summary>
    private async Task<WorkReportExportFile> ExportPersonalAsync(
        int workshopId, int weekId, string phase, CancellationToken cancellationToken)
    {
        var week = await weekRepository.GetByIdAsync(weekId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy tuần.");
        var otherStart = week.StartDate.AddDays(phase == WorkReportPhases.Report ? 7 : -7);
        var otherWeek = (await weekRepository.GetByStartDateRangeAsync(otherStart, otherStart, cancellationToken))
            .FirstOrDefault();
        var reportWeekId = phase == WorkReportPhases.Report ? weekId : otherWeek?.Id;
        var planWeekId = phase == WorkReportPhases.Report ? otherWeek?.Id : weekId;
        if (reportWeekId is null)
        {
            throw new BusinessException("Chưa có tuần báo cáo trước tuần kế hoạch này để xuất.");
        }

        var reportRequest = new WorkReportGridRequest { WorkshopId = workshopId, WeekId = reportWeekId.Value };
        var reportGrid = await reportService.GetGridAsync(reportRequest, cancellationToken);
        var summary = await reportService.GetSummaryAsync(reportRequest, cancellationToken);
        WorkGridDto<WeeklyPlanFormDto>? planGrid = null;
        if (planWeekId is { } planId)
        {
            planGrid = await planService.GetGridAsync(
                new WorkReportGridRequest { WorkshopId = workshopId, WeekId = planId }, cancellationToken);
        }

        if (reportGrid.Forms.Count == 0 && (planGrid?.Forms.Count ?? 0) == 0)
        {
            throw new BusinessException("Không có đơn vị nào của nhóm trong tuần này để xuất.");
        }

        var data = new PersonalExportData(
            reportGrid.WorkshopName,
            reportGrid.Week,
            reportGrid.Forms.Select(x => new WorkReportExportForm(x, x.Items)).ToList(),
            planGrid?.Week,
            planGrid?.Forms.Select(x => new WorkReportExportForm(x, x.Items)).ToList() ?? [],
            summary);
        return new WorkReportExportFile(
            WorkReportPersonalExcel.BuildFileName(data),
            WorkReportPersonalExcel.Build(data));
    }
}