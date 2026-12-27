using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Modules.WorkReports.Validators;
using Server.Shared.Exceptions;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Báo cáo tuần. Dòng kế hoạch tự đồng bộ sang báo cáo khi báo cáo mở (<see cref="WorkReportPlanSync"/>): chỉ nhập
/// (9) người thực hiện (đúng số người kế hoạch) và (12)–(18), không xóa; việc không làm thì ghi lý do ở (17), để trống
/// (12). Việc phát sinh thêm/sửa/xóa tự do. Giờ công thực tế chưa nhập chưa được tính. Người thực hiện vắng ngày làm
/// của dòng (tab Nhân sự tổ) → không lưu được.
/// </summary>
public class WorkReportService(
    IWorkReportItemRepository itemRepository,
    IWorkPlanItemRepository planItemRepository,
    IWorkReportMaterialRepository materialRepository,
    IWeeklyFormRepository formRepository,
    IWeeklyFormService formService,
    WorkItemSupport support,
    WorkReportPlanSync planSync,
    IWorkReportNotifier notifier,
    IUnitOfWork unitOfWork,
    IWorkReportAbsenceRepository absenceRepository) : IWorkReportService
{
    private const string Phase = WorkReportPhases.Report;
    private const string NotFoundMessage = "Không tìm thấy dòng báo cáo (có thể đã bị xóa).";
    private const string ConflictMessage =
        "Dòng báo cáo vừa được người khác sửa. Hãy xem bản mới nhất rồi chọn giữ bản nào.";

    public Task<WorkGridDto<WeeklyReportFormDto>> GetGridAsync(
        WorkReportGridRequest request, CancellationToken cancellationToken) =>
        formService.BuildGridAsync<WeeklyReportFormDto>(request, Phase, async contexts =>
        {
            await planSync.SyncForReadAsync(contexts, cancellationToken);

            var items = await itemRepository.GetByFormIdsAsync(
                contexts.Select(x => x.Form.Id).ToList(), cancellationToken);

            // Mã KH của dòng từ kế hoạch (mã báo cáo đánh riêng; rê chuột mã để đối chiếu)
            var planIds = items.Where(x => x.PlanItemId is not null).Select(x => x.PlanItemId!.Value).ToHashSet();
            var planCodes = (await planItemRepository.GetByIdsAsync(planIds, cancellationToken))
                .ToDictionary(x => x.Id, x => x.Code);

            var lookups = await support.LoadLookupsAsync(items.SelectMany(x => x.Workers), cancellationToken);
            var itemsByForm = items.ToLookup(x => x.WeeklyFormId);

            // Có mặt so với nhân lực quy đổi cả tuần: lưới cảnh báo ngày quy đổi vượt số người có mặt
            var week = contexts.Count > 0 ? contexts[0].Week : null;
            var absencesByUnit = week is null
                ? null
                : (await absenceRepository.GetByUnitsAsync(
                    contexts.Select(x => x.Form.WorkReportUnitId).Distinct().ToList(), week.StartDate, week.EndDate,
                    cancellationToken))
                    .ToLookup(x => x.WorkReportUnitId);

            IReadOnlyList<WeeklyReportFormDto> forms = contexts.Select(context =>
            {
                var formItems = WorkItemSupport.OrderForGrid<WorkReportItem, WorkReportItemWorker>(
                        itemsByForm[context.Form.Id], lookups.Categories)
                    .Select(x =>
                    {
                        var itemDto = WorkItemMapper.ToDto(x.Item, lookups.Categories, lookups.Employees, x.Tt);
                        itemDto.PlanCode = x.Item.PlanItemId is { } planId ? planCodes.GetValueOrDefault(planId) : null;
                        return itemDto;
                    })
                    .ToList();
                var dto = WeeklyFormService.ToFormDto<WeeklyReportFormDto>(
                    context,
                    formItems.Count,
                    formItems.Sum(x => x.PlannedMinutes ?? 0),
                    formItems.Sum(x => x.EffectiveActualMinutes));
                dto.Items = formItems;
                if (absencesByUnit is not null)
                {
                    dto.Attendance = WorkAttendanceCalculator.ForUnit(
                        context.Form, context.Week.StartDate, context.Week.EndDate,
                        absencesByUnit[context.Form.WorkReportUnitId].ToList(),
                        itemsByForm[context.Form.Id]
                            .Select(x => new AttendanceWork(x.StartDate, x.EndDate, WorkItemMapper.EffectiveActualMinutes(x))),
                        isWholeWeek: true);
                }

                return dto;
            }).ToList();

            await support.FillUpdatedByNamesAsync(forms.SelectMany(x => x.Items), cancellationToken);
            // Người thực hiện vắng ngày làm của dòng: Client hiện tên đỏ
            await support.FillAbsentDatesAsync(forms.SelectMany(x => x.Items).ToList(), cancellationToken);
            IReadOnlySet<int> usedCategoryIds = items.Select(x => x.WorkCategoryId).ToHashSet();
            return (forms, usedCategoryIds);
        }, cancellationToken);

    public async Task<WorkReportSummaryDto> GetSummaryAsync(WorkReportGridRequest request, CancellationToken cancellationToken)
    {
        await planSync.SyncForReadAsync(
            await formService.GetVisibleFormsAsync(request.WorkshopId, request.WeekId, Phase, request.UnitId, cancellationToken),
            cancellationToken);

        // Lọc ngày thực hiện: chỉ dòng có khoảng ngày giao với khoảng lọc, vật tư theo các dòng đó
        var countedIds = new HashSet<int>();
        // Dòng đúng 1 ngày Chủ nhật: vật tư đếm ở bảng phụ Chủ nhật của tổ HC (06/12/2026)
        var sundayIds = new HashSet<int>();
        return await formService.BuildSummaryAsync(
            request,
            Phase,
            async formIds =>
            {
                var items = (await itemRepository.GetByFormIdsAsync(formIds, cancellationToken))
                    .Where(x => request.InDateRange(x.StartDate, x.EndDate))
                    .ToList();
                countedIds.UnionWith(items.Select(x => x.Id));
                sundayIds.UnionWith(items
                    .Where(x => WorkAttendanceCalculator.IsSundayOnly(x.StartDate, x.EndDate))
                    .Select(x => x.Id));
                return items
                    .Select(x => new SummaryEntry(
                        x.WeeklyFormId, x.WorkCategoryId, WorkItemMapper.EffectiveActualMinutes(x), x.StartDate, x.EndDate,
                        WorkItemMapper.ReportFiveSMinutes(x),
                        x.Engineers.Count > 0 ? x.Engineers[0].EmployeeId : null, x.PlannedMinutes ?? 0,
                        x.ResultPercent))
                    .ToList();
            },
            async formIds => (await materialRepository.GetByFormIdsAsync(formIds, cancellationToken))
                .Where(x => countedIds.Contains(x.WorkReportItemId))
                .Select(x => new SummaryMaterial(
                    x.WeeklyFormId, x.MaterialCode, x.MaterialName, sundayIds.Contains(x.WorkReportItemId)))
                .ToList(),
            cancellationToken);
    }

    public async Task<WorkReportItemDto> CreateAsync(int formId, ReportItemRequest request, CancellationToken cancellationToken)
    {
        var context = await formService.GetContextAsync(formId, Phase, WorkItemAction.Create, cancellationToken);
        Normalize(request);
        // Xưởng nhập 5S bằng số phút (08/12/2026)
        request.FiveS = WorkItemRequestValidator.ApplyFiveSMinutes(request.FiveS, context.FiveSInMinutes);
        if (context.IsPersonal)
        {
            // Form cá nhân (13/12/2026): việc phát sinh – ngày làm, phút mỗi ngày → giờ KH; (7) thực tế nhập tổng
            await support.PreparePersonalAsync(request, context, computePlanned: true, cancellationToken);
        }
        else
        {
            WorkItemRequestValidator.ValidateReport(request, context.Week, context.Form.LaborType, isUnplanned: true);
        }

        var category = await support.GetUsableCategoryAsync(request.WorkCategoryId, context.Form.WorkshopId, cancellationToken);
        var workers = await support.BuildWorkersAsync(request, context.Form, cancellationToken);
        await EnsurePresentAsync(request, workers, cancellationToken);
        var wholeGroups = await support.ResolveWholeGroupsAsync(request, context.Form, cancellationToken);
        var engineers = await support.ResolveEngineersAsync(request, context.Form, null, cancellationToken);
        var equipment = await support.ResolveEquipmentAsync(request.EquipmentCode, cancellationToken);

        var item = new WorkReportItem
        {
            WeeklyFormId = formId,
            WorkCategoryId = category.Id,
            SortOrder = request.SortOrder
                        ?? await itemRepository.GetMaxSortOrderAsync(formId, cancellationToken) + WorkItemSupport.SortOrderStep,
        };
        WorkItemSupport.ApplyCommonFields(item, request, equipment, workers, () => new WorkReportItemWorker());
        item.PlannedMinutes = request.PlannedMinutes;
        ApplyResultFields(item, request);
        item.Engineers = engineers;
        item.WholeGroups = wholeGroups;
        // Form cá nhân: thêm thẳng vào I. Công việc cố định (13/12/2026)
        item.IsFixed = context.IsPersonal && request.IsFixed == true;

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // (4) trống = tự sinh; mã đang có của báo cáo = dùng chung mã (việc làm tiếp ngày khác)
            (item.Code, item.CodeSeq) = await support.ResolveCodeAsync(
                itemRepository, context.Form, Phase, category, null, null, 0, false, request.Code,
                item.StartDate, item.EndDate, ct);
            itemRepository.Add(item);
        }, cancellationToken);

        await notifier.FormChangedAsync(context.Form, Phase);
        return await ToDtoAsync(item, cancellationToken);
    }

    public async Task<WorkReportItemDto> UpdateAsync(int id, UpdateReportItemRequest request, CancellationToken cancellationToken)
    {
        var (item, context) = await LoadForChangeAsync(id, request.RowVersion, cancellationToken);
        Normalize(request);
        // Xưởng nhập 5S bằng số phút (08/12/2026)
        request.FiveS = WorkItemRequestValidator.ApplyFiveSMinutes(request.FiveS, context.FiveSInMinutes);
        var isUnplanned = item.PlanItemId is null;
        // Dòng từ kế hoạch sửa (3)–(10) như việc phát sinh (07/12/2026): đã sửa trước đó, hoặc lần này đổi nội dung
        // Form cá nhân: dòng từ kế hoạch chỉ nhập kết quả (thực tế, %, diễn giải, ghi chú)
        var editsPlanRow = !isUnplanned && !context.IsPersonal && (item.IsPlanEdited || ChangesPlanContent(item, request));
        WorkCategory? newCategory = null;
        if (isUnplanned || editsPlanRow)
        {
            if (editsPlanRow)
            {
                // (11) giờ KH luôn theo kế hoạch
                request.PlannedMinutes = item.PlannedMinutes;
            }

            if (context.IsPersonal)
            {
                await support.PreparePersonalAsync(request, context, computePlanned: true, cancellationToken);
            }
            else
            {
                WorkItemRequestValidator.ValidateReport(request, context.Week, context.Form.LaborType, isUnplanned: isUnplanned);
            }

            if (request.WorkCategoryId != item.WorkCategoryId)
            {
                newCategory = await support.GetUsableCategoryAsync(
                    request.WorkCategoryId, context.Form.WorkshopId, cancellationToken);
            }

            var workers = await support.BuildWorkersAsync(request, context.Form, cancellationToken);
            await EnsurePresentAsync(request, workers, cancellationToken);
            var wholeGroups = await support.ResolveWholeGroupsAsync(request, context.Form, cancellationToken);
            var engineers = await support.ResolveEngineersAsync(request, context.Form, item.Engineers, cancellationToken);
            var equipment = await support.ResolveEquipmentAsync(request.EquipmentCode, cancellationToken);

            WorkItemSupport.ApplyCommonFields(item, request, equipment, workers, () => new WorkReportItemWorker());
            item.PlannedMinutes = request.PlannedMinutes;
            item.Engineers = engineers;
            item.WholeGroups = wholeGroups;
            item.SortOrder = request.SortOrder ?? item.SortOrder;
            // Form cá nhân: chuyển việc không từ kế hoạch giữa I (cố định) / II (phát sinh)
            if (context.IsPersonal && isUnplanned && request.IsFixed is { } isFixed)
            {
                item.IsFixed = isFixed;
            }
            if (editsPlanRow)
            {
                item.IsPlanEdited = true;
            }
        }
        else
        {
            // Dòng từ kế hoạch: cột (1)–(11) theo kế hoạch, chỉ nhận (9) (đúng số người kế hoạch; "Cả tổ" theo kế hoạch)
            // và (12)(14)–(18)
            WorkItemRequestValidator.ValidateReportResult(
                request, WorkItemMapper.RequiredWorkerCount(item), checkWorkers: !item.IsWholeUnit && !context.IsPersonal,
                requireResultPercent: !context.IsPersonal && WorkReportDefaults.UsesCompletionPercent(context.Week.StartDate));
            if (!item.IsWholeUnit && !context.IsPersonal)
            {
                request.IsWholeUnit = false;
                var workers = await support.BuildWorkersAsync(request, context.Form, cancellationToken);
                await support.EnsureWorkersPresentAsync(workers, item.StartDate, item.EndDate, cancellationToken);
                WorkItemSupport.SetWorkers(item, workers, () => new WorkReportItemWorker());
            }

            item.Note = request.Note;
        }

        ApplyResultFields(item, request);
        await SaveChangeAsync(
            item, context, request.RowVersion, newCategory, isUnplanned || editsPlanRow ? request.Code : null, cancellationToken);
        return await ToDtoAsync(item, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var item = await itemRepository.FindByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);
        var context = await formService.GetContextAsync(item.WeeklyFormId, Phase, WorkItemAction.Delete, cancellationToken);
        // Dòng từ kế hoạch xóa được (07/12/2026): kế hoạch giữ nguyên, đồng bộ không tạo lại dòng đã xóa
        await support.EnsureRowEngineerAsync(context, item.Engineers, WorkItemAction.Delete, cancellationToken);

        foreach (var material in await materialRepository.FindByItemIdsAsync([id], cancellationToken))
        {
            materialRepository.Remove(material);
        }

        itemRepository.Remove(item);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await notifier.FormChangedAsync(context.Form, Phase);
    }

    /// <summary>Dòng (tracking) + quyền sửa + KTV phụ trách dòng + rowVersion khớp (lệch → 409).</summary>
    private async Task<(WorkReportItem Item, WeeklyFormContext Context)> LoadForChangeAsync(
        int id, string? rowVersion, CancellationToken cancellationToken)
    {
        var item = await itemRepository.FindByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);
        var context = await formService.GetContextAsync(item.WeeklyFormId, Phase, WorkItemAction.Update, cancellationToken);
        await support.EnsureRowEngineerAsync(context, item.Engineers, WorkItemAction.Update, cancellationToken);

        var clientRowVersion = WorkItemSupport.ParseRowVersion(rowVersion);
        if (!clientRowVersion.SequenceEqual(item.RowVersion))
        {
            throw new ConflictException(ConflictMessage, await ToDtoAsync(item, cancellationToken));
        }

        return (item, context);
    }

    /// <summary>
    /// Lưu dòng đã sửa, báo trang đang xem tải lại. Việc phát sinh (<paramref name="code"/> khác null hoặc đổi đầu mục):
    /// mã (4) giữ / dùng chung mã đang có / đổi đầu mục → cấp mã mới. Dòng từ kế hoạch chưa sửa: mã theo kế hoạch, không
    /// đổi; đã sửa (3)–(10) (IsPlanEdited): như việc phát sinh.
    /// </summary>
    private async Task SaveChangeAsync(
        WorkReportItem item,
        WeeklyFormContext context,
        string? rowVersion,
        WorkCategory? newCategory,
        string? code,
        CancellationToken cancellationToken)
    {
        itemRepository.PrepareConcurrentUpdate(item, WorkItemSupport.ParseRowVersion(rowVersion));
        try
        {
            if (item.PlanItemId is not null && !item.IsPlanEdited)
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            else
            {
                var category = newCategory ?? await support.GetCategoryAsync(item.WorkCategoryId, cancellationToken);
                await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    (item.Code, item.CodeSeq) = await support.ResolveCodeAsync(
                        itemRepository, context.Form, Phase, category, item.Id, item.Code, item.CodeSeq,
                        newCategory is not null, code, item.StartDate, item.EndDate, ct);
                    item.WorkCategoryId = category.Id;
                }, cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            var latest = await itemRepository.GetByIdAsync(item.Id, cancellationToken)
                ?? throw new NotFoundException(NotFoundMessage);
            throw new ConflictException(ConflictMessage, await ToDtoAsync(latest, cancellationToken));
        }

        await notifier.FormChangedAsync(context.Form, Phase);
    }

    /// <summary>
    /// Dòng từ kế hoạch: yêu cầu sửa có đổi (3)–(10) so với dòng hiện tại không (đầu mục, thiết bị, hạng mục, ngày, "Cả tổ",
    /// tổ "Cả tổ", KTV, số người khác số người kế hoạch). Chỉ đổi tên người đúng số người kế hoạch thì không tính (như cũ).
    /// </summary>
    private static bool ChangesPlanContent(WorkReportItem item, ReportItemRequest request)
    {
        static bool SameText(string? a, string? b) =>
            string.Equals(TextNormalizer.TrimToNull(a), TextNormalizer.TrimToNull(b), StringComparison.OrdinalIgnoreCase);

        if (request.WorkCategoryId != item.WorkCategoryId
            || !SameText(request.EquipmentCode, item.EquipmentCode)
            || (request.EquipmentName is not null && !SameText(request.EquipmentName, item.EquipmentName))
            || !string.Equals(request.Description?.Trim(), item.Description?.Trim(), StringComparison.Ordinal)
            || request.StartDate != item.StartDate
            || (request.EndDate ?? request.StartDate) != item.EndDate
            || request.IsWholeUnit != item.IsWholeUnit)
        {
            return true;
        }

        if (request.IsWholeUnit)
        {
            var groups = (request.WholeGroupOrgUnitIds ?? []).Order().ToList();
            if (!groups.SequenceEqual(item.WholeGroups.Select(x => x.OrgUnitId).Order()))
            {
                return true;
            }
        }
        else if (WorkItemMapper.RequiredWorkerCount(item) is { } required && request.Workers.Count != required)
        {
            return true;
        }

        return request.EngineerIds is { } engineerIds
               && item.Engineers.Count > 0
               && !engineerIds.Order().SequenceEqual(item.Engineers.Select(x => x.EmployeeId).Order());
    }

    /// <summary>Báo cáo: người thực hiện chọn lẻ (không "Cả tổ") không được vắng ngày làm của dòng.</summary>
    private Task EnsurePresentAsync(
        ReportItemRequest request, IReadOnlyList<(int? EmployeeId, string DisplayName)> workers,
        CancellationToken cancellationToken) =>
        request.IsWholeUnit
            ? Task.CompletedTask
            : support.EnsureWorkersPresentAsync(
                workers, request.StartDate!.Value, request.EndDate ?? request.StartDate.Value, cancellationToken);

    /// <summary>Cột nhập ở báo cáo: (12)(14)–(17).</summary>
    private static void ApplyResultFields(WorkReportItem item, ReportItemRequest request)
    {
        item.ActualMinutes = request.ActualMinutes;
        item.ResultPercent = request.ResultPercent;
        item.WorkPermit = request.WorkPermit;
        item.FiveS = request.FiveS;
        item.Explanation = request.Explanation;
    }

    private static void Normalize(ReportItemRequest request)
    {
        WorkItemSupport.NormalizeCommon(request);
        request.PlannedMinutes = WorkItemSupport.RoundOrNull(request.PlannedMinutes);
        request.ActualMinutes = WorkItemSupport.RoundOrNull(request.ActualMinutes);
        request.ResultPercent = WorkItemSupport.RoundOrNull(request.ResultPercent);
        request.FiveS = TextNormalizer.TrimToNull(request.FiveS);
        request.Explanation = TextNormalizer.TrimToNull(request.Explanation);

        // GPLV: cách viết tắt → 1 trong 3 lựa chọn; chữ khác giữ nguyên (validator kiểm tra độ dài)
        WorkItemSupport.TryParseWorkPermit(request.WorkPermit, out var permit);
        request.WorkPermit = permit;
    }

    private async Task<WorkReportItemDto> ToDtoAsync(WorkReportItem item, CancellationToken cancellationToken)
    {
        var lookups = await support.LoadLookupsAsync(item.Workers, cancellationToken);
        var dto = WorkItemMapper.ToDto(item, lookups.Categories, lookups.Employees);
        if (item.PlanItemId is { } planId)
        {
            dto.PlanCode = (await planItemRepository.GetByIdAsync(planId, cancellationToken))?.Code;
        }

        await support.FillUpdatedByNamesAsync([dto], cancellationToken);
        await support.FillAbsentDatesAsync([dto], cancellationToken);
        return dto;
    }
}