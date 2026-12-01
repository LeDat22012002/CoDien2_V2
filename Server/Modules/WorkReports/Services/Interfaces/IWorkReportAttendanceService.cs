using Server.Modules.WorkReports.DTOs;

namespace Server.Modules.WorkReports.Services.Interfaces;

/// <summary>Tab "Nhân sự tổ" của báo cáo: danh sách nhân sự, tick vắng, có mặt so với nhân lực quy đổi.</summary>
public interface IWorkReportAttendanceService
{
    /// <summary>Nhân sự + ngày vắng + thống kê các tổ/kíp người gọi xem được trong xưởng, tuần.</summary>
    Task<WorkReportAttendanceSheetDto> GetSheetAsync(WorkReportAttendanceRequest request, CancellationToken cancellationToken);

    /// <summary>Tick / bỏ tick vắng 1 người 1 ngày (quyền sửa báo cáo của tổ/kíp, báo cáo đang mở).</summary>
    Task SetAbsenceAsync(int formId, SetWorkAbsenceRequest request, CancellationToken cancellationToken);
}