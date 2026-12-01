using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Modules.WorkReports.Validators;
using Server.Shared.Exceptions;
using Server.Shared.Services;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Báo cáo tuần. Dòng kế hoạch tự đồng bộ sang báo cáo khi báo cáo mở (<see cref="WorkReportPlanSync"/>): chỉ nhập
/// (12)–(18), không xóa, việc không làm thì hủy kèm lý do (không tính giờ công). Việc phát sinh thêm/sửa/xóa tự do.
/// Giờ công thực tế chưa nhập chưa được tính.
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
    ICurrentUserService currentUserService,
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
            await planSync.SyncAsync(contexts, cancellationToken);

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
                var counted = formItems.Where(x => !x.IsCancelled).ToList();
                var dto = WeeklyFormService.ToFormDto<WeeklyReportFormDto>(
                    context,
                    formItems.Count,
                    counted.Sum(x => x.PlannedMinutes ?? 0),
                    counted.Sum(x => x.EffectiveActualMinutes));
                dto.Items = formItems;
                if (absencesByUnit is not null)
                {
                    dto.Attendance = WorkAttendanceCalculator.ForUnit(
                        context.Form, context.Week.StartDate, context.Week.EndDate,
                        absencesByUnit[context.Form.WorkReportUnitId].ToList(),
                        itemsByForm[context.Form.Id]
                            .Where(WorkItemMapper.IsCounted)
                            .Select(x => new AttendanceWork(x.StartDate, x.EndDate, WorkItemMapper.EffectiveActualMinutes(x))));
                }

                return dto;
            }).ToList();

            await support.FillUpdatedByNamesAsync(forms.SelectMany(x => x.Items), cancellationToken);
            IReadOnlySet<int> usedCategoryIds = items.Select(x => x.WorkCategoryId).ToHashSet();
            return (forms, usedCategoryIds);
        }, cancellationToken);

    public async Task<WorkReportSummaryDto> GetSummaryAsync(WorkReportGridRequest request, CancellationToken cancellationToken)
    {
        await planSync.SyncAsync(
            await formService.GetVisibleFormsAsync(request.WorkshopId, request.WeekId, Phase, request.UnitId, cancellationToken),
            cancellationToken);

        // Dòng đã hủy không tính (cả giờ công, số dòng, vật tư). Lọc ngày thực hiện: chỉ dòng có khoảng ngày giao với
        // khoảng lọc, vật tư theo các dòng đó
        var countedIds = new HashSet<int>();
        return await formService.BuildSummaryAsync(
            request,
            Phase,
            async formIds =>
            {
                var items = (await itemRepository.GetByFormIdsAsync(formIds, cancellationToken))
                    .Where(x => WorkItemMapper.IsCounted(x) && request.InDateRange(x.StartDate, x.EndDate))
                    .ToList();
                countedIds.UnionWith(items.Select(x => x.Id));
                return items
                    .Select(x => new SummaryEntry(
                        x.WeeklyFormId, x.WorkCategoryId, WorkItemMapper.EffectiveActualMinutes(x), x.StartDate, x.EndDate))
                    .ToList();
            },
            async formIds => (await materialRepository.GetByFormIdsAsync(formIds, cancellationToken))
                .Where(x => countedIds.Contains(x.WorkReportItemId))
                .Select(x => new SummaryMaterial(x.WeeklyFormId, x.MaterialCode, x.MaterialName))
                .ToList(),
            cancellationToken);
    }

    public async Task<WorkReportItemDto> CreateAsync(int formId, ReportItemRequest request, CancellationToken cancellationToken)
    {
        var context = await formService.GetContextAsync(formId, Phase, WorkItemAction.Create, cancellationToken);
        Normalize(request);
        WorkItemRequestValidator.ValidateReport(request, context.Week, context.Form.LaborType, isUnplanned: true);

        var category = await support.GetUsableCategoryAsync(request.WorkCategoryId, context.Form.WorkshopId, cancellationToken);
        var workers = await support.BuildWorkersAsync(request, context.Form, cancellationToken);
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

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var seq = await formRepository.NextCodeSeqAsync(formId, Phase, category.Id, ct);
            item.CodeSeq = seq;
            item.Code = WeeklyFormRules.BuildCode(context.Form.CodePrefix, category.CodeSuffix, seq);
            itemRepository.Add(item);
        }, cancellationToken);

        await notifier.FormChangedAsync(context.Form, Phase);
        return await ToDtoAsync(item, cancellationToken);
    }

    public async Task<WorkReportItemDto> UpdateAsync(int id, UpdateReportItemRequest request, CancellationToken cancellationToken)
    {
        var (item, context) = await LoadForChangeAsync(id, request.RowVersion, cancellationToken);
        if (item.IsCancelled)
        {
            throw new BusinessException("Dòng này đã hủy. Bỏ hủy trước khi nhập số liệu.");
        }

        Normalize(request);
        var isUnplanned = item.PlanItemId is null;
        WorkCategory? newCategory = null;
        if (isUnplanned)
        {
            WorkItemRequestValidator.ValidateReport(request, context.Week, context.Form.LaborType, isUnplanned: true);
            if (request.WorkCategoryId != item.WorkCategoryId)
            {
                newCategory = await support.GetUsableCategoryAsync(
                    request.WorkCategoryId, context.Form.WorkshopId, cancellationToken);
            }

            var workers = await support.BuildWorkersAsync(request, context.Form, cancellationToken);
            var wholeGroups = await support.ResolveWholeGroupsAsync(request, context.Form, cancellationToken);
            var engineers = await support.ResolveEngineersAsync(request, context.Form, item.Engineers, cancellationToken);
            var equipment = await support.ResolveEquipmentAsync(request.EquipmentCode, cancellationToken);

            WorkItemSupport.ApplyCommonFields(item, request, equipment, workers, () => new WorkReportItemWorker());
            item.PlannedMinutes = request.PlannedMinutes;
            item.Engineers = engineers;
            item.WholeGroups = wholeGroups;
            item.SortOrder = request.SortOrder ?? item.SortOrder;
        }
        else
        {
            // Dòng từ kế hoạch: cột (1)–(11) theo kế hoạch, chỉ nhận (12)(14)–(18)
            WorkItemRequestValidator.ValidateReportResult(request);
            item.Note = request.Note;
        }

        ApplyResultFields(item, request);
        await SaveChangeAsync(item, context, request.RowVersion, newCategory, cancellationToken);
        return await ToDtoAsync(item, cancellationToken);
    }

    public async Task<WorkReportItemDto> CancelAsync(int id, CancelReportItemRequest request, CancellationToken cancellationToken)
    {
        var (item, context) = await LoadForChangeAsync(id, request.RowVersion, cancellationToken);
        if (item.PlanItemId is null)
        {
            throw new BusinessException("Chỉ hủy được việc trong kế hoạch. Việc phát sinh không làm thì xóa dòng.");
        }

        request.Reason = request.Reason?.Trim();
        WorkItemRequestValidator.ValidateCancel(request);

        item.IsCancelled = true;
        item.CancelReason = request.Reason;
        item.CancelledAt = DateTime.UtcNow;
        item.CancelledBy = currentUserService.UserName;
        await SaveChangeAsync(item, context, request.RowVersion, null, cancellationToken);
        return await ToDtoAsync(item, cancellationToken);
    }

    public async Task<WorkReportItemDto> RestoreAsync(int id, RestoreReportItemRequest request, CancellationToken cancellationToken)
    {
        var (item, context) = await LoadForChangeAsync(id, request.RowVersion, cancellationToken);
        if (!item.IsCancelled)
        {
            throw new BusinessException("Dòng này chưa hủy.");
        }

        item.IsCancelled = false;
        item.CancelReason = null;
        item.CancelledAt = null;
        item.CancelledBy = null;
        await SaveChangeAsync(item, context, request.RowVersion, null, cancellationToken);
        return await ToDtoAsync(item, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var item = await itemRepository.FindByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);
        var context = await formService.GetContextAsync(item.WeeklyFormId, Phase, WorkItemAction.Delete, cancellationToken);
        if (item.PlanItemId is not null)
        {
            throw new BusinessException("Không xóa được việc trong kế hoạch. Việc không thực hiện thì bấm Hủy và ghi lý do.");
        }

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

    /// <summary>Lưu dòng đã sửa (đổi đầu mục → cấp mã mới), báo trang đang xem tải lại.</summary>
    private async Task SaveChangeAsync(
        WorkReportItem item,
        WeeklyFormContext context,
        string? rowVersion,
        WorkCategory? newCategory,
        CancellationToken cancellationToken)
    {
        itemRepository.PrepareConcurrentUpdate(item, WorkItemSupport.ParseRowVersion(rowVersion));
        try
        {
            if (newCategory is null)
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            else
            {
                await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var seq = await formRepository.NextCodeSeqAsync(item.WeeklyFormId, Phase, newCategory.Id, ct);
                    item.WorkCategoryId = newCategory.Id;
                    item.CodeSeq = seq;
                    item.Code = WeeklyFormRules.BuildCode(context.Form.CodePrefix, newCategory.CodeSuffix, seq);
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
        return dto;
    }
}