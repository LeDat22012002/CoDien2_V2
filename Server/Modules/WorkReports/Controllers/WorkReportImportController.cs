using Microsoft.AspNetCore.Mvc;
using Server.Gateway.Authorization;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Services;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Constants;
using Server.Shared.Models;

namespace Server.Modules.WorkReports.Controllers;

/// <summary>
/// Nhập Excel kế hoạch / báo cáo tuần theo xưởng (quyền work-reports.import; quyền thêm/sửa từng tổ/kíp kiểm tra trong
/// Service như trên lưới).
/// </summary>
[ApiController]
[Route("api/work-reports/import")]
[HasPermission(PermissionCodes.WorkReports.Import)]
public class WorkReportImportController(IWorkReportImportService importService) : ControllerBase
{
    /// <summary>
    /// GET /api/work-reports/import/template?workshopId=&amp;weekId=&amp;phase=PLAN|REPORT → file mẫu nhập .xlsx
    /// (chỉ các tổ/kíp người gọi được nhập).
    /// </summary>
    [HttpGet("template")]
    public async Task<IActionResult> Template([FromQuery] WorkReportExportRequest request, CancellationToken cancellationToken)
    {
        var file = await importService.BuildTemplateAsync(request, cancellationToken);
        return File(file.Content, WorkReportExportFile.ContentType, file.FileName);
    }

    /// <summary>Tải file mẫu đã điền (multipart: file, workshopId, weekId, phase) → dữ liệu xem trước, không ghi DB.</summary>
    [HttpPost("preview")]
    [RequestSizeLimit(WorkReportImportService.MaxFileBytes + 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<WorkReportImportPreviewDto>>> Preview(
        [FromForm] WorkReportImportUploadRequest request, CancellationToken cancellationToken)
    {
        var result = await importService.PreviewAsync(request, cancellationToken);
        return Ok(ApiResponse<WorkReportImportPreviewDto>.Ok(result));
    }

    /// <summary>Kiểm tra lại dữ liệu đã sửa ở màn xem trước (JSON), không ghi DB.</summary>
    [HttpPost("validate")]
    public async Task<ActionResult<ApiResponse<WorkReportImportPreviewDto>>> Validate(
        WorkReportImportDataDto data, CancellationToken cancellationToken)
    {
        var result = await importService.ValidateAsync(data, cancellationToken);
        return Ok(ApiResponse<WorkReportImportPreviewDto>.Ok(result));
    }

    /// <summary>Lưu các dòng mới / sửa hợp lệ (1 transaction).</summary>
    [HttpPost("commit")]
    public async Task<ActionResult<ApiResponse<WorkReportImportResultDto>>> Commit(
        WorkReportImportDataDto data, CancellationToken cancellationToken)
    {
        var result = await importService.CommitAsync(data, cancellationToken);
        return Ok(ApiResponse<WorkReportImportResultDto>.Ok(result, "Đã nhập dữ liệu từ Excel."));
    }
}
