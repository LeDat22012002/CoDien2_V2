using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Exceptions;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Nhập Excel. File mẫu lấy dữ liệu qua đúng các service của lưới / Tổng hợp / Vật tư (đã lọc phạm vi), chỉ giữ tổ/kíp
/// người gọi đang được thêm hoặc sửa dòng; dựng file bằng <see cref="WorkReportExcelBuilder.BuildTemplate"/>.
/// </summary>
public class WorkReportImportService(
    IWorkPlanService planService,
    IWorkReportService reportService,
    IWorkPlanMaterialService planMaterialService,
    IWorkReportMaterialService reportMaterialService,
    IWorkerOptionService workerOptionService,
    IMaterialPurposeService purposeService) : IWorkReportImportService
{
    public async Task<WorkReportExportFile> BuildTemplateAsync(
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

        var gridRequest = new WorkReportGridRequest { WorkshopId = request.WorkshopId, WeekId = request.WeekId };
        var materialFilter = new WorkshopMaterialFilterRequest { WorkshopId = request.WorkshopId, WeekId = request.WeekId };

        string workshopName;
        WorkWeekDto week;
        IReadOnlyList<WorkCategoryDto> categories;
        List<(WeeklyFormDto Form, IReadOnlyList<WorkItemDtoBase> Items, IReadOnlyList<WorkPlanItemDto> Suggestions)> forms;
        IReadOnlyList<WorkMaterialDto> materials;
        WorkReportSummaryDto summary;
        if (phase == WorkReportPhases.Plan)
        {
            var grid = await planService.GetGridAsync(gridRequest, cancellationToken);
            (workshopName, week, categories) = (grid.WorkshopName, grid.Week, grid.Categories);
            forms = grid.Forms
                .Where(CanImport)
                .Select(x => ((WeeklyFormDto)x, (IReadOnlyList<WorkItemDtoBase>)x.Items, (IReadOnlyList<WorkPlanItemDto>)[]))
                .ToList();
            summary = await planService.GetSummaryAsync(gridRequest, cancellationToken);
            materials = await planMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken);
        }
        else
        {
            var grid = await reportService.GetGridAsync(gridRequest, cancellationToken);
            (workshopName, week, categories) = (grid.WorkshopName, grid.Week, grid.Categories);
            forms = grid.Forms
                .Where(CanImport)
                .Select(x => ((WeeklyFormDto)x, (IReadOnlyList<WorkItemDtoBase>)x.Items, x.Suggestions))
                .ToList();
            summary = await reportService.GetSummaryAsync(gridRequest, cancellationToken);
            materials = await reportMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken);
        }

        if (forms.Count == 0)
        {
            throw new BusinessException("Bạn không có tổ/kíp nào được nhập trong xưởng / tuần / giai đoạn này.");
        }

        var templateForms = new List<WorkReportTemplateForm>();
        foreach (var (form, items, suggestions) in forms)
        {
            var members = await workerOptionService.GetUnitMembersAsync(form.UnitId, cancellationToken);
            templateForms.Add(new WorkReportTemplateForm(form, items, suggestions, members));
        }

        var formIds = forms.Select(x => x.Form.FormId).ToHashSet();
        var data = new WorkReportTemplateData(
            phase,
            request.WorkshopId,
            workshopName,
            week,
            categories,
            summary.Columns,
            templateForms,
            materials.Where(x => formIds.Contains(x.WeeklyFormId)).ToList(),
            await purposeService.GetListAsync(false, cancellationToken),
            DateTime.Now,
            null);

        return new WorkReportExportFile(
            WorkReportExcelBuilder.BuildTemplateFileName(phase, workshopName, week),
            WorkReportExcelBuilder.BuildTemplate(data));
    }

    /// <summary>Tổ/kíp đang được thêm hoặc sửa dòng (form mở, hoặc quản đốc sửa cả khi khóa).</summary>
    private static bool CanImport(WeeklyFormDto form) => form.CanCreate || form.CanUpdate;
}