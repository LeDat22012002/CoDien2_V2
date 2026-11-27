using Microsoft.AspNetCore.Mvc;
using Server.Gateway.Authorization;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Constants;

namespace Server.Modules.WorkReports.Controllers;

/// <summary>Nhập Excel kế hoạch / báo cáo tuần theo xưởng (quyền work-reports.import).</summary>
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
}