using Microsoft.AspNetCore.Mvc;
using Server.Gateway.Authorization;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Constants;
using Server.Shared.Models;

namespace Server.Modules.WorkReports.Controllers;

/// <summary>
/// Dán từ Excel vào 1 tổ/kíp (03/12/2026, HUONG_DAN mục 33): người thêm / sửa được trên lưới (kỹ sư, quyền plan.* /
/// report.*, nhập Excel); quyền thêm / sửa từng tổ/kíp, khóa, KTV phụ trách dòng kiểm tra trong Service như nhập file.
/// Xem trước → kiểm tra lại → lưu dùng chung logic nhập Excel (lưu 1 transaction).
/// </summary>
[ApiController]
[Route("api/work-reports/paste")]
[HasPermission(
    PermissionCodes.WorkReports.Submit, PermissionCodes.WorkReports.Import,
    PermissionCodes.WorkReports.PlanCreate, PermissionCodes.WorkReports.PlanUpdate,
    PermissionCodes.WorkReports.ReportCreate, PermissionCodes.WorkReports.ReportUpdate)]
public class WorkReportPasteController(IWorkReportImportService importService) : ControllerBase
{
    /// <summary>
    /// Nội dung dán (text clipboard) của 1 tổ/kíp → dữ liệu xem trước + cách ghép cột, không ghi DB. Gửi kèm Mapping để
    /// đọc lại theo cách ghép cột người dùng chọn.
    /// </summary>
    [HttpPost("preview")]
    public async Task<ActionResult<ApiResponse<WorkReportPastePreviewDto>>> Preview(
        WorkReportPasteRequest request, CancellationToken cancellationToken)
    {
        var result = await importService.PasteAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkReportPastePreviewDto>.Ok(result));
    }

    /// <summary>Kiểm tra lại dữ liệu đã sửa ở màn xem trước (như nhập file), không ghi DB.</summary>
    [HttpPost("validate")]
    public async Task<ActionResult<ApiResponse<WorkReportImportPreviewDto>>> Validate(
        WorkReportImportDataDto data, CancellationToken cancellationToken)
    {
        var result = await importService.ValidateAsync(data, cancellationToken);
        return Ok(ApiResponse<WorkReportImportPreviewDto>.Ok(result));
    }

    /// <summary>Lưu các dòng mới / sửa hợp lệ (1 transaction, lỗi bất kỳ dòng nào thì không lưu gì).</summary>
    [HttpPost("commit")]
    public async Task<ActionResult<ApiResponse<WorkReportImportResultDto>>> Commit(
        WorkReportImportDataDto data, CancellationToken cancellationToken)
    {
        var result = await importService.CommitAsync(data, cancellationToken);
        return Ok(ApiResponse<WorkReportImportResultDto>.Ok(result, "Đã lưu dữ liệu dán từ Excel."));
    }

    /// <summary>
    /// Nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): lưu các dòng đã xem trước trên web (thêm / sửa) trong 1 transaction,
    /// lỗi bất kỳ dòng nào thì không lưu gì.
    /// </summary>
    [HttpPost("personal-commit")]
    public async Task<ActionResult<ApiResponse<WorkReportImportResultDto>>> CommitPersonal(
        PersonalPasteCommitRequest request, CancellationToken cancellationToken)
    {
        var result = await importService.CommitPersonalPasteAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkReportImportResultDto>.Ok(result, "Đã lưu dữ liệu dán từ Excel."));
    }
}