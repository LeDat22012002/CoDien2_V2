using Server.Modules.WorkReports.Entities;

namespace Server.Modules.WorkReports.Repositories.Interfaces;

/// <summary>Dòng kế hoạch (<see cref="WorkPlanItem"/>) hoặc dòng báo cáo (<see cref="WorkReportItem"/>), kèm người thực hiện.</summary>
public interface IWorkItemRepository<TItem> where TItem : class
{
    /// <summary>Không tracking.</summary>
    Task<IReadOnlyList<TItem>> GetByFormIdsAsync(IReadOnlyCollection<int> formIds, CancellationToken cancellationToken);

    /// <summary>Không tracking.</summary>
    Task<IReadOnlyList<TItem>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken);

    /// <summary>Không tracking.</summary>
    Task<TItem?> GetByIdAsync(int id, CancellationToken cancellationToken);

    /// <summary>Có tracking.</summary>
    Task<TItem?> FindByIdAsync(int id, CancellationToken cancellationToken);

    Task<int> GetMaxSortOrderAsync(int formId, CancellationToken cancellationToken);

    /// <summary>Các dòng (chưa xóa) của form đang dùng mã code (không phân biệt hoa thường).</summary>
    Task<IReadOnlyList<WorkItemCodeUsage>> GetCodeUsagesAsync(int formId, string code, CancellationToken cancellationToken);

    /// <summary>Dòng ĐÃ XÓA (xóa mềm) của các form: nhập lại file cũ không thêm lại dòng người dùng đã xóa trên web.</summary>
    Task<IReadOnlyList<WorkItemContent>> GetDeletedByFormIdsAsync(
        IReadOnlyCollection<int> formIds, CancellationToken cancellationToken);

    void Add(TItem item);

    void Remove(TItem item);

    /// <summary>Gắn rowVersion client gửi lên làm giá trị gốc để EF phát hiện người khác đã sửa (409).</summary>
    void PrepareConcurrentUpdate(TItem item, byte[] clientRowVersion);
}

/// <summary>1 dòng đang dùng 1 mã công việc: để kiểm tra dùng chung mã (cùng đầu mục, khác ngày).</summary>
public sealed record WorkItemCodeUsage(int Id, string Code, int WorkCategoryId, DateOnly StartDate, DateOnly EndDate, int CodeSeq);

/// <summary>Nội dung dùng để nhận ra dòng giống nhau: đầu mục, hạng mục, thiết bị, ngày.</summary>
public sealed record WorkItemContent(
    int Id, int WeeklyFormId, string Code, int WorkCategoryId, string Description, string? EquipmentCode,
    string? EquipmentName, DateOnly StartDate);

public interface IWorkPlanItemRepository : IWorkItemRepository<WorkPlanItem>;

public interface IWorkReportItemRepository : IWorkItemRepository<WorkReportItem>
{
    /// <summary>Có tracking, kèm người thực hiện: dòng báo cáo lấy từ kế hoạch của các form.</summary>
    Task<IReadOnlyList<WorkReportItem>> FindPlanLinkedByFormIdsAsync(
        IReadOnlyCollection<int> formIds, CancellationToken cancellationToken);

    /// <summary>
    /// Id dòng kế hoạch mà dòng báo cáo tương ứng đã bị xóa (xóa mềm) ở các form: đồng bộ không tạo lại (07/12/2026).
    /// </summary>
    Task<IReadOnlySet<int>> GetDeletedPlanItemIdsAsync(IReadOnlyCollection<int> formIds, CancellationToken cancellationToken);

    /// <summary>Không tracking: dòng báo cáo (chưa xóa) lấy từ dòng kế hoạch planItemId.</summary>
    Task<WorkReportItem?> GetByPlanItemIdAsync(int planItemId, CancellationToken cancellationToken);
}