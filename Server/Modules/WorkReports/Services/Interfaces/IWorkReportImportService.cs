using Server.Modules.WorkReports.DTOs;

namespace Server.Modules.WorkReports.Services.Interfaces;

/// <summary>
/// Nhập Excel kế hoạch / báo cáo tuần theo xưởng: file mẫu → tải lên xem trước (không ghi DB) → sửa, kiểm tra lại →
/// lưu (1 transaction qua các service của lưới). HUONG_DAN mục 27.
/// </summary>
public interface IWorkReportImportService
{
    /// <summary>
    /// File mẫu nhập của xưởng / tuần / giai đoạn: chỉ các tổ/kíp người gọi được nhập (thêm / sửa dòng) lúc tải.
    /// </summary>
    Task<WorkReportExportFile> BuildTemplateAsync(WorkReportExportRequest request, CancellationToken cancellationToken);

    /// <summary>Đọc file mẫu đã điền, kiểm tra từng dòng; không ghi DB.</summary>
    Task<WorkReportImportPreviewDto> PreviewAsync(WorkReportImportUploadRequest request, CancellationToken cancellationToken);

    /// <summary>Kiểm tra lại dữ liệu (đã sửa ở màn xem trước); không ghi DB.</summary>
    Task<WorkReportImportPreviewDto> ValidateAsync(WorkReportImportDataDto data, CancellationToken cancellationToken);

    /// <summary>Kiểm tra lại rồi lưu các dòng mới / sửa hợp lệ trong 1 transaction (lỗi bất kỳ → không lưu gì).</summary>
    Task<WorkReportImportResultDto> CommitAsync(WorkReportImportDataDto data, CancellationToken cancellationToken);
}
