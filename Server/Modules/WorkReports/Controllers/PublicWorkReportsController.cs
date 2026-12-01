using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Models;

namespace Server.Modules.WorkReports.Controllers;

/// <summary>
/// Trang công khai /work-reports (Ban Giám đốc xem, ai cũng xem được, không cần đăng nhập): chỉ đọc, mọi xưởng.
/// Mọi action gọi UsePublicView trước để phạm vi không phụ thuộc người đăng nhập (form trả canCreate/Update/Delete = false,
/// báo cáo không kèm gợi ý từ kế hoạch). Kế hoạch: /plan/*, báo cáo: /report/*.
/// </summary>
[ApiController]
[Route("api/work-reports/public")]
[AllowAnonymous]
public class PublicWorkReportsController(
    IWorkReportScopeService scopeService,
    IWorkPlanService planService,
    IWorkReportService reportService,
    IWorkPlanMaterialService planMaterialService,
    IWorkReportMaterialService reportMaterialService,
    IWorkWeekService weekService,
    IWorkReportDashboardService dashboardService,
    IWorkReportAttendanceService attendanceService) : ControllerBase
{
    // ===== Hôm nay / Phân tích =====

    /// <summary>Lưới báo cáo từng xưởng công khai, chỉ dòng có khoảng ngày làm phủ ngày date (trống = hôm nay).</summary>
    [HttpGet("daily/report")]
    public async Task<ActionResult<ApiResponse<DailyWorkDto<WeeklyReportFormDto>>>> GetDailyReport(
        [FromQuery] DailyWorkRequest request, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var date = request.Date ?? DateOnly.FromDateTime(DateTime.Now);
        var result = await dashboardService.GetDailyReportAsync(date, cancellationToken);
        return Ok(ApiResponse<DailyWorkDto<WeeklyReportFormDto>>.Ok(result));
    }

    /// <summary>Lưới kế hoạch từng xưởng công khai, chỉ dòng có khoảng ngày làm phủ ngày date (trống = ngày mai).</summary>
    [HttpGet("daily/plan")]
    public async Task<ActionResult<ApiResponse<DailyWorkDto<WeeklyPlanFormDto>>>> GetDailyPlan(
        [FromQuery] DailyWorkRequest request, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var date = request.Date ?? DateOnly.FromDateTime(DateTime.Now).AddDays(1);
        var result = await dashboardService.GetDailyPlanAsync(date, cancellationToken);
        return Ok(ApiResponse<DailyWorkDto<WeeklyPlanFormDto>>.Ok(result));
    }

    /// <summary>
    /// Dashboard kế hoạch – thực hiện của các xưởng công khai theo kỳ: period=WEEK&amp;weekId= (trống = tuần đang báo cáo),
    /// period=DAY&amp;date=, period=MONTH&amp;date= (1 ngày trong tháng).
    /// </summary>
    [HttpGet("dashboard")]
    public async Task<ActionResult<ApiResponse<WorkReportDashboardDto>>> GetDashboard(
        [FromQuery] WorkReportDashboardRequest request, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await dashboardService.GetDashboardAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkReportDashboardDto>.Ok(result));
    }

    /// <summary>Các xưởng có đơn vị báo cáo (bộ chọn xưởng).</summary>
    [HttpGet("scope")]
    public async Task<ActionResult<ApiResponse<MyWorkReportScopeDto>>> GetScope(CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await scopeService.GetMyScopeAsync(cancellationToken);
        return Ok(ApiResponse<MyWorkReportScopeDto>.Ok(result));
    }

    [HttpGet("weeks")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WorkWeekDto>>>> GetWeeks(
        [FromQuery] WorkWeekFilterRequest filter, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await weekService.GetListAsync(filter, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WorkWeekDto>>.Ok(result));
    }

    [HttpGet("weeks/current")]
    public async Task<ActionResult<ApiResponse<WorkingWeeksDto>>> GetWorkingWeeks(
        [FromQuery] int? workshopId, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await weekService.GetWorkingWeeksAsync(workshopId, cancellationToken);
        return Ok(ApiResponse<WorkingWeeksDto>.Ok(result));
    }

    // ===== Kế hoạch =====

    [HttpGet("plan/grid")]
    public async Task<ActionResult<ApiResponse<WorkGridDto<WeeklyPlanFormDto>>>> GetPlanGrid(
        [FromQuery] WorkReportGridRequest request, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await planService.GetGridAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkGridDto<WeeklyPlanFormDto>>.Ok(result));
    }

    [HttpGet("plan/summary")]
    public async Task<ActionResult<ApiResponse<WorkReportSummaryDto>>> GetPlanSummary(
        [FromQuery] WorkReportGridRequest request, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await planService.GetSummaryAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkReportSummaryDto>.Ok(result));
    }

    [HttpGet("plan/materials")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WorkMaterialDto>>>> GetPlanMaterials(
        [FromQuery] WorkshopMaterialFilterRequest filter, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await planMaterialService.GetWorkshopMaterialsAsync(filter, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WorkMaterialDto>>.Ok(result));
    }

    [HttpGet("plan/forms/{formId:int}/materials")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WorkMaterialDto>>>> GetPlanFormMaterials(
        int formId, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await planMaterialService.GetByFormAsync(formId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WorkMaterialDto>>.Ok(result));
    }

    // ===== Báo cáo =====

    [HttpGet("report/grid")]
    public async Task<ActionResult<ApiResponse<WorkGridDto<WeeklyReportFormDto>>>> GetReportGrid(
        [FromQuery] WorkReportGridRequest request, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await reportService.GetGridAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkGridDto<WeeklyReportFormDto>>.Ok(result));
    }

    [HttpGet("report/summary")]
    public async Task<ActionResult<ApiResponse<WorkReportSummaryDto>>> GetReportSummary(
        [FromQuery] WorkReportGridRequest request, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await reportService.GetSummaryAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkReportSummaryDto>.Ok(result));
    }

    /// <summary>
    /// Tab "Nhân sự tổ" (chỉ xem): lượt vắng từng ngày của mỗi tổ/kíp, có mặt so với nhân lực quy đổi.
    /// Không trả danh sách nhân sự (trang không cần đăng nhập).
    /// </summary>
    [HttpGet("report/attendance")]
    public async Task<ActionResult<ApiResponse<WorkReportAttendanceSheetDto>>> GetReportAttendance(
        [FromQuery] WorkReportAttendanceRequest request, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await attendanceService.GetSheetAsync(request, cancellationToken);
        foreach (var unit in result.Units)
        {
            unit.Members = [];
        }

        return Ok(ApiResponse<WorkReportAttendanceSheetDto>.Ok(result));
    }

    [HttpGet("report/materials")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WorkMaterialDto>>>> GetReportMaterials(
        [FromQuery] WorkshopMaterialFilterRequest filter, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await reportMaterialService.GetWorkshopMaterialsAsync(filter, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WorkMaterialDto>>.Ok(result));
    }

    [HttpGet("report/forms/{formId:int}/materials")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WorkMaterialDto>>>> GetReportFormMaterials(
        int formId, CancellationToken cancellationToken)
    {
        await scopeService.UsePublicViewAsync(cancellationToken);
        var result = await reportMaterialService.GetByFormAsync(formId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WorkMaterialDto>>.Ok(result));
    }
}