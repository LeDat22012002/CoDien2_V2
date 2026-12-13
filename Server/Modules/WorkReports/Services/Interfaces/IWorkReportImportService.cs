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

    /// <summary>
    /// Dán từ Excel (1 tổ/kíp): nhận dạng dòng + cột của nội dung copy từ file mẫu → dữ liệu xem trước (kiểm tra lại /
    /// lưu bằng <see cref="ValidateAsync"/> / <see cref="CommitAsync"/>), không ghi DB. HUONG_DAN mục 33.
    /// </summary>
    Task<WorkReportPastePreviewDto> PasteAsync(WorkReportPasteRequest request, CancellationToken cancellationToken);

    /// <summary>Kiểm tra lại rồi lưu các dòng mới / sửa hợp lệ trong 1 transaction (lỗi bất kỳ → không lưu gì).</summary>
    Task<WorkReportImportResultDto> CommitAsync(WorkReportImportDataDto data, CancellationToken cancellationToken);

    /// <summary>
    /// Dán từ Excel của nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): lưu các dòng đã xem trước trên web trong 1
    /// transaction qua chính service thêm / sửa dòng của lưới (quyền, khóa, ngày, mục I / II); lỗi bất kỳ → không lưu gì.
    /// </summary>
    Task<WorkReportImportResultDto> CommitPersonalPasteAsync(
        PersonalPasteCommitRequest request, CancellationToken cancellationToken);
}