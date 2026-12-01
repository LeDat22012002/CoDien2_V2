using Server.Shared.Entities;

namespace Server.Modules.WorkReports.Entities;

/// <summary>
/// Nhân sự tổ vắng cả ngày (01/12/2026, tab "Nhân sự tổ" của báo cáo). Mỗi người mỗi ngày tối đa 1 dòng.
/// Đếm vắng của tổ/kíp theo <see cref="WorkReportUnitId"/> (tổ/kíp nơi tick, giữ đúng số liệu tuần cũ khi điều chuyển người);
/// ẩn người vắng ở ô chọn người thực hiện theo <see cref="EmployeeId"/>. Bỏ tick = xóa mềm (giữ người / lúc bỏ).
/// </summary>
public class WorkReportAbsence : BaseEntity
{
    public int WorkReportUnitId { get; set; }

    /// <summary>Employee.Id của người vắng.</summary>
    public int EmployeeId { get; set; }

    /// <summary>Ngày vắng (cả ngày). Tổ HC không tick Chủ nhật.</summary>
    public DateOnly AbsenceDate { get; set; }

    public WorkReportUnit WorkReportUnit { get; set; } = null!;
}