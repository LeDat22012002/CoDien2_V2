using Server.Modules.Employees.Services.Interfaces;
using Server.Modules.Organization.Entities;
using Server.Modules.Organization.Services.Interfaces;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Constants;
using Server.Shared.Exceptions;
using Server.Shared.Services;

namespace Server.Modules.WorkReports.Services;

public class WorkReportScopeService(
    IEmployeeService employeeService,
    IAssignmentService assignmentService,
    IPermissionChecker permissionChecker,
    ICurrentUserService currentUserService,
    IWorkReportUnitRepository unitRepository,
    IWorkReportSettingRepository settingRepository,
    IOrgTreeProvider orgTreeProvider) : IWorkReportScopeService
{
    private const string InvalidSessionMessage = "Phiên đăng nhập không hợp lệ hoặc đã hết hạn.";

    private WorkReportScope? _scope;

    public async Task<WorkReportScope> GetScopeAsync(CancellationToken cancellationToken)
    {
        if (_scope is not null)
        {
            return _scope;
        }

        var userId = currentUserService.UserId ?? throw new UnauthorizedException(InvalidSessionMessage);
        Task<bool> Has(string code) => permissionChecker.HasPermissionAsync(userId, code, cancellationToken);

        var canConfigure = await Has(PermissionCodes.WorkReports.Configure);
        var canSubmit = await Has(PermissionCodes.WorkReports.Submit);
        var canManage = await Has(PermissionCodes.WorkReports.Manage);
        var canAssignEngineers = await Has(PermissionCodes.WorkReports.AssignEngineers);
        var canUnlock = await Has(PermissionCodes.WorkReports.Unlock);
        var canExport = await Has(PermissionCodes.WorkReports.Export);
        var canImport = await Has(PermissionCodes.WorkReports.Import);
        var hasWorkshopScope = await Has(PermissionCodes.WorkReports.WorkshopScope);
        var hasTeamScope = await Has(PermissionCodes.WorkReports.TeamScope);
        var planRights = new PhaseRights(
            await Has(PermissionCodes.WorkReports.PlanCreate),
            await Has(PermissionCodes.WorkReports.PlanUpdate),
            await Has(PermissionCodes.WorkReports.PlanDelete));
        var reportRights = new PhaseRights(
            await Has(PermissionCodes.WorkReports.ReportCreate),
            await Has(PermissionCodes.WorkReports.ReportUpdate),
            await Has(PermissionCodes.WorkReports.ReportDelete));

        var employeeId = await employeeService.GetCurrentEmployeeIdAsync(cancellationToken);
        var engineerUnitIds = new HashSet<int>();
        IReadOnlyList<EngineerAssignmentPeriod> engineerHistory = [];
        var headTeamIds = new HashSet<int>();
        var headWorkshopIds = new HashSet<int>();
        var memberOrgUnitIds = new HashSet<int>();
        var workshopScopeIds = new HashSet<int>();

        // Mã quyền quyết định vai trò; phân công / sơ đồ tổ chức quyết định tổ, đội, xưởng nào
        if (employeeId is { } id && canSubmit)
        {
            engineerUnitIds.UnionWith(await unitRepository.GetUnitIdsOfEngineerAsync(id, Today, cancellationToken));
            engineerHistory = await unitRepository.GetEngineerHistoryAsync(id, cancellationToken);
        }

        // Chức vụ trên sơ đồ chỉ có tác dụng khi có ít nhất 1 quyền dùng theo chức vụ
        var usesHeadPositions = canManage || canAssignEngineers || canUnlock || planRights.Any || reportRights.Any;
        if (employeeId is { } managerId && usesHeadPositions)
        {
            var tree = await orgTreeProvider.GetAsync(cancellationToken);
            var positions = await assignmentService.GetCurrentAssignmentsAsync([managerId], cancellationToken);
            if (hasWorkshopScope)
            {
                // workshop-scope (05/12/2026): như quản đốc/phó của xưởng mình thuộc, không cần chức vụ trưởng/phó
                // = xưởng chứa mọi vị trí của mình trên sơ đồ (kể cả vị trí ở cấp xưởng; bỏ cấp nhà máy) + xưởng của
                // tổ/kíp đang phụ trách
                foreach (var position in positions)
                {
                    var unit = tree.Get(position.OrgUnitId);
                    if (unit?.ParentId is not null && tree.GetWorkshop(unit.Id) is { } workshop)
                    {
                        workshopScopeIds.Add(workshop.Id);
                    }
                }

                // Chỉ dùng để biết xưởng (không cho quyền kỹ sư nếu không có work-reports.submit)
                var assignedPeriods = canSubmit
                    ? engineerHistory
                    : await unitRepository.GetEngineerHistoryAsync(managerId, cancellationToken);
                foreach (var period in assignedPeriods.Where(x => x.IsActiveOn(Today)))
                {
                    if (tree.GetWorkshop(period.OrgUnitId) is { } workshop)
                    {
                        workshopScopeIds.Add(workshop.Id);
                    }
                }
            }

            if (hasTeamScope)
            {
                // team-scope (27/12/2026): như đội trưởng/phó của đội mình thuộc, không cần chức vụ trưởng/phó (vd KS sắp lên
                // đội trưởng) = đội (TEAM) chứa vị trí của mình trên sơ đồ + đội của tổ/kíp đang phụ trách. Vị trí ở cấp xưởng
                // / nhà máy (không nằm trong đội nào) không tính
                var assignedPeriods = canSubmit
                    ? engineerHistory
                    : await unitRepository.GetEngineerHistoryAsync(managerId, cancellationToken);
                var orgUnitIds = positions.Select(x => x.OrgUnitId)
                    .Concat(assignedPeriods.Where(x => x.IsActiveOn(Today)).Select(x => x.OrgUnitId));
                foreach (var orgUnitId in orgUnitIds)
                {
                    if (tree.GetTeam(orgUnitId) is not { ParentId: not null } team)
                    {
                        continue;
                    }

                    // Đội trực thuộc Nhà máy (đơn vị cấp 1): như trưởng đơn vị cấp 1, giống chức vụ trưởng/phó thật
                    if (tree.GetWorkshop(team.Id)?.Id == team.Id)
                    {
                        headWorkshopIds.Add(team.Id);
                    }
                    else
                    {
                        headTeamIds.Add(team.Id);
                    }
                }
            }

            if (canAssignEngineers)
            {
                // assign-engineers không cần chức vụ trưởng/phó: chỉ phân công tổ/kíp, đội của chính mình
                // = đơn vị có vị trí của mình trên sơ đồ (mọi chức vụ; bỏ cấp xưởng, nhà máy) + tổ/kíp đang phụ trách
                foreach (var position in positions)
                {
                    var unit = tree.Get(position.OrgUnitId);
                    if (unit is null || unit.ParentId is null || tree.GetWorkshop(unit.Id)?.Id == unit.Id)
                    {
                        continue;
                    }

                    memberOrgUnitIds.Add(unit.Id);
                }

                foreach (var period in engineerHistory.Where(x => x.IsActiveOn(Today)))
                {
                    memberOrgUnitIds.Add(period.OrgUnitId);
                }
            }

            foreach (var position in positions.Where(x => x.UnitRole is UnitRoles.Head or UnitRoles.Deputy))
            {
                var unit = tree.Get(position.OrgUnitId);
                if (unit is null || unit.ParentId is null)
                {
                    // Trưởng/phó Nhà máy (Ban Giám đốc) xem toàn nhà máy ở trang công khai /work-reports
                    continue;
                }

                if (tree.GetWorkshop(unit.Id)?.Id == unit.Id)
                {
                    // Trưởng/phó đơn vị cấp 1 (quản đốc/phó; đội trưởng của đội trực thuộc Nhà máy): cả đơn vị
                    headWorkshopIds.Add(unit.Id);
                }
                else if (unit.TypeCode == OrgUnitTypeCodes.Team)
                {
                    headTeamIds.Add(unit.Id);
                }
            }

            // Xưởng theo workshop-scope dùng y như xưởng mình là quản đốc/phó (xem, cấu hình, phân công, thêm/sửa/xóa, mở khóa
            // — đúng các quyền role đang có)
            headWorkshopIds.UnionWith(workshopScopeIds);
        }

        return _scope = new WorkReportScope
        {
            EmployeeId = employeeId,
            CanConfigure = canConfigure,
            CanManage = canManage,
            CanAssignEngineers = canAssignEngineers,
            CanUnlock = canUnlock,
            CanExport = canExport,
            CanImport = canImport,
            EngineerUnitIds = engineerUnitIds,
            EngineerHistory = engineerHistory,
            HeadTeamIds = headTeamIds,
            HeadWorkshopIds = headWorkshopIds,
            WorkshopScopeIds = workshopScopeIds,
            MemberOrgUnitIds = memberOrgUnitIds,
            PlanRights = planRights,
            ReportRights = reportRights,
        };
    }

    public async Task UsePublicViewAsync(CancellationToken cancellationToken)
    {
        // Rỗng = chưa cấu hình → mọi xưởng
        var ids = (await settingRepository.GetAsync(cancellationToken)).PublicWorkshopIds;
        _scope = new WorkReportScope { CanViewFactory = true, PublicWorkshopIds = ids.Count > 0 ? ids.ToHashSet() : null };
    }

    public Task<WorkReportUnitAccessDto> GetUnitAccessAsync(WorkReportUnit unit, CancellationToken cancellationToken) =>
        GetUnitAccessAsync(unit, null, null, cancellationToken);

    public async Task<WorkReportUnitAccessDto> GetUnitAccessAsync(
        WorkReportUnit unit, int? workshopId, WorkWeek? week, CancellationToken cancellationToken)
    {
        var scope = await GetScopeAsync(cancellationToken);
        var tree = await orgTreeProvider.GetAsync(cancellationToken);
        return ComputeAccess(scope, tree, unit, workshopId, week);
    }

    public async Task<bool> CanManageWorkshopAsync(int workshopId, CancellationToken cancellationToken)
    {
        var scope = await GetScopeAsync(cancellationToken);
        return scope.CanConfigure || scope.ManagedWorkshopIds.Contains(workshopId);
    }

    public async Task<MyWorkReportScopeDto> GetMyScopeAsync(CancellationToken cancellationToken)
    {
        var scope = await GetScopeAsync(cancellationToken);
        var tree = await orgTreeProvider.GetAsync(cancellationToken);
        var units = await unitRepository.GetListAsync(includeInactive: false, cancellationToken);

        var unitsByWorkshop = units
            .GroupBy(x => tree.GetWorkshop(x.OrgUnitId)?.Id ?? 0)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToList());

        var workshops = new List<WorkReportScopeWorkshopDto>();
        foreach (var workshop in tree.GetWorkshops())
        {
            if (scope.PublicWorkshopIds is { } publicIds && !publicIds.Contains(workshop.Id))
            {
                continue;
            }

            var accesses = unitsByWorkshop.GetValueOrDefault(workshop.Id, [])
                .Select(x => ComputeAccess(scope, tree, x))
                .Where(x => x.CanView)
                .ToList();
            var isManager = scope.CanConfigure || scope.ManagedWorkshopIds.Contains(workshop.Id);
            // Từng phụ trách tổ/kíp của xưởng (kể cả tổ đã ngừng dùng / đã xóa): vẫn vào xưởng xem lại các tuần cũ
            var wasEngineer = scope.EngineerHistory.Any(x => tree.GetWorkshop(x.OrgUnitId)?.Id == workshop.Id);

            if (isManager || scope.CanViewFactory || accesses.Count > 0 || wasEngineer)
            {
                workshops.Add(new WorkReportScopeWorkshopDto
                {
                    WorkshopId = workshop.Id,
                    WorkshopName = workshop.Name,
                    IsManager = isManager,
                    Units = accesses,
                });
            }
        }

        return new MyWorkReportScopeDto
        {
            EmployeeId = scope.EmployeeId,
            CanConfigure = scope.CanConfigure,
            CanViewFactory = scope.CanViewFactory,
            CanExport = scope.CanExport,
            CanImport = scope.CanImport,
            Workshops = workshops,
        };
    }

    /// <param name="formWorkshopId">Xưởng đã chụp trong form (tổ đã chuyển xưởng thì tuần cũ thuộc quản đốc xưởng cũ).</param>
    /// <param name="week">
    /// Tuần của form đang xem; null = quyền trên đơn vị nói chung (danh sách tổ/kíp, phân công…).
    /// Kỹ sư đang phụ trách: đủ quyền kỹ sư chỉ với tuần từ lúc bắt đầu phụ trách trở đi (tuần trước đó không xem, không sửa).
    /// Kỹ sư đã bị thay người: chỉ XEM form của tuần từng phụ trách.
    /// </param>
    private static WorkReportUnitAccessDto ComputeAccess(
        WorkReportScope scope, OrgTree tree, WorkReportUnit unit, int? formWorkshopId = null, WorkWeek? week = null)
    {
        var isShift = tree.IsShiftUnit(unit.OrgUnitId);
        var workshopId = formWorkshopId ?? tree.GetWorkshop(unit.OrgUnitId)?.Id;
        // Trang công khai: xưởng tạm ẩn thì không xem được
        var isPublicHidden = scope.PublicWorkshopIds is { } publicIds
                             && (workshopId is not { } publicWsId || !publicIds.Contains(publicWsId));

        var isAdmin = scope.CanConfigure;
        // Quản đốc/phó của xưởng, hoặc có workshop-scope và thuộc xưởng này (đã gộp vào HeadWorkshopIds)
        var isWorkshopHead = workshopId is { } wsId && scope.HeadWorkshopIds.Contains(wsId);
        // Đơn vị tự đặt gắn trực tiếp với đội: OrgUnitId chính là đội
        var isTeamHead = scope.HeadTeamIds.Contains(unit.OrgUnitId)
                         || tree.GetAncestors(unit.OrgUnitId).Any(x => scope.HeadTeamIds.Contains(x.Id));
        // Đang phụ trách: với form của 1 tuần, phân công hiện tại phải bắt đầu trước khi tuần đó kết thúc
        var today = Today;
        var isEngineer = scope.EngineerUnitIds.Contains(unit.Id)
                         && (week is null || scope.EngineerHistory.Any(x =>
                             x.UnitId == unit.Id && x.IsActiveOn(today) && x.StartDate <= week.EndDate));
        // Đã bị thay người (hoặc đơn vị ngừng dùng / đã xóa): chỉ xem tuần từng phụ trách
        var wasEngineer = !isEngineer && scope.EngineerHistory.Any(x =>
            x.UnitId == unit.Id && (week is null || x.Overlaps(week.StartDate, week.EndDate)));
        var isWorkshopManager = scope.CanManage && isWorkshopHead;
        var isTeamManager = scope.CanManage && isTeamHead;

        // Kỹ sư phụ trách: mặc định đủ quyền; người khác: quyền admin cấp, trong đội/xưởng mình là trưởng/phó (admin: mọi xưởng)
        var inHeadScope = isAdmin || isWorkshopHead || isTeamHead;
        var plan = RightsOf(isEngineer, inHeadScope, scope.PlanRights);
        var report = RightsOf(isEngineer, inHeadScope, scope.ReportRights);
        var canUnlock = scope.CanUnlock && inHeadScope;
        // Có quyền assign-engineers (02/12/2026): không cần là trưởng/phó, chỉ phân công tổ/kíp của mình (đang phụ trách,
        // hoặc mình thuộc tổ/kíp đó trên sơ đồ) và các tổ trong đội mình thuộc; trưởng/phó: như cũ; configure: mọi xưởng
        var isOwnUnit = scope.EngineerUnitIds.Contains(unit.Id)
                        || scope.MemberOrgUnitIds.Contains(unit.OrgUnitId)
                        || tree.GetAncestors(unit.OrgUnitId).Any(x => scope.MemberOrgUnitIds.Contains(x.Id));
        var canAssignEngineers = scope.CanAssignEngineers
                                 && (isAdmin || isWorkshopHead || isOwnUnit || (isTeamHead && !isShift));
        var hasGrantedRight = plan.Any || report.Any || canUnlock || canAssignEngineers;

        var role = isWorkshopHead && (isWorkshopManager || hasGrantedRight) ? WorkReportRoles.WorkshopManager
            : isTeamHead && (isTeamManager || hasGrantedRight) ? WorkReportRoles.TeamManager
            : isEngineer ? WorkReportRoles.Engineer
            : isAdmin ? WorkReportRoles.Admin
            // Chỉ có quyền phân công kỹ sư ở tổ/kíp này: xem (để chọn người phụ trách), không thêm/sửa dòng
            : scope.CanViewFactory || wasEngineer || canAssignEngineers ? WorkReportRoles.Viewer
            : WorkReportRoles.None;

        return new WorkReportUnitAccessDto
        {
            UnitId = unit.Id,
            OrgUnitId = unit.OrgUnitId,
            DisplayName = unit.DisplayName,
            LaborType = unit.LaborType,
            SortOrder = unit.SortOrder,
            Role = role,
            CanView = !isPublicHidden && (isAdmin || scope.CanViewFactory || isWorkshopManager || isTeamManager || isEngineer
                      || wasEngineer || hasGrantedRight),
            Plan = plan,
            Report = report,
            CanUnlock = canUnlock,
            CanManageEngineers = canAssignEngineers,
            CanConfigure = isAdmin || isWorkshopManager,
        };
    }

    private static WorkReportRightsDto RightsOf(bool isEngineer, bool inHeadScope, PhaseRights granted)
    {
        var rights = isEngineer ? PhaseRights.All : inHeadScope ? granted : PhaseRights.None;
        return new WorkReportRightsDto { CanCreate = rights.Create, CanUpdate = rights.Update, CanDelete = rights.Delete };
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
}