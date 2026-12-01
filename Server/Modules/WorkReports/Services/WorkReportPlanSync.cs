using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Đồng bộ kế hoạch → báo cáo của cùng form (tổ/kíp × tuần), chỉ khi báo cáo đang mở (từ 00:00 T2 tới hạn / mở khóa):
/// - Mỗi dòng kế hoạch có đúng 1 dòng báo cáo (PlanItemId): tạo nếu chưa có (cấp mã báo cáo), cập nhật cột (3)–(11)
///   theo kế hoạch. Phần nhập ở báo cáo (12)–(18), trạng thái hủy giữ nguyên. Ghi chú chỉ chép lúc tạo.
/// - (15) GPLV, (16) 5S của kế hoạch là giá trị mặc định của báo cáo: chép lúc tạo; kế hoạch đổi thì báo cáo đổi theo
///   khi ô báo cáo chưa bị sửa (còn bằng giá trị đã chép lần trước: PlanWorkPermit / PlanFiveS).
/// - Dòng kế hoạch đã xóa: dòng báo cáo chưa có số liệu thì xóa theo; đã có số liệu (dữ liệu cũ) thì thành việc phát sinh.
/// - Vật tư kế hoạch: chép vật tư còn thiếu, cập nhật số lượng KH; vật tư kế hoạch đã xóa thì bỏ (đã nhập SL thực tế →
///   thành vật tư phát sinh).
/// Gọi khi mở lưới / tổng hợp báo cáo và sau mỗi lần ghi kế hoạch. Chỉ ghi khi có khác biệt (không đổi rowVersion vô ích).
/// </summary>
public class WorkReportPlanSync(
    IWorkReportItemRepository reportItemRepository,
    IWorkPlanItemRepository planItemRepository,
    IWorkReportMaterialRepository reportMaterialRepository,
    IWorkPlanMaterialRepository planMaterialRepository,
    IWorkCategoryRepository categoryRepository,
    IWeeklyFormRepository formRepository,
    IWorkReportAbsenceRepository absenceRepository,
    IWorkReportNotifier notifier,
    IUnitOfWork unitOfWork,
    ILogger<WorkReportPlanSync> logger)
{
    private const string Phase = WorkReportPhases.Report;

    /// <summary>1 tiến trình IIS: tuần tự hóa để 2 request mở lưới cùng lúc không tạo trùng dòng.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>
    /// Dòng báo cáo đã có số liệu nhập ở báo cáo (hoặc đã hủy). GPLV / 5S chép từ kế hoạch mà chưa sửa ở báo cáo
    /// không tính.
    /// </summary>
    public static bool HasReportData(WorkReportItem item) => item.IsCancelled || HasEnteredResult(item);

    /// <summary>
    /// Đã nhập phần thực hiện (12)(14)–(17) ở báo cáo. GPLV / 5S còn bằng giá trị chép từ kế hoạch thì chưa tính là nhập.
    /// </summary>
    public static bool HasEnteredResult(WorkReportItem item) =>
        item.ActualMinutes is not null
        || item.ResultPercent is not null
        || !string.Equals(item.WorkPermit, item.PlanWorkPermit, StringComparison.Ordinal)
        || !string.Equals(item.FiveS, item.PlanFiveS, StringComparison.Ordinal)
        || item.Explanation is not null;

    /// <summary>Đồng bộ các form có báo cáo đang mở; có thay đổi thì báo các trang đang xem báo cáo tải lại.</summary>
    public async Task SyncAsync(IEnumerable<WeeklyFormContext> contexts, CancellationToken cancellationToken)
    {
        var forms = contexts
            .Where(x => x.ReportState.IsOpen)
            .Select(x => x.Form)
            .DistinctBy(x => x.Id)
            .ToDictionary(x => x.Id);
        if (forms.Count == 0)
        {
            return;
        }

        IReadOnlySet<int> changed;
        await Gate.WaitAsync(cancellationToken);
        try
        {
            changed = await SyncCoreAsync(forms, cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            // Không làm hỏng thao tác chính (mở lưới / lưu kế hoạch); lần mở lưới sau đồng bộ lại
            logger.LogWarning(ex, "Đồng bộ kế hoạch sang báo cáo lỗi, bỏ qua (form {FormIds})", string.Join(",", forms.Keys));
            return;
        }
        finally
        {
            Gate.Release();
        }

        foreach (var formId in changed)
        {
            await notifier.FormChangedAsync(forms[formId], Phase);
        }
    }

    private async Task<IReadOnlySet<int>> SyncCoreAsync(
        IReadOnlyDictionary<int, WeeklyForm> forms, CancellationToken cancellationToken)
    {
        var formIds = forms.Keys.ToList();
        var planItems = await planItemRepository.GetByFormIdsAsync(formIds, cancellationToken);
        var reportItems = await reportItemRepository.FindPlanLinkedByFormIdsAsync(formIds, cancellationToken);
        var planMaterials = await planMaterialRepository.GetByFormIdsAsync(formIds, cancellationToken);
        var reportMaterials = (await reportMaterialRepository.FindPlanLinkedByFormIdsAsync(formIds, cancellationToken)).ToList();
        var absentWorkers = await LoadAbsentWorkersAsync(forms, planItems, cancellationToken);

        var changed = new HashSet<int>();
        var needCode = new List<WorkReportItem>();

        // ===== Dòng =====
        var reportByPlan = reportItems
            .GroupBy(x => x.PlanItemId!.Value)
            .ToDictionary(g => g.Key, g => g.First());
        var planIds = planItems.Select(x => x.Id).ToHashSet();
        var removedItemIds = new HashSet<int>();

        foreach (var plan in planItems)
        {
            if (!reportByPlan.TryGetValue(plan.Id, out var report))
            {
                report = new WorkReportItem
                {
                    WeeklyFormId = plan.WeeklyFormId,
                    PlanItemId = plan.Id,
                    SortOrder = plan.SortOrder,
                    Note = plan.Note,
                };
                CopyFromPlan(report, plan, absentWorkers);
                reportItemRepository.Add(report);
                reportByPlan[plan.Id] = report;
                needCode.Add(report);
                changed.Add(plan.WeeklyFormId);
                continue;
            }

            var oldCategoryId = report.WorkCategoryId;
            if (CopyFromPlan(report, plan, absentWorkers))
            {
                changed.Add(plan.WeeklyFormId);
                if (report.WorkCategoryId != oldCategoryId)
                {
                    // Kế hoạch đổi đầu mục → dòng báo cáo nhận mã mới theo đầu mục mới
                    needCode.Add(report);
                }
            }
        }

        foreach (var orphan in reportItems.Where(x => !planIds.Contains(x.PlanItemId!.Value)))
        {
            if (HasReportData(orphan))
            {
                // Dữ liệu cũ (kế hoạch bị xóa sau khi đã nhập báo cáo): giữ lại thành việc phát sinh
                orphan.PlanItemId = null;
            }
            else
            {
                reportItemRepository.Remove(orphan);
                removedItemIds.Add(orphan.Id);
                foreach (var material in await reportMaterialRepository.FindByItemIdsAsync([orphan.Id], cancellationToken))
                {
                    reportMaterialRepository.Remove(material);
                    reportMaterials.Remove(material);
                }
            }

            changed.Add(orphan.WeeklyFormId);
        }

        // ===== Vật tư =====
        var reportByPlanMaterial = reportMaterials
            .GroupBy(x => x.PlanMaterialId!.Value)
            .ToDictionary(g => g.Key, g => g.First());
        var planMaterialIds = planMaterials.Select(x => x.Id).ToHashSet();

        foreach (var planMaterial in planMaterials)
        {
            if (!reportByPlan.TryGetValue(planMaterial.WorkPlanItemId, out var report))
            {
                continue;
            }

            if (!reportByPlanMaterial.TryGetValue(planMaterial.Id, out var material))
            {
                reportMaterialRepository.Add(new WorkReportMaterial
                {
                    WeeklyFormId = planMaterial.WeeklyFormId,
                    WorkReportItem = report,
                    PlanMaterialId = planMaterial.Id,
                    PlannedQuantity = planMaterial.Quantity,
                    MaterialCode = planMaterial.MaterialCode,
                    MaterialName = planMaterial.MaterialName,
                    Uom = planMaterial.Uom,
                    UsageDate = planMaterial.UsageDate,
                    MaterialPurposeId = planMaterial.MaterialPurposeId,
                    Note = planMaterial.Note,
                });
                changed.Add(planMaterial.WeeklyFormId);
                continue;
            }

            if (material.PlannedQuantity != planMaterial.Quantity)
            {
                material.PlannedQuantity = planMaterial.Quantity;
                changed.Add(material.WeeklyFormId);
            }

            if (report.Id != 0 && material.WorkReportItemId != report.Id)
            {
                // Vật tư kế hoạch chuyển sang dòng kế hoạch khác
                material.WorkReportItemId = report.Id;
                changed.Add(material.WeeklyFormId);
            }
        }

        foreach (var material in reportMaterials.Where(x => !planMaterialIds.Contains(x.PlanMaterialId!.Value)))
        {
            if (removedItemIds.Contains(material.WorkReportItemId))
            {
                continue;
            }

            if (material.ActualQuantity is null)
            {
                reportMaterialRepository.Remove(material);
            }
            else
            {
                material.PlanMaterialId = null;
            }

            changed.Add(material.WeeklyFormId);
        }

        if (changed.Count == 0)
        {
            return changed;
        }

        var categories = needCode.Count == 0
            ? new Dictionary<int, WorkCategory>()
            : (await categoryRepository.GetListAsync(includeInactive: true, cancellationToken)).ToDictionary(x => x.Id);
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Cấp mã báo cáo theo thứ tự đầu mục rồi mã kế hoạch (giống thứ tự trên bảng)
            foreach (var item in needCode
                         .OrderBy(x => x.WeeklyFormId)
                         .ThenBy(x => categories.GetValueOrDefault(x.WorkCategoryId)?.SortOrder ?? int.MaxValue)
                         .ThenBy(x => x.WorkCategoryId)
                         .ThenBy(x => x.SortOrder))
            {
                var seq = await formRepository.NextCodeSeqAsync(item.WeeklyFormId, Phase, item.WorkCategoryId, ct);
                item.CodeSeq = seq;
                item.Code = WeeklyFormRules.BuildCode(
                    forms[item.WeeklyFormId].CodePrefix,
                    categories.GetValueOrDefault(item.WorkCategoryId)?.CodeSuffix ?? string.Empty,
                    seq);
            }
        }, cancellationToken);

        return changed;
    }

    /// <summary>Chép cột (3)–(11) của kế hoạch sang dòng báo cáo; true nếu có thay đổi.</summary>
    /// <summary>
    /// "Cả tổ" của kế hoạch: người vắng (tab Nhân sự tổ) mọi ngày làm trong khoảng của dòng → (PlanItemId, EmployeeId).
    /// </summary>
    private async Task<IReadOnlySet<(int PlanItemId, int EmployeeId)>> LoadAbsentWorkersAsync(
        IReadOnlyDictionary<int, WeeklyForm> forms, IReadOnlyList<WorkPlanItem> planItems,
        CancellationToken cancellationToken)
    {
        var wholeItems = planItems.Where(x => x.IsWholeUnit && x.Workers.Count > 0).ToList();
        if (wholeItems.Count == 0)
        {
            return new HashSet<(int, int)>();
        }

        var employeeIds = wholeItems.SelectMany(x => x.Workers)
            .Where(x => x.EmployeeId is not null).Select(x => x.EmployeeId!.Value).Distinct().ToList();
        var absences = await absenceRepository.GetByEmployeesAsync(
            employeeIds, wholeItems.Min(x => x.StartDate), wholeItems.Max(x => x.EndDate), cancellationToken);
        if (absences.Count == 0)
        {
            return new HashSet<(int, int)>();
        }

        var byEmployee = absences
            .GroupBy(x => x.EmployeeId)
            .ToDictionary(x => x.Key, x => (IReadOnlySet<DateOnly>)x.Select(a => a.AbsenceDate).ToHashSet());
        var result = new HashSet<(int, int)>();
        foreach (var item in wholeItems)
        {
            var isShift = forms.TryGetValue(item.WeeklyFormId, out var form) && WorkAttendanceCalculator.IsShift(form.LaborType);
            foreach (var employeeId in item.Workers.Where(x => x.EmployeeId is not null).Select(x => x.EmployeeId!.Value))
            {
                if (byEmployee.TryGetValue(employeeId, out var dates)
                    && WorkAttendanceCalculator.IsAbsentWholeRange(dates, item.StartDate, item.EndDate, isShift))
                {
                    result.Add((item.Id, employeeId));
                }
            }
        }

        return result;
    }

    private static bool CopyFromPlan(
        WorkReportItem report, WorkPlanItem plan, IReadOnlySet<(int PlanItemId, int EmployeeId)> absentWorkers)
    {
        var changed = false;

        void Set<T>(T current, T value, Action<T> assign)
        {
            if (!EqualityComparer<T>.Default.Equals(current, value))
            {
                assign(value);
                changed = true;
            }
        }

        Set(report.WorkCategoryId, plan.WorkCategoryId, v => report.WorkCategoryId = v);
        Set(report.EquipmentId, plan.EquipmentId, v => report.EquipmentId = v);
        Set(report.EquipmentCode, plan.EquipmentCode, v => report.EquipmentCode = v);
        Set(report.EquipmentName, plan.EquipmentName, v => report.EquipmentName = v);
        Set(report.Description, plan.Description, v => report.Description = v);
        Set(report.StartDate, plan.StartDate, v => report.StartDate = v);
        Set(report.EndDate, plan.EndDate, v => report.EndDate = v);
        Set(report.IsWholeUnit, plan.IsWholeUnit, v => report.IsWholeUnit = v);
        Set(report.PlannedMinutes, plan.PlannedMinutes, v => report.PlannedMinutes = v);

        // (15) GPLV, (16) 5S: giá trị mặc định từ kế hoạch; ô báo cáo đã sửa (khác giá trị chép lần trước) thì giữ
        if (string.Equals(report.WorkPermit, report.PlanWorkPermit, StringComparison.Ordinal))
        {
            Set(report.WorkPermit, plan.WorkPermit, v => report.WorkPermit = v);
        }

        if (string.Equals(report.FiveS, report.PlanFiveS, StringComparison.Ordinal))
        {
            Set(report.FiveS, plan.FiveS, v => report.FiveS = v);
        }

        Set(report.PlanWorkPermit, plan.WorkPermit, v => report.PlanWorkPermit = v);
        Set(report.PlanFiveS, plan.FiveS, v => report.PlanFiveS = v);

        if (!report.WholeGroups.Select(x => (x.OrgUnitId, x.Name))
                .SequenceEqual(plan.WholeGroups.Select(x => (x.OrgUnitId, x.Name))))
        {
            report.WholeGroups = plan.WholeGroups
                .Select(x => new WorkItemGroup { OrgUnitId = x.OrgUnitId, Name = x.Name })
                .ToList();
            changed = true;
        }

        // KTV phụ trách: theo dòng kế hoạch (dòng kế hoạch cũ chưa lưu KTV thì để trống = KTV của tổ/kíp)
        if (!report.Engineers.Select(x => (x.EmployeeId, x.FullName))
                .SequenceEqual(plan.Engineers.Select(x => (x.EmployeeId, x.FullName))))
        {
            report.Engineers = plan.Engineers
                .Select(x => new WorkItemEngineer { EmployeeId = x.EmployeeId, FullName = x.FullName })
                .ToList();
            changed = true;
        }

        var workers = plan.Workers
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .Select(x => (x.EmployeeId, x.DisplayName))
            .ToList();

        // "Cả tổ": báo cáo trừ người vắng mọi ngày làm của dòng (còn ít nhất 1 người)
        if (plan.IsWholeUnit)
        {
            var present = workers
                .Where(x => x.EmployeeId is not { } id || !absentWorkers.Contains((plan.Id, id)))
                .ToList();
            if (present.Count > 0)
            {
                workers = present;
            }
        }
        var currentWorkers = report.Workers
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .Select(x => (x.EmployeeId, x.DisplayName))
            .ToList();
        if (!currentWorkers.SequenceEqual(workers))
        {
            WorkItemSupport.SetWorkers(report, workers, () => new WorkReportItemWorker());
            changed = true;
        }

        // (8) Số người nhập tay (kế hoạch chưa ghi tên)
        if (report.ManualWorkerCount != plan.ManualWorkerCount)
        {
            report.ManualWorkerCount = plan.ManualWorkerCount;
            changed = true;
        }

        return changed;
    }
}