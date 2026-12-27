using System.Globalization;
using Server.Data;
using Server.Modules.Employees.Services.Interfaces;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Modules.WorkReports.Validators;
using Server.Shared.Exceptions;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Nhập Excel kế hoạch / báo cáo tuần theo xưởng (HUONG_DAN mục 27):
/// 1. File mẫu (<see cref="WorkReportExcelBuilder.BuildTemplate"/>): chỉ tổ/kíp người tải được nhập.
/// 2. Xem trước: đọc file (<see cref="WorkReportImportReader"/>) rồi kiểm tra từng dòng, KHÔNG ghi DB.
/// 3. Kiểm tra lại: dữ liệu (đã sửa ở màn xem trước) gửi lên dạng JSON, kiểm tra lại từ đầu.
/// 4. Lưu: kiểm tra lại, ghi các dòng mới / sửa hợp lệ trong 1 transaction qua chính các service của lưới
///    (cùng quyền, khóa, mã, KTV phụ trách dòng, đồng bộ kế hoạch → báo cáo); lỗi ở bất kỳ dòng nào thì không lưu gì.
/// Quy tắc: ô trống giữ giá trị web; không xóa dòng web; dòng web bị sửa sau khi tải file (rowVersion lệch) giữ bản web
/// trừ khi người dùng chọn ghi đè; dòng báo cáo lấy từ kế hoạch chỉ nhận (12)–(19).
/// </summary>
public class WorkReportImportService(
    IWorkPlanService planService,
    IWorkReportService reportService,
    IWorkPlanMaterialService planMaterialService,
    IWorkReportMaterialService reportMaterialService,
    IWorkerOptionService workerOptionService,
    IMaterialPurposeService purposeService,
    IWorkWeekRepository weekRepository,
    IWeeklyFormRepository formRepository,
    IEmployeeService employeeService,
    IWorkReportNotifier notifier,
    IWorkReportAbsenceRepository absenceRepository,
    IWorkPlanItemRepository planItemRepository,
    IWorkReportItemRepository reportItemRepository,
    IWeeklyFormService formService,
    IUnitOfWork unitOfWork) : IWorkReportImportService
{
    /// <summary>Nhóm báo cáo theo cá nhân (KHTH): file mẫu / nhập / dán theo layout riêng làm ở GĐ2 (13/12/2026).</summary>
    private async Task EnsureNotPersonalAsync(int workshopId, CancellationToken cancellationToken)
    {
        if ((await formService.GetPersonalWorkshopIdsAsync(cancellationToken)).Contains(workshopId))
        {
            throw new BusinessException("Nhóm báo cáo theo cá nhân chưa hỗ trợ file mẫu / nhập Excel / dán từ Excel, nhập trên web.");
        }
    }

    /// <summary>Dung lượng file tối đa (10 MB).</summary>
    public const long MaxFileBytes = 10 * 1024 * 1024;

    private const string WholeUnitLabel = "Cả tổ";

    // ===== Bước 1: file mẫu =====

    public async Task<WorkReportExportFile> BuildTemplateAsync(
        WorkReportExportRequest request, CancellationToken cancellationToken)
    {
        var phase = NormalizePhase(request.Phase, request.WorkshopId, request.WeekId);
        await EnsureNotPersonalAsync(request.WorkshopId, cancellationToken);
        var gridRequest = new WorkReportGridRequest { WorkshopId = request.WorkshopId, WeekId = request.WeekId };
        var materialFilter = new WorkshopMaterialFilterRequest { WorkshopId = request.WorkshopId, WeekId = request.WeekId };

        string workshopName;
        WorkWeekDto week;
        IReadOnlyList<WorkCategoryDto> categories;
        List<(WeeklyFormDto Form, IReadOnlyList<WorkItemDtoBase> Items)> forms;
        IReadOnlyList<WorkMaterialDto> materials;
        WorkReportSummaryDto summary;
        if (phase == WorkReportPhases.Plan)
        {
            var grid = await planService.GetGridAsync(gridRequest, cancellationToken);
            (workshopName, week, categories) = (grid.WorkshopName, grid.Week, grid.Categories);
            forms = grid.Forms.Where(CanImport)
                .Select(x => ((WeeklyFormDto)x, (IReadOnlyList<WorkItemDtoBase>)x.Items))
                .ToList();
            summary = await planService.GetSummaryAsync(gridRequest, cancellationToken);
            materials = await planMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken);
        }
        else
        {
            // Lưới báo cáo tự đồng bộ dòng kế hoạch (báo cáo đang mở) nên file có đủ dòng kế hoạch
            var grid = await reportService.GetGridAsync(gridRequest, cancellationToken);
            (workshopName, week, categories) = (grid.WorkshopName, grid.Week, grid.Categories);
            forms = grid.Forms.Where(CanImport)
                .Select(x => ((WeeklyFormDto)x, (IReadOnlyList<WorkItemDtoBase>)x.Items))
                .ToList();
            summary = await reportService.GetSummaryAsync(gridRequest, cancellationToken);
            materials = await reportMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken);
        }

        if (forms.Count == 0)
        {
            throw new BusinessException("Bạn không có tổ/kíp nào được nhập trong xưởng / tuần / giai đoạn này.");
        }

        var templateForms = new List<WorkReportTemplateForm>();
        foreach (var (form, items) in forms)
        {
            var members = await workerOptionService.GetUnitMembersAsync(form.UnitId, cancellationToken);
            templateForms.Add(new WorkReportTemplateForm(form, items, members));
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

    // ===== Bước 2–4 =====

    public async Task<WorkReportImportPreviewDto> PreviewAsync(
        WorkReportImportUploadRequest request, CancellationToken cancellationToken)
    {
        var phase = NormalizePhase(request.Phase, request.WorkshopId, request.WeekId);
        await EnsureNotPersonalAsync(request.WorkshopId, cancellationToken);
        var file = request.File;
        if (file is null || file.Length == 0)
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["file"] = ["Chọn file Excel đã điền."],
            });
        }

        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || file.Length > MaxFileBytes)
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["file"] = [$"Chỉ nhận file .xlsx tối đa {MaxFileBytes / 1024 / 1024} MB (file mẫu tải từ web)."],
            });
        }

        // ClosedXML cần stream đọc tùy ý vị trí
        using var buffer = new MemoryStream();
        await using (var upload = file.OpenReadStream())
        {
            await upload.CopyToAsync(buffer, cancellationToken);
        }

        buffer.Position = 0;
        var content = WorkReportImportReader.Read(buffer);
        if (content.WorkshopId != request.WorkshopId || content.Phase != phase)
        {
            throw new BusinessException(
                "File mẫu là của xưởng / giai đoạn khác với đang chọn trên web. Hãy chọn đúng xưởng, giai đoạn của file " +
                "(hoặc tải file mẫu mới).");
        }

        // 1 file dùng nhiều tuần (07/12/2026): file của tuần khác (cùng xưởng, giai đoạn) → nhập vào tuần đang chọn
        var sheets = content.Sheets;
        string? sourceWeekLabel = null;
        if (content.WeekId != request.WeekId)
        {
            (sheets, sourceWeekLabel) = await RebaseToWeekAsync(content, request.WeekId, phase, cancellationToken);
        }

        var data = new WorkReportImportDataDto
        {
            WorkshopId = request.WorkshopId,
            WeekId = request.WeekId,
            Phase = phase,
            FileName = file.FileName,
            SourceWeekLabel = sourceWeekLabel,
            Items = content.Items,
            Materials = content.Materials,
        };
        return (await EvaluateAsync(data, sheets, cancellationToken)).Preview;
    }

    /// <summary>
    /// File mẫu của tuần khác (07/12/2026): người dùng giữ 1 file, thêm dòng / sửa ngày rồi nhập mỗi tuần.
    /// - Tổ/kíp: form của file (tuần cũ) → form cùng tổ/kíp ở tuần đang chọn (theo UnitId). Tổ/kíp không còn ở tuần này
    ///   giữ form cũ → màn xem trước báo "Không xem được", dòng của nó không lưu.
    /// - Bỏ ID / RowVersion ẩn: mọi dòng là dòng mới (không sửa nhầm dòng của tuần cũ). Dòng đã có trên web tuần này
    ///   vẫn tự ghép theo nội dung (đầu mục + hạng mục + thiết bị + ngày) nên nhập lại không nhân đôi.
    /// - Ngày ngoài tuần đang chọn (dòng của tuần cũ còn trong file): báo lỗi ở dòng, khi lưu bỏ qua (như mọi dòng lỗi).
    /// </summary>
    private async Task<(IReadOnlyList<WorkReportImportSheet> Sheets, string SourceWeekLabel)> RebaseToWeekAsync(
        WorkReportImportFile content, int weekId, string phase, CancellationToken cancellationToken)
    {
        var sourceWeek = await weekRepository.GetByIdAsync(content.WeekId, cancellationToken);
        var sourceWeekLabel = sourceWeek is null
            ? "tuần khác"
            : $"Tuần {sourceWeek.IsoWeek:D2} ({sourceWeek.StartDate:dd/MM} – {sourceWeek.EndDate:dd/MM/yyyy})";

        // Mở lưới tuần đang chọn: tạo form còn thiếu, lấy form theo tổ/kíp
        var gridRequest = new WorkReportGridRequest { WorkshopId = content.WorkshopId, WeekId = weekId };
        var targetForms = phase == WorkReportPhases.Plan
            ? (await planService.GetGridAsync(gridRequest, cancellationToken)).Forms.Select(x => (x.UnitId, x.FormId))
            : (await reportService.GetGridAsync(gridRequest, cancellationToken)).Forms.Select(x => (x.UnitId, x.FormId));
        var formByUnit = targetForms
            .GroupBy(x => x.UnitId)
            .ToDictionary(g => g.Key, g => g.First().FormId);
        var formMap = content.Sheets
            .Where(x => formByUnit.ContainsKey(x.UnitId))
            .GroupBy(x => x.FormId)
            .ToDictionary(g => g.Key, g => formByUnit[g.First().UnitId]);
        int Map(int formId) => formMap.GetValueOrDefault(formId, formId);

        foreach (var row in content.Items)
        {
            row.FormId = Map(row.FormId);
            row.Id = null;
            row.RowVersion = null;
        }

        foreach (var row in content.Materials)
        {
            row.FormId = Map(row.FormId);
            row.Id = null;
            row.RowVersion = null;
        }

        var sheets = content.Sheets
            .Select(x => x with { FormId = Map(x.FormId) })
            .ToList();
        return (sheets, sourceWeekLabel);
    }

    public async Task<WorkReportImportPreviewDto> ValidateAsync(
        WorkReportImportDataDto data, CancellationToken cancellationToken) =>
        (await EvaluateAsync(data, null, cancellationToken)).Preview;

    // ===== Dán từ Excel (03/12/2026, HUONG_DAN mục 33) =====

    /// <summary>Tên hiển thị nguồn dữ liệu ở màn xem trước (thay tên file).</summary>
    public const string PasteSourceName = "Dán từ Excel";

    public async Task<WorkReportPastePreviewDto> PasteAsync(
        WorkReportPasteRequest request, CancellationToken cancellationToken)
    {
        var phase = NormalizePhase(request.Phase, request.WorkshopId, request.WeekId);
        await EnsureNotPersonalAsync(request.WorkshopId, cancellationToken);
        var isPlan = phase == WorkReportPhases.Plan;
        var kind = request.Kind?.Trim().ToUpperInvariant();
        if (kind is not (WorkReportPasteKinds.Items or WorkReportPasteKinds.Materials))
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["kind"] = ["Chọn dán dòng công việc (ITEMS) hoặc vật tư (MATERIALS)."],
            });
        }

        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > WorkReportPasteParser.MaxTextLength)
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["text"] = [string.IsNullOrWhiteSpace(request.Text)
                    ? "Dán (Ctrl+V) các dòng copy từ file Excel."
                    : "Nội dung dán quá dài: dán ít dòng hơn."],
            });
        }

        // Tổ/kíp dán vào + dòng / vật tư đang có (để nhận dạng cột theo mã, tên và ghép dòng có sẵn theo mã)
        var gridRequest = new WorkReportGridRequest { WorkshopId = request.WorkshopId, WeekId = request.WeekId };
        WeeklyFormDto? form;
        IReadOnlyList<WorkItemDtoBase> formItems;
        IReadOnlyList<WorkCategoryDto> categories;
        if (isPlan)
        {
            var grid = await planService.GetGridAsync(gridRequest, cancellationToken);
            var planForm = grid.Forms.FirstOrDefault(x => x.FormId == request.FormId);
            form = planForm;
            formItems = planForm?.Items ?? (IReadOnlyList<WorkItemDtoBase>)[];
            categories = grid.Categories;
        }
        else
        {
            var grid = await reportService.GetGridAsync(gridRequest, cancellationToken);
            var reportForm = grid.Forms.FirstOrDefault(x => x.FormId == request.FormId);
            form = reportForm;
            formItems = reportForm?.Items ?? (IReadOnlyList<WorkItemDtoBase>)[];
            categories = grid.Categories;
        }

        if (form is null)
        {
            throw new NotFoundException("Không tìm thấy tổ/kíp trong xưởng / tuần này (hoặc bạn không xem được).");
        }

        if (!CanImport(form))
        {
            throw new BusinessException(FormClosedMessage(form));
        }

        var isMaterials = kind == WorkReportPasteKinds.Materials;
        var materialFilter = new WorkshopMaterialFilterRequest { WorkshopId = request.WorkshopId, WeekId = request.WeekId };
        List<WorkMaterialDto> formMaterials = isMaterials
            ? (await (isPlan
                    ? planMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken)
                    : reportMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken)))
                .Where(x => x.WeeklyFormId == form.FormId)
                .ToList()
            : [];

        var members = await workerOptionService.GetUnitMembersAsync(form.UnitId, cancellationToken);
        var engineerNames = form.Engineers.Select(x => x.FullName).ToList();
        if (await employeeService.GetCurrentEmployeeIdAsync(cancellationToken) is { } meId)
        {
            engineerNames.AddRange((await employeeService.GetBriefsAsync([meId], cancellationToken)).Select(x => x.FullName));
        }

        var purposes = await purposeService.GetListAsync(false, cancellationToken);
        var categoryByKey = new Dictionary<string, string>();
        var categoryByName = new Dictionary<string, string>();
        foreach (var category in categories)
        {
            categoryByKey.TryAdd(TextNormalizer.ToKey(category.Code), category.Code);
            categoryByKey.TryAdd(TextNormalizer.ToKey(category.Name), category.Code);
            categoryByName.TryAdd(TextNormalizer.ToKey(category.Name), category.Code);
        }

        var context = new WorkReportPasteContext(
            isPlan,
            isMaterials,
            form.UnitName,
            form.CodePrefix,
            categoryByKey,
            categoryByName,
            formItems.Select(x => x.Code.Trim().ToUpperInvariant()).ToHashSet(),
            formItems.Where(x => !string.IsNullOrWhiteSpace(x.EquipmentCode))
                .Select(x => x.EquipmentCode!.Trim().ToUpperInvariant())
                .ToHashSet(),
            members.Select(x => TextNormalizer.ToKey(x.FullName)).ToHashSet(),
            engineerNames.Select(TextNormalizer.ToKey).ToHashSet(),
            purposes.SelectMany(x => new[] { x.Code, x.Name ?? string.Empty })
                .Where(x => x.Length > 0)
                .Select(TextNormalizer.ToKey)
                .ToHashSet());
        var parsed = WorkReportPasteParser.Parse(request.Text, request.Mapping, context);
        if (parsed.Items.Count + parsed.Materials.Count > WorkReportImportReader.MaxRows)
        {
            throw new BusinessException($"Quá nhiều dòng (tối đa {WorkReportImportReader.MaxRows:N0}).");
        }

        var week = await weekRepository.GetByIdAsync(request.WeekId, cancellationToken)
                   ?? throw new NotFoundException("Không tìm thấy kỳ tuần.");
        var items = MatchPastedItems(parsed.Items, form, formItems, week);
        var materials = MatchPastedMaterials(parsed.Materials, form, formMaterials, formItems, out var byEquipment);
        var data = new WorkReportImportDataDto
        {
            WorkshopId = request.WorkshopId,
            WeekId = request.WeekId,
            Phase = phase,
            FileName = PasteSourceName,
            Items = items,
            Materials = materials,
        };
        // Luôn có tab tổ/kíp đang dán (kể cả chưa nhận ra dòng nào: người dùng chọn lại cột)
        var sheet = new WorkReportImportSheet(form.UnitName, form.FormId, form.UnitId, form.UnitName);
        var evaluation = await EvaluateAsync(data, [sheet], cancellationToken);

        var warnings = parsed.Warnings.ToList();
        if (byEquipment > 0)
        {
            warnings.Add($"{byEquipment} dòng vật tư ghi mã thiết bị ở cột Mã công việc: đã gắn vào dòng công việc có " +
                         "thiết bị đó (kiểm tra lại cột Mã công việc).");
        }

        if (items.Count + materials.Count == 0)
        {
            warnings.Add("Không nhận ra dòng dữ liệu nào: kiểm tra cách ghép cột (cần cột Hạng mục / Ngày / Mã công việc " +
                         "với công việc; Mã công việc / Mã VT / Tên VT với vật tư) hoặc copy lại từ file mẫu.");
        }

        return new WorkReportPastePreviewDto
        {
            Kind = kind,
            FormId = form.FormId,
            Preview = evaluation.Preview,
            Columns = parsed.Columns,
            Fields = parsed.Fields,
            NeedsColumnReview = items.Count + materials.Count == 0
                                || parsed.Columns.Any(x => x.Confidence == WorkReportPasteConfidences.Low),
            Warnings = warnings,
        };
    }

    /// <summary>
    /// Dòng dán → dòng có sẵn: theo ID (cột ẩn, đúng tổ/kíp) hoặc trùng Mã công việc (4) + ngày (7) → sửa dòng đó (phiên
    /// bản dòng lấy từ cột ẩn nếu đúng dòng, không có thì lấy bản web hiện tại). 05/12/2026: 1 mã dùng cho nhiều ngày →
    /// cùng mã khác ngày là dòng MỚI dùng chung mã (việc làm tiếp); ngày không đọc được mà mã chỉ có 1 dòng thì ghép dòng đó.
    /// Còn lại là dòng mới: ô (3) trống thì lấy đầu mục của dòng nhóm phía trên. Mỗi dòng web chỉ ghép 1 lần.
    /// </summary>
    private static List<WorkReportImportItemRow> MatchPastedItems(
        IReadOnlyList<WorkReportPasteItem> pasted, WeeklyFormDto form, IReadOnlyList<WorkItemDtoBase> formItems,
        WorkWeek week)
    {
        var byId = formItems.ToDictionary(x => x.Id);
        var byCode = formItems.ToLookup(x => x.Code.Trim().ToUpperInvariant());
        var matched = new HashSet<int>();
        var result = new List<WorkReportImportItemRow>();

        WorkItemDtoBase? ByCodeAndDate(WorkReportImportItemRow row)
        {
            if (TextNormalizer.TrimToNull(row.Code) is not { } code)
            {
                return null;
            }

            var rows = byCode[code.ToUpperInvariant()].Where(x => !matched.Contains(x.Id)).ToList();
            var dates = WorkReportImportParser.FixSwappedDayMonth(row.Dates, week) ?? row.Dates;
            if (!WorkReportImportParser.TryParseDateRange(dates, week, out var start, out _))
            {
                return rows.Count == 1 ? rows[0] : null;
            }

            return rows.FirstOrDefault(x => x.StartDate <= start && x.EndDate >= start);
        }

        foreach (var (row, inheritedCategory) in pasted)
        {
            row.FormId = form.FormId;
            row.SheetName = form.UnitName;
            var web = row.Id is { } id && byId.TryGetValue(id, out var withId)
                ? withId
                : ByCodeAndDate(row);
            if (web is not null && matched.Add(web.Id))
            {
                if (row.Id != web.Id || string.IsNullOrWhiteSpace(row.RowVersion))
                {
                    row.RowVersion = web.RowVersion;
                }

                row.Id = web.Id;
            }
            else
            {
                row.Id = null;
                row.RowVersion = null;
                if (TextNormalizer.TrimToNull(row.CategoryCode) is null)
                {
                    row.CategoryCode = inheritedCategory;
                }
            }

            result.Add(row);
        }

        return result;
    }

    /// <summary>
    /// Vật tư dán → vật tư có sẵn: theo ID (cột ẩn) hoặc trùng Mã CV + Mã VT → sửa; còn lại thêm mới.
    /// File cũ của xưởng hay ghi mã thiết bị ở cột Mã công việc: không có mã CV đó mà đúng 1 dòng công việc của tổ/kíp
    /// có thiết bị đó → đổi sang mã CV của dòng (đếm vào <paramref name="byEquipment"/> để cảnh báo).
    /// </summary>
    private static List<WorkReportImportMaterialRow> MatchPastedMaterials(
        IReadOnlyList<WorkReportImportMaterialRow> pasted,
        WeeklyFormDto form,
        IReadOnlyList<WorkMaterialDto> formMaterials,
        IReadOnlyList<WorkItemDtoBase> formItems,
        out int byEquipment)
    {
        byEquipment = 0;
        var itemCodes = formItems.Select(x => x.Code.Trim().ToUpperInvariant()).ToHashSet();
        var itemsByEquipment = formItems
            .Where(x => !string.IsNullOrWhiteSpace(x.EquipmentCode))
            .GroupBy(x => x.EquipmentCode!.Trim().ToUpperInvariant())
            .ToDictionary(g => g.Key, g => g.ToList());
        foreach (var row in pasted)
        {
            var code = TextNormalizer.TrimToNull(row.WorkItemCode)?.ToUpperInvariant();
            if (code is not null && !itemCodes.Contains(code)
                && itemsByEquipment.TryGetValue(code, out var items) && items.Count == 1)
            {
                row.WorkItemCode = items[0].Code;
                byEquipment++;
            }
        }

        static string Key(string? itemCode, string? materialCode) =>
            $"{itemCode?.Trim().ToUpperInvariant()}|{materialCode?.Trim().ToUpperInvariant()}";

        var byId = formMaterials.ToDictionary(x => x.Id);
        var byCode = formMaterials
            .Where(x => !string.IsNullOrWhiteSpace(x.MaterialCode))
            .GroupBy(x => Key(x.WorkItemCode, x.MaterialCode))
            .ToDictionary(g => g.Key, g => g.First());
        var matched = new HashSet<int>();
        foreach (var row in pasted)
        {
            row.FormId = form.FormId;
            row.SheetName = form.UnitName;
            var web = row.Id is { } id && byId.TryGetValue(id, out var withId)
                ? withId
                : TextNormalizer.TrimToNull(row.WorkItemCode) is not null && TextNormalizer.TrimToNull(row.MaterialCode) is not null
                  && byCode.TryGetValue(Key(row.WorkItemCode, row.MaterialCode), out var withCode)
                    ? withCode
                    : null;
            if (web is not null && matched.Add(web.Id))
            {
                if (row.Id != web.Id || string.IsNullOrWhiteSpace(row.RowVersion))
                {
                    row.RowVersion = web.RowVersion;
                }

                row.Id = web.Id;
            }
            else
            {
                row.Id = null;
                row.RowVersion = null;
            }
        }

        return pasted.ToList();
    }

    public async Task<WorkReportImportResultDto> CommitAsync(
        WorkReportImportDataDto data, CancellationToken cancellationToken)
    {
        await EnsureNotPersonalAsync(data.WorkshopId, cancellationToken);
        var evaluation = await EvaluateAsync(data, null, cancellationToken);
        if (evaluation.Items.Count == 0 && evaluation.Materials.Count == 0)
        {
            throw new BusinessException("Không có dòng nào để lưu (không có dòng mới / dòng sửa hợp lệ).");
        }

        var isPlan = evaluation.IsPlan;
        var result = new WorkReportImportResultDto();
        var touchedFormIds = evaluation.Items.Select(x => x.Row.FormId)
            .Concat(evaluation.Materials.Select(x => x.Row.FormId))
            .Distinct()
            .ToList();
        try
        {
            await CommitCoreAsync(evaluation, isPlan, result, cancellationToken);
        }
        finally
        {
            // Đồng bộ kế hoạch → báo cáo chạy trong transaction: commit hay rollback thì lần mở sau cũng đồng bộ lại
            WorkReportPlanSync.MarkChanged(touchedFormIds);
        }

        // Báo lại sau khi commit (các service đã báo trong transaction, trang khác có thể tải trước khi lưu xong)
        var phase = isPlan ? WorkReportPhases.Plan : WorkReportPhases.Report;
        foreach (var formId in touchedFormIds)
        {
            if (await formRepository.GetByIdAsync(formId, cancellationToken) is { } form)
            {
                await notifier.FormChangedAsync(form, phase);
            }
        }

        var saved = evaluation.Items.Count + evaluation.Materials.Count;
        result.NotSaved = data.Items.Count + data.Materials.Count - saved;
        return result;
    }

    public async Task<WorkReportImportResultDto> CommitPersonalPasteAsync(
        PersonalPasteCommitRequest request, CancellationToken cancellationToken)
    {
        var phase = NormalizePhase(request.Phase, request.WorkshopId, request.WeekId);
        var isPlan = phase == WorkReportPhases.Plan;
        if (!(await formService.GetPersonalWorkshopIdsAsync(cancellationToken)).Contains(request.WorkshopId))
        {
            throw new BusinessException("Chỉ dùng cho nhóm báo cáo theo cá nhân.");
        }

        if (request.Rows.Count == 0)
        {
            throw new BusinessException("Không có dòng nào để lưu.");
        }

        // Đơn vị của từng dòng phải thuộc nhóm + tuần đang dán; dòng sửa phải thuộc đúng đơn vị đó
        var formIds = request.Rows.Select(x => x.FormId).Distinct().ToList();
        foreach (var formId in formIds)
        {
            var form = await formRepository.GetByIdAsync(formId, cancellationToken);
            if (form is null || form.WorkshopId != request.WorkshopId || form.WorkWeekId != request.WeekId)
            {
                throw new BusinessException("Dữ liệu dán có đơn vị không thuộc nhóm / tuần đang dán, tải lại trang rồi dán lại.");
            }
        }

        var result = new WorkReportImportResultDto();
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                foreach (var row in request.Rows.OrderBy(x => x.Line))
                {
                    try
                    {
                        await SavePersonalRowAsync(row, isPlan, result, ct);
                    }
                    catch (AppException ex)
                    {
                        var detail = ex.Errors is { Count: > 0 } errors
                            ? string.Join(" ", errors.SelectMany(x => x.Value))
                            : ex.Message;
                        throw new BusinessException(
                            $"Không lưu được – hàng {row.Line}: {detail} Chưa có dòng nào được lưu; hãy kiểm tra lại rồi lưu lại.");
                    }
                }
            }, cancellationToken);
        }
        finally
        {
            WorkReportPlanSync.MarkChanged(formIds);
        }

        // Báo lại sau khi commit (các service đã báo trong transaction, trang khác có thể tải trước khi lưu xong)
        foreach (var formId in formIds)
        {
            if (await formRepository.GetByIdAsync(formId, cancellationToken) is { } form)
            {
                await notifier.FormChangedAsync(form, phase);
            }
        }

        return result;
    }

    private async Task SavePersonalRowAsync(
        PersonalPasteRowRequest row, bool isPlan, WorkReportImportResultDto result, CancellationToken cancellationToken)
    {
        if (isPlan)
        {
            var request = row.Plan ?? throw new BusinessException("Thiếu dữ liệu dòng kế hoạch.");
            if (row.ItemId is { } planId)
            {
                var item = await planItemRepository.FindByIdAsync(planId, cancellationToken);
                if (item is null || item.WeeklyFormId != row.FormId)
                {
                    throw new BusinessException("Dòng cần sửa không còn hoặc không thuộc đơn vị này, tải lại rồi dán lại.");
                }

                await planService.UpdateAsync(planId, request, cancellationToken);
                result.UpdatedItems++;
            }
            else
            {
                await planService.CreateAsync(row.FormId, request, cancellationToken);
                result.CreatedItems++;
            }

            return;
        }

        var report = row.Report ?? throw new BusinessException("Thiếu dữ liệu dòng báo cáo.");
        if (row.ItemId is { } reportId)
        {
            var item = await reportItemRepository.FindByIdAsync(reportId, cancellationToken);
            if (item is null || item.WeeklyFormId != row.FormId)
            {
                throw new BusinessException("Dòng cần sửa không còn hoặc không thuộc đơn vị này, tải lại rồi dán lại.");
            }

            await reportService.UpdateAsync(reportId, report, cancellationToken);
            result.UpdatedItems++;
        }
        else
        {
            await reportService.CreateAsync(row.FormId, report, cancellationToken);
            result.CreatedItems++;
        }
    }

    private Task CommitCoreAsync(
        Evaluation evaluation, bool isPlan, WorkReportImportResultDto result, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Dòng mới ghi mã (theo tổ/kíp, ngày) → Id dòng vừa thêm, để gắn vật tư
            var newItemIds = new Dictionary<(int FormId, string Code, DateOnly Date), int>();
            // Mã tạm (M1…) → mã chính thức cấp cho dòng mới đầu tiên ghi mã đó: các dòng sau cùng mã tạm dùng chung mã này
            var realCodes = new Dictionary<(int FormId, string Code), string>();
            foreach (var action in evaluation.Items)
            {
                try
                {
                    if (action.Id is null && action.TempCode is { } temp && !action.ReuseWebCode)
                    {
                        action.Request.Code = realCodes.GetValueOrDefault((action.Row.FormId, temp));
                    }

                    var (itemId, itemCode) = await SaveItemAsync(action, isPlan, result, ct);
                    if (action.Id is null && action.TempCode is { } code)
                    {
                        realCodes.TryAdd((action.Row.FormId, code), itemCode);
                        if (action.Date is { } date)
                        {
                            newItemIds[(action.Row.FormId, code, date)] = itemId;
                        }
                    }
                }
                catch (AppException ex)
                {
                    throw new BusinessException(RowError(action.Row, ex));
                }
            }

            foreach (var action in evaluation.Materials)
            {
                try
                {
                    action.Request.WorkItemId = action.WorkItemId
                                                ?? newItemIds[(action.Row.FormId, action.TempItemCode!, action.TempItemDate!.Value)];
                    var service = isPlan ? (IWorkMaterialService)planMaterialService : reportMaterialService;
                    if (action.Id is { } id)
                    {
                        await service.UpdateAsync(id, (UpdateWorkMaterialRequest)action.Request, ct);
                        result.UpdatedMaterials++;
                    }
                    else
                    {
                        await service.CreateAsync(action.Row.FormId, (CreateWorkMaterialRequest)action.Request, ct);
                        result.CreatedMaterials++;
                    }
                }
                catch (AppException ex)
                {
                    throw new BusinessException(RowError(action.Row, ex));
                }
            }
        }, cancellationToken);

    /// <returns>Id và mã công việc của dòng đã lưu.</returns>
    private async Task<(int Id, string Code)> SaveItemAsync(
        ItemAction action, bool isPlan, WorkReportImportResultDto result, CancellationToken cancellationToken)
    {
        if (isPlan)
        {
            var request = (UpdatePlanItemRequest)action.Request;
            if (action.Id is { } planId)
            {
                var updated = await planService.UpdateAsync(planId, request, cancellationToken);
                result.UpdatedItems++;
                return (planId, updated.Code);
            }

            result.CreatedItems++;
            var created = await planService.CreateAsync(action.Row.FormId, request, cancellationToken);
            return (created.Id, created.Code);
        }

        var reportRequest = (UpdateReportItemRequest)action.Request;
        if (action.Id is not { } id)
        {
            result.CreatedItems++;
            var created = await reportService.CreateAsync(action.Row.FormId, reportRequest, cancellationToken);
            return (created.Id, created.Code);
        }

        var saved = await reportService.UpdateAsync(id, reportRequest, cancellationToken);
        result.UpdatedItems++;
        return (id, saved.Code);
    }

    // ===== Kiểm tra =====

    private sealed class FormState
    {
        public required WeeklyFormDto Form { get; init; }
        public required IReadOnlyDictionary<int, WorkItemDtoBase> ItemsById { get; init; }

        /// <summary>Mã công việc web (chữ hoa) → các dòng (1 mã có thể dùng cho nhiều ngày, 05/12/2026).</summary>
        public required ILookup<string, WorkItemDtoBase> ItemsByCode { get; init; }

        public required IReadOnlyList<WorkerOptionDto> Members { get; init; }

        public bool CanImport => Form.CanCreate || Form.CanUpdate;
    }

    private sealed class ItemAction
    {
        public required WorkReportImportItemRow Row { get; init; }
        public int? Id { get; init; }

        /// <summary>UpdatePlanItemRequest / UpdateReportItemRequest (dòng mới dùng như request thêm).</summary>
        public required WorkItemRequestBase Request { get; init; }

        /// <summary>
        /// Mã (chữ hoa) ghi ở dòng mới: mã tạm (M1…, dòng mới cùng mã tạm dùng chung 1 mã chính thức) hoặc mã đang có trên
        /// web (<see cref="ReuseWebCode"/>: dùng chung mã đó, việc làm tiếp ngày khác). Vật tư gắn theo mã + ngày.
        /// </summary>
        public string? TempCode { get; init; }

        public bool ReuseWebCode { get; init; }

        /// <summary>Ngày (7) của dòng mới (gắn vật tư theo mã + ngày).</summary>
        public DateOnly? Date { get; init; }
    }

    private sealed class MaterialAction
    {
        public required WorkReportImportMaterialRow Row { get; init; }
        public int? Id { get; init; }
        public required WorkMaterialRequestBase Request { get; init; }
        public int? WorkItemId { get; init; }
        public string? TempItemCode { get; init; }
        public DateOnly? TempItemDate { get; init; }
    }

    private sealed record Evaluation(
        WorkReportImportPreviewDto Preview, bool IsPlan, List<ItemAction> Items, List<MaterialAction> Materials);

    private sealed record Lookup(
        bool IsPlan,
        WorkWeek Week,
        IReadOnlyDictionary<int, FormState> Forms,
        IReadOnlyDictionary<string, WorkCategoryDto> Categories,
        IReadOnlyDictionary<int, WorkMaterialDto> MaterialsById,
        IReadOnlyDictionary<string, MaterialPurposeDto> Purposes,
        int? CurrentEmployeeId,
        EngineerOptionDto? CurrentEngineer,
        ILookup<int, DateOnly> Absences,
        ContentMatcher Matcher);

    /// <summary>
    /// Nhập lại file cũ (05/12/2026): dòng mới (không ID) giống dòng đã có trên web (cùng tổ/kíp, đầu mục, hạng mục, thiết bị,
    /// ngày) thì ghép với dòng đó; giống dòng đã xóa trên web thì bỏ qua. Vật tư: cùng mã CV, mã VT (không mã: tên), ngày
    /// sử dụng. Mỗi dòng web chỉ ghép 1 lần (dòng file có ID ghép trước).
    /// </summary>
    private sealed class ContentMatcher
    {
        /// <summary>Theo form: khóa nội dung → dòng web.</summary>
        public required IReadOnlyDictionary<int, ILookup<string, WorkItemDtoBase>> Items { get; init; }

        public required IReadOnlyDictionary<int, ILookup<string, WorkItemContent>> DeletedItems { get; init; }

        public required IReadOnlyDictionary<int, ILookup<string, WorkMaterialDto>> Materials { get; init; }

        public HashSet<int> ClaimedItemIds { get; } = [];
        public HashSet<int> ClaimedMaterialIds { get; } = [];

        /// <summary>Mã ghi trong file của dòng đã ghép (vd mã tạm M1) → mã web: vật tư ghi M1 gắn đúng dòng.</summary>
        public Dictionary<(int FormId, string Code), string> CodeAliases { get; } = [];

        /// <summary>Khóa nội dung (mỗi dòng 1 ngày: so ngày bắt đầu).</summary>
        public static string ItemKey(int categoryId, string? description, string? equipment, DateOnly date) =>
            $"{categoryId}|{Normalize(description)}|{Normalize(equipment)}|{date:yyyyMMdd}";

        public static string MaterialKey(string? workItemCode, string? materialCode, string? materialName, DateOnly? usageDate) =>
            $"{Normalize(workItemCode)}|{(TextNormalizer.TrimToNull(materialCode) is { } code ? "C:" + Normalize(code) : "N:" + Normalize(materialName))}" +
            $"|{usageDate:yyyyMMdd}";

        /// <summary>Không dấu, không phân biệt hoa thường, gộp khoảng trắng.</summary>
        private static string Normalize(string? value) =>
            string.Join(' ', TextNormalizer.ToKey(value ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private async Task<Evaluation> EvaluateAsync(
        WorkReportImportDataDto data, IReadOnlyList<WorkReportImportSheet>? sheets, CancellationToken cancellationToken)
    {
        var phase = NormalizePhase(data.Phase, data.WorkshopId, data.WeekId);
        var isPlan = phase == WorkReportPhases.Plan;
        var items = data.Items ?? [];
        var materialRows = data.Materials ?? [];
        if (items.Count + materialRows.Count > WorkReportImportReader.MaxRows)
        {
            throw new BusinessException($"Quá nhiều dòng (tối đa {WorkReportImportReader.MaxRows:N0}).");
        }

        var week = await weekRepository.GetByIdAsync(data.WeekId, cancellationToken)
                   ?? throw new NotFoundException("Không tìm thấy kỳ tuần.");
        var gridRequest = new WorkReportGridRequest { WorkshopId = data.WorkshopId, WeekId = data.WeekId };
        var materialFilter = new WorkshopMaterialFilterRequest { WorkshopId = data.WorkshopId, WeekId = data.WeekId };

        string workshopName;
        WorkWeekDto weekDto;
        IReadOnlyList<WorkCategoryDto> categories;
        List<(WeeklyFormDto Form, IReadOnlyList<WorkItemDtoBase> Items)> gridForms;
        IReadOnlyList<WorkMaterialDto> materials;
        if (isPlan)
        {
            var grid = await planService.GetGridAsync(gridRequest, cancellationToken);
            (workshopName, weekDto, categories) = (grid.WorkshopName, grid.Week, grid.Categories);
            gridForms = grid.Forms.Select(x => ((WeeklyFormDto)x, (IReadOnlyList<WorkItemDtoBase>)x.Items)).ToList();
            materials = await planMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken);
        }
        else
        {
            var grid = await reportService.GetGridAsync(gridRequest, cancellationToken);
            (workshopName, weekDto, categories) = (grid.WorkshopName, grid.Week, grid.Categories);
            gridForms = grid.Forms.Select(x => ((WeeklyFormDto)x, (IReadOnlyList<WorkItemDtoBase>)x.Items)).ToList();
            materials = await reportMaterialService.GetWorkshopMaterialsAsync(materialFilter, cancellationToken);
        }

        var usedFormIds = items.Select(x => x.FormId)
            .Concat(materialRows.Select(x => x.FormId))
            .Concat(sheets?.Select(x => x.FormId) ?? [])
            .ToHashSet();
        var forms = new Dictionary<int, FormState>();
        foreach (var (form, formItems) in gridForms.Where(x => usedFormIds.Contains(x.Form.FormId)))
        {
            forms[form.FormId] = new FormState
            {
                Form = form,
                ItemsById = formItems.ToDictionary(x => x.Id),
                ItemsByCode = formItems.ToLookup(x => x.Code.Trim().ToUpperInvariant()),
                Members = await workerOptionService.GetUnitMembersAsync(form.UnitId, cancellationToken),
            };
        }

        var currentEmployeeId = await employeeService.GetCurrentEmployeeIdAsync(cancellationToken);
        var currentEngineer = currentEmployeeId is { } meId
            ? (await employeeService.GetBriefsAsync([meId], cancellationToken))
                .Select(x => new EngineerOptionDto { EmployeeId = x.Id, FullName = x.FullName })
                .FirstOrDefault()
            : null;
        // Báo cáo: ngày vắng (tab Nhân sự tổ) của nhân viên tổ/kíp + người đang có trên dòng → người vắng ngày làm = lỗi
        var absenceEmployeeIds = forms.Values
            .SelectMany(x => x.Members.Select(m => m.EmployeeId)
                .Concat(x.ItemsById.Values.SelectMany(i => i.Workers)
                    .Where(w => w.EmployeeId is not null).Select(w => w.EmployeeId!.Value)))
            .Distinct().ToList();
        var absences = isPlan || absenceEmployeeIds.Count == 0
            ? Array.Empty<WorkReportAbsence>().ToLookup(x => x.EmployeeId, x => x.AbsenceDate)
            : (await absenceRepository.GetByEmployeesAsync(absenceEmployeeIds, week.StartDate, week.EndDate, cancellationToken))
                .ToLookup(x => x.EmployeeId, x => x.AbsenceDate);
        foreach (var member in forms.Values.SelectMany(x => x.Members))
        {
            member.AbsentDates = absences[member.EmployeeId].Distinct().OrderBy(d => d).ToList();
        }

        var lookup = new Lookup(
            isPlan,
            week,
            forms,
            categories
                .GroupBy(x => TextNormalizer.ToKey(x.Code))
                .ToDictionary(g => g.Key, g => g.First()),
            materials.ToDictionary(x => x.Id),
            (await purposeService.GetListAsync(false, cancellationToken))
                .GroupBy(x => TextNormalizer.ToKey(x.Code))
                .ToDictionary(g => g.Key, g => g.First()),
            currentEmployeeId,
            currentEngineer,
            absences,
            await BuildMatcherAsync(forms, materials, isPlan, cancellationToken));

        // Dòng có ID (kể cả dòng đã tự ghép ở lần kiểm tra trước) giữ dòng web của mình trước
        foreach (var row in items.Where(x => x.Id is not null && !x.Skip))
        {
            lookup.Matcher.ClaimedItemIds.Add(row.Id!.Value);
        }

        foreach (var row in materialRows.Where(x => x.Id is not null && !x.Skip))
        {
            lookup.Matcher.ClaimedMaterialIds.Add(row.Id!.Value);
        }

        var itemActions = new List<ItemAction>();
        foreach (var row in items)
        {
            if (EvaluateItem(row, lookup) is { } action)
            {
                itemActions.Add(action);
            }
        }

        CheckTempCodes(items, lookup);
        itemActions.RemoveAll(x => x.Row.Status == WorkReportImportStatuses.Error);

        // Dòng mới hợp lệ có ghi mã (mã tạm / mã web dùng lại), theo tổ/kíp + mã: ngày + KTV ghi ở dòng (để vật tư gắn vào)
        var newRowsByCode = itemActions
            .Where(x => x.Id is null && x.TempCode is not null && x.Date is not null)
            .GroupBy(x => (x.Row.FormId, Code: x.TempCode!))
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => new NewCodeRow(x.Date!.Value, TextNormalizer.TrimToNull(x.Row.Engineers))).ToList());
        var allNewCodes = items
            .Where(x => x.Id is null && TextNormalizer.TrimToNull(x.Code) is not null)
            .Select(x => (x.FormId, x.Code!.Trim().ToUpperInvariant()))
            .ToHashSet();

        var materialActions = new List<MaterialAction>();
        foreach (var row in materialRows)
        {
            if (EvaluateMaterial(row, lookup, newRowsByCode, allNewCodes) is { } action)
            {
                materialActions.Add(action);
            }
        }

        var formDtos = forms.Values
            .OrderBy(x => x.Form.OrderNo)
            .Select(x => new WorkReportImportFormDto
            {
                FormId = x.Form.FormId,
                UnitId = x.Form.UnitId,
                UnitName = x.Form.UnitName,
                SheetName = sheets?.FirstOrDefault(s => s.FormId == x.Form.FormId)?.SheetName
                            ?? items.FirstOrDefault(i => i.FormId == x.Form.FormId)?.SheetName
                            ?? x.Form.UnitName,
                OrderLabel = x.Form.OrderLabel,
                CanImport = x.CanImport,
                Message = x.CanImport ? null : FormClosedMessage(x.Form),
                Engineers = EngineerOptions(x, lookup.CurrentEngineer, null),
                Members = x.Members,
            })
            .ToList();
        // Tổ/kíp trong file nhưng không còn xem được trong xưởng / tuần này
        foreach (var sheet in sheets ?? [])
        {
            if (!forms.ContainsKey(sheet.FormId))
            {
                formDtos.Add(new WorkReportImportFormDto
                {
                    FormId = sheet.FormId,
                    UnitId = sheet.UnitId,
                    UnitName = sheet.UnitName,
                    SheetName = sheet.SheetName,
                    Message = "Không xem được tổ/kíp này.",
                });
            }
        }

        var preview = new WorkReportImportPreviewDto
        {
            WorkshopId = data.WorkshopId,
            WeekId = data.WeekId,
            Phase = phase,
            FileName = data.FileName,
            SourceWeekLabel = data.SourceWeekLabel,
            WorkshopName = workshopName,
            WeekLabel = $"Tuần {weekDto.IsoWeek:D2} · Tháng {weekDto.LabelMonth:D2}/{weekDto.LabelYear} " +
                        $"({weekDto.StartDate:dd/MM} – {weekDto.EndDate:dd/MM/yyyy})",
            WeekText = $"Tuần {weekDto.IsoWeek:D2} tháng {weekDto.LabelMonth:D2} năm {weekDto.LabelYear}",
            Categories = categories,
            Forms = formDtos,
            Items = items,
            Materials = materialRows,
            ItemCounts = Count(items),
            MaterialCounts = Count(materialRows),
            CanCommit = itemActions.Count + materialActions.Count > 0,
        };
        return new Evaluation(preview, isPlan, itemActions, materialActions);
    }

    private async Task<ContentMatcher> BuildMatcherAsync(
        IReadOnlyDictionary<int, FormState> forms, IReadOnlyList<WorkMaterialDto> materials, bool isPlan,
        CancellationToken cancellationToken)
    {
        var formIds = forms.Keys.ToList();
        var deleted = isPlan
            ? await planItemRepository.GetDeletedByFormIdsAsync(formIds, cancellationToken)
            : await reportItemRepository.GetDeletedByFormIdsAsync(formIds, cancellationToken);
        return new ContentMatcher
        {
            Items = forms.ToDictionary(
                x => x.Key,
                x => x.Value.ItemsById.Values.ToLookup(item => ContentMatcher.ItemKey(
                    item.WorkCategoryId, item.Description, item.EquipmentCode ?? item.EquipmentName, item.StartDate))),
            DeletedItems = deleted
                .GroupBy(x => x.WeeklyFormId)
                .ToDictionary(
                    g => g.Key,
                    g => g.ToLookup(item => ContentMatcher.ItemKey(
                        item.WorkCategoryId, item.Description, item.EquipmentCode ?? item.EquipmentName, item.StartDate))),
            Materials = materials
                .Where(x => forms.ContainsKey(x.WeeklyFormId))
                .GroupBy(x => x.WeeklyFormId)
                .ToDictionary(
                    g => g.Key,
                    g => g.ToLookup(x => ContentMatcher.MaterialKey(x.WorkItemCode, x.MaterialCode, x.MaterialName, x.UsageDate))),
        };
    }

    /// <summary>
    /// Dòng mới (không ID) giống đúng 1 dòng web chưa ghép → ghép với dòng đó (gán Id, AutoMatched; RowVersion rỗng nên khác
    /// web là Xung đột, mặc định giữ web). Giống nhiều dòng / dòng đã ghép với dòng khác / dòng đã xóa → bỏ qua (IsDuplicate,
    /// người dùng tích Vẫn thêm). Trả về kết quả khi đã bỏ qua; null = đánh giá tiếp (dòng mới hoặc dòng đã ghép).
    /// </summary>
    private static ItemAction? MatchItemByContent(WorkReportImportItemRow row, Lookup lookup, out bool handled)
    {
        handled = false;
        if (row.Id is not null || row.ForceAdd
            || TextNormalizer.TrimToNull(row.CategoryCode) is not { } categoryCode
            || !lookup.Categories.TryGetValue(TextNormalizer.ToKey(categoryCode), out var category)
            || !WorkReportImportParser.TryParseDateRange(row.Dates, lookup.Week, out var start, out _))
        {
            return null;
        }

        var matcher = lookup.Matcher;
        var key = ContentMatcher.ItemKey(category.Id, row.Description, row.Equipment, start);
        var live = matcher.Items.TryGetValue(row.FormId, out var index) ? index[key].ToList() : [];
        var free = live.Where(x => !matcher.ClaimedItemIds.Contains(x.Id)).ToList();
        if (free.Count == 1)
        {
            var web = free[0];
            matcher.ClaimedItemIds.Add(web.Id);
            if (TextNormalizer.TrimToNull(row.Code) is { } fileCode
                && !string.Equals(fileCode, web.Code, StringComparison.OrdinalIgnoreCase))
            {
                matcher.CodeAliases[(row.FormId, fileCode.ToUpperInvariant())] = web.Code;
            }

            row.Id = web.Id;
            row.RowVersion = string.Empty;
            row.AutoMatched = true;
            row.Code = web.Code;
            return null;
        }

        if (live.Count > 0 && free.Count == 0)
        {
            // Copy trùng trong file: dòng web đã được dòng khác trong file ghép → coi như đã có, bỏ qua (không cho thêm)
            handled = true;
            row.AutoMatched = true;
            row.Status = WorkReportImportStatuses.Unchanged;
            row.Message = $"Đã có trên web ({live[0].Code}), dòng copy trùng trong file.";
            return null;
        }

        string? reason = null;
        if (live.Count > 0)
        {
            reason = $"Trùng {live.Count} dòng trên web ({string.Join(", ", live.Select(x => x.Code))}).";
        }
        else if (matcher.DeletedItems.TryGetValue(row.FormId, out var deleted) && deleted[key].FirstOrDefault() is { } removed)
        {
            reason = $"Dòng {removed.Code} đã bị xóa trên web.";
        }

        if (reason is null)
        {
            return null;
        }

        handled = true;
        row.IsDuplicate = true;
        return Skip(row, $"{reason} Tích Vẫn thêm nếu là việc mới.");
    }

    // ----- Dòng công việc -----

    /// <summary>
    /// Cột (3)–(11) của dòng báo cáo lấy từ kế hoạch: theo kế hoạch, bỏ qua khi nhập. (9) đổi người được (đúng số người
    /// kế hoạch); "Cả tổ" thì (9) cũng theo kế hoạch.
    /// </summary>
    /// <summary>
    /// Dòng báo cáo lấy từ kế hoạch: sửa (3)–(10) được như việc phát sinh (07/12/2026); mã và (11) giờ KH theo kế hoạch.
    /// </summary>
    private static readonly string[] PlanRowLockedFields = ["code", "plannedMinutes"];

    /// <summary>Cột (3)–(10) của dòng từ kế hoạch: đổi ô nào thì dòng thành "đã sửa so với kế hoạch".</summary>
    private static readonly string[] PlanContentFields =
        ["categoryCode", "equipment", "description", "dates", "workerCount", "engineers"];

    private static ItemAction? EvaluateItem(WorkReportImportItemRow row, Lookup lookup)
    {
        ResetResult(row);
        if (!lookup.Forms.TryGetValue(row.FormId, out var state))
        {
            return Skip(row, "Không xem được tổ/kíp này.");
        }

        if (row.Skip)
        {
            return Skip(row, "Bạn chọn bỏ qua.");
        }

        // "thiên" → "Huỳnh Đình Thiên": đổi tên viết tắt / chữ thường về họ tên đầy đủ trước khi so với web
        row.Workers = CanonicalWorkersText(row.Workers, state);
        row.Dates = FixSwappedDates(row, row.Dates, lookup.Week);

        // Nhập lại file cũ: dòng mới giống dòng đã có / đã xóa trên web
        var duplicate = MatchItemByContent(row, lookup, out var isDuplicate);
        if (isDuplicate)
        {
            return duplicate;
        }

        return row.Id is { } id
            ? EvaluateExistingItem(row, id, state, lookup)
            : EvaluateNewItem(row, state, lookup);
    }

    private static ItemAction? EvaluateNewItem(WorkReportImportItemRow row, FormState state, Lookup lookup)
    {
        if (!state.Form.CanCreate)
        {
            return Skip(row, state.CanImport ? "Không có quyền thêm dòng." : FormClosedMessage(state.Form));
        }

        var errors = new Dictionary<string, string[]>();
        var category = ResolveCategory(row.CategoryCode, lookup, errors, requireActive: true);
        var (workers, wholeUnit, groupIds, workerCount) = ResolveWorkers(row.Workers, state, row, errors);
        var request = BuildItemRequest(lookup.IsPlan);
        if (lookup.IsPlan)
        {
            request.WorkerCount = ResolveManualWorkerCount(
                row, row.WorkerCount, workers.Count > 0 || wholeUnit, workerCount, errors);
            workerCount = request.WorkerCount ?? workerCount;
        }

        request.WorkCategoryId = category?.Id ?? 0;
        request.EquipmentCode = TextNormalizer.TrimToNull(row.Equipment);
        request.Description = row.Description?.Trim() ?? string.Empty;
        ApplyDates(request, row.Dates, lookup.Week, errors);
        request.Workers = workers;
        request.IsWholeUnit = wholeUnit;
        request.WholeGroupOrgUnitIds = groupIds;
        request.EngineerIds = ResolveEngineers(row.Engineers, state, lookup, null, errors);
        request.Note = TextNormalizer.TrimToNull(row.Note);
        ApplyMinutesAndResult(request, row, workerCount, errors, includePlanned: true);

        Validate(request, lookup, state, isUnplannedOrPlan: true, errors);
        CheckAbsentWorkers(request, lookup, errors);

        // (4) mã đang có trên web = dùng chung mã đó (việc làm tiếp ngày khác): cùng đầu mục, không trùng ngày
        var code = TextNormalizer.TrimToNull(row.Code)?.ToUpperInvariant();
        var reuseWeb = code is not null && state.ItemsByCode.Contains(code);
        if (reuseWeb && !errors.ContainsKey("code"))
        {
            var webRows = state.ItemsByCode[code!].ToList();
            if (category is not null && webRows.Any(x => x.WorkCategoryId != category.Id))
            {
                errors["code"] = [$"Mã {code} thuộc đầu mục {webRows[0].CategoryCode}, phải cùng đầu mục."];
            }
            else if (request.StartDate is { } start
                     && webRows.FirstOrDefault(x => x.StartDate <= (request.EndDate ?? start) && x.EndDate >= start) is { } clash)
            {
                errors["code"] = [$"Mã {code} đã có dòng ngày {clash.StartDate:dd/MM}."];
            }
            else
            {
                request.Code = code;
            }
        }

        if (errors.Count > 0)
        {
            return Fail(row, errors);
        }

        row.Status = WorkReportImportStatuses.New;
        if (reuseWeb)
        {
            row.Warnings.Add($"Dùng chung mã {code} (làm tiếp ngày khác).");
        }

        return new ItemAction
        {
            Row = row,
            Request = request,
            TempCode = code,
            ReuseWebCode = reuseWeb,
            Date = request.StartDate,
        };
    }

    private static ItemAction? EvaluateExistingItem(WorkReportImportItemRow row, int id, FormState state, Lookup lookup)
    {
        if (!state.ItemsById.TryGetValue(id, out var web))
        {
            return Skip(row, "Dòng đã bị xóa trên web.");
        }

        var report = web as WorkReportItemDto;
        var isPlanRow = report is { IsUnplanned: false };
        row.WebValues = WebValues(web, state.Form);
        row.LockedFields = isPlanRow ? [.. PlanRowLockedFields] : ["code"];

        // Ô khác web (ô trống = giữ web; ô chỉ xem bị bỏ qua)
        var ignoredLocked = false;
        foreach (var (field, value) in FileValues(row))
        {
            if (TextNormalizer.TrimToNull(value) is null)
            {
                continue;
            }

            var isDifferent = !SameValue(field, value, row.WebValues.GetValueOrDefault(field), lookup.Week);
            if (!isDifferent)
            {
                continue;
            }

            if (row.LockedFields.Contains(field))
            {
                ignoredLocked = true;
                continue;
            }

            row.ChangedFields.Add(field);
        }

        if (ignoredLocked)
        {
            row.Warnings.Add(isPlanRow
                ? "Dòng theo kế hoạch: mã (4) và giờ KH (11) theo kế hoạch, ô khác ở 2 cột này bỏ qua."
                : "Không đổi được mã công việc.");
        }

        if (row.ChangedFields.Count == 0)
        {
            if (row.AutoMatched)
            {
                // Không phải cảnh báo: dòng đã có, tự bỏ qua (không lưu)
                row.Message = $"Đã có trên web ({web.Code}).";
            }

            row.Status = WorkReportImportStatuses.Unchanged;
            return null;
        }

        if (!state.Form.CanUpdate)
        {
            return Skip(row, state.CanImport ? "Không có quyền sửa dòng." : FormClosedMessage(state.Form));
        }

        if (!WorkItemSupport.IsRowUnrestricted(state.Form.Role) && web.Engineers.Count > 0
            && (lookup.CurrentEmployeeId is not { } me || web.Engineers.All(x => x.EmployeeId != me)))
        {
            return Skip(row,
                $"Dòng của {string.Join(", ", web.Engineers.Select(x => x.FullName))}, bạn không sửa được.");
        }

        if (!string.Equals(row.RowVersion, web.RowVersion, StringComparison.Ordinal) && !row.Overwrite)
        {
            row.Status = WorkReportImportStatuses.Conflict;
            row.Message = row.AutoMatched
                ? $"Đã có trên web ({web.Code}), file khác ô nền xanh. Tích Ghi đè để lưu bản file."
                : $"{web.UpdatedByName ?? web.UpdatedBy ?? "Người khác"} vừa sửa trên web" +
                  (web.UpdatedAt is { } at ? $" lúc {at.ToLocalTime():HH:mm dd/MM}" : string.Empty) +
                  ". Tích Ghi đè để lưu bản file.";
            return null;
        }

        // Giá trị lưu = web, đè các ô khác web
        var errors = new Dictionary<string, string[]>();
        var request = BuildItemRequest(lookup.IsPlan);
        string Value(string field) =>
            row.ChangedFields.Contains(field) ? GetFileValue(row, field)! : row.WebValues.GetValueOrDefault(field) ?? string.Empty;

        request.WorkCategoryId = web.WorkCategoryId;
        if (row.ChangedFields.Contains("categoryCode"))
        {
            request.WorkCategoryId = ResolveCategory(row.CategoryCode, lookup, errors, requireActive: true)?.Id ?? 0;
        }

        request.EquipmentCode = web.EquipmentCode;
        request.EquipmentName = web.EquipmentName;
        if (row.ChangedFields.Contains("equipment"))
        {
            request.EquipmentCode = TextNormalizer.TrimToNull(row.Equipment);
            request.EquipmentName = null;
        }

        request.Description = Value("description").Trim();
        if (row.ChangedFields.Contains("dates"))
        {
            ApplyDates(request, row.Dates, lookup.Week, errors);
        }
        else
        {
            request.StartDate = web.StartDate;
            request.EndDate = web.EndDate;
        }

        var workerCount = web.WorkerCount;
        if (row.ChangedFields.Contains("workers"))
        {
            (request.Workers, request.IsWholeUnit, request.WholeGroupOrgUnitIds, workerCount) =
                ResolveWorkers(row.Workers, state, row, errors);
        }
        else
        {
            request.IsWholeUnit = web.IsWholeUnit;
            request.WholeGroupOrgUnitIds = web.WholeGroups.Select(x => x.OrgUnitId).ToList();
            request.Workers = web.Workers
                .Select(x => new WorkItemWorkerRequest { EmployeeId = x.EmployeeId, DisplayName = x.DisplayName })
                .ToList();
        }

        if (lookup.IsPlan)
        {
            // (8) Số người nhập tay khi (9) trống: theo file nếu đổi, không thì như web
            request.WorkerCount = ResolveManualWorkerCount(
                row, Value("workerCount"), request.Workers.Count > 0 || request.IsWholeUnit, workerCount, errors);
            workerCount = request.WorkerCount ?? workerCount;
        }

        // KTV phụ trách: theo file nếu đổi; không đổi thì như web (dòng cũ chưa lưu KTV: KTV của tổ/kíp, như khi sửa trên lưới)
        request.EngineerIds = row.ChangedFields.Contains("engineers")
            ? ResolveEngineers(row.Engineers, state, lookup, web.Engineers, errors)
            : (web.Engineers.Count > 0 ? web.Engineers : state.Form.Engineers)
                .Select(x => x.EmployeeId)
                .ToList();
        request.Note = TextNormalizer.TrimToNull(Value("note"));

        var source = new WorkReportImportItemRow
        {
            PlannedMinutes = Value("plannedMinutes"),
            ActualMinutes = Value("actualMinutes"),
            ResultPercent = Value("resultPercent"),
            WorkPermit = Value("workPermit"),
            FiveS = Value("fiveS"),
            Explanation = Value("explanation"),
        };
        ApplyMinutesAndResult(request, source, workerCount, errors, includePlanned: !isPlanRow);
        if (request is UpdateReportItemRequest reportRequest && isPlanRow)
        {
            reportRequest.PlannedMinutes = report!.PlannedMinutes;
        }

        // Dòng từ kế hoạch đổi (3)–(10) (hoặc đã sửa trước đó): kiểm tra như việc phát sinh (trừ giờ KH)
        var planContentEdited = isPlanRow
                                && (report!.IsPlanEdited
                                    || row.ChangedFields.Intersect(PlanContentFields).Any()
                                    || request.IsWholeUnit != web.IsWholeUnit
                                    || (!request.IsWholeUnit && report.RequiredWorkerCount is { } required
                                                             && request.Workers.Count != required));
        Validate(request, lookup, state, isUnplannedOrPlan: !isPlanRow, errors, report, planContentEdited);
        CheckAbsentWorkers(request, lookup, errors);
        if (errors.Count > 0)
        {
            return Fail(row, errors);
        }

        SetRowVersion(request, web.RowVersion);
        row.Status = WorkReportImportStatuses.Update;
        return new ItemAction
        {
            Row = row,
            Id = web.Id,
            Request = request,
        };
    }

    /// <summary>
    /// Dòng mới cùng 1 mã trong file (05/12/2026: 1 mã dùng cho nhiều ngày): mã tạm (M1…) hoặc mã web dùng lại.
    /// Các dòng cùng mã phải cùng đầu mục (3) và khác ngày (7) (mỗi mã mỗi ngày 1 dòng). Trùng với dòng web cùng ngày đã
    /// báo ở từng dòng (EvaluateNewItem).
    /// </summary>
    private static void CheckTempCodes(IReadOnlyList<WorkReportImportItemRow> items, Lookup lookup)
    {
        foreach (var group in items
                     .Where(x => x.Id is null && !x.Skip && TextNormalizer.TrimToNull(x.Code) is not null
                                 && x.Status != WorkReportImportStatuses.Skipped
                                 && x.Status != WorkReportImportStatuses.Unchanged)
                     .GroupBy(x => (x.FormId, Code: x.Code!.Trim().ToUpperInvariant())))
        {
            var rows = group.ToList();
            if (rows.Count == 1)
            {
                continue;
            }

            void Error(WorkReportImportItemRow row, string message)
            {
                row.Errors["code"] = [message];
                row.Status = WorkReportImportStatuses.Error;
            }

            if (rows.Select(x => TextNormalizer.ToKey(x.CategoryCode ?? string.Empty)).Distinct().Count() > 1)
            {
                foreach (var row in rows)
                {
                    Error(row, $"Các dòng mã {group.Key.Code} phải cùng đầu mục.");
                }

                continue;
            }

            foreach (var sameDay in rows
                         .Select(x => (Row: x, Ok: WorkReportImportParser.TryParseDateRange(x.Dates, lookup.Week, out var start, out _),
                             Date: start))
                         .Where(x => x.Ok)
                         .GroupBy(x => x.Date)
                         .Where(g => g.Count() > 1))
            {
                foreach (var (row, _, date) in sameDay)
                {
                    Error(row, $"Mã {group.Key.Code} trùng ngày {date:dd/MM}.");
                }
            }
        }
    }

    /// <summary>1 dòng mới trong file có ghi mã: ngày + KTV ghi ở dòng (để gắn / kiểm tra vật tư).</summary>
    private sealed record NewCodeRow(DateOnly Date, string? Engineers);

    // ----- Vật tư -----

    private static MaterialAction? EvaluateMaterial(
        WorkReportImportMaterialRow row,
        Lookup lookup,
        IReadOnlyDictionary<(int FormId, string Code), List<NewCodeRow>> newRowsByCode,
        IReadOnlySet<(int, string)> allNewCodes)
    {
        ResetResult(row);
        if (!lookup.Forms.TryGetValue(row.FormId, out var state))
        {
            return SkipMaterial(row, "Không xem được tổ/kíp này.");
        }

        if (row.Skip)
        {
            return SkipMaterial(row, "Bạn chọn bỏ qua.");
        }

        row.UsageDate = FixSwappedDates(row, row.UsageDate, lookup.Week);

        // Nhập lại file cũ: mã tạm của dòng công việc đã ghép với dòng web → mã web; vật tư giống vật tư đã có → ghép
        var matcher = lookup.Matcher;
        if (row.Id is null && TextNormalizer.TrimToNull(row.WorkItemCode) is { } fileItemCode
            && matcher.CodeAliases.TryGetValue((row.FormId, fileItemCode.ToUpperInvariant()), out var webItemCode))
        {
            row.WorkItemCode = webItemCode;
        }

        if (row.Id is null && !row.ForceAdd && matcher.Materials.TryGetValue(row.FormId, out var materialIndex))
        {
            DateOnly? fileUsageDay = WorkReportImportParser.TryParseDate(row.UsageDate, lookup.Week, out var day) ? day : null;
            var same = materialIndex[ContentMatcher.MaterialKey(row.WorkItemCode, row.MaterialCode, row.MaterialName, fileUsageDay)]
                .ToList();
            var free = same.Where(x => !matcher.ClaimedMaterialIds.Contains(x.Id)).ToList();
            if (free.Count == 1)
            {
                matcher.ClaimedMaterialIds.Add(free[0].Id);
                row.Id = free[0].Id;
                row.RowVersion = string.Empty;
                row.AutoMatched = true;
            }
            else if (same.Count > 0 && free.Count == 0)
            {
                // Copy trùng trong file: vật tư web đã được dòng khác trong file ghép → coi như đã có, bỏ qua
                row.AutoMatched = true;
                row.Status = WorkReportImportStatuses.Unchanged;
                row.Message = $"Đã có trên web ({same[0].WorkItemCode}), dòng copy trùng trong file.";
                return null;
            }
            else if (same.Count > 0)
            {
                row.IsDuplicate = true;
                return SkipMaterial(row, $"Trùng vật tư trên web ({same[0].WorkItemCode}). Tích Vẫn thêm nếu là vật tư mới.");
            }
        }

        WorkMaterialDto? web = null;
        if (row.Id is { } id)
        {
            if (!lookup.MaterialsById.TryGetValue(id, out web) || web.WeeklyFormId != row.FormId)
            {
                return SkipMaterial(row, "Vật tư đã bị xóa trên web.");
            }

            row.WebValues = new Dictionary<string, string?>
            {
                ["workItemCode"] = web.WorkItemCode,
                ["materialCode"] = web.MaterialCode,
                ["materialName"] = web.MaterialName,
                ["uom"] = web.Uom,
                ["plannedQuantity"] = WorkReportImportParser.FormatNumber(web.PlannedQuantity),
                ["actualQuantity"] = WorkReportImportParser.FormatNumber(web.ActualQuantity),
                ["note"] = web.Note,
                ["usageDate"] = web.UsageDate?.ToString("dd/MM/yyyy"),
                ["purposeCode"] = web.MaterialPurposeLabel,
            };
            row.LockedFields = lookup.IsPlan
                ? ["actualQuantity"]
                : web.IsUnplanned
                    ? ["plannedQuantity"]
                    : ["workItemCode", "materialCode", "materialName", "uom", "plannedQuantity", "usageDate", "purposeCode"];

            foreach (var (field, value) in MaterialFileValues(row))
            {
                if (TextNormalizer.TrimToNull(value) is null
                    || SameValue(field, value, row.WebValues.GetValueOrDefault(field), lookup.Week))
                {
                    continue;
                }

                if (row.LockedFields.Contains(field))
                {
                    continue;
                }

                row.ChangedFields.Add(field);
            }

            if (row.ChangedFields.Count == 0 && row.AutoMatched)
            {
                row.Message = $"Đã có trên web ({web.WorkItemCode}).";
            }

            if (row.ChangedFields.Count == 0)
            {
                // Không đổi gì nhưng KTV ghi sai vẫn báo để người dùng sửa
                var webCode = web.WorkItemCode.Trim().ToUpperInvariant();
                var webItemEngineers = state.ItemsById.TryGetValue(web.WorkItemId, out var webItem)
                    ? ItemEngineerNames(webItem, state)
                    : null;
                if (MaterialEngineerError(row, webCode, webItemEngineers) is { } unchangedError)
                {
                    row.Errors = new Dictionary<string, string[]> { ["engineers"] = [unchangedError] };
                    row.Status = WorkReportImportStatuses.Error;
                    return null;
                }

                row.Status = WorkReportImportStatuses.Unchanged;
                return null;
            }

            if (!state.Form.CanUpdate)
            {
                return SkipMaterial(row,
                    state.CanImport ? "Không có quyền sửa vật tư." : FormClosedMessage(state.Form));
            }

            if (!string.Equals(row.RowVersion, web.RowVersion, StringComparison.Ordinal) && !row.Overwrite)
            {
                row.Status = WorkReportImportStatuses.Conflict;
                row.Message = row.AutoMatched
                    ? "Đã có trên web, file khác ô nền xanh. Tích Ghi đè để lưu bản file."
                    : $"{web.UpdatedByName ?? web.UpdatedBy ?? "Người khác"} vừa sửa trên web. Tích Ghi đè để lưu bản file.";
                return null;
            }
        }
        else if (!state.Form.CanCreate)
        {
            return SkipMaterial(row,
                state.CanImport ? "Không có quyền thêm vật tư." : FormClosedMessage(state.Form));
        }

        string? Value(string field) => web is null || row.ChangedFields.Contains(field)
            ? TextNormalizer.TrimToNull(GetMaterialValue(row, field))
            : row.WebValues.GetValueOrDefault(field);

        var errors = new Dictionary<string, string[]>();
        WorkMaterialRequestBase request = web is null ? new CreateWorkMaterialRequest() : new UpdateWorkMaterialRequest();

        // Mã công việc → dòng web cùng tổ/kíp hoặc dòng mới trong file. 1 mã có thể có nhiều dòng (mỗi ngày 1 dòng,
        // 05/12/2026): chọn dòng theo Ngày sử dụng
        int? workItemId = null;
        string? tempCode = null;
        DateOnly? tempDate = null;
        string? itemEngineers = null;
        var code = Value("workItemCode")?.Trim().ToUpperInvariant();
        DateOnly? usageDay = WorkReportImportParser.TryParseDate(Value("usageDate"), lookup.Week, out var parsedUsage)
            ? parsedUsage
            : null;
        if (code is null)
        {
            errors["workItemCode"] = ["Nhập mã công việc."];
        }
        else if (web is not null && !row.ChangedFields.Contains("workItemCode")
                 && state.ItemsById.TryGetValue(web.WorkItemId, out var currentItem))
        {
            // Vật tư có sẵn, không đổi mã: giữ dòng đang gắn
            workItemId = currentItem.Id;
            itemEngineers = ItemEngineerNames(currentItem, state);
        }
        else
        {
            var webRows = state.ItemsByCode[code].ToList();
            var newRows = newRowsByCode.GetValueOrDefault((row.FormId, code)) ?? [];
            var total = webRows.Count + newRows.Count;
            if (total == 0)
            {
                errors["workItemCode"] = [allNewCodes.Contains((row.FormId, code))
                    ? $"Dòng {code} trong file bị lỗi / bỏ qua."
                    : $"Không có mã {code} trong tổ/kíp."];
            }
            else
            {
                var matchedWeb = total == 1 ? webRows : webRows.Where(x => usageDay is { } d && x.StartDate <= d && x.EndDate >= d).ToList();
                var matchedNew = total == 1 ? newRows : newRows.Where(x => usageDay == x.Date).ToList();
                if (matchedWeb.Count + matchedNew.Count == 1)
                {
                    if (matchedWeb.Count == 1)
                    {
                        workItemId = matchedWeb[0].Id;
                        itemEngineers = ItemEngineerNames(matchedWeb[0], state);
                    }
                    else
                    {
                        tempCode = code;
                        tempDate = matchedNew[0].Date;
                        itemEngineers = matchedNew[0].Engineers ?? lookup.CurrentEngineer?.FullName ?? state.Form.EngineerNames;
                    }
                }
                else
                {
                    var days = string.Join(", ", webRows.Select(x => x.StartDate).Concat(newRows.Select(x => x.Date))
                        .Distinct().OrderBy(x => x).Select(x => x.ToString("dd/MM")));
                    errors["usageDate"] = [usageDay is null
                        ? $"Mã {code} có nhiều ngày ({days}), ghi Ngày sử dụng."
                        : $"Mã {code} không có ngày {usageDay:dd/MM} (có: {days})."];
                }
            }
        }

        request.WorkItemId = workItemId ?? 1;
        request.MaterialCode = Value("materialCode");
        request.MaterialName = Value("materialName") ?? string.Empty;
        request.Uom = Value("uom");
        request.Note = Value("note");
        request.PlannedQuantity = ParseQuantity(Value("plannedQuantity"), "plannedQuantity", errors);
        request.ActualQuantity = ParseQuantity(Value("actualQuantity"), "actualQuantity", errors);

        if (Value("usageDate") is { } usage)
        {
            if (WorkReportImportParser.TryParseDate(usage, lookup.Week, out var usageDate))
            {
                request.UsageDate = usageDate;
            }
            else
            {
                errors["usageDate"] = ["Ngày sai, nhập dd/mm/yyyy."];
            }
        }

        // Mục đích: khớp danh mục (BTBD, BTSC…) thì gắn danh mục; xưởng ghi khác thì lưu nguyên chữ (03/12/2026)
        if (Value("purposeCode") is { } purposeCode)
        {
            if (lookup.Purposes.TryGetValue(TextNormalizer.ToKey(purposeCode), out var purpose))
            {
                request.MaterialPurposeId = purpose.Id;
            }
            else if (web?.MaterialPurposeCode == purposeCode && web.MaterialPurposeId is { } oldPurpose)
            {
                // Mục đích đã ngừng dùng nhưng giữ nguyên như web
                request.MaterialPurposeId = oldPurpose;
            }
            else
            {
                request.MaterialPurposeText = purposeCode;
                row.Warnings.Add($"Mục đích \"{purposeCode}\" không có trong danh mục, lưu dạng chữ.");
            }
        }

        if (MaterialEngineerError(row, code, itemEngineers) is { } engineerError)
        {
            errors["engineers"] = [engineerError];
        }

        try
        {
            WorkMaterialRequestValidator.Validate(request, lookup.Week, lookup.IsPlan);
        }
        catch (ValidationException ex)
        {
            foreach (var (key, messages) in ex.Errors!)
            {
                errors.TryAdd(key == "workItemId" ? "workItemCode" : key, messages);
            }
        }

        if (errors.Count > 0)
        {
            row.Errors = errors;
            row.Status = WorkReportImportStatuses.Error;
            return null;
        }

        if (request is UpdateWorkMaterialRequest update)
        {
            update.RowVersion = web!.RowVersion;
        }

        row.Status = web is null ? WorkReportImportStatuses.New : WorkReportImportStatuses.Update;
        return new MaterialAction
        {
            Row = row,
            Id = web?.Id,
            Request = request,
            WorkItemId = workItemId,
            TempItemCode = tempCode,
            TempItemDate = tempDate,
        };
    }

    /// <summary>
    /// KTV phụ trách ghi ở vật tư (file / nội dung dán, 03/12/2026): không lưu (KTV theo dòng công việc) nhưng mỗi tên phải
    /// là KTV của dòng công việc có mã CV đó — dòng web (dòng cũ chưa lưu KTV: KTV của tổ/kíp) hoặc dòng mới trong file
    /// (KTV ghi ở dòng đó, trống = người nhập). Sai tên → lỗi, chặn lưu tới khi sửa. Ô trống / mã CV không tìm được: không
    /// kiểm tra (mã CV đã báo lỗi riêng).
    /// </summary>
    /// <param name="expected">KTV của dòng công việc vật tư gắn vào (null = chưa xác định dòng: không kiểm tra).</param>
    private static string? MaterialEngineerError(WorkReportImportMaterialRow row, string? code, string? expected)
    {
        if (TextNormalizer.TrimToNull(row.Engineers) is not { } text || code is null || expected is null)
        {
            return null;
        }

        var allowed = SplitNames(expected ?? string.Empty).Select(TextNormalizer.ToKey).ToHashSet();
        var wrong = SplitNames(text).Where(x => !allowed.Contains(TextNormalizer.ToKey(x))).ToList();
        return wrong.Count == 0
            ? null
            : $"{string.Join(", ", wrong)} không phải KTV của mã này.";
    }

    /// <summary>KTV của dòng web (dòng cũ chưa lưu KTV: KTV của tổ/kíp).</summary>
    private static string? ItemEngineerNames(WorkItemDtoBase item, FormState state) =>
        item.Engineers.Count > 0 ? string.Join(", ", item.Engineers.Select(x => x.FullName)) : state.Form.EngineerNames;

    // ===== Hỗ trợ =====

    private static WorkItemRequestBase BuildItemRequest(bool isPlan) =>
        isPlan ? new UpdatePlanItemRequest() : new UpdateReportItemRequest();

    private static void SetRowVersion(WorkItemRequestBase request, string rowVersion)
    {
        switch (request)
        {
            case UpdatePlanItemRequest plan:
                plan.RowVersion = rowVersion;
                break;
            case UpdateReportItemRequest report:
                report.RowVersion = rowVersion;
                break;
        }
    }

    private static WorkCategoryDto? ResolveCategory(
        string? code, Lookup lookup, Dictionary<string, string[]> errors, bool requireActive)
    {
        if (TextNormalizer.TrimToNull(code) is null)
        {
            errors["categoryCode"] = ["Chọn đầu mục (3)."];
            return null;
        }

        if (!lookup.Categories.TryGetValue(TextNormalizer.ToKey(code), out var category)
            || (requireActive && !category.IsActive))
        {
            errors["categoryCode"] = [$"Không có đầu mục \"{code}\"."];
            return null;
        }

        return category;
    }

    /// <summary>
    /// Ngày bị Excel đảo ngày/tháng (máy cài kiểu tháng/ngày/năm: gõ 1/12/2026 → 12/01/2026): ngày ngoài tuần mà đảo lại
    /// rơi vào tuần thì sửa, kèm cảnh báo để người dùng xem lại.
    /// </summary>
    private static string? FixSwappedDates(WorkReportImportRowBase row, string? text, WorkWeek week)
    {
        if (WorkReportImportParser.FixSwappedDayMonth(text, week) is not { } fixedText)
        {
            return text;
        }

        row.Warnings.Add(
            $"Đã đổi \"{text!.Trim()}\" thành {fixedText} (Excel đảo ngày/tháng), kiểm tra lại.");
        return fixedText;
    }

    private static void ApplyDates(
        WorkItemRequestBase request, string? text, WorkWeek week, Dictionary<string, string[]> errors)
    {
        if (TextNormalizer.TrimToNull(text) is null)
        {
            errors["dates"] = ["Nhập ngày."];
            return;
        }

        if (!WorkReportImportParser.TryParseDateRange(text, week, out var start, out var end))
        {
            errors["dates"] = [$"Ngày \"{text}\" sai, nhập dd/mm/yyyy."];
            return;
        }

        request.StartDate = start;
        request.EndDate = end;
    }

    /// <summary>
    /// (9) Người thực hiện: "Cả tổ" = cả tổ/kíp; "Cả tổ Lò cao 1, 2…" = các tổ gợi ý; còn lại tách dấu phẩy / chấm phẩy,
    /// khớp mã NV hoặc họ tên (duy nhất) trong tổ/kíp; không khớp = tên tự do (cảnh báo).
    /// </summary>
    /// <summary>
    /// (8) Số người nhập tay (kế hoạch): chỉ khi (9) trống; số nguyên 1–999. (9) có tên / "Cả tổ" thì (8) đếm theo (9),
    /// số trong file bị bỏ qua (cảnh báo khi người dùng gõ khác).
    /// </summary>
    private static int? ResolveManualWorkerCount(
        WorkReportImportRowBase row, string? text, bool hasWorkers, int namedCount, Dictionary<string, string[]> errors)
    {
        var raw = TextNormalizer.TrimToNull(text);
        if (raw is null)
        {
            return null;
        }

        if (hasWorkers)
        {
            if (WorkReportImportParser.TryParseNumber(raw, out var typed) && typed != namedCount && namedCount > 0)
            {
                row.Warnings.Add($"Số người = {namedCount} theo tên ở (9).");
            }

            return null;
        }

        if (!WorkReportImportParser.TryParseNumber(raw, out var number) || number != decimal.Truncate(number)
            || number < 1 || number > WorkItemRequestValidator.MaxWorkerCount)
        {
            errors["workerCount"] =
            [
                $"Số người (8) phải là số nguyên từ 1 đến {WorkItemRequestValidator.MaxWorkerCount} " +
                "(hoặc ghi tên người thực hiện ở (9)).",
            ];
            return null;
        }

        return (int)number;
    }

    private static (List<WorkItemWorkerRequest> Workers, bool WholeUnit, List<int> GroupIds, int Count) ResolveWorkers(
        string? text, FormState state, WorkReportImportRowBase row, Dictionary<string, string[]> errors)
    {
        var raw = TextNormalizer.TrimToNull(text);
        if (raw is null)
        {
            return ([], false, [], 0);
        }

        var key = TextNormalizer.ToKey(raw);
        var wholeKey = TextNormalizer.ToKey(WholeUnitLabel);
        if (key.StartsWith(wholeKey, StringComparison.Ordinal))
        {
            if (key == wholeKey)
            {
                return ([], true, [], state.Members.Count);
            }

            var groups = state.Members
                .Where(x => x.GroupOrgUnitId is not null && x.GroupName is not null)
                .GroupBy(x => x.GroupOrgUnitId!.Value)
                .Select(g => (Id: g.Key,
                    Key: TextNormalizer.ToKey($"{WholeUnitLabel} {WorkReportExcelBuilder.GroupShortName(g.First().GroupName!)}"),
                    Count: g.Count()))
                .Where(x => key.Contains(x.Key, StringComparison.Ordinal))
                .ToList();
            if (groups.Count == 0)
            {
                errors["workers"] = ["Không nhận ra tổ trong \"Cả tổ …\"."];
                return ([], false, [], 0);
            }

            return ([], true, groups.Select(x => x.Id).ToList(), groups.Sum(x => x.Count));
        }

        var workers = new List<WorkItemWorkerRequest>();
        var unknown = new List<string>();
        foreach (var name in SplitNames(raw))
        {
            if (MatchMember(name, state) is { } member)
            {
                workers.Add(new WorkItemWorkerRequest { EmployeeId = member.EmployeeId });
            }
            else
            {
                workers.Add(new WorkItemWorkerRequest { DisplayName = name });
                unknown.Add(name);
            }
        }

        if (unknown.Count > 0)
        {
            row.Warnings.Add($"Tên không có trong tổ/kíp (lưu tên tự do): {string.Join(", ", unknown)}.");
        }

        return (workers, false, [], workers.Count);
    }

    private static IEnumerable<string> SplitNames(string text) =>
        text.Split([',', ';', '\n', '+'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Chữ thường, giữ dấu, gộp khoảng trắng: "  ĐÌNH  thiên" → "đình thiên".</summary>
    private static string LowerWithMarks(string value) =>
        string.Join(' ', value.Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Tìm nhân viên tổ/kíp theo 1 tên trong ô (9), chỉ nhận khi khớp đúng 1 người:
    /// mã NV → họ tên đầy đủ (không dấu, không phân biệt hoa thường) → phần cuối họ tên có dấu ("thiên", "đình thiên")
    /// → phần cuối họ tên không dấu ("thien"). Trùng nhiều người = không khớp (thành tên tự do).
    /// </summary>
    private static WorkerOptionDto? MatchMember(string name, FormState state)
    {
        var members = state.Members;
        var code = name.Trim().ToUpperInvariant();
        var byCode = members.Where(x => x.EmpCode.Trim().ToUpperInvariant() == code).Take(2).ToList();
        if (byCode.Count == 1)
        {
            return byCode[0];
        }

        var key = TextNormalizer.ToKey(name);
        if (key.Length == 0)
        {
            return null;
        }

        var lower = LowerWithMarks(name);
        Func<WorkerOptionDto, bool>[] rules =
        [
            x => TextNormalizer.ToKey(x.FullName) == key,
            x => LowerWithMarks(x.FullName) is var full && (full == lower || full.EndsWith(" " + lower, StringComparison.Ordinal)),
            x => TextNormalizer.ToKey(x.FullName) is var full && full.EndsWith(" " + key, StringComparison.Ordinal),
        ];
        foreach (var rule in rules)
        {
            var matches = members.Where(rule).Take(2).ToList();
            if (matches.Count == 1)
            {
                return matches[0];
            }

            if (matches.Count > 1)
            {
                return null; // trùng tên: không đoán, để tên tự do
            }
        }

        return null;
    }

    /// <summary>Đổi từng tên khớp nhân viên tổ/kíp về họ tên đầy đủ; "Cả tổ…" và tên không khớp giữ nguyên.</summary>
    private static string? CanonicalWorkersText(string? text, FormState state)
    {
        var raw = TextNormalizer.TrimToNull(text);
        if (raw is null || TextNormalizer.ToKey(raw).StartsWith(TextNormalizer.ToKey(WholeUnitLabel), StringComparison.Ordinal))
        {
            return text;
        }

        return string.Join(", ", SplitNames(raw).Select(name => MatchMember(name, state)?.FullName ?? name));
    }

    /// <summary>Lựa chọn KTV phụ trách của tổ/kíp: kỹ sư được phân công + người nhập (+ KTV đang có trên dòng).</summary>
    private static IReadOnlyList<EngineerOptionDto> EngineerOptions(
        FormState state, EngineerOptionDto? currentEngineer, IReadOnlyList<EngineerOptionDto>? rowEngineers) =>
        state.Form.Engineers
            .Concat(currentEngineer is null ? [] : [currentEngineer])
            .Concat(rowEngineers ?? [])
            .DistinctBy(x => x.EmployeeId)
            .ToList();

    /// <summary>
    /// (10) KTV phụ trách: họ tên cách nhau dấu phẩy, khớp kỹ sư được phân công tổ/kíp / người nhập / KTV đang có trên
    /// dòng (không dấu, không phân biệt hoa thường). Trống → null (= người nhập). Tên không khớp → lỗi.
    /// </summary>
    private static List<int>? ResolveEngineers(
        string? text,
        FormState state,
        Lookup lookup,
        IReadOnlyList<EngineerOptionDto>? rowEngineers,
        Dictionary<string, string[]> errors)
    {
        if (TextNormalizer.TrimToNull(text) is null)
        {
            return null;
        }

        var options = EngineerOptions(state, lookup.CurrentEngineer, rowEngineers)
            .GroupBy(x => TextNormalizer.ToKey(x.FullName))
            .ToDictionary(g => g.Key, g => g.ToList());
        var ids = new List<int>();
        var unknown = new List<string>();
        foreach (var name in text!.Split([',', ';', '\n', '+'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (options.TryGetValue(TextNormalizer.ToKey(name), out var matches) && matches.Count == 1)
            {
                ids.Add(matches[0].EmployeeId);
            }
            else
            {
                unknown.Add(name);
            }
        }

        if (unknown.Count > 0)
        {
            errors["engineers"] =
            [
                $"Không phải kỹ sư được phân công tổ/kíp.",
            ];
            return null;
        }

        return ids.Distinct().ToList();
    }

    /// <summary>
    /// (11)(12)(14)–(17): giờ công ("8h" = số người × 8 × 60), kết quả %, GPLV, 5S, diễn giải. Kế hoạch: (11), GPLV, 5S.
    /// </summary>
    private static void ApplyMinutesAndResult(
        WorkItemRequestBase request,
        WorkReportImportItemRow source,
        int workerCount,
        Dictionary<string, string[]> errors,
        bool includePlanned)
    {
        decimal? Minutes(string field, string? text)
        {
            if (TextNormalizer.TrimToNull(text) is null)
            {
                return null;
            }

            if (WorkReportImportParser.TryParseMinutes(text, workerCount, out var minutes))
            {
                return minutes;
            }

            errors[field] = [$"\"{text}\" không phải số phút (vd 480 hoặc 8h)."];
            return null;
        }

        switch (request)
        {
            case PlanItemRequest plan:
                plan.PlannedMinutes = Minutes("plannedMinutes", source.PlannedMinutes);

                // (15) GPLV, (16) 5S dự kiến (30/11/2026): cách viết tắt → 1 trong 3 lựa chọn
                WorkItemSupport.TryParseWorkPermit(source.WorkPermit, out var planPermit);
                plan.WorkPermit = planPermit;
                plan.FiveS = TextNormalizer.TrimToNull(source.FiveS);
                break;
            case ReportItemRequest report:
                if (includePlanned)
                {
                    report.PlannedMinutes = Minutes("plannedMinutes", source.PlannedMinutes);
                }

                report.ActualMinutes = Minutes("actualMinutes", source.ActualMinutes);
                if (TextNormalizer.TrimToNull(source.ResultPercent) is { } percentText)
                {
                    if (WorkReportImportParser.TryParsePercent(percentText, out var percent))
                    {
                        report.ResultPercent = percent;
                    }
                    else
                    {
                        errors["resultPercent"] = [$"\"{percentText}\" không phải %, vd 100%."];
                    }
                }

                // Cách viết tắt → 1 trong 3 lựa chọn; độ dài kiểm tra ở validator chung
                WorkItemSupport.TryParseWorkPermit(source.WorkPermit, out var permit);
                report.WorkPermit = permit;

                report.FiveS = TextNormalizer.TrimToNull(source.FiveS);
                report.Explanation = TextNormalizer.TrimToNull(source.Explanation);
                break;
        }
    }

    /// <summary>Kiểm tra như khi lưu trên lưới (validator chung); lỗi gắn vào trường của dòng nhập.</summary>
    /// <summary>
    /// Báo cáo: người thực hiện chọn lẻ (không "Cả tổ") vắng ngày làm của dòng (tab Nhân sự tổ) → lỗi, phải đổi người
    /// (lưu trên web cũng bị chặn).
    /// </summary>
    private static void CheckAbsentWorkers(WorkItemRequestBase request, Lookup lookup, Dictionary<string, string[]> errors)
    {
        if (lookup.IsPlan || request.IsWholeUnit || request.StartDate is not { } start || errors.ContainsKey("workers"))
        {
            return;
        }

        var end = request.EndDate ?? start;
        var absent = request.Workers
            .Where(x => x.EmployeeId is not null)
            .Select(x => (x.DisplayName, Dates: lookup.Absences[x.EmployeeId!.Value]
                .Where(d => d >= start && d <= end).Distinct().OrderBy(d => d).ToList()))
            .Where(x => x.Dates.Count > 0)
            .Select(x => $"{x.DisplayName ?? "?"} ({string.Join(", ", x.Dates.Select(d => d.ToString("dd/MM")))})")
            .ToList();
        if (absent.Count > 0)
        {
            errors["workers"] = [$"Người vắng: {string.Join(", ", absent)}. Đổi người khác."];
        }
    }

    private static void Validate(
        WorkItemRequestBase request, Lookup lookup, FormState state, bool isUnplannedOrPlan,
        Dictionary<string, string[]> errors, WorkReportItemDto? planRow = null, bool planContentEdited = false)
    {
        WorkItemSupport.NormalizeCommon(request);
        // Xưởng nhập 5S bằng số phút (08/12/2026): ô 5S phải là số, lưu dạng chuẩn
        switch (request)
        {
            case PlanItemRequest plan:
                plan.FiveS = WorkItemRequestValidator.ApplyFiveSMinutes(
                    TextNormalizer.TrimToNull(plan.FiveS), state.Form.FiveSInMinutes, errors);
                break;
            case ReportItemRequest report:
                report.FiveS = WorkItemRequestValidator.ApplyFiveSMinutes(
                    TextNormalizer.TrimToNull(report.FiveS), state.Form.FiveSInMinutes, errors);
                break;
        }

        try
        {
            switch (request)
            {
                case PlanItemRequest plan:
                    WorkItemRequestValidator.ValidatePlan(plan, lookup.Week, state.Form.LaborType);
                    break;
                case ReportItemRequest report when isUnplannedOrPlan:
                    WorkItemRequestValidator.ValidateReport(report, lookup.Week, state.Form.LaborType, isUnplanned: true);
                    break;
                case ReportItemRequest report when planContentEdited:
                    WorkItemRequestValidator.ValidateReport(report, lookup.Week, state.Form.LaborType, isUnplanned: false);
                    break;
                case ReportItemRequest report:
                    WorkItemRequestValidator.ValidateReportResult(
                        report, planRow?.RequiredWorkerCount, checkWorkers: planRow is not { IsWholeUnit: true },
                        requireResultPercent: WorkReportDefaults.UsesCompletionPercent(lookup.Week.StartDate));
                    break;
            }
        }
        catch (ValidationException ex)
        {
            foreach (var (key, messages) in ex.Errors!)
            {
                errors.TryAdd(FieldOf(key), messages);
            }
        }
    }

    /// <summary>Khóa lỗi của validator → trường của dòng nhập.</summary>
    private static string FieldOf(string key) => key switch
    {
        "workCategoryId" => "categoryCode",
        "equipmentCode" or "equipmentName" => "equipment",
        "startDate" or "endDate" => "dates",
        "engineerIds" => "engineers",
        _ => key,
    };

    private static decimal? ParseQuantity(string? text, string field, Dictionary<string, string[]> errors)
    {
        if (TextNormalizer.TrimToNull(text) is null)
        {
            return null;
        }

        if (WorkReportImportParser.TryParseNumber(text, out var value))
        {
            return Math.Round(value, 3);
        }

        errors[field] = [$"\"{text}\" không phải số."];
        return null;
    }

    /// <summary>Giá trị web của dòng, cùng cách ghi như file mẫu (để so với file và hiện "web → file").</summary>
    private static Dictionary<string, string?> WebValues(WorkItemDtoBase web, WeeklyFormDto form)
    {
        var values = new Dictionary<string, string?>
        {
            ["categoryCode"] = web.CategoryCode,
            ["code"] = web.Code,
            ["equipment"] = web.EquipmentCode ?? web.EquipmentName,
            ["description"] = web.Description,
            ["dates"] = WorkReportImportParser.FormatDateRange(web.StartDate, web.EndDate),
            ["workers"] = WorkReportExcelBuilder.WorkersText(web),
            ["engineers"] = web.Engineers.Count > 0
                ? string.Join(", ", web.Engineers.Select(x => x.FullName))
                : form.EngineerNames,
            ["note"] = web.Note,
        };
        switch (web)
        {
            case WorkPlanItemDto plan:
                // (8) Số người (đếm tên hoặc nhập tay), cùng cách ghi như ô (8) của file mẫu
                values["workerCount"] = plan.WorkerCount > 0 ? plan.WorkerCount.ToString(CultureInfo.InvariantCulture) : null;
                values["plannedMinutes"] = WorkReportImportParser.FormatNumber(plan.PlannedMinutes);
                values["workPermit"] = plan.WorkPermit;
                values["fiveS"] = plan.FiveS;
                break;
            case WorkReportItemDto report:
                values["plannedMinutes"] = WorkReportImportParser.FormatNumber(report.PlannedMinutes);
                values["actualMinutes"] = WorkReportImportParser.FormatNumber(report.ActualMinutes);
                values["resultPercent"] = WorkReportImportParser.FormatNumber(report.ResultPercent);
                values["workPermit"] = report.WorkPermit;
                values["fiveS"] = report.FiveS;
                values["explanation"] = report.Explanation;
                values["workerCount"] = report.WorkerCount > 0 ? report.WorkerCount.ToString(CultureInfo.InvariantCulture) : null;
                break;
        }

        return values;
    }

    private static IEnumerable<(string Field, string? Value)> FileValues(WorkReportImportItemRow row) =>
    [
        ("categoryCode", row.CategoryCode), ("code", row.Code), ("equipment", row.Equipment),
        ("description", row.Description), ("dates", row.Dates), ("workers", row.Workers),
        ("workerCount", row.WorkerCount), ("engineers", row.Engineers),
        ("plannedMinutes", row.PlannedMinutes), ("actualMinutes", row.ActualMinutes),
        ("resultPercent", row.ResultPercent), ("workPermit", row.WorkPermit), ("fiveS", row.FiveS),
        ("explanation", row.Explanation), ("note", row.Note),
    ];

    private static string? GetFileValue(WorkReportImportItemRow row, string field) =>
        FileValues(row).First(x => x.Field == field).Value;

    private static IEnumerable<(string Field, string? Value)> MaterialFileValues(WorkReportImportMaterialRow row) =>
    [
        ("workItemCode", row.WorkItemCode), ("materialCode", row.MaterialCode), ("materialName", row.MaterialName),
        ("uom", row.Uom), ("plannedQuantity", row.PlannedQuantity), ("actualQuantity", row.ActualQuantity),
        ("note", row.Note), ("usageDate", row.UsageDate), ("purposeCode", row.PurposeCode),
    ];

    private static string? GetMaterialValue(WorkReportImportMaterialRow row, string field) =>
        MaterialFileValues(row).First(x => x.Field == field).Value;

    /// <summary>So giá trị file với web theo kiểu của trường (số, ngày, %, GPLV, chữ không phân biệt khoảng trắng thừa).</summary>
    private static bool SameValue(string field, string? file, string? web, WorkWeek week)
    {
        var a = TextNormalizer.TrimToNull(file);
        var b = TextNormalizer.TrimToNull(web);
        if (a is null || b is null)
        {
            return a == b;
        }

        switch (field)
        {
            case "plannedMinutes" or "actualMinutes" or "plannedQuantity" or "actualQuantity" or "workerCount":
                return WorkReportImportParser.TryParseNumber(a, out var x) && WorkReportImportParser.TryParseNumber(b, out var y)
                    ? x == y
                    : a == b;
            case "resultPercent":
                return WorkReportImportParser.TryParsePercent(a, out var p) && WorkReportImportParser.TryParsePercent(b, out var q)
                    ? p == q
                    : a == b;
            case "dates":
                return WorkReportImportParser.TryParseDateRange(a, week, out var s1, out var e1)
                       && WorkReportImportParser.TryParseDateRange(b, week, out var s2, out var e2)
                       && s1 == s2 && e1 == e2;
            case "usageDate":
                return WorkReportImportParser.TryParseDate(a, week, out var d1)
                       && WorkReportImportParser.TryParseDate(b, week, out var d2)
                       && d1 == d2;
            case "workPermit":
                WorkItemSupport.TryParseWorkPermit(a, out var w1);
                WorkItemSupport.TryParseWorkPermit(b, out var w2);
                return w1 == w2;
            case "categoryCode" or "workers" or "engineers" or "purposeCode":
                return NormalizeList(a) == NormalizeList(b);
            case "code" or "workItemCode" or "equipment" or "materialCode" or "uom":
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            default:
                return string.Join(' ', a.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                       == string.Join(' ', b.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }
    }

    private static string NormalizeList(string value) =>
        string.Join(',', value.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(TextNormalizer.ToKey));

    private static void ResetResult(WorkReportImportRowBase row)
    {
        row.Status = string.Empty;
        row.Errors = [];
        row.Warnings = [];
        row.ChangedFields = [];
        row.WebValues = [];
        row.LockedFields = [];
        row.Message = null;
        row.IsDuplicate = false;
    }

    private static ItemAction? Skip(WorkReportImportItemRow row, string message)
    {
        row.Status = WorkReportImportStatuses.Skipped;
        row.Message = message;
        return null;
    }

    private static MaterialAction? SkipMaterial(WorkReportImportMaterialRow row, string message)
    {
        row.Status = WorkReportImportStatuses.Skipped;
        row.Message = message;
        return null;
    }

    private static ItemAction? Fail(WorkReportImportItemRow row, Dictionary<string, string[]> errors)
    {
        row.Errors = errors;
        row.Status = WorkReportImportStatuses.Error;
        return null;
    }

    private static WorkReportImportCountsDto Count(IEnumerable<WorkReportImportRowBase> rows)
    {
        var list = rows.ToList();
        return new WorkReportImportCountsDto
        {
            New = list.Count(x => x.Status == WorkReportImportStatuses.New),
            Update = list.Count(x => x.Status == WorkReportImportStatuses.Update),
            Unchanged = list.Count(x => x.Status == WorkReportImportStatuses.Unchanged),
            Error = list.Count(x => x.Status == WorkReportImportStatuses.Error),
            Conflict = list.Count(x => x.Status == WorkReportImportStatuses.Conflict),
            Skipped = list.Count(x => x.Status == WorkReportImportStatuses.Skipped),
        };
    }

    private static string FormClosedMessage(WeeklyFormDto form) =>
        form.Status switch
        {
            FormPhaseStatuses.Locked => "Tổ/kíp đã khóa, cần mở khóa.",
            FormPhaseStatuses.NotStarted => "Báo cáo chưa mở.",
            _ => "Bạn không có quyền nhập tổ/kíp này.",
        };

    private static string RowError(WorkReportImportRowBase row, AppException ex)
    {
        var detail = ex.Errors is { Count: > 0 } errors
            ? string.Join(" ", errors.SelectMany(x => x.Value))
            : ex.Message;
        return $"Không lưu được – {row.SheetName} hàng {row.SheetRow}: {detail} Chưa có dòng nào được lưu; hãy kiểm tra lại rồi lưu lại.";
    }

    private static string NormalizePhase(string? phase, int workshopId, int weekId)
    {
        var value = phase?.Trim().ToUpperInvariant();
        if (value is not (WorkReportPhases.Plan or WorkReportPhases.Report) || workshopId <= 0 || weekId <= 0)
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["phase"] = ["Chọn xưởng, tuần và giai đoạn (PLAN | REPORT)."],
            });
        }

        return value;
    }

    /// <summary>Tổ/kíp đang được thêm hoặc sửa dòng (form mở + có quyền).</summary>
    private static bool CanImport(WeeklyFormDto form) => form.CanCreate || form.CanUpdate;
}