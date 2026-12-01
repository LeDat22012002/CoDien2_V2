using Microsoft.AspNetCore.Mvc;
using Server.Gateway.Authorization;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Constants;
using Server.Shared.Models;

namespace Server.Modules.WorkReports.Controllers;

/// <summary>
/// Báo cáo tuần: lưới (dòng kế hoạch tự đồng bộ), tổng hợp, dòng báo cáo (hủy / bỏ hủy), vật tư báo cáo, mở khóa.
/// Thêm/sửa/xóa: kỹ sư phụ trách (work-reports.submit) hoặc work-reports.report.create/update/delete trong phạm vi;
/// chỉ khi báo cáo đang mở (hoặc admin đã mở khóa). Phạm vi đơn vị kiểm tra trong Service.
/// </summary>
[ApiController]
[Route("api/work-reports/report")]
[HasPermission(
    PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.Manage, PermissionCodes.WorkReports.Configure,
    PermissionCodes.WorkReports.PlanCreate, PermissionCodes.WorkReports.PlanUpdate, PermissionCodes.WorkReports.PlanDelete,
    PermissionCodes.WorkReports.ReportCreate, PermissionCodes.WorkReports.ReportUpdate,
    PermissionCodes.WorkReports.ReportDelete, PermissionCodes.WorkReports.AssignEngineers, PermissionCodes.WorkReports.Unlock)]
public class WorkReportItemsController(
    IWorkReportService reportService,
    IWorkReportMaterialService materialService,
    IWeeklyFormService formService,
    IWorkReportAttendanceService attendanceService) : ControllerBase
{
    /// <summary>Tab "Nhân sự tổ": nhân sự từng tổ/kíp, ngày vắng, có mặt so với nhân lực quy đổi theo ngày / tuần.</summary>
    [HttpGet("attendance")]
    public async Task<ActionResult<ApiResponse<WorkReportAttendanceSheetDto>>> GetAttendance(
        [FromQuery] WorkReportAttendanceRequest request, CancellationToken cancellationToken)
    {
        var result = await attendanceService.GetSheetAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkReportAttendanceSheetDto>.Ok(result));
    }

    /// <summary>Tick / bỏ tick vắng cả ngày 1 người của tổ/kíp (quyền sửa báo cáo, báo cáo đang mở).</summary>
    [HttpPut("forms/{formId:int}/absences")]
    public async Task<ActionResult<ApiResponse<object>>> SetAbsence(
        int formId, SetWorkAbsenceRequest request, CancellationToken cancellationToken)
    {
        await attendanceService.SetAbsenceAsync(formId, request, cancellationToken);
        return Ok(ApiResponse.Ok(request.IsAbsent ? "Đã đánh vắng." : "Đã bỏ vắng."));
    }

    [HttpGet("grid")]
    public async Task<ActionResult<ApiResponse<WorkGridDto<WeeklyReportFormDto>>>> GetGrid(
        [FromQuery] WorkReportGridRequest request, CancellationToken cancellationToken)
    {
        var result = await reportService.GetGridAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkGridDto<WeeklyReportFormDto>>.Ok(result));
    }

    [HttpGet("summary")]
    public async Task<ActionResult<ApiResponse<WorkReportSummaryDto>>> GetSummary(
        [FromQuery] WorkReportGridRequest request, CancellationToken cancellationToken)
    {
        var result = await reportService.GetSummaryAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkReportSummaryDto>.Ok(result));
    }

    [HttpGet("materials")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WorkMaterialDto>>>> GetWorkshopMaterials(
        [FromQuery] WorkshopMaterialFilterRequest filter, CancellationToken cancellationToken)
    {
        var result = await materialService.GetWorkshopMaterialsAsync(filter, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WorkMaterialDto>>.Ok(result));
    }

    /// <summary>Mở khóa báo cáo đã quá hạn tới body.until (null = khóa lại). Quyền unlock, phạm vi theo chức vụ.</summary>
    [HasPermission(PermissionCodes.WorkReports.Unlock)]
    [HttpPost("forms/{formId:int}/unlock")]
    public async Task<ActionResult<ApiResponse<object>>> Unlock(
        int formId, UnlockFormRequest request, CancellationToken cancellationToken)
    {
        await formService.UnlockAsync(formId, WorkReportPhases.Report, request, cancellationToken);
        return Ok(ApiResponse.Ok(request.Until is null ? "Đã khóa lại báo cáo." : "Đã mở khóa báo cáo."));
    }

    // ===== Dòng báo cáo =====

    /// <summary>Thêm việc phát sinh (không có trong kế hoạch).</summary>
    [HasPermission(PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.ReportCreate)]
    [HttpPost("forms/{formId:int}/items")]
    public async Task<ActionResult<ApiResponse<WorkReportItemDto>>> CreateItem(
        int formId, ReportItemRequest request, CancellationToken cancellationToken)
    {
        var result = await reportService.CreateAsync(formId, request, cancellationToken);
        return Ok(ApiResponse<WorkReportItemDto>.Ok(result, "Đã thêm dòng báo cáo."));
    }

    /// <summary>Hủy việc kế hoạch không thực hiện: body { reason, rowVersion }.</summary>
    [HasPermission(PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.ReportUpdate)]
    [HttpPost("items/{id:int}/cancel")]
    public async Task<ActionResult<ApiResponse<WorkReportItemDto>>> CancelItem(
        int id, CancelReportItemRequest request, CancellationToken cancellationToken)
    {
        var result = await reportService.CancelAsync(id, request, cancellationToken);
        return Ok(ApiResponse<WorkReportItemDto>.Ok(result, "Đã hủy công việc."));
    }

    /// <summary>Bỏ hủy: body { rowVersion }.</summary>
    [HasPermission(PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.ReportUpdate)]
    [HttpPost("items/{id:int}/restore")]
    public async Task<ActionResult<ApiResponse<WorkReportItemDto>>> RestoreItem(
        int id, RestoreReportItemRequest request, CancellationToken cancellationToken)
    {
        var result = await reportService.RestoreAsync(id, request, cancellationToken);
        return Ok(ApiResponse<WorkReportItemDto>.Ok(result, "Đã bỏ hủy công việc."));
    }

    /// <summary>
    /// Body có rowVersion. Người khác vừa sửa → 409 kèm dòng mới nhất trong data. Dòng từ kế hoạch chỉ nhận (12)–(18).
    /// </summary>
    [HasPermission(PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.ReportUpdate)]
    [HttpPut("items/{id:int}")]
    public async Task<ActionResult<ApiResponse<WorkReportItemDto>>> UpdateItem(
        int id, UpdateReportItemRequest request, CancellationToken cancellationToken)
    {
        var result = await reportService.UpdateAsync(id, request, cancellationToken);
        return Ok(ApiResponse<WorkReportItemDto>.Ok(result, "Đã lưu dòng báo cáo."));
    }

    [HasPermission(PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.ReportDelete)]
    [HttpDelete("items/{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteItem(int id, CancellationToken cancellationToken)
    {
        await reportService.DeleteAsync(id, cancellationToken);
        return Ok(ApiResponse.Ok("Đã xóa dòng báo cáo."));
    }

    // ===== Vật tư báo cáo =====

    [HttpGet("forms/{formId:int}/materials")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WorkMaterialDto>>>> GetFormMaterials(
        int formId, CancellationToken cancellationToken)
    {
        var result = await materialService.GetByFormAsync(formId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WorkMaterialDto>>.Ok(result));
    }

    [HasPermission(PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.ReportCreate)]
    [HttpPost("forms/{formId:int}/materials")]
    public async Task<ActionResult<ApiResponse<WorkMaterialDto>>> CreateMaterial(
        int formId, CreateWorkMaterialRequest request, CancellationToken cancellationToken)
    {
        var result = await materialService.CreateAsync(formId, request, cancellationToken);
        return Ok(ApiResponse<WorkMaterialDto>.Ok(result, "Đã thêm vật tư."));
    }

    [HasPermission(PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.ReportUpdate)]
    [HttpPut("materials/{id:int}")]
    public async Task<ActionResult<ApiResponse<WorkMaterialDto>>> UpdateMaterial(
        int id, UpdateWorkMaterialRequest request, CancellationToken cancellationToken)
    {
        var result = await materialService.UpdateAsync(id, request, cancellationToken);
        return Ok(ApiResponse<WorkMaterialDto>.Ok(result, "Đã lưu vật tư."));
    }

    [HasPermission(PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.ReportDelete)]
    [HttpDelete("materials/{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteMaterial(int id, CancellationToken cancellationToken)
    {
        await materialService.DeleteAsync(id, cancellationToken);
        return Ok(ApiResponse.Ok("Đã xóa vật tư."));
    }
}