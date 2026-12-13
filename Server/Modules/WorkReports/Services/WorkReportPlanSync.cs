using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Đồng bộ kế hoạch → báo cáo của cùng form (tổ/kíp × tuần), chỉ khi báo cáo đang mở (từ hạn kế hoạch tới hạn báo cáo /
/// mở khóa):
/// - Mỗi dòng kế hoạch có đúng 1 dòng báo cáo (PlanItemId): tạo nếu chưa có (cấp mã báo cáo), cập nhật cột (3)–(11)
///   theo kế hoạch. Phần nhập ở báo cáo (12)–(18) giữ nguyên. Ghi chú chỉ chép lúc tạo.
/// - (8)(9): "Cả tổ" luôn theo kế hoạch (trừ người vắng). Còn lại kỹ sư chọn lại người ở báo cáo (đúng số người kế hoạch);
///   kế hoạch đổi người / số người (PlanWorkersKey khác) thì báo cáo lấy lại theo kế hoạch.
/// - (15) GPLV, (16) 5S của kế hoạch là giá trị mặc định của báo cáo: chép lúc tạo; kế hoạch đổi thì báo cáo đổi theo
///   khi ô báo cáo chưa bị sửa (còn bằng giá trị đã chép lần trước: PlanWorkPermit / PlanFiveS).
/// - Dòng kế hoạch đã xóa: dòng báo cáo chưa có số liệu thì xóa theo; đã có số liệu (dữ liệu cũ) thì thành việc phát sinh.
/// - 07/12/2026: dòng báo cáo đã sửa (3)–(10) (IsPlanEdited) chỉ còn theo kế hoạch (11) giờ KH, GPLV / 5S mặc định; mã báo
///   cáo cấp như việc phát sinh. Dòng báo cáo người dùng đã xóa thì không tạo lại (kế hoạch giữ nguyên).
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

    /// <summary>
    /// Khi mở lưới / tổng hợp / nhân sự (chỉ đọc): form đã đồng bộ trong khoảng này và không có gì đổi thì bỏ qua.
    /// Mọi lần ghi kế hoạch / vật tư KH / vắng đều đánh dấu đổi, nên khoảng này chỉ là lưới an toàn (vd sửa DB tay).
    /// </summary>
    private static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(2);

    /// <summary>
    /// 1 tiến trình IIS (Maximum Worker Processes = 1): khóa theo (xưởng, tuần) để 2 request cùng form không tạo trùng
    /// dòng; xưởng / tuần khác không phải chờ nhau (03/12/2026, trước là 1 khóa chung cả server).
    /// </summary>
    private static readonly ConcurrentDictionary<(int WorkshopId, int WeekId), SemaphoreSlim> Gates = new();

    /// <summary>Phiên bản thay đổi của từng form (tăng khi đánh dấu đổi).</summary>
    private static readonly ConcurrentDictionary<int, long> Versions = new();

    /// <summary>Lần đồng bộ xong gần nhất của form: thời điểm + phiên bản form + phiên bản chung lúc bắt đầu đồng bộ.</summary>
    private static readonly ConcurrentDictionary<int, (DateTime At, long Version, long GlobalVersion)> Synced = new();

    /// <summary>Phiên bản chung: tăng khi thay đổi có thể ảnh hưởng mọi form (vd tick vắng).</summary>
    private static long _globalVersion;

    /// <summary>Đánh dấu form cần đồng bộ lại ở lần mở tiếp theo.</summary>
    public static void MarkChanged(IEnumerable<int> formIds)
    {
        foreach (var formId in formIds)
        {
            Versions.AddOrUpdate(formId, 1, (_, version) => version + 1);
        }
    }

    /// <summary>Đánh dấu mọi form cần đồng bộ lại (thay đổi không gắn với 1 form, vd người vắng).</summary>
    public static void MarkAllChanged() => Interlocked.Increment(ref _globalVersion);

    private static bool IsFresh(int formId, DateTime now) =>
        Synced.TryGetValue(formId, out var synced)
        && now - synced.At < FreshFor
        && synced.Version == Versions.GetValueOrDefault(formId)
        && synced.GlobalVersion == Interlocked.Read(ref _globalVersion);

    /// <summary>
    /// Dòng báo cáo đã có số liệu nhập ở báo cáo. GPLV / 5S chép từ kế hoạch mà chưa sửa ở báo cáo không tính.
    /// </summary>
    public static bool HasReportData(WorkReportItem item) => HasEnteredResult(item) || item.IsPlanEdited;

    /// <summary>
    /// Đã nhập phần thực hiện (9) (chọn lại người), (12)(14)–(17) ở báo cáo. GPLV / 5S còn bằng giá trị chép từ kế hoạch
    /// thì chưa tính là nhập.
    /// </summary>
    public static bool HasEnteredResult(WorkReportItem item) =>
        item.ActualMinutes is not null
        || item.ResultPercent is not null
        || !string.Equals(item.WorkPermit, item.PlanWorkPermit, StringComparison.Ordinal)
        || !string.Equals(item.FiveS, item.PlanFiveS, StringComparison.Ordinal)
        || item.Explanation is not null
        || HasEditedWorkers(item);

    /// <summary>
    /// Sau khi ghi kế hoạch / vật tư kế hoạch: đánh dấu đổi rồi đồng bộ ngay các form có báo cáo đang mở; có thay đổi
    /// thì báo các trang đang xem báo cáo tải lại.
    /// </summary>
    public Task SyncAsync(IEnumerable<WeeklyFormContext> contexts, CancellationToken cancellationToken)
    {
        var list = contexts.ToList();
        // Cả form báo cáo chưa mở: lúc mở (hoặc được mở khóa) phải đồng bộ lại
        MarkChanged(list.Select(x => x.Form.Id));
        return SyncCoreLockedAsync(list, onlyStale: false, cancellationToken);
    }

    /// <summary>
    /// Khi mở lưới / tổng hợp / nhân sự báo cáo: chỉ đồng bộ form có thay đổi từ lần trước (hoặc quá
    /// <see cref="FreshFor"/>). Nhiều người cùng tải lại sau 1 lần lưu thì chỉ người đầu đồng bộ, còn lại bỏ qua ngay.
    /// </summary>
    public Task SyncForReadAsync(IEnumerable<WeeklyFormContext> contexts, CancellationToken cancellationToken) =>
        SyncCoreLockedAsync(contexts.ToList(), onlyStale: true, cancellationToken);

    private async Task SyncCoreLockedAsync(
        IReadOnlyList<WeeklyFormContext> contexts, bool onlyStale, CancellationToken cancellationToken)
    {
        var open = contexts
            .Where(x => x.ReportState.IsOpen)
            .Select(x => x.Form)
            .DistinctBy(x => x.Id)
            .ToList();
        if (onlyStale)
        {
            var now = DateTime.UtcNow;
            open = open.Where(x => !IsFresh(x.Id, now)).ToList();
        }

        if (open.Count == 0)
        {
            return;
        }

        // Khóa theo thứ tự cố định để 2 request nhiều (xưởng, tuần) không chờ vòng nhau
        var gates = open
            .Select(x => (x.WorkshopId, WeekId: x.WorkWeekId))
            .Distinct()
            .OrderBy(x => x.WorkshopId).ThenBy(x => x.WeekId)
            .Select(key => Gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1)))
            .ToList();
        var entered = new List<SemaphoreSlim>();
        IReadOnlySet<int> changed;
        Dictionary<int, WeeklyForm> forms;
        try
        {
            foreach (var gate in gates)
            {
                await gate.WaitAsync(cancellationToken);
                entered.Add(gate);
            }

            // Trong lúc chờ khóa, request khác có thể vừa đồng bộ xong các form này
            var startedAt = DateTime.UtcNow;
            forms = (onlyStale ? open.Where(x => !IsFresh(x.Id, startedAt)) : open).ToDictionary(x => x.Id);
            if (forms.Count == 0)
            {
                return;
            }

            // Ghi nhận phiên bản trước khi đọc dữ liệu: thay đổi xảy ra trong lúc đồng bộ → lần sau vẫn đồng bộ lại
            var globalVersion = Interlocked.Read(ref _globalVersion);
            var versions = forms.Keys.ToDictionary(x => x, x => Versions.GetValueOrDefault(x));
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

            foreach (var (formId, version) in versions)
            {
                Synced[formId] = (startedAt, version, globalVersion);
            }
        }
        finally
        {
            foreach (var gate in entered)
            {
                gate.Release();
            }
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
        // Form cá nhân "Hằng ngày" (13/12/2026): giờ KH báo cáo trừ ngày vắng của người thực hiện
        var personalPlanned = await LoadPersonalPlannedAsync(planItems, cancellationToken);
        // Dòng báo cáo người dùng đã xóa (07/12/2026): không tạo lại
        var deletedPlanIds = await reportItemRepository.GetDeletedPlanItemIdsAsync(formIds, cancellationToken);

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
                if (deletedPlanIds.Contains(plan.Id))
                {
                    continue;
                }

                report = new WorkReportItem
                {
                    WeeklyFormId = plan.WeeklyFormId,
                    PlanItemId = plan.Id,
                    SortOrder = plan.SortOrder,
                    Note = plan.Note,
                };
                CopyFromPlan(report, plan, absentWorkers, personalPlanned);
                reportItemRepository.Add(report);
                reportByPlan[plan.Id] = report;
                needCode.Add(report);
                changed.Add(plan.WeeklyFormId);
                continue;
            }

            var oldCategoryId = report.WorkCategoryId;
            if (CopyFromPlan(report, plan, absentWorkers, personalPlanned))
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
                // Dữ liệu cũ (kế hoạch bị xóa sau khi đã nhập / sửa báo cáo): giữ lại thành việc phát sinh
                orphan.PlanItemId = null;
                orphan.IsPlanEdited = false;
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
                    MaterialPurposeText = planMaterial.MaterialPurposeText,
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

        // ===== Mã báo cáo theo mã kế hoạch (05/12/2026) =====
        // Dòng kế hoạch dùng chung 1 mã (việc làm tiếp nhiều ngày) → các dòng báo cáo tương ứng cũng dùng chung 1 mã báo cáo.
        var newCodeGroups = GroupReportCodes(reportByPlan.Values, planItems, needCode, changed);

        if (changed.Count == 0)
        {
            return changed;
        }

        var categories = newCodeGroups.Count == 0
            ? new Dictionary<int, WorkCategory>()
            : (await categoryRepository.GetListAsync(includeInactive: true, cancellationToken)).ToDictionary(x => x.Id);
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Cấp mã báo cáo theo thứ tự đầu mục rồi mã kế hoạch (giống thứ tự trên bảng); 1 nhóm dùng chung 1 số
            foreach (var group in newCodeGroups
                         .OrderBy(x => x[0].WeeklyFormId)
                         .ThenBy(x => categories.GetValueOrDefault(x[0].WorkCategoryId)?.SortOrder ?? int.MaxValue)
                         .ThenBy(x => x[0].WorkCategoryId)
                         .ThenBy(x => x.Min(item => item.SortOrder)))
            {
                var first = group[0];
                var seq = await formRepository.NextCodeSeqAsync(first.WeeklyFormId, Phase, first.WorkCategoryId, ct);
                var code = WeeklyFormRules.BuildCode(
                    forms[first.WeeklyFormId].CodePrefix,
                    categories.GetValueOrDefault(first.WorkCategoryId)?.CodeSuffix ?? string.Empty,
                    seq);
                foreach (var item in group)
                {
                    item.CodeSeq = seq;
                    item.Code = code;
                }
            }
        }, cancellationToken);

        return changed;
    }

    /// <summary>
    /// Nhóm dòng báo cáo lấy từ kế hoạch theo (form, mã kế hoạch, đầu mục): mọi dòng trong nhóm dùng chung 1 mã báo cáo.
    /// Nhóm giữ mã báo cáo đang dùng nhiều nhất của các thành viên (chưa nhóm nào khác giữ; dòng vừa đổi đầu mục không
    /// mang mã cũ theo); thành viên khác mã thì đổi theo (đánh dấu form đã đổi). Nhóm chưa có mã dùng được → trả về để cấp
    /// mã mới (trong transaction). Kế hoạch tách 1 dòng ra mã khác → dòng báo cáo đó sang nhóm mới, nhận mã mới.
    /// </summary>
    private static List<List<WorkReportItem>> GroupReportCodes(
        IEnumerable<WorkReportItem> reports,
        IReadOnlyList<WorkPlanItem> planItems,
        IReadOnlyCollection<WorkReportItem> needCode,
        HashSet<int> changed)
    {
        var planById = planItems.ToDictionary(x => x.Id);
        // Dòng có sẵn vừa đổi đầu mục: mã cũ (theo đầu mục cũ) không dùng làm mã nhóm
        var categoryChanged = needCode.Where(x => !string.IsNullOrEmpty(x.Code)).ToHashSet();
        var newCodeGroups = new List<List<WorkReportItem>>();
        foreach (var formReports in reports
                     .Where(x => !x.IsDeleted && !x.IsPlanEdited && x.PlanItemId is { } planId && planById.ContainsKey(planId))
                     .GroupBy(x => x.WeeklyFormId))
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var groups = formReports
                .GroupBy(x => (Code: planById[x.PlanItemId!.Value].Code.Trim().ToUpperInvariant(), x.WorkCategoryId))
                .OrderBy(g => g.Min(x => planById[x.PlanItemId!.Value].CodeSeq))
                .ThenBy(g => g.Key.Code, StringComparer.Ordinal);
            foreach (var group in groups)
            {
                var members = group.ToList();
                var keep = members
                    .Where(x => !string.IsNullOrEmpty(x.Code) && !categoryChanged.Contains(x) && !used.Contains(x.Code))
                    .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(g => g.Count())
                    .ThenBy(g => g.Min(x => x.CodeSeq))
                    .Select(g => g.First())
                    .FirstOrDefault();
                if (keep is null)
                {
                    newCodeGroups.Add(members);
                    foreach (var member in members)
                    {
                        changed.Add(member.WeeklyFormId);
                    }

                    continue;
                }

                used.Add(keep.Code);
                foreach (var member in members.Where(x =>
                             !string.Equals(x.Code, keep.Code, StringComparison.OrdinalIgnoreCase) || x.CodeSeq != keep.CodeSeq))
                {
                    member.Code = keep.Code;
                    member.CodeSeq = keep.CodeSeq;
                    changed.Add(member.WeeklyFormId);
                }
            }
        }

        return newCodeGroups;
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

    /// <summary>
    /// Form cá nhân, dòng "Hằng ngày": giờ KH = phút/ngày × (T2–T7 trừ ngày vắng của người thực hiện) theo ngày vắng hiện
    /// tại (KS tick vắng ở tab Nhân sự → lần đồng bộ sau tính lại).
    /// </summary>
    private async Task<IReadOnlyDictionary<int, decimal?>> LoadPersonalPlannedAsync(
        IReadOnlyList<WorkPlanItem> planItems, CancellationToken cancellationToken)
    {
        // Chỉ dòng cũ còn lưu phút/ngày; từ 13/12/2026 người nhập tự ghi tổng phút (MinutesPerDay = null) → chép nguyên KH
        var daily = planItems
            .Where(x => x.DayMode == WorkDayModes.Daily && x.MinutesPerDay != null && x.Engineers.Count > 0)
            .ToList();
        if (daily.Count == 0)
        {
            return new Dictionary<int, decimal?>();
        }

        var employeeIds = daily.Select(x => x.Engineers[0].EmployeeId).Distinct().ToList();
        var absences = await absenceRepository.GetByEmployeesAsync(
            employeeIds, daily.Min(x => x.StartDate), daily.Max(x => x.EndDate), cancellationToken);
        var byEmployee = absences
            .GroupBy(x => x.EmployeeId)
            .ToDictionary(x => x.Key, x => (IReadOnlySet<DateOnly>)x.Select(a => a.AbsenceDate).ToHashSet());

        return daily.ToDictionary(
            x => x.Id,
            x => WorkItemSupport.PersonalPlannedMinutes(
                x.MinutesPerDay,
                WorkItemSupport.PersonalDayCount(
                    x.DayMode, x.WorkDates, x.StartDate,
                    byEmployee.GetValueOrDefault(x.Engineers[0].EmployeeId) ?? new HashSet<DateOnly>())));
    }

    private static bool CopyFromPlan(
        WorkReportItem report, WorkPlanItem plan, IReadOnlySet<(int PlanItemId, int EmployeeId)> absentWorkers,
        IReadOnlyDictionary<int, decimal?> personalPlanned)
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

        // Form cá nhân "Hằng ngày": giờ KH trừ ngày vắng hiện tại
        Set(report.PlannedMinutes,
            personalPlanned.TryGetValue(plan.Id, out var personal) ? personal : plan.PlannedMinutes,
            v => report.PlannedMinutes = v);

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

        // Đã sửa (3)–(10) ở báo cáo (07/12/2026): các cột này thuộc báo cáo, không chép lại từ kế hoạch
        if (report.IsPlanEdited)
        {
            return changed;
        }

        Set(report.WorkCategoryId, plan.WorkCategoryId, v => report.WorkCategoryId = v);
        Set(report.EquipmentId, plan.EquipmentId, v => report.EquipmentId = v);
        Set(report.EquipmentCode, plan.EquipmentCode, v => report.EquipmentCode = v);
        Set(report.EquipmentName, plan.EquipmentName, v => report.EquipmentName = v);
        Set(report.Description, plan.Description, v => report.Description = v);
        Set(report.StartDate, plan.StartDate, v => report.StartDate = v);
        Set(report.EndDate, plan.EndDate, v => report.EndDate = v);
        Set(report.IsWholeUnit, plan.IsWholeUnit, v => report.IsWholeUnit = v);

        // Form cá nhân (13/12/2026): kiểu ngày, phút mỗi ngày, các ngày làm
        Set(report.DayMode, plan.DayMode, v => report.DayMode = v);
        Set(report.MinutesPerDay, plan.MinutesPerDay, v => report.MinutesPerDay = v);
        if ((report.WorkDates is null) != (plan.WorkDates is null)
            || !(report.WorkDates ?? []).SequenceEqual(plan.WorkDates ?? []))
        {
            report.WorkDates = plan.WorkDates?.ToList();
            changed = true;
        }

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

        var planWorkers = plan.Workers
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .Select(x => (x.EmployeeId, x.DisplayName))
            .ToList();
        var planKey = WorkersKey(plan.IsWholeUnit, planWorkers, plan.ManualWorkerCount);

        if (plan.IsWholeUnit)
        {
            // "Cả tổ": luôn theo kế hoạch, báo cáo trừ người vắng mọi ngày làm của dòng (còn ít nhất 1 người)
            var present = planWorkers
                .Where(x => x.EmployeeId is not { } id || !absentWorkers.Contains((plan.Id, id)))
                .ToList();
            SetReportWorkers(present.Count > 0 ? present : planWorkers, plan.ManualWorkerCount);
        }
        else if (report.PlanWorkersKey != planKey)
        {
            // Lần đầu / kế hoạch đổi người hoặc số người → lấy lại theo kế hoạch (bỏ người kỹ sư đã chọn ở báo cáo).
            // (8) của báo cáo = số người phải chọn: số tên kế hoạch hoặc số nhập tay.
            SetReportWorkers(planWorkers, planWorkers.Count > 0 ? planWorkers.Count : plan.ManualWorkerCount);
        }

        // Kế hoạch không đổi người: giữ người kỹ sư đã chọn lại ở báo cáo
        Set(report.PlanWorkersKey, planKey, v => report.PlanWorkersKey = v);
        return changed;

        void SetReportWorkers(List<(int? EmployeeId, string DisplayName)> workers, int? manualCount)
        {
            var currentWorkers = report.Workers
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
                .Select(x => (x.EmployeeId, x.DisplayName))
                .ToList();
            if (!currentWorkers.SequenceEqual(workers))
            {
                WorkItemSupport.SetWorkers(report, workers, () => new WorkReportItemWorker());
                changed = true;
            }

            Set(report.ManualWorkerCount, manualCount, v => report.ManualWorkerCount = v);
        }
    }

    /// <summary>
    /// Dấu (8)(9) để biết kế hoạch đổi người / số người, hoặc người ở báo cáo khác bản chép từ kế hoạch:
    /// SHA-256 của "Cả tổ" + danh sách (Id nhân viên / tên tự do) + số người nhập tay (chỉ khi chưa có tên).
    /// </summary>
    public static string WorkersKey(
        bool isWholeUnit, IReadOnlyList<(int? EmployeeId, string DisplayName)> workers, int? manualCount)
    {
        var text = $"{(isWholeUnit ? 1 : 0)}|{(workers.Count == 0 ? manualCount : null)}|"
                   + string.Join(";", workers.Select(x => x.EmployeeId is { } id ? $"e{id}" : $"n:{x.DisplayName}"));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>Dòng từ kế hoạch (không "Cả tổ") mà kỹ sư đã chọn lại người thực hiện ở báo cáo.</summary>
    public static bool HasEditedWorkers(WorkReportItem item)
    {
        if (item.PlanItemId is null || item.IsWholeUnit || item.PlanWorkersKey is null)
        {
            return false;
        }

        var workers = item.Workers
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .Select(x => (x.EmployeeId, x.DisplayName))
            .ToList();
        return WorkersKey(false, workers, item.ManualWorkerCount) != item.PlanWorkersKey;
    }
}