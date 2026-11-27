using Server.Modules.WorkReports.DTOs;

namespace Server.Modules.WorkReports.Services.Interfaces;

/// <summary>
/// Nhập Excel kế hoạch / báo cáo tuần theo xưởng. Bước 1: file mẫu nhập (file xuất + ID ẩn, dropdown, dòng trống,
/// công thức sống). Các bước đọc file, xem trước, lưu làm sau.
/// </summary>
public interface IWorkReportImportService
{
    /// <summary>
    /// File mẫu nhập của xưởng / tuần / giai đoạn: chỉ các tổ/kíp người gọi được nhập (thêm / sửa dòng) lúc tải.
    /// </summary>
    Task<WorkReportExportFile> BuildTemplateAsync(WorkReportExportRequest request, CancellationToken cancellationToken);
}