using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Modules.Employees.Services.Interfaces;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Exceptions;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Form tuần: tạo / cập nhật thông tin chụp, quyền + trạng thái giai đoạn, mở khóa, khung lưới và Tổng hợp của xưởng
/// (dòng của từng giai đoạn do WorkPlanService / WorkReportService nạp).
/// Thông tin chụp cập nhật theo hiện tại khi báo cáo còn mở, cố định khi đã khóa báo cáo;
/// tiền tố chỉ đổi khi form chưa cấp mã nào (mã trong 1 form luôn cùng tiền tố).
/// </summary>
public class WeeklyFormService(
    IWeeklyFormRepository formRepository,
    IWorkReportUnitRepository unitRepository,
    IWorkWeekRepository weekRepository,
    IWorkReportSettingRepository settingRepository,
    IWorkCategoryRepository categoryRepository,
    IWorkWeekService weekService,
    IWorkReportScopeService scopeService,
    IWorkReportUnitSyncService unitSyncService,
    IWorkReportNotifier notifier,
    IOrgTreeProvider orgTreeProvider,
    IEmployeeService employeeService,
    IWorkerOptionService workerOptionService,
    IWorkReportAbsenceRepository absenceRepository,
    IUnitOfWork unitOfWork,
    ILogger<WeeklyFormService> logger) : IWeeklyFormService
{
    private const string FormNotFoundMessage = "Không tìm thấy form báo cáo.";
    private const int EngineerNamesMaxLength = 500;
    private const int MaxUnlockDays = 30;

    /// <summary>
    /// Mở lưới / tổng hợp (03/12/2026): đồng bộ tổ/kíp theo sơ đồ + form (KTV, quân số, tên tổ…) của 1 (xưởng, tuần)
    /// tối đa 1 lần trong khoảng này. Thay đổi trong module (tổ/kíp, KTV, cài đặt, hạn) gọi <see cref="MarkFormsChanged"/>
    /// để áp ngay; thay đổi sơ đồ / phân công ở module khác áp sau tối đa khoảng này.
    /// </summary>
    private static readonly TimeSpan FormSyncFreshFor = TimeSpan.FromMinutes(3);

    private static readonly ConcurrentDictionary<(int WorkshopId, int WeekId), (DateTime At, long Version)> FormSynced = new();

    private static long _formSyncVersion;

    /// <summary>Lần mở lưới / tổng hợp tiếp theo đồng bộ lại tổ/kíp + form (mọi xưởng, mọi tuần).</summary>
    public static void MarkFormsChanged() => Interlocked.Increment(ref _formSyncVersion);

    private static bool IsFormSyncFresh((int WorkshopId, int WeekId) key) =>
        FormSynced.TryGetValue(key, out var synced)
        && DateTime.UtcNow - synced.At < FormSyncFreshFor
        && synced.Version == Interlocked.Read(ref _formSyncVersion);

    public async Task SyncFormsAsync(IReadOnlyCollection<int>? unitIds, CancellationToken cancellationToken)
    {
        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);
        var currentMonday = WorkWeekCalculator.GetMonday(today);

        await weekService.EnsureWeeksAsync(currentMonday.AddDays(-7), 3, cancellationToken);
        var weeks = await weekRepository.GetByStartDateRangeAsync(
            currentMonday.AddDays(-7), currentMonday.AddDays(7), cancellationToken);

        var units = (await unitRepository.GetListAsync(includeInactive: true, cancellationToken))
            .Where(x => unitIds is null || unitIds.Contains(x.Id))
            .ToList();
        if (units.Count == 0 || weeks.Count == 0)
        {
            return;
        }

        var unitIdList = units.Select(x => x.Id).ToList();
        var tree = await orgTreeProvider.GetAsync(cancellationToken);
        var setting = await settingRepository.GetAsync(cancellationToken);
        var engineerNames = await GetEngineerNamesAsync(unitIdList, weeks, cancellationToken);
        // Quân số theo sơ đồ (chụp vào form như tên tổ, KTV)
        var memberCounts = await workerOptionService.GetMemberCountsAsync(
            units.Where(x => x.IsActive).ToList(), cancellationToken);

        var forms = await formRepository.FindByWeeksAsync(
            weeks.Select(x => x.Id).ToList(), unitIdList, cancellationToken);
        var existingIds = forms.Select(x => x.Id).ToList();
        var formIdsWithCodes = (await formRepository.GetFormIdsWithCodesAsync(existingIds, cancellationToken)).ToHashSet();
        var formIdsWithItems = (await formRepository.GetFormIdsWithItemsAsync(existingIds, cancellationToken)).ToHashSet();

        var added = new List<WeeklyForm>();
        foreach (var unit in units)
        {
            var orgUnit = tree.Get(unit.OrgUnitId);
            var workshop = tree.GetWorkshop(unit.OrgUnitId);
            var isUsable = unit.IsActive && orgUnit?.IsActive == true && workshop is not null;

            foreach (var week in weeks)
            {
                // KTV của form = mọi người phụ trách trong tuần đó (đổi người giữa tuần → "B, C")
                var names = engineerNames.GetValueOrDefault((unit.Id, week.Id));
                var form = forms.FirstOrDefault(x => x.WorkReportUnitId == unit.Id && x.WorkWeekId == week.Id);
                if (form is null)
                {
                    if (isUsable && IsReportStillOpen(week, workshop!.Id, now))
                    {
                        form = new WeeklyForm { WorkReportUnitId = unit.Id, WorkWeekId = week.Id };
                        ApplySnapshot(form, unit, workshop.Id, names, setting, updatePrefix: true);
                        form.MemberCount = memberCounts.GetValueOrDefault(unit.Id);
                        formRepository.Add(form);
                        added.Add(form);
                    }

                    continue;
                }

                if (!IsReportStillOpen(week, form.WorkshopId, now))
                {
                    // Tuần đã khóa (quá hạn báo cáo, kể cả khi admin mở khóa lại để sửa số liệu): giữ nguyên form
                    // và thông tin đã chụp; thêm / sửa / ngừng dùng / xóa đơn vị chỉ áp từ tuần còn mở trở đi
                    continue;
                }

                if (!isUsable)
                {
                    // Đơn vị ngừng dùng: bỏ form trống của mọi tuần còn mở (kể cả tuần đang chạy); form đã có dữ liệu giữ nguyên
                    if (!formIdsWithItems.Contains(form.Id))
                    {
                        formRepository.Remove(form);
                    }

                    continue;
                }

                ApplySnapshot(form, unit, workshop!.Id, names, setting, updatePrefix: !formIdsWithCodes.Contains(form.Id));
                if (memberCounts.TryGetValue(unit.Id, out var memberCount) && form.MemberCount != memberCount)
                {
                    form.MemberCount = memberCount;
                }
            }
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            if (added.Count > 0)
            {
                logger.LogInformation("Đã tạo {Count} form báo cáo tuần", added.Count);
            }
        }
        catch (DbUpdateException ex) when (added.Count > 0)
        {
            // Request khác vừa tạo cùng form (trùng đơn vị + tuần): bỏ form vừa thêm, lưu lại phần cập nhật
            logger.LogWarning(ex, "Form báo cáo tuần đã được tiến trình khác tạo, bỏ qua");
            formRepository.Detach(added);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<WeeklyFormContext> GetContextAsync(
        int formId, string phase, WorkItemAction action, CancellationToken cancellationToken)
    {
        var form = await formRepository.GetByIdAsync(formId, cancellationToken)
            ?? throw new NotFoundException(FormNotFoundMessage);

        var access = await scopeService.GetUnitAccessAsync(
            form.WorkReportUnit, form.WorkshopId, form.WorkWeek, cancellationToken);
        if (!access.CanView)
        {
            throw new ForbiddenException("Bạn không có quyền xem form của đơn vị này.");
        }

        var fiveSIds = await GetFiveSMinutesWorkshopIdsAsync(cancellationToken);
        var personalIds = await GetPersonalWorkshopIdsAsync(cancellationToken);
        var context = BuildContext(form, form.WorkWeek, access, phase, DateTime.Now, 0, fiveSIds.Contains(form.WorkshopId),
            personalIds.Contains(form.WorkshopId));
        if (action != WorkItemAction.View)
        {
            EnsureCan(context, action);
        }

        return context;
    }

    public async Task<IReadOnlyList<WeeklyFormContext>> GetVisibleFormsAsync(
        int workshopId, int weekId, string phase, int? unitId, CancellationToken cancellationToken)
    {
        var week = await weekRepository.GetByIdAsync(weekId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy kỳ tuần.");

        var tree = await orgTreeProvider.GetAsync(cancellationToken);
        if (tree.Get(workshopId) is null || tree.GetWorkshop(workshopId)?.Id != workshopId)
        {
            throw new NotFoundException("Không tìm thấy xưởng.");
        }

        // Tuần đang làm việc: tạo đơn vị cho tổ/kíp mới trên sơ đồ, tạo form còn thiếu cho đơn vị hiện thuộc xưởng.
        // Chỉ chạy lại sau FormSyncFreshFor hoặc khi đổi tổ/kíp, KTV, cài đặt, hạn (MarkFormsChanged)
        var currentMonday = WorkWeekCalculator.GetMonday(DateOnly.FromDateTime(DateTime.Now));
        var syncKey = (workshopId, weekId);
        if (week.StartDate >= currentMonday.AddDays(-7) && week.StartDate <= currentMonday.AddDays(7)
            && !IsFormSyncFresh(syncKey))
        {
            var version = Interlocked.Read(ref _formSyncVersion);
            var startedAt = DateTime.UtcNow;
            await unitSyncService.EnsureFromOrgChartAsync(workshopId, cancellationToken);
            var unitIdsInWorkshop = (await unitRepository.GetListAsync(includeInactive: false, cancellationToken))
                .Where(x => tree.GetWorkshop(x.OrgUnitId)?.Id == workshopId)
                .Select(x => x.Id)
                .ToList();
            if (unitIdsInWorkshop.Count > 0)
            {
                await SyncFormsAsync(unitIdsInWorkshop, cancellationToken);
            }

            FormSynced[syncKey] = (startedAt, version);
        }

        var forms = (await formRepository.GetByWeekAndWorkshopAsync(weekId, workshopId, cancellationToken))
            .OrderBy(x => x.WorkReportUnit.SortOrder).ThenBy(x => x.WorkReportUnitId)
            .ToList();

        var now = DateTime.Now;
        var fiveSInMinutes = (await GetFiveSMinutesWorkshopIdsAsync(cancellationToken)).Contains(workshopId);
        var isPersonal = (await GetPersonalWorkshopIdsAsync(cancellationToken)).Contains(workshopId);
        var visible = new List<WeeklyFormContext>();
        for (var i = 0; i < forms.Count; i++)
        {
            var access = await scopeService.GetUnitAccessAsync(forms[i].WorkReportUnit, workshopId, week, cancellationToken);
            if (access.CanView)
            {
                visible.Add(BuildContext(forms[i], week, access, phase, now, i + 1, fiveSInMinutes, isPersonal));
            }
        }

        var scope = await scopeService.GetScopeAsync(cancellationToken);
        if (scope.PublicWorkshopIds is { } publicIds && !publicIds.Contains(workshopId))
        {
            throw new ForbiddenException("Xưởng này chưa được hiện trên trang công khai.");
        }

        var canSeeWorkshop = scope.CanConfigure || scope.CanViewFactory
                             || scope.ManagedWorkshopIds.Contains(workshopId) || visible.Count > 0;
        if (!canSeeWorkshop)
        {
            throw new ForbiddenException("Bạn không có quyền xem báo cáo công việc của xưởng này.");
        }

        return unitId is { } id ? visible.Where(x => x.Form.WorkReportUnitId == id).ToList() : visible;
    }

    public async Task<WorkGridDto<TForm>> BuildGridAsync<TForm>(
        WorkReportGridRequest request,
        string phase,
        Func<IReadOnlyList<WeeklyFormContext>, Task<(IReadOnlyList<TForm> Forms, IReadOnlySet<int> UsedCategoryIds)>> buildForms,
        CancellationToken cancellationToken)
        where TForm : WeeklyFormDto
    {
        var contexts = await GetVisibleFormsAsync(request.WorkshopId, request.WeekId, phase, request.UnitId, cancellationToken);
        var (forms, usedCategoryIds) = await buildForms(contexts);

        // Lựa chọn cột (10) KTV phụ trách: kỹ sư đang được phân công từng tổ/kíp
        var engineerOptions = await GetEngineerOptionsAsync(
            forms.Select(x => x.UnitId).Distinct().ToList(), cancellationToken);
        foreach (var form in forms)
        {
            form.Engineers = engineerOptions.GetValueOrDefault(form.UnitId, []);
        }

        var categories = await categoryRepository.GetListAsync(includeInactive: true, cancellationToken);
        var week = await weekService.GetByIdAsync(request.WeekId, request.WorkshopId, cancellationToken);
        var tree = await orgTreeProvider.GetAsync(cancellationToken);
        var workshopName = tree.GetName(request.WorkshopId);

        return new WorkGridDto<TForm>
        {
            WorkshopId = request.WorkshopId,
            WorkshopName = workshopName,
            Phase = phase,
            Title = WeeklyFormRules.BuildTitle(phase, workshopName, ToWeek(week)),
            Week = week,
            Categories = categories
                .Where(x => usedCategoryIds.Contains(x.Id) || IsCategoryUsable(x, request.WorkshopId))
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
                .Select(WorkCategoryService.ToDto)
                .ToList(),
            Forms = forms,
        };
    }

    public async Task<WorkReportSummaryDto> BuildSummaryAsync(
        WorkReportGridRequest request,
        string phase,
        Func<IReadOnlyList<int>, Task<IReadOnlyList<SummaryEntry>>> loadEntries,
        Func<IReadOnlyList<int>, Task<IReadOnlyList<SummaryMaterial>>> loadMaterials,
        CancellationToken cancellationToken)
    {
        var contexts = await GetVisibleFormsAsync(request.WorkshopId, request.WeekId, phase, request.UnitId, cancellationToken);
        // Lọc tổ/kíp (ô chọn ở tab Tổng hợp); lọc ngày thực hiện làm ở loadEntries / loadMaterials của từng giai đoạn
        if (request.ParseUnitIds() is { } unitIds)
        {
            contexts = contexts.Where(x => unitIds.Contains(x.Form.WorkReportUnitId)).ToList();
        }

        var formIds = contexts.Select(x => x.Form.Id).ToList();

        var entries = await loadEntries(formIds);
        var materials = await loadMaterials(formIds);
        var categories = await categoryRepository.GetListAsync(includeInactive: true, cancellationToken);

        // Xưởng nhập 5S bằng số phút (08/12/2026): phút 5S của mọi dòng cộng vào đầu mục mã "5S" (cùng ngày của dòng
        // → bảng phụ Chủ nhật của tổ HC theo dòng Chủ nhật). Giờ công của chính dòng không đổi
        if ((await GetFiveSMinutesWorkshopIdsAsync(cancellationToken)).Contains(request.WorkshopId)
            && FindFiveSCategory(categories, request.WorkshopId) is { } fiveSCategory)
        {
            entries = entries
                .Concat(entries
                    .Where(x => x.FiveSMinutes > 0)
                    .Select(x => x with
                    {
                        CategoryId = fiveSCategory.Id, Minutes = x.FiveSMinutes, FiveSMinutes = 0, IsExtra = true,
                    }))
                .ToList();
        }

        var usedCategoryIds = entries.Select(x => x.CategoryId).ToHashSet();
        var columns = categories
            .Where(x => x.ShowInSummary && (usedCategoryIds.Contains(x.Id) || IsCategoryUsable(x, request.WorkshopId)))
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .ToList();

        var entriesByForm = entries.ToLookup(x => x.FormId);
        var materialsByForm = materials.ToLookup(x => x.FormId);
        var week = await weekService.GetByIdAsync(request.WeekId, request.WorkshopId, cancellationToken);

        // Báo cáo: có mặt (quân số − vắng) so với nhân lực quy đổi trong khoảng lọc (cắt theo tuần)
        var isReport = NormalizePhase(phase) == WorkReportPhases.Report;
        var rangeFrom = request.FromDate is { } f && f > week.StartDate ? f : week.StartDate;
        var rangeTo = request.ToDate is { } t && t < week.EndDate ? t : week.EndDate;
        // % hoàn thành (27/12/2026, Server/Docs/HUONG_DAN_PHAN_TRAM_HOAN_THANH.md): báo cáo từ tuần 53/2026; tuần trước "-"
        var usesCompletion = isReport && WorkReportDefaults.UsesCompletionPercent(week.StartDate);
        var absencesByUnit = isReport
            ? (await absenceRepository.GetByUnitsAsync(
                contexts.Select(x => x.Form.WorkReportUnitId).Distinct().ToList(), rangeFrom, rangeTo, cancellationToken))
                .ToLookup(x => x.WorkReportUnitId)
            : null;

        var built = contexts.Select(context =>
        {
            var allEntries = entriesByForm[context.Form.Id].ToList();
            // 06/12/2026 (Server/Docs/HUONG_DAN_CHU_NHAT_HC.md): tổ HC tách dòng Chủ nhật (CN → CN) ra bảng phụ; bảng chính
            // chỉ T2 → T7. Kíp: Chủ nhật là ca bình thường, không tách.
            var isHc = !WorkAttendanceCalculator.IsShift(context.Form.LaborType);
            var formEntries = isHc
                ? allEntries.Where(x => !WorkAttendanceCalculator.IsSundayOnly(x.Start, x.End)).ToList()
                : allEntries;
            var sundayEntries = isHc
                ? allEntries.Where(x => WorkAttendanceCalculator.IsSundayOnly(x.Start, x.End)).ToList()
                : [];
            var sundayMinutes = sundayEntries.Sum(x => x.Minutes);
            var hcDaily = Math.Round(
                WorkAttendanceCalculator.DailyCapacity(context.Form.CapacityMinutes, context.Form.LaborType), 2);
            decimal? sundayManpower = isHc && sundayMinutes > 0 && hcDaily > 0
                ? Math.Round(sundayMinutes / hcDaily, 2)
                : null;
            var total = formEntries.Sum(x => x.Minutes);
            var capacity = SummaryCapacity.Of(context.Form, week, request, formEntries);
            var sundayRow = sundayManpower is { } sundayValue
                ? new WorkReportSummaryRowDto
                {
                    FormId = context.Form.Id,
                    UnitId = context.Form.WorkReportUnitId,
                    OrderLabel = WeeklyFormRules.ToRoman(context.OrderNo),
                    UnitName = context.Form.UnitName,
                    LaborType = context.Form.LaborType,
                    EngineerNames = context.Form.EngineerNames,
                    MaterialCodeCount = CountMaterialCodes(materialsByForm[context.Form.Id].Where(x => x.IsSunday)),
                    MinutesByCategory = columns.ToDictionary(
                        c => c.Id,
                        c => sundayEntries.Where(x => x.CategoryId == c.Id).Sum(x => x.Minutes)),
                    TotalMinutes = sundayMinutes,
                    CapacityMinutes = hcDaily,
                    DailyCapacityMinutes = hcDaily,
                    CapacityDays = 1,
                    Manpower = sundayValue,
                    SundayMinutes = sundayMinutes,
                    SundayManpower = sundayValue,
                    ItemCount = sundayEntries.Count,
                    Status = context.State.Status,
                }
                : null;
            var mainRow = new WorkReportSummaryRowDto
            {
                FormId = context.Form.Id,
                UnitId = context.Form.WorkReportUnitId,
                OrderLabel = WeeklyFormRules.ToRoman(context.OrderNo),
                UnitName = context.Form.UnitName,
                LaborType = context.Form.LaborType,
                EngineerNames = context.Form.EngineerNames,
                MaterialCodeCount = CountMaterialCodes(materialsByForm[context.Form.Id]),
                MinutesByCategory = columns.ToDictionary(
                    c => c.Id,
                    c => formEntries.Where(x => x.CategoryId == c.Id).Sum(x => x.Minutes)),
                TotalMinutes = total,
                CapacityMinutes = capacity.Minutes,
                DailyCapacityMinutes = capacity.DailyMinutes,
                CapacityDays = capacity.Days,
                Manpower = capacity.Minutes > 0 ? Math.Round(total / capacity.Minutes, 2) : 0,
                SundayMinutes = sundayMinutes,
                SundayManpower = sundayManpower,
                // Số dòng: cả tuần (gồm dòng Chủ nhật)
                ItemCount = allEntries.Count,
                // % hoàn thành: mọi dòng của tổ (gồm dòng Chủ nhật tổ HC)
                CompletionPercent = usesCompletion ? CompletionOf(allEntries).Percent : null,
                CompletionItemCount = usesCompletion ? CompletionOf(allEntries).Count : null,
                CompletionMissingCount = usesCompletion ? CompletionOf(allEntries).Missing : null,
                Status = context.State.Status,
                Attendance = absencesByUnit is null
                    ? null
                    : WorkAttendanceCalculator.ForUnit(
                        context.Form, rangeFrom, rangeTo, absencesByUnit[context.Form.WorkReportUnitId].ToList(),
                        // Mọi dòng (ô ngày Chủ nhật vẫn hiện phút); quy đổi khoảng lấy từ bảng chính (không gồm Chủ nhật)
                        allEntries.Select(x => new AttendanceWork(x.Start, x.End, x.Minutes)),
                        !request.HasDateFilter,
                        capacity.Minutes > 0 ? Math.Round(total / capacity.Minutes, 2) : 0),
            };
            return (Main: mainRow, Sunday: sundayRow);
        }).ToList();
        var rows = built.Select(x => x.Main).ToList();
        var sundayRows = built.Where(x => x.Sunday is not null).Select(x => x.Sunday!).ToList();
        var sundayFormIds = sundayRows.Select(x => x.FormId).ToHashSet();

        var tree = await orgTreeProvider.GetAsync(cancellationToken);
        var workshopName = tree.GetName(request.WorkshopId);

        // Form cá nhân (13/12/2026): Tổng hợp theo người
        var isPersonal = (await GetPersonalWorkshopIdsAsync(cancellationToken)).Contains(request.WorkshopId);
        var (persons, personTotal) = isPersonal
            ? await BuildPersonsAsync(contexts, entries, isReport, week.StartDate, cancellationToken)
            : ([], null);

        return new WorkReportSummaryDto
        {
            IsPersonal = isPersonal,
            // Chỉ ẩn / hiện cột (% luôn tính): báo cáo, xưởng được chọn ở cài đặt, không phải form cá nhân
            ShowCompletionPercent = isReport && !isPersonal
                && (await GetCompletionPercentWorkshopIdsAsync(cancellationToken)).Contains(request.WorkshopId),
            Persons = persons,
            PersonTotal = personTotal,
            WorkshopId = request.WorkshopId,
            WorkshopName = workshopName,
            Phase = phase,
            Title = WeeklyFormRules.BuildTitle(phase, workshopName, ToWeek(week)),
            Week = week,
            Columns = columns.Select(WorkCategoryService.ToDto).ToList(),
            Rows = rows,
            Total = new WorkReportSummaryRowDto
            {
                UnitName = "Tổng cộng",
                MaterialCodeCount = CountMaterialCodes(materials),
                MinutesByCategory = columns.ToDictionary(c => c.Id, c => rows.Sum(r => r.MinutesByCategory[c.Id])),
                TotalMinutes = rows.Sum(x => x.TotalMinutes),
                CapacityMinutes = rows.Sum(x => x.CapacityMinutes),
                Manpower = rows.Sum(x => x.Manpower),
                SundayMinutes = rows.Sum(x => x.SundayMinutes),
                SundayManpower = sundayRows.Count > 0 ? sundayRows.Sum(x => x.SundayManpower ?? 0) : null,
                ItemCount = rows.Sum(x => x.ItemCount),
                // Cả xưởng: Σ (14) mọi dòng ÷ tổng số dòng (không lấy trung bình % các tổ)
                CompletionPercent = usesCompletion ? CompletionOf(entries).Percent : null,
                CompletionItemCount = usesCompletion ? CompletionOf(entries).Count : null,
                CompletionMissingCount = usesCompletion ? CompletionOf(entries).Missing : null,
                Attendance = isReport
                    ? WorkAttendanceCalculator.Total(
                        rows.Where(x => x.Attendance is not null).Select(x => x.Attendance!).ToList(),
                        rows.Sum(x => x.Manpower))
                    : null,
            },
            SundayRows = sundayRows,
            SundayTotal = sundayRows.Count == 0
                ? null
                : new WorkReportSummaryRowDto
                {
                    UnitName = "Tổng cộng",
                    MaterialCodeCount = CountMaterialCodes(
                        materials.Where(x => x.IsSunday && sundayFormIds.Contains(x.FormId))),
                    MinutesByCategory = columns.ToDictionary(
                        c => c.Id, c => sundayRows.Sum(r => r.MinutesByCategory[c.Id])),
                    TotalMinutes = sundayRows.Sum(x => x.TotalMinutes),
                    CapacityMinutes = sundayRows.Sum(x => x.CapacityMinutes),
                    Manpower = sundayRows.Sum(x => x.Manpower),
                    SundayMinutes = sundayRows.Sum(x => x.SundayMinutes),
                    SundayManpower = sundayRows.Sum(x => x.SundayManpower ?? 0),
                    ItemCount = sundayRows.Sum(x => x.ItemCount),
                },
        };
    }

    public async Task UnlockAsync(int formId, string phase, UnlockFormRequest request, CancellationToken cancellationToken)
    {
        var context = await GetContextAsync(formId, phase, WorkItemAction.View, cancellationToken);
        if (!context.Access.CanUnlock)
        {
            throw new ForbiddenException(
                "Bạn không có quyền mở khóa tổ/kíp này (cần quyền work-reports.unlock và là trưởng/phó đội/xưởng chứa tổ/kíp).");
        }

        var now = DateTime.Now;
        if (request.Until is { } until)
        {
            if (until <= now)
            {
                throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
                {
                    ["until"] = ["Thời điểm mở khóa tới phải sau hiện tại."],
                });
            }

            if (until > now.AddDays(MaxUnlockDays))
            {
                throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
                {
                    ["until"] = [$"Chỉ mở khóa tối đa {MaxUnlockDays} ngày."],
                });
            }
        }

        var form = await formRepository.FindByIdAsync(formId, cancellationToken)
            ?? throw new NotFoundException(FormNotFoundMessage);
        if (context.IsPlan)
        {
            form.PlanUnlockedUntil = request.Until;
        }
        else
        {
            form.ReportUnlockedUntil = request.Until;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await notifier.FormChangedAsync(context.Form, context.Phase);
        logger.LogInformation(
            "Form {FormId} ({Phase}) mở khóa tới {Until}", formId, context.Phase, request.Until?.ToString("O") ?? "(khóa lại)");
    }

    // ===== Hỗ trợ =====

    public static string NormalizePhase(string? phase)
    {
        var value = phase?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!WorkReportPhases.All.Contains(value))
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["phase"] = ["Giai đoạn phải là PLAN (kế hoạch) hoặc REPORT (báo cáo)."],
            });
        }

        return value;
    }

    /// <summary>Phần đầu form (trạng thái, quyền, tổng) cho DTO lưới của từng giai đoạn.</summary>
    public static TForm ToFormDto<TForm>(
        WeeklyFormContext context, int itemCount, decimal totalPlanned, decimal totalActual)
        where TForm : WeeklyFormDto, new() => new()
    {
        FormId = context.Form.Id,
        UnitId = context.Form.WorkReportUnitId,
        WorkWeekId = context.Form.WorkWeekId,
        WorkshopId = context.Form.WorkshopId,
        OrderNo = context.OrderNo,
        OrderLabel = WeeklyFormRules.ToRoman(context.OrderNo),
        UnitName = context.Form.UnitName,
        CodePrefix = context.Form.CodePrefix,
        LaborType = context.Form.LaborType,
        CapacityMinutes = context.Form.CapacityMinutes,
        EngineerNames = context.Form.EngineerNames,
        Status = context.State.Status,
        DeadlineAt = context.State.DeadlineAt,
        PlanStatus = context.PlanState.Status,
        PlanDeadlineAt = context.PlanState.DeadlineAt,
        ReportStatus = context.ReportState.Status,
        ReportDeadlineAt = context.ReportState.DeadlineAt,
        Role = context.Access.Role,
        CanCreate = context.CanCreateNow,
        CanUpdate = context.CanUpdateNow,
        CanDelete = context.CanDeleteNow,
        CanUnlock = context.Access.CanUnlock,
        IsUnlocked = context.State.IsUnlocked,
        ItemCount = itemCount,
        TotalPlannedMinutes = totalPlanned,
        TotalActualMinutes = totalActual,
        FiveSInMinutes = context.FiveSInMinutes,
        IsPersonal = context.IsPersonal,
    };

    private static void EnsureCan(WeeklyFormContext context, WorkItemAction action)
    {
        var phaseName = context.IsPlan ? "kế hoạch" : "báo cáo";
        var allowed = action switch
        {
            WorkItemAction.Create => context.Rights.CanCreate,
            WorkItemAction.Update => context.Rights.CanUpdate,
            WorkItemAction.Delete => context.Rights.CanDelete,
            _ => true,
        };
        if (!allowed)
        {
            var verb = action switch
            {
                WorkItemAction.Create => "thêm",
                WorkItemAction.Update => "sửa",
                _ => "xóa",
            };
            throw new ForbiddenException($"Bạn không có quyền {verb} {phaseName} của {context.Form.UnitName}.");
        }

        if (context.State.IsOpen)
        {
            return;
        }

        throw new BusinessException(context.State.Status == FormPhaseStatuses.NotStarted
            ? $"Báo cáo tuần {context.Week.IsoWeek:D2} chưa mở: mở lúc kế hoạch tuần này đến hạn "
              + $"({WeeklyFormRules.ReportOpensAt(WorkWeekService.GetEffectiveDeadlines(context.Week, context.Form.WorkshopId).Plan):HH:mm dd/MM/yyyy})."
            : $"{(context.IsPlan ? "Kế hoạch" : "Báo cáo")} tuần {context.Week.IsoWeek:D2} của {context.Form.UnitName} đã khóa lúc "
              + $"{context.State.DeadlineAt:HH:mm dd/MM/yyyy}. Liên hệ quản trị để mở khóa.");
    }

    private static WeeklyFormContext BuildContext(
        WeeklyForm form, WorkWeek week, WorkReportUnitAccessDto access, string phase, DateTime now, int orderNo,
        bool fiveSInMinutes, bool isPersonal) => new()
    {
        Form = form,
        Week = week,
        Access = access,
        Phase = NormalizePhase(phase),
        PlanState = WeeklyFormRules.GetPlanState(form, week, now),
        ReportState = WeeklyFormRules.GetReportState(form, week, now),
        OrderNo = orderNo,
        FiveSInMinutes = fiveSInMinutes,
        IsPersonal = isPersonal,
    };

    private IReadOnlySet<int>? _fiveSMinutesWorkshopIds;
    private IReadOnlySet<int>? _personalWorkshopIds;
    private IReadOnlySet<int>? _completionPercentWorkshopIds;

    /// <summary>Xưởng hiện cột % hoàn thành (WorkReportSetting.CompletionPercentWorkshopIds), đọc 1 lần mỗi request.</summary>
    public async Task<IReadOnlySet<int>> GetCompletionPercentWorkshopIdsAsync(CancellationToken cancellationToken) =>
        _completionPercentWorkshopIds ??=
            (await settingRepository.GetAsync(cancellationToken)).CompletionPercentWorkshopIds.ToHashSet();

    /// <summary>
    /// % hoàn thành của các dòng (27/12/2026): bình quân đều (14) theo dòng, (14) trống tính 0%. Bỏ dòng phụ (IsExtra).
    /// Không có dòng nào → null ("-").
    /// </summary>
    private static (decimal? Percent, int Count, int Missing) CompletionOf(IEnumerable<SummaryEntry> entries)
    {
        var items = entries.Where(x => !x.IsExtra).ToList();
        return items.Count == 0
            ? (null, 0, 0)
            : (Math.Round(items.Sum(x => x.ResultPercent ?? 0) / items.Count, 2), items.Count,
                items.Count(x => x.ResultPercent is null));
    }

    /// <summary>Nhóm báo cáo theo cá nhân (WorkReportSetting.PersonalWorkshopIds), đọc 1 lần mỗi request.</summary>
    public async Task<IReadOnlySet<int>> GetPersonalWorkshopIdsAsync(CancellationToken cancellationToken) =>
        _personalWorkshopIds ??=
            (await settingRepository.GetAsync(cancellationToken)).PersonalWorkshopIds.ToHashSet();

    /// <summary>Xưởng nhập 5S bằng số phút (WorkReportSetting.FiveSMinutesWorkshopIds), đọc 1 lần mỗi request.</summary>
    public async Task<IReadOnlySet<int>> GetFiveSMinutesWorkshopIdsAsync(CancellationToken cancellationToken) =>
        _fiveSMinutesWorkshopIds ??=
            (await settingRepository.GetAsync(cancellationToken)).FiveSMinutesWorkshopIds.ToHashSet();

    /// <summary>Phút làm việc 1 ngày (định mức form cá nhân).</summary>
    public const decimal PersonalDailyNormMinutes = 480;

    /// <summary>
    /// Tổng hợp theo người (form cá nhân, 13/12/2026): KH, thực tế, chênh lệch, định mức = 480 × (6 − ngày vắng T2–T7).
    /// Người = kỹ sư được phân công đơn vị (kể cả chưa có việc); dòng của người không phân công (trưởng nhóm) gộp
    /// thành 1 dòng mang tiền tố đơn vị (vd "KHTH"), không có định mức.
    /// </summary>
    private async Task<(IReadOnlyList<PersonalSummaryRowDto> Persons, PersonalSummaryRowDto? Total)> BuildPersonsAsync(
        IReadOnlyList<WeeklyFormContext> contexts, IReadOnlyList<SummaryEntry> entries, bool isReport, DateOnly monday,
        CancellationToken cancellationToken)
    {
        var unitIds = contexts.Select(x => x.Form.WorkReportUnitId).Distinct().ToList();
        var engineers = (await GetEngineerOptionsAsync(unitIds, cancellationToken))
            .SelectMany(x => x.Value)
            .GroupBy(x => x.EmployeeId)
            .Select(x => x.First())
            .ToList();
        var assignedIds = engineers.Select(x => x.EmployeeId).ToHashSet();
        var prefixByForm = contexts.ToDictionary(x => x.Form.Id, x => x.Form.CodePrefix);
        var workdays = WorkItemSupport.PersonalWorkdays(monday).ToHashSet();
        var absentDays = (await absenceRepository.GetByEmployeesAsync(
                assignedIds.ToList(), monday, monday.AddDays(5), cancellationToken))
            .Where(x => workdays.Contains(x.AbsenceDate))
            .GroupBy(x => x.EmployeeId)
            .ToDictionary(x => x.Key, x => x.Select(a => a.AbsenceDate).Distinct().Count());

        PersonalSummaryRowDto Row(int? employeeId, string name, IReadOnlyCollection<SummaryEntry> items, int absent)
        {
            var planned = items.Sum(x => x.PlannedMinutes);
            decimal? actual = isReport ? items.Sum(x => x.Minutes) : null;
            decimal? norm = employeeId is null ? null : PersonalDailyNormMinutes * Math.Max(0, 6 - absent);
            var basis = actual ?? planned;
            return new PersonalSummaryRowDto
            {
                EmployeeId = employeeId,
                Name = name,
                PlannedMinutes = planned,
                ActualMinutes = actual,
                // Chênh lệch = KH − thực tế, giống cột (13) của xưởng (13/12/2026)
                DiffMinutes = actual is { } value ? planned - value : null,
                AbsentDays = absent,
                NormMinutes = norm,
                NormPercent = norm is > 0 ? Math.Round(basis / norm.Value * 100, 1) : null,
                ItemCount = items.Count,
            };
        }

        var byEmployee = entries
            .Where(x => x.EmployeeId is { } id && assignedIds.Contains(id))
            .ToLookup(x => x.EmployeeId!.Value);
        var groupEntries = entries.Where(x => x.EmployeeId is not { } id || !assignedIds.Contains(id)).ToList();

        var rows = new List<PersonalSummaryRowDto>();
        foreach (var prefix in groupEntries.GroupBy(x => prefixByForm.GetValueOrDefault(x.FormId) ?? string.Empty))
        {
            rows.Add(Row(null, string.IsNullOrEmpty(prefix.Key) ? "Nhóm" : prefix.Key, prefix.ToList(), 0));
        }

        rows.AddRange(engineers
            .OrderBy(x => x.FullName)
            .Select(x => Row(x.EmployeeId, x.FullName, byEmployee[x.EmployeeId].ToList(),
                absentDays.GetValueOrDefault(x.EmployeeId))));

        var totalNorm = rows.Sum(x => x.NormMinutes ?? 0);
        var totalPlanned = rows.Sum(x => x.PlannedMinutes);
        decimal? totalActual = isReport ? rows.Sum(x => x.ActualMinutes ?? 0) : null;
        var total = new PersonalSummaryRowDto
        {
            Name = "Tổng cộng",
            PlannedMinutes = totalPlanned,
            ActualMinutes = totalActual,
            DiffMinutes = totalActual is { } actualValue ? totalPlanned - actualValue : null,
            AbsentDays = rows.Sum(x => x.AbsentDays),
            NormMinutes = totalNorm,
            NormPercent = totalNorm > 0 ? Math.Round((totalActual ?? totalPlanned) / totalNorm * 100, 1) : null,
            ItemCount = rows.Sum(x => x.ItemCount),
        };
        return (rows, total);
    }

    /// <summary>Đầu mục nhận phút 5S của xưởng nhập 5S bằng phút: mã "5S" (không phân biệt hoa thường), dùng được ở xưởng.</summary>
    public static WorkCategory? FindFiveSCategory(IEnumerable<WorkCategory> categories, int workshopId) =>
        categories.FirstOrDefault(x =>
            string.Equals(x.Code.Trim(), WorkItemMapper.FiveSCategoryCode, StringComparison.OrdinalIgnoreCase)
            && IsCategoryUsable(x, workshopId));

    /// <summary>Đầu mục đang dùng và áp dụng cho xưởng (không có danh sách xưởng = mọi xưởng).</summary>
    public static bool IsCategoryUsable(WorkCategory category, int workshopId) =>
        category.IsActive && (category.Workshops.Count == 0 || category.Workshops.Any(x => x.WorkshopId == workshopId));

    /// <summary>Số đầu mã vật tư: đếm mã khác nhau (vật tư chưa có mã thì đếm theo tên).</summary>
    public static int CountMaterialCodes(IEnumerable<SummaryMaterial> materials) =>
        materials
            .Select(x => TextNormalizer.ToKey(string.IsNullOrWhiteSpace(x.MaterialCode) ? x.MaterialName : x.MaterialCode))
            .Where(x => x.Length > 0)
            .Distinct()
            .Count();

    /// <summary>Báo cáo của tuần chưa khóa (theo hạn hiệu lực của xưởng) → còn tạo form được.</summary>
    private static bool IsReportStillOpen(WorkWeek week, int workshopId, DateTime now) =>
        now <= WorkWeekService.GetEffectiveDeadlines(week, workshopId).Report;

    private static void ApplySnapshot(
        WeeklyForm form, WorkReportUnit unit, int workshopId, string? engineerNames,
        WorkReportSetting setting, bool updatePrefix)
    {
        form.WorkshopId = workshopId;
        form.UnitName = unit.DisplayName;
        form.LaborType = unit.LaborType;
        form.CapacityMinutes = unit.LaborType == LaborTypes.Shift ? setting.ShiftMinutesPerWeek : setting.HcMinutesPerWeek;
        form.EngineerNames = engineerNames;
        if (updatePrefix)
        {
            form.CodePrefix = unit.CodePrefix;
        }
    }

    private async Task<IReadOnlyDictionary<int, IReadOnlyList<EngineerOptionDto>>> GetEngineerOptionsAsync(
        IReadOnlyCollection<int> unitIds, CancellationToken cancellationToken)
    {
        if (unitIds.Count == 0)
        {
            return new Dictionary<int, IReadOnlyList<EngineerOptionDto>>();
        }

        var engineers = await unitRepository.GetActiveEngineersAsync(
            unitIds, DateOnly.FromDateTime(DateTime.Now), cancellationToken);
        var employees = (await employeeService.GetBriefsAsync(
                engineers.Select(x => x.EmployeeId).Distinct().ToList(), cancellationToken))
            .ToDictionary(x => x.Id, x => x.FullName);

        return engineers
            .GroupBy(x => x.WorkReportUnitId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<EngineerOptionDto>)g
                    .Select(x => new EngineerOptionDto
                    {
                        EmployeeId = x.EmployeeId,
                        FullName = employees.GetValueOrDefault(x.EmployeeId) ?? $"#{x.EmployeeId}",
                    })
                    .ToList());
    }

    /// <summary>
    /// Tên KTV theo (đơn vị, tuần): mọi kỹ sư có phân công hiệu lực ít nhất 1 ngày trong tuần, theo thứ tự bắt đầu phụ trách.
    /// </summary>
    private async Task<IReadOnlyDictionary<(int UnitId, int WeekId), string>> GetEngineerNamesAsync(
        IReadOnlyCollection<int> unitIds, IReadOnlyList<WorkWeek> weeks, CancellationToken cancellationToken)
    {
        var result = new Dictionary<(int UnitId, int WeekId), string>();
        if (weeks.Count == 0)
        {
            return result;
        }

        var engineers = await unitRepository.GetEngineersInRangeAsync(
            unitIds, weeks.Min(x => x.StartDate), weeks.Max(x => x.EndDate), cancellationToken);
        if (engineers.Count == 0)
        {
            return result;
        }

        var employees = (await employeeService.GetBriefsAsync(
                engineers.Select(x => x.EmployeeId).Distinct().ToList(), cancellationToken))
            .ToDictionary(x => x.Id, x => x.FullName);

        foreach (var group in engineers.GroupBy(x => x.WorkReportUnitId))
        {
            foreach (var week in weeks)
            {
                var employeeIds = group
                    .Where(x => x.StartDate <= week.EndDate && (x.EndDate is null || x.EndDate >= week.StartDate))
                    .Select(x => x.EmployeeId)
                    .Distinct()
                    .ToList();
                if (employeeIds.Count == 0)
                {
                    continue;
                }

                var names = string.Join(", ", employeeIds.Select(id => employees.GetValueOrDefault(id) ?? $"#{id}"));
                result[(group.Key, week.Id)] = names.Length > EngineerNamesMaxLength ? names[..EngineerNamesMaxLength] : names;
            }
        }

        return result;
    }

    /// <summary>Dựng WorkWeek tạm từ DTO để tạo tiêu đề.</summary>
    private static WorkWeek ToWeek(WorkWeekDto dto) => new()
    {
        IsoYear = dto.IsoYear,
        IsoWeek = dto.IsoWeek,
        StartDate = dto.StartDate,
        EndDate = dto.EndDate,
        LabelMonth = dto.LabelMonth,
        LabelYear = dto.LabelYear,
    };
}

/// <summary>
/// Giờ công hiệu dụng của 1 tổ/kíp ở Tổng hợp (30/11/2026; kíp đổi 04/12/2026 theo Server/Docs/HUONG_DAN_GIO_CONG_KIP.md).
/// Không lọc ngày: cả tuần (chụp trong form: HC 2.700, KIP 2.467,44).
/// Lọc ngày (cắt theo tuần):
/// - HC làm thứ 2 → thứ 7: công ngày = tuần ÷ 6 (2.700 ÷ 6 = 450 = 7,5 × 60) × số ngày T2 → T7 trong khoảng. Lọc trọn
///   tuần ra lại đúng 2.700. Khoảng chỉ có Chủ nhật = 0 ngày (06/12/2026: Chủ nhật tổ HC tính riêng ở cột Nhân lực CN,
///   entries không gồm dòng Chủ nhật).
/// - KIP làm 12 giờ nghỉ 24 giờ: công 1 ca 600 phút × số <b>ngày có việc</b> trong khoảng (ngày có dòng phút &gt; 0 phủ;
///   ngày nghỉ ca không tính). 0 ngày có việc → 0 (quy đổi 0). Lọc đủ 7 ngày không ra lại 2.467,44: khi đó quy đổi là số
///   người bình quân mỗi ca.
/// entries: các dòng đã lọc theo khoảng ngày của form (cần Start / End để đếm ngày có việc của kíp).
/// </summary>
public readonly record struct SummaryCapacity(decimal Minutes, decimal? DailyMinutes, int? Days)
{
    public static SummaryCapacity Of(
        WeeklyForm form, WorkWeekDto week, WorkReportGridRequest request, IEnumerable<SummaryEntry> entries)
    {
        if (!request.HasDateFilter)
        {
            return new SummaryCapacity(form.CapacityMinutes, null, null);
        }

        var from = request.FromDate is { } f && f > week.StartDate ? f : week.StartDate;
        var to = request.ToDate is { } t && t < week.EndDate ? t : week.EndDate;
        var isShift = form.LaborType == LaborTypes.Shift;
        if (isShift)
        {
            var workedDays = WorkAttendanceCalculator.CountWorkedDays(
                entries.Select(x => new AttendanceWork(x.Start, x.End, x.Minutes)), from, to);
            var perShift = WorkReportDefaults.ShiftMinutesPerShift;
            return new SummaryCapacity(perShift * workedDays, perShift, workedDays);
        }

        var days = 0;
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (day.DayOfWeek != DayOfWeek.Sunday)
            {
                days++;
            }
        }

        var daily = WorkAttendanceCalculator.DailyCapacity(form.CapacityMinutes, form.LaborType);
        return new SummaryCapacity(Math.Round(daily * days, 2), Math.Round(daily, 2), days);
    }
}