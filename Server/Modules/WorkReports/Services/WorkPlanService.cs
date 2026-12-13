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
/// Kế hoạch tuần: thêm/sửa/xóa tự do trong hạn kế hoạch; quá hạn thì khóa, chỉ admin mở khóa.
/// Báo cáo đang mở thì mỗi lần ghi đồng bộ ngay sang báo cáo (<see cref="WorkReportPlanSync"/>).
/// </summary>
public class WorkPlanService(
    IWorkPlanItemRepository itemRepository,
    IWorkPlanMaterialRepository materialRepository,
    IWeeklyFormRepository formRepository,
    IWorkReportItemRepository reportItemRepository,
    IWeeklyFormService formService,
    WorkItemSupport support,
    WorkReportPlanSync planSync,
    IWorkReportNotifier notifier,
    IUnitOfWork unitOfWork) : IWorkPlanService
{
    private const string Phase = WorkReportPhases.Plan;
    private const string NotFoundMessage = "Không tìm thấy dòng kế hoạch (có thể đã bị xóa).";
    private const string ConflictMessage =
        "Dòng kế hoạch vừa được người khác sửa. Hãy xem bản mới nhất rồi chọn giữ bản nào.";

    public Task<WorkGridDto<WeeklyPlanFormDto>> GetGridAsync(
        WorkReportGridRequest request, CancellationToken cancellationToken) =>
        formService.BuildGridAsync<WeeklyPlanFormDto>(request, Phase, async contexts =>
        {
            var items = await itemRepository.GetByFormIdsAsync(
                contexts.Select(x => x.Form.Id).ToList(), cancellationToken);
            var lookups = await support.LoadLookupsAsync(items.SelectMany(x => x.Workers), cancellationToken);
            var itemsByForm = items.ToLookup(x => x.WeeklyFormId);

            IReadOnlyList<WeeklyPlanFormDto> forms = contexts.Select(context =>
            {
                var formItems = WorkItemSupport.OrderForGrid<WorkPlanItem, WorkPlanItemWorker>(
                        itemsByForm[context.Form.Id], lookups.Categories)
                    .Select(x => WorkItemMapper.ToDto(x.Item, lookups.Categories, lookups.Employees, x.Tt))
                    .ToList();
                var total = formItems.Sum(x => x.PlannedMinutes ?? 0);
                var dto = WeeklyFormService.ToFormDto<WeeklyPlanFormDto>(context, formItems.Count, total, total);
                dto.Items = formItems;
                return dto;
            }).ToList();

            await support.FillUpdatedByNamesAsync(forms.SelectMany(x => x.Items), cancellationToken);
            IReadOnlySet<int> usedCategoryIds = items.Select(x => x.WorkCategoryId).ToHashSet();
            return (forms, usedCategoryIds);
        }, cancellationToken);

    public Task<WorkReportSummaryDto> GetSummaryAsync(WorkReportGridRequest request, CancellationToken cancellationToken)
    {
        // Lọc ngày thực hiện: chỉ dòng có khoảng ngày giao với khoảng lọc, vật tư theo các dòng đó
        var itemIds = new HashSet<int>();
        // Dòng đúng 1 ngày Chủ nhật: vật tư đếm ở bảng phụ Chủ nhật của tổ HC (06/12/2026)
        var sundayIds = new HashSet<int>();
        return formService.BuildSummaryAsync(
            request,
            Phase,
            async formIds =>
            {
                var items = (await itemRepository.GetByFormIdsAsync(formIds, cancellationToken))
                    .Where(x => request.InDateRange(x.StartDate, x.EndDate))
                    .ToList();
                itemIds.UnionWith(items.Select(x => x.Id));
                sundayIds.UnionWith(items
                    .Where(x => WorkAttendanceCalculator.IsSundayOnly(x.StartDate, x.EndDate))
                    .Select(x => x.Id));
                return items
                    // Start / End: đếm ngày có việc của kíp khi lọc ngày (SummaryCapacity)
                    .Select(x => new SummaryEntry(
                        x.WeeklyFormId, x.WorkCategoryId, x.PlannedMinutes ?? 0, x.StartDate, x.EndDate,
                        WorkItemMapper.FiveSMinutes(x.FiveS),
                        x.Engineers.Count > 0 ? x.Engineers[0].EmployeeId : null, x.PlannedMinutes ?? 0))
                    .ToList();
            },
            async formIds => (await materialRepository.GetByFormIdsAsync(formIds, cancellationToken))
                .Where(x => !request.HasDateFilter || itemIds.Contains(x.WorkPlanItemId))
                .Select(x => new SummaryMaterial(
                    x.WeeklyFormId, x.MaterialCode, x.MaterialName, sundayIds.Contains(x.WorkPlanItemId)))
                .ToList(),
            cancellationToken);
    }

    public async Task<WorkPlanItemDto> CreateAsync(int formId, PlanItemRequest request, CancellationToken cancellationToken)
    {
        var context = await formService.GetContextAsync(formId, Phase, WorkItemAction.Create, cancellationToken);
        Normalize(request);
        // Xưởng nhập 5S bằng số phút (08/12/2026)
        request.FiveS = WorkItemRequestValidator.ApplyFiveSMinutes(request.FiveS, context.FiveSInMinutes);
        if (context.IsPersonal)
        {
            // Form cá nhân (13/12/2026): ngày làm, phút mỗi ngày, người thực hiện; tính giờ KH
            await support.PreparePersonalAsync(request, context, computePlanned: true, cancellationToken);
        }
        else
        {
            WorkItemRequestValidator.ValidatePlan(request, context.Week, context.Form.LaborType);
        }

        var category = await support.GetUsableCategoryAsync(request.WorkCategoryId, context.Form.WorkshopId, cancellationToken);
        var workers = await support.BuildWorkersAsync(request, context.Form, cancellationToken);
        var wholeGroups = await support.ResolveWholeGroupsAsync(request, context.Form, cancellationToken);
        var engineers = await support.ResolveEngineersAsync(request, context.Form, null, cancellationToken);
        var equipment = await support.ResolveEquipmentAsync(request.EquipmentCode, cancellationToken);

        var item = new WorkPlanItem
        {
            WeeklyFormId = formId,
            WorkCategoryId = category.Id,
            PlannedMinutes = request.PlannedMinutes,
            WorkPermit = request.WorkPermit,
            FiveS = request.FiveS,
            SortOrder = request.SortOrder
                        ?? await itemRepository.GetMaxSortOrderAsync(formId, cancellationToken) + WorkItemSupport.SortOrderStep,
        };
        WorkItemSupport.ApplyCommonFields(item, request, equipment, workers, () => new WorkPlanItemWorker());
        item.Engineers = engineers;
        item.WholeGroups = wholeGroups;

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // (4) trống = tự sinh; mã đang có = dùng chung mã (việc làm tiếp ngày khác)
            (item.Code, item.CodeSeq) = await support.ResolveCodeAsync(
                itemRepository, context.Form, Phase, category, null, null, 0, false, request.Code,
                item.StartDate, item.EndDate, ct);
            itemRepository.Add(item);
        }, cancellationToken);

        await notifier.FormChangedAsync(context.Form, Phase);
        await planSync.SyncAsync([context], cancellationToken);
        return await ToDtoAsync(item, cancellationToken);
    }

    public async Task<WorkPlanItemDto> UpdateAsync(int id, UpdatePlanItemRequest request, CancellationToken cancellationToken)
    {
        var item = await itemRepository.FindByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);
        var context = await formService.GetContextAsync(item.WeeklyFormId, Phase, WorkItemAction.Update, cancellationToken);
        await support.EnsureRowEngineerAsync(context, item.Engineers, WorkItemAction.Update, cancellationToken);

        var clientRowVersion = WorkItemSupport.ParseRowVersion(request.RowVersion);
        if (!clientRowVersion.SequenceEqual(item.RowVersion))
        {
            throw new ConflictException(ConflictMessage, await ToDtoAsync(item, cancellationToken));
        }

        Normalize(request);
        // Xưởng nhập 5S bằng số phút (08/12/2026)
        request.FiveS = WorkItemRequestValidator.ApplyFiveSMinutes(request.FiveS, context.FiveSInMinutes);
        if (context.IsPersonal)
        {
            // Form cá nhân (13/12/2026): ngày làm, phút mỗi ngày, người thực hiện; tính giờ KH
            await support.PreparePersonalAsync(request, context, computePlanned: true, cancellationToken);
        }
        else
        {
            WorkItemRequestValidator.ValidatePlan(request, context.Week, context.Form.LaborType);
        }

        WorkCategory? newCategory = null;
        if (request.WorkCategoryId != item.WorkCategoryId)
        {
            newCategory = await support.GetUsableCategoryAsync(request.WorkCategoryId, context.Form.WorkshopId, cancellationToken);
        }

        var workers = await support.BuildWorkersAsync(request, context.Form, cancellationToken);
        var wholeGroups = await support.ResolveWholeGroupsAsync(request, context.Form, cancellationToken);
        var engineers = await support.ResolveEngineersAsync(
            request, context.Form, item.Engineers, cancellationToken);
        var equipment = await support.ResolveEquipmentAsync(request.EquipmentCode, cancellationToken);

        WorkItemSupport.ApplyCommonFields(item, request, equipment, workers, () => new WorkPlanItemWorker());
        item.Engineers = engineers;
        item.WholeGroups = wholeGroups;
        item.PlannedMinutes = request.PlannedMinutes;
        item.WorkPermit = request.WorkPermit;
        item.FiveS = request.FiveS;
        item.SortOrder = request.SortOrder ?? item.SortOrder;
        itemRepository.PrepareConcurrentUpdate(item, clientRowVersion);
        var category = newCategory ?? await support.GetCategoryAsync(item.WorkCategoryId, cancellationToken);

        try
        {
            // Mã (4): giữ / dùng chung mã đang có; đổi đầu mục → cấp mã mới theo đầu mục mới (số cũ không dùng lại)
            await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                (item.Code, item.CodeSeq) = await support.ResolveCodeAsync(
                    itemRepository, context.Form, Phase, category, item.Id, item.Code, item.CodeSeq,
                    newCategory is not null, request.Code, item.StartDate, item.EndDate, ct);
                item.WorkCategoryId = category.Id;
            }, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            var latest = await itemRepository.GetByIdAsync(id, cancellationToken)
                ?? throw new NotFoundException(NotFoundMessage);
            throw new ConflictException(ConflictMessage, await ToDtoAsync(latest, cancellationToken));
        }

        await notifier.FormChangedAsync(context.Form, Phase);
        await planSync.SyncAsync([context], cancellationToken);
        return await ToDtoAsync(item, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var item = await itemRepository.FindByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);
        var context = await formService.GetContextAsync(item.WeeklyFormId, Phase, WorkItemAction.Delete, cancellationToken);
        await support.EnsureRowEngineerAsync(context, item.Engineers, WorkItemAction.Delete, cancellationToken);

        // Dòng báo cáo đã nhập số liệu: không xóa kế hoạch (mất số liệu báo cáo)
        if (await reportItemRepository.GetByPlanItemIdAsync(id, cancellationToken) is { } report
            && WorkReportPlanSync.HasReportData(report))
        {
            throw new BusinessException(
                $"Dòng kế hoạch {item.Code} đã có số liệu báo cáo ({report.Code}), không xóa được. "
                + "Việc không thực hiện thì để trống giờ thực tế (12) và ghi lý do ở Diễn giải (17) của báo cáo.");
        }

        foreach (var material in await materialRepository.FindByItemIdsAsync([id], cancellationToken))
        {
            materialRepository.Remove(material);
        }

        itemRepository.Remove(item);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await notifier.FormChangedAsync(context.Form, Phase);
        await planSync.SyncAsync([context], cancellationToken);
    }

    private static void Normalize(PlanItemRequest request)
    {
        WorkItemSupport.NormalizeCommon(request);
        request.PlannedMinutes = WorkItemSupport.RoundOrNull(request.PlannedMinutes);
        request.FiveS = TextNormalizer.TrimToNull(request.FiveS);

        // GPLV: cách viết tắt → 1 trong 3 lựa chọn; chữ khác giữ nguyên (validator kiểm tra độ dài)
        WorkItemSupport.TryParseWorkPermit(request.WorkPermit, out var permit);
        request.WorkPermit = permit;
    }

    private async Task<WorkPlanItemDto> ToDtoAsync(WorkPlanItem item, CancellationToken cancellationToken)
    {
        var lookups = await support.LoadLookupsAsync(item.Workers, cancellationToken);
        var dto = WorkItemMapper.ToDto(item, lookups.Categories, lookups.Employees);
        await support.FillUpdatedByNamesAsync([dto], cancellationToken);
        return dto;
    }
}