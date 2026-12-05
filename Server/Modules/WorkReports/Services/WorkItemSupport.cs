using Server.Modules.Employees.DTOs;
using Server.Modules.Employees.Services.Interfaces;
using Server.Modules.Equipments.DTOs;
using Server.Modules.Equipments.Services.Interfaces;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Exceptions;

namespace Server.Modules.WorkReports.Services;

/// <summary>Danh mục đầu mục + nhân viên đã nạp sẵn để map nhiều dòng sang DTO.</summary>
public sealed record WorkItemLookups(
    IReadOnlyDictionary<int, WorkCategory> Categories,
    IReadOnlyDictionary<int, EmployeeBriefDto> Employees);

/// <summary>
/// Phần dùng chung khi ghi dòng kế hoạch / báo cáo: chuẩn hóa, kiểm tra đầu mục, người thực hiện, thiết bị,
/// rowVersion, gán trường chung, nạp dữ liệu để map DTO. Scoped, chỉ dùng trong các service của module.
/// </summary>
public class WorkItemSupport(
    IWorkCategoryRepository categoryRepository,
    IEmployeeService employeeService,
    IEquipmentService equipmentService,
    IWorkerOptionService workerOptionService,
    IWorkReportUnitRepository unitRepository,
    IWorkReportAbsenceRepository absenceRepository,
    IWeeklyFormRepository formRepository)
{
    private const int MaxEngineers = 20;
    public const int SortOrderStep = 10;

    /// <summary>Đầu mục hiện tại của dòng (kể cả đã ngừng dùng) để kiểm tra mã dùng chung.</summary>
    public async Task<WorkCategory> GetCategoryAsync(int categoryId, CancellationToken cancellationToken) =>
        await categoryRepository.GetByIdAsync(categoryId, cancellationToken)
        ?? throw new NotFoundException("Không tìm thấy đầu mục công việc của dòng.");

    public async Task<WorkCategory> GetUsableCategoryAsync(int categoryId, int workshopId, CancellationToken cancellationToken)
    {
        var category = await categoryRepository.GetByIdAsync(categoryId, cancellationToken);
        if (category is null || !WeeklyFormService.IsCategoryUsable(category, workshopId))
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["workCategoryId"] = ["Đầu mục không tồn tại, đã ngừng dùng hoặc không áp dụng cho xưởng này."],
            });
        }

        return category;
    }

    /// <summary>
    /// Người thực hiện: "Cả tổ" = chụp toàn bộ nhân viên của tổ/kíp trên sơ đồ; còn lại chọn nhân viên
    /// (kiểm tra tồn tại, tên trống = họ tên nhân viên) hoặc tên gõ tự do.
    /// </summary>
    public async Task<IReadOnlyList<(int? EmployeeId, string DisplayName)>> BuildWorkersAsync(
        WorkItemRequestBase request, WeeklyForm form, CancellationToken cancellationToken)
    {
        if (!request.IsWholeUnit)
        {
            return await BuildWorkersAsync(request.Workers, cancellationToken);
        }

        var groupIds = (request.WholeGroupOrgUnitIds ?? []).Where(x => x > 0).Distinct().ToList();
        var members = groupIds.Count > 0
            ? (await workerOptionService.GetGroupMembersAsync(form.WorkReportUnitId, groupIds, cancellationToken)).Members
            : await workerOptionService.GetUnitMembersAsync(form.WorkReportUnitId, cancellationToken);
        if (members.Count == 0)
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["workers"] = ["Tổ/kíp chưa có nhân viên trên sơ đồ tổ chức, không chọn \"Cả tổ\" được. Hãy chọn hoặc gõ tên từng người."],
            });
        }

        // "Cả tổ" trừ người vắng (tab Nhân sự tổ) mọi ngày làm trong khoảng của dòng
        if (request.StartDate is { } start)
        {
            var present = await ExcludeAbsentAsync(
                members.Select(x => (x.EmployeeId, x.FullName)).ToList(), start, request.EndDate ?? start,
                form.LaborType, cancellationToken);
            if (present.Count == 0)
            {
                throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
                {
                    ["workers"] = ["Cả tổ đều vắng trong ngày của dòng này (tab Nhân sự tổ). Hãy bỏ tick vắng hoặc chọn người khác."],
                });
            }

            return present.Select(x => ((int?)x.EmployeeId, x.FullName)).ToList();
        }

        return members.Select(x => ((int?)x.EmployeeId, x.FullName)).ToList();
    }

    /// <summary>
    /// Báo cáo (01/12/2026): người thực hiện (nhân viên) vắng ít nhất 1 ngày trong [start, end] (tab Nhân sự tổ) → 400,
    /// phải đổi người khác mới lưu được.
    /// </summary>
    public async Task EnsureWorkersPresentAsync(
        IReadOnlyList<(int? EmployeeId, string DisplayName)> workers, DateOnly start, DateOnly end,
        CancellationToken cancellationToken)
    {
        var ids = workers.Where(x => x.EmployeeId is not null).Select(x => x.EmployeeId!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var absences = await absenceRepository.GetByEmployeesAsync(ids, start, end, cancellationToken);
        if (absences.Count == 0)
        {
            return;
        }

        var absent = workers
            .Where(x => x.EmployeeId is not null)
            .Select(x => (x.DisplayName, Dates: absences.Where(a => a.EmployeeId == x.EmployeeId)
                .Select(a => a.AbsenceDate).Distinct().OrderBy(d => d).ToList()))
            .Where(x => x.Dates.Count > 0)
            .Select(x => $"{x.DisplayName} ({string.Join(", ", x.Dates.Select(d => d.ToString("dd/MM")))})");
        throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
        {
            ["workers"] = [$"Người thực hiện vắng ngày làm {string.Join(", ", absent)}. Hãy đổi người khác."],
        });
    }

    /// <summary>Điền ngày vắng (trong khoảng ngày của dòng) cho người thực hiện của các dòng báo cáo (1 truy vấn).</summary>
    public async Task FillAbsentDatesAsync(IReadOnlyCollection<WorkReportItemDto> items, CancellationToken cancellationToken)
    {
        var ids = items.SelectMany(x => x.Workers)
            .Where(x => x.EmployeeId is not null).Select(x => x.EmployeeId!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var absences = await absenceRepository.GetByEmployeesAsync(
            ids, items.Min(x => x.StartDate), items.Max(x => x.EndDate), cancellationToken);
        if (absences.Count == 0)
        {
            return;
        }

        var byEmployee = absences.ToLookup(x => x.EmployeeId, x => x.AbsenceDate);
        foreach (var item in items)
        {
            foreach (var worker in item.Workers.Where(x => x.EmployeeId is not null))
            {
                worker.AbsentDates = byEmployee[worker.EmployeeId!.Value]
                    .Where(d => d >= item.StartDate && d <= item.EndDate)
                    .Distinct().OrderBy(d => d).ToList();
            }
        }
    }

    /// <summary>Bỏ người vắng mọi ngày làm của khoảng [start, end] (vắng 1 ngày trong khoảng nhiều ngày vẫn giữ).</summary>
    public async Task<IReadOnlyList<(int EmployeeId, string FullName)>> ExcludeAbsentAsync(
        IReadOnlyList<(int EmployeeId, string FullName)> members, DateOnly start, DateOnly end, string laborType,
        CancellationToken cancellationToken)
    {
        if (members.Count == 0 || end < start)
        {
            return members;
        }

        var absences = await absenceRepository.GetByEmployeesAsync(
            members.Select(x => x.EmployeeId).Distinct().ToList(), start, end, cancellationToken);
        if (absences.Count == 0)
        {
            return members;
        }

        var isShift = WorkAttendanceCalculator.IsShift(laborType);
        var byEmployee = absences
            .GroupBy(x => x.EmployeeId)
            .ToDictionary(x => x.Key, x => (IReadOnlySet<DateOnly>)x.Select(a => a.AbsenceDate).ToHashSet());
        return members
            .Where(x => !byEmployee.TryGetValue(x.EmployeeId, out var dates)
                        || !WorkAttendanceCalculator.IsAbsentWholeRange(dates, start, end, isShift))
            .ToList();
    }

    /// <summary>"Cả tổ" theo từng tổ: bản chụp tên các tổ được chọn (không phải "Cả tổ" hoặc cả đơn vị → rỗng).</summary>
    public async Task<List<WorkItemGroup>> ResolveWholeGroupsAsync(
        WorkItemRequestBase request, WeeklyForm form, CancellationToken cancellationToken)
    {
        var groupIds = (request.WholeGroupOrgUnitIds ?? []).Where(x => x > 0).Distinct().ToList();
        if (!request.IsWholeUnit || groupIds.Count == 0)
        {
            return [];
        }

        var (_, groups) = await workerOptionService.GetGroupMembersAsync(form.WorkReportUnitId, groupIds, cancellationToken);
        return groups.Select(x => new WorkItemGroup { OrgUnitId = x.OrgUnitId, Name = x.Name }).ToList();
    }

    private async Task<IReadOnlyList<(int? EmployeeId, string DisplayName)>> BuildWorkersAsync(
        IReadOnlyList<WorkItemWorkerRequest> workers, CancellationToken cancellationToken)
    {
        var employeeIds = workers.Where(x => x.EmployeeId is not null).Select(x => x.EmployeeId!.Value).Distinct().ToList();
        var employees = employeeIds.Count == 0
            ? new Dictionary<int, EmployeeBriefDto>()
            : (await employeeService.GetBriefsAsync(employeeIds, cancellationToken)).ToDictionary(x => x.Id);

        if (employeeIds.Any(x => !employees.ContainsKey(x)))
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["workers"] = ["Có người thực hiện không tồn tại trong danh sách nhân viên."],
            });
        }

        return workers
            .Select(x => (x.EmployeeId,
                x.DisplayName ?? (x.EmployeeId is { } id ? employees[id].FullName : string.Empty)))
            .ToList();
    }

    /// <summary>
    /// Sửa / xóa dòng: kỹ sư chỉ được thao tác dòng mình là KTV phụ trách (dòng nhiều KTV thì ai trong số đó cũng được).
    /// Admin, quản đốc/phó, đội trưởng/phó được mọi dòng trong phạm vi; dòng cũ chưa lưu KTV theo dòng không giới hạn.
    /// </summary>
    public async Task EnsureRowEngineerAsync(
        WeeklyFormContext context,
        IReadOnlyCollection<WorkItemEngineer> engineers,
        WorkItemAction action,
        CancellationToken cancellationToken)
    {
        if (IsRowUnrestricted(context.Access.Role) || engineers.Count == 0)
        {
            return;
        }

        var currentEmployeeId = await employeeService.GetCurrentEmployeeIdAsync(cancellationToken);
        if (currentEmployeeId is { } me && engineers.Any(x => x.EmployeeId == me))
        {
            return;
        }

        var verb = action == WorkItemAction.Delete ? "xóa" : "sửa";
        throw new ForbiddenException(
            $"Chỉ KTV phụ trách dòng này ({string.Join(", ", engineers.Select(x => x.FullName))}) mới được {verb}.");
    }

    /// <summary>Vai trò sửa / xóa được mọi dòng của tổ/kíp (không cần là KTV phụ trách dòng).</summary>
    public static bool IsRowUnrestricted(string role) =>
        role is WorkReportRoles.Admin or WorkReportRoles.WorkshopManager or WorkReportRoles.TeamManager;

    /// <summary>
    /// (10) KTV phụ trách dòng: trống = người nhập. Chỉ nhận kỹ sư đang được phân công tổ/kíp, người nhập
    /// hoặc KTV đã có trên dòng (kỹ sư đã thôi phân công vẫn giữ được). Bản chụp họ tên lúc lưu.
    /// </summary>
    public async Task<List<WorkItemEngineer>> ResolveEngineersAsync(
        WorkItemRequestBase request,
        WeeklyForm form,
        IReadOnlyCollection<WorkItemEngineer>? current,
        CancellationToken cancellationToken)
    {
        var currentEmployeeId = await employeeService.GetCurrentEmployeeIdAsync(cancellationToken);
        var ids = (request.EngineerIds ?? []).Where(x => x > 0).Distinct().ToList();
        if (ids.Count == 0)
        {
            ids = currentEmployeeId is { } me ? [me] : [];
        }

        if (ids.Count > MaxEngineers)
        {
            throw EngineerError($"Tối đa {MaxEngineers} KTV phụ trách 1 dòng.");
        }

        var allowed = (await unitRepository.GetActiveEngineersAsync([form.WorkReportUnitId], Today, cancellationToken))
            .Select(x => x.EmployeeId)
            .Concat(current?.Select(x => x.EmployeeId) ?? [])
            .ToHashSet();
        if (currentEmployeeId is { } self)
        {
            allowed.Add(self);
        }

        if (ids.Any(x => !allowed.Contains(x)))
        {
            throw EngineerError("Chỉ chọn được kỹ sư đang được phân công tổ/kíp này hoặc chính người nhập.");
        }

        var names = (await employeeService.GetBriefsAsync(ids, cancellationToken)).ToDictionary(x => x.Id, x => x.FullName);
        var oldNames = current?.ToDictionary(x => x.EmployeeId, x => x.FullName) ?? new Dictionary<int, string>();
        return ids
            .Select(id => new WorkItemEngineer
            {
                EmployeeId = id,
                FullName = names.GetValueOrDefault(id) ?? oldNames.GetValueOrDefault(id) ?? $"#{id}",
            })
            .ToList();
    }

    private static ValidationException EngineerError(string message) =>
        new("Dữ liệu không hợp lệ.", new Dictionary<string, string[]> { ["engineerIds"] = [message] });

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Mã có trong danh mục thiết bị → gắn Id; không có → gõ tự do.</summary>
    public async Task<EquipmentDto?> ResolveEquipmentAsync(string? code, CancellationToken cancellationToken) =>
        code is null ? null : await equipmentService.GetByCodeAsync(code, cancellationToken);

    /// <summary>Đầu mục (cả đã ngừng) + tên hiện tại của nhân viên trong các danh sách người thực hiện.</summary>
    public async Task<WorkItemLookups> LoadLookupsAsync(
        IEnumerable<WorkItemWorkerBase> workers, CancellationToken cancellationToken)
    {
        var categories = (await categoryRepository.GetListAsync(includeInactive: true, cancellationToken))
            .ToDictionary(x => x.Id);
        var employeeIds = WorkItemMapper.CollectEmployeeIds(workers);
        var employees = employeeIds.Count == 0
            ? new Dictionary<int, EmployeeBriefDto>()
            : (await employeeService.GetBriefsAsync(employeeIds, cancellationToken)).ToDictionary(x => x.Id);
        return new WorkItemLookups(categories, employees);
    }

    /// <summary>Điền họ tên người sửa cuối (UpdatedBy là mã NV) cho dòng kế hoạch / báo cáo.</summary>
    public async Task FillUpdatedByNamesAsync(IEnumerable<WorkItemDtoBase> dtos, CancellationToken cancellationToken)
    {
        var list = dtos.ToList();
        var names = await GetEmployeeNamesAsync(list.Select(x => x.UpdatedBy), cancellationToken);
        list.ForEach(x => x.UpdatedByName = x.UpdatedBy is { } code ? names.GetValueOrDefault(code) : null);
    }

    /// <summary>Điền họ tên người sửa cuối cho vật tư.</summary>
    public async Task FillUpdatedByNamesAsync(IEnumerable<WorkMaterialDto> dtos, CancellationToken cancellationToken)
    {
        var list = dtos.ToList();
        var names = await GetEmployeeNamesAsync(list.Select(x => x.UpdatedBy), cancellationToken);
        list.ForEach(x => x.UpdatedByName = x.UpdatedBy is { } code ? names.GetValueOrDefault(code) : null);
    }

    private async Task<IReadOnlyDictionary<string, string>> GetEmployeeNamesAsync(
        IEnumerable<string?> empCodes, CancellationToken cancellationToken)
    {
        var codes = empCodes.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Distinct().ToList();
        if (codes.Count == 0)
        {
            return new Dictionary<string, string>();
        }

        return (await employeeService.GetBriefsByEmpCodesAsync(codes, cancellationToken))
            .GroupBy(x => x.EmpCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().FullName, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Chuẩn hóa phần chung; ngày kết thúc trống = ngày bắt đầu.</summary>
    public static void NormalizeCommon(WorkItemRequestBase request)
    {
        request.Code = TextNormalizer.TrimToNull(request.Code)?.ToUpperInvariant();
        request.EquipmentCode = TextNormalizer.TrimToNull(request.EquipmentCode);
        request.EquipmentName = TextNormalizer.TrimToNull(request.EquipmentName);
        request.Description = request.Description?.Trim() ?? string.Empty;
        request.Note = TextNormalizer.TrimToNull(request.Note);
        request.EndDate ??= request.StartDate;
        request.Workers = (request.Workers ?? [])
            .Select(x => new WorkItemWorkerRequest
            {
                EmployeeId = x.EmployeeId is > 0 ? x.EmployeeId : null,
                DisplayName = TextNormalizer.TrimToNull(x.DisplayName),
            })
            .Where(x => x.EmployeeId is not null || x.DisplayName is not null)
            .ToList();

        // (8) Số người nhập tay chỉ dùng khi (9) trống: có tên / "Cả tổ" thì đếm theo (9)
        if (request.Workers.Count > 0 || request.IsWholeUnit)
        {
            request.WorkerCount = null;
        }
    }

    public static decimal? RoundOrNull(decimal? value) => value is { } number ? Math.Round(number, 2) : null;

    /// <summary>
    /// Mã công việc (4) của dòng đang thêm / sửa (05/12/2026). GỌI TRONG TRANSACTION (khóa gán mã của form + giai đoạn,
    /// giữ tới hết transaction):
    /// - Thêm dòng, <paramref name="requestedCode"/> trống → tự sinh (bộ đếm, không dùng lại số).
    /// - Sửa dòng, mã trống hoặc đúng mã hiện tại → giữ mã; nhưng đổi đầu mục → cấp mã mới theo đầu mục mới (như trước).
    /// - Ghi mã khác: phải là mã ĐANG CÓ trong form (cùng tuần, giai đoạn), cùng đầu mục, và không có dòng nào cùng mã trùng
    ///   ngày (mỗi mã mỗi ngày 1 dòng) → dùng chung mã đó (việc làm tiếp ngày khác).
    /// Sai → 400 trường "code".
    /// </summary>
    /// <param name="itemId">Dòng đang sửa (null = thêm mới).</param>
    public async Task<(string Code, int CodeSeq)> ResolveCodeAsync<TItem>(
        IWorkItemRepository<TItem> items,
        WeeklyForm form,
        string phase,
        WorkCategory category,
        int? itemId,
        string? currentCode,
        int currentSeq,
        bool categoryChanged,
        string? requestedCode,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken)
        where TItem : class
    {
        await formRepository.LockCodesAsync(form.Id, phase, cancellationToken);

        var requested = TextNormalizer.TrimToNull(requestedCode)?.ToUpperInvariant();
        var isCurrent = itemId is not null && currentCode is not null
                        && (requested is null || string.Equals(requested, currentCode, StringComparison.OrdinalIgnoreCase));
        if (isCurrent && categoryChanged)
        {
            // Đổi đầu mục mà giữ mã cũ: cấp mã mới theo đầu mục mới (rời nhóm dùng chung mã nếu có)
            requested = null;
        }
        else if (isCurrent)
        {
            requested = currentCode;
        }

        if (requested is null)
        {
            var seq = await formRepository.NextCodeSeqAsync(form.Id, phase, category.Id, cancellationToken);
            return (WeeklyFormRules.BuildCode(form.CodePrefix, category.CodeSuffix, seq), seq);
        }

        var others = (await items.GetCodeUsagesAsync(form.Id, requested, cancellationToken))
            .Where(x => x.Id != itemId)
            .ToList();
        if (others.Count == 0)
        {
            if (isCurrent)
            {
                return (currentCode!, currentSeq);
            }

            throw CodeError($"Mã {requested} chưa có trong tổ/kíp tuần này. Để trống ô Mã công việc để hệ thống tự sinh mã, "
                            + "hoặc chép đúng mã của dòng đã có (việc làm tiếp ngày khác).");
        }

        if (others.Any(x => x.WorkCategoryId != category.Id))
        {
            var otherCategory = await categoryRepository.GetByIdAsync(
                others.First(x => x.WorkCategoryId != category.Id).WorkCategoryId, cancellationToken);
            throw CodeError($"Mã {requested} đang dùng cho đầu mục {otherCategory?.Code ?? "khác"}: các dòng dùng chung mã phải "
                            + "cùng đầu mục (3).");
        }

        if (others.FirstOrDefault(x => x.StartDate <= endDate && x.EndDate >= startDate) is { } clash)
        {
            throw CodeError($"Mã {requested} đã có dòng ngày {clash.StartDate:dd/MM/yyyy}: mỗi mã chỉ 1 dòng mỗi ngày.");
        }

        // Giữ đúng cách viết hoa / thường của mã đang có (mã gõ tay đã chuyển chữ hoa)
        return isCurrent ? (currentCode!, currentSeq) : (others[0].Code, others.Min(x => x.CodeSeq));
    }

    private static ValidationException CodeError(string message) =>
        new("Dữ liệu không hợp lệ.", new Dictionary<string, string[]> { ["code"] = [message] });

    /// <summary>Gán trường chung (đầu mục và mã gán riêng).</summary>
    public static void ApplyCommonFields<TWorker>(
        WorkItemBase<TWorker> item,
        WorkItemRequestBase request,
        EquipmentDto? equipment,
        IReadOnlyList<(int? EmployeeId, string DisplayName)> workers,
        Func<TWorker> createWorker)
        where TWorker : WorkItemWorkerBase
    {
        item.EquipmentId = equipment?.Id;
        item.EquipmentCode = equipment?.Code ?? request.EquipmentCode;
        item.EquipmentName = request.EquipmentName ?? equipment?.Name;
        item.Description = request.Description;
        item.StartDate = request.StartDate!.Value;
        item.EndDate = request.EndDate ?? request.StartDate.Value;
        item.Note = request.Note;
        item.IsWholeUnit = request.IsWholeUnit;
        SetWorkers(item, workers, createWorker);
        item.ManualWorkerCount = workers.Count > 0 ? null : request.WorkerCount;
    }

    /// <summary>Ghi lại danh sách người thực hiện nếu có thay đổi (bảng con, xóa cứng).</summary>
    public static void SetWorkers<TWorker>(
        WorkItemBase<TWorker> item,
        IReadOnlyList<(int? EmployeeId, string DisplayName)> workers,
        Func<TWorker> createWorker)
        where TWorker : WorkItemWorkerBase
    {
        var current = item.Workers.OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .Select(x => (x.EmployeeId, x.DisplayName))
            .ToList();
        if (current.SequenceEqual(workers))
        {
            return;
        }

        item.Workers.Clear();
        for (var i = 0; i < workers.Count; i++)
        {
            var worker = createWorker();
            worker.EmployeeId = workers[i].EmployeeId;
            worker.DisplayName = workers[i].DisplayName;
            worker.SortOrder = i + 1;
            item.Workers.Add(worker);
        }
    }

    public static byte[] ParseRowVersion(string? rowVersion)
    {
        try
        {
            var bytes = string.IsNullOrWhiteSpace(rowVersion) ? [] : Convert.FromBase64String(rowVersion);
            if (bytes.Length > 0)
            {
                return bytes;
            }
        }
        catch (FormatException)
        {
            // Báo lỗi bên dưới
        }

        throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
        {
            ["rowVersion"] = ["Thiếu hoặc sai rowVersion của dòng; hãy tải lại dữ liệu rồi sửa."],
        });
    }

    /// <summary>
    /// GPLV: đưa cách viết tắt về 1 trong 3 lựa chọn (<see cref="WorkPermitValues"/>): "co", "x", "Đã có GPLV" → Có GPLV;
    /// "chưa có…" → Chưa có GPLV; "không cần…", "kc" → Không cần GPLV. Chữ khác giữ nguyên như đã gõ (vd dữ liệu cũ
    /// "Không"); trống → null. Luôn true (độ dài kiểm tra ở validator).
    /// </summary>
    public static bool TryParseWorkPermit(string? raw, out string? value)
    {
        value = TextNormalizer.TrimToNull(raw);
        var key = TextNormalizer.ToKey(raw);
        if (key.Length == 0)
        {
            return true;
        }

        if (key.StartsWith("chua"))
        {
            value = WorkPermitValues.Pending;
        }
        else if (key is "kc" || key.StartsWith("khong can"))
        {
            value = WorkPermitValues.NotRequired;
        }
        else if (key is "c" or "co" or "x" or "yes" or "y" or "v" || key.StartsWith("co gplv") || key.StartsWith("da co"))
        {
            value = WorkPermitValues.Granted;
        }

        return true;
    }

    /// <summary>TT đánh lại trong từng nhóm đầu mục, theo thứ tự đầu mục rồi mã công việc.</summary>
    public static IReadOnlyList<(TItem Item, int Tt)> OrderForGrid<TItem, TWorker>(
        IEnumerable<TItem> items, IReadOnlyDictionary<int, WorkCategory> categories)
        where TItem : WorkItemBase<TWorker>
        where TWorker : WorkItemWorkerBase
    {
        var tt = new Dictionary<int, int>();
        return items
            .OrderBy(x => categories.GetValueOrDefault(x.WorkCategoryId)?.SortOrder ?? int.MaxValue)
            .ThenBy(x => x.WorkCategoryId)
            // Trong đầu mục: theo mã công việc (01, 02…), giống file Excel (TT đi theo thứ tự mã)
            .ThenBy(x => x.CodeSeq).ThenBy(x => x.Id)
            .Select(x =>
            {
                tt[x.WorkCategoryId] = tt.GetValueOrDefault(x.WorkCategoryId) + 1;
                return (x, tt[x.WorkCategoryId]);
            })
            .ToList();
    }
}