using Server.Modules.WorkReports.DTOs;

namespace Server.Modules.WorkReports.Services.Interfaces;

/// <summary>Gợi ý người thực hiện (dùng chung kế hoạch / báo cáo).</summary>
public interface IWorkerOptionService
{
    /// <summary>Scope UNIT (tổ/kíp) | TEAM (đội) | WORKSHOP (xưởng).</summary>
    Task<IReadOnlyList<WorkerOptionDto>> GetWorkerOptionsAsync(
        WorkerOptionFilterRequest filter, CancellationToken cancellationToken);

    /// <summary>Nhân viên của tổ/kíp (kể cả đơn vị con) trên sơ đồ, không kiểm tra quyền: dùng cho "Cả tổ".</summary>
    Task<IReadOnlyList<WorkerOptionDto>> GetUnitMembersAsync(int unitId, CancellationToken cancellationToken);

    /// <summary>Quân số (số nhân viên như <see cref="GetUnitMembersAsync"/>) của nhiều tổ/kíp, 1 lần đọc sơ đồ.</summary>
    Task<IReadOnlyDictionary<int, int>> GetMemberCountsAsync(
        IReadOnlyCollection<Entities.WorkReportUnit> units, CancellationToken cancellationToken);

    /// <summary>
    /// "Cả tổ" theo từng tổ: nhân viên các tổ gợi ý được chọn của đơn vị (tổ không thuộc tổ gợi ý → 400), kèm tên tổ.
    /// </summary>
    Task<(IReadOnlyList<WorkerOptionDto> Members, IReadOnlyList<OrgUnitOptionDto> Groups)> GetGroupMembersAsync(
        int unitId, IReadOnlyCollection<int> groupOrgUnitIds, CancellationToken cancellationToken);
}

/// <summary>Kế hoạch tuần: lưới, tổng hợp, thêm/sửa/xóa dòng (trong hạn kế hoạch hoặc khi admin mở khóa).</summary>
public interface IWorkPlanService
{
    Task<WorkGridDto<WeeklyPlanFormDto>> GetGridAsync(WorkReportGridRequest request, CancellationToken cancellationToken);

    Task<WorkReportSummaryDto> GetSummaryAsync(WorkReportGridRequest request, CancellationToken cancellationToken);

    Task<WorkPlanItemDto> CreateAsync(int formId, PlanItemRequest request, CancellationToken cancellationToken);

    /// <summary>Body có rowVersion; người khác vừa sửa → 409 kèm dòng mới nhất.</summary>
    Task<WorkPlanItemDto> UpdateAsync(int id, UpdatePlanItemRequest request, CancellationToken cancellationToken);

    /// <summary>Xóa cả vật tư kế hoạch của dòng. Mã đã cấp không dùng lại.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <summary>
/// Báo cáo tuần: lưới, tổng hợp (dòng kế hoạch tự đồng bộ khi báo cáo mở), việc phát sinh thêm/sửa/xóa,
/// dòng từ kế hoạch chỉ nhập (12)–(18) và hủy / bỏ hủy.
/// </summary>
public interface IWorkReportService
{
    Task<WorkGridDto<WeeklyReportFormDto>> GetGridAsync(WorkReportGridRequest request, CancellationToken cancellationToken);

    Task<WorkReportSummaryDto> GetSummaryAsync(WorkReportGridRequest request, CancellationToken cancellationToken);

    /// <summary>Thêm việc phát sinh (không có trong kế hoạch).</summary>
    Task<WorkReportItemDto> CreateAsync(int formId, ReportItemRequest request, CancellationToken cancellationToken);

    /// <summary>Việc phát sinh: sửa mọi cột. Dòng từ kế hoạch: chỉ (12)(14)–(18). Dòng đã hủy: không sửa.</summary>
    Task<WorkReportItemDto> UpdateAsync(int id, UpdateReportItemRequest request, CancellationToken cancellationToken);

    /// <summary>Hủy việc kế hoạch không thực hiện (lý do bắt buộc): không tính giờ công báo cáo.</summary>
    Task<WorkReportItemDto> CancelAsync(int id, CancelReportItemRequest request, CancellationToken cancellationToken);

    /// <summary>Bỏ hủy.</summary>
    Task<WorkReportItemDto> RestoreAsync(int id, RestoreReportItemRequest request, CancellationToken cancellationToken);

    /// <summary>Chỉ việc phát sinh; xóa cả vật tư báo cáo của dòng.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <summary>Vật tư của 1 giai đoạn (kế hoạch hoặc báo cáo; 2 bản đăng ký riêng).</summary>
public interface IWorkMaterialService
{
    Task<IReadOnlyList<WorkMaterialDto>> GetByFormAsync(int formId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkMaterialDto>> GetWorkshopMaterialsAsync(
        WorkshopMaterialFilterRequest filter, CancellationToken cancellationToken);

    Task<WorkMaterialDto> CreateAsync(int formId, CreateWorkMaterialRequest request, CancellationToken cancellationToken);

    Task<WorkMaterialDto> UpdateAsync(int id, UpdateWorkMaterialRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

public interface IWorkPlanMaterialService : IWorkMaterialService;

public interface IWorkReportMaterialService : IWorkMaterialService;