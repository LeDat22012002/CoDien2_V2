namespace Server.Modules.WorkReports.DTOs;

/// <summary>Loại dữ liệu dán: dòng công việc (sheet tổ/kíp) hoặc vật tư (sheet VẬT TƯ SỬ DỤNG).</summary>
public static class WorkReportPasteKinds
{
    public const string Items = "ITEMS";
    public const string Materials = "MATERIALS";
}

/// <summary>Độ tin nhận dạng 1 cột dán.</summary>
public static class WorkReportPasteConfidences
{
    /// <summary>Chắc: theo tiêu đề cột / hàng số cột, nội dung đặc trưng, hoặc nằm liền chuỗi cột chắc chắn.</summary>
    public const string High = "HIGH";

    /// <summary>Chưa chắc: đoán theo thứ tự (chữ tự do, số) — dải "Cột dán → Cột mẫu" hiện để người dùng kiểm tra.</summary>
    public const string Low = "LOW";

    /// <summary>Cột trống (không có dữ liệu ở dòng nào).</summary>
    public const string Empty = "EMPTY";

    /// <summary>Người dùng tự chọn.</summary>
    public const string User = "USER";
}

/// <summary>
/// Dán từ Excel (03/12/2026): nội dung copy từ file mẫu (cột cách nhau bằng Tab, ô nhiều dòng trong dấu ngoặc kép) của
/// 1 tổ/kíp → dữ liệu xem trước như nhập file. Không ghi DB.
/// </summary>
public class WorkReportPasteRequest
{
    public int WorkshopId { get; set; }
    public int WeekId { get; set; }

    /// <summary>PLAN | REPORT.</summary>
    public string Phase { get; set; } = string.Empty;

    /// <summary>Form (tổ/kíp) dán vào.</summary>
    public int FormId { get; set; }

    /// <summary>ITEMS | MATERIALS.</summary>
    public string Kind { get; set; } = WorkReportPasteKinds.Items;

    /// <summary>Nội dung clipboard dạng text (Excel: Tab giữa các cột, xuống dòng giữa các hàng).</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Ghép cột người dùng chọn lại (dải "Cột dán → Cột mẫu"): phần tử i = số cột mẫu của cột dán thứ i
    /// (<see cref="WorkReportPasteFieldDto.No"/>), null / 0 = bỏ qua cột. Null = tự nhận dạng.
    /// </summary>
    public List<int?>? Mapping { get; set; }
}

/// <summary>1 cột mẫu ghép được (lựa chọn của ô "Cột mẫu").</summary>
public class WorkReportPasteFieldDto
{
    /// <summary>Số cột trong file mẫu (1)…(18); cột ẩn: 101 ID, 102 RowVersion, 103 loại dòng.</summary>
    public int No { get; set; }

    /// <summary>Trường của dòng nhập (vd "description").</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Nhãn hiển thị, vd "(6) Hạng mục công việc".</summary>
    public string Label { get; set; } = string.Empty;
}

/// <summary>Kết quả nhận dạng 1 cột dán.</summary>
public class WorkReportPasteColumnDto
{
    /// <summary>Thứ tự cột dán (0 = cột đầu).</summary>
    public int Index { get; set; }

    /// <summary>Số cột mẫu đã ghép; null = bỏ qua (không nhận ra / người dùng bỏ).</summary>
    public int? FieldNo { get; set; }

    /// <summary>HIGH | LOW | EMPTY | USER.</summary>
    public string Confidence { get; set; } = WorkReportPasteConfidences.High;

    /// <summary>Lý do ngắn, vd "Theo tiêu đề cột", "Khớp mã đầu mục", "Chữ tự do: đoán theo thứ tự".</summary>
    public string? Reason { get; set; }

    /// <summary>Giá trị mẫu (ô đầu tiên có dữ liệu) để người dùng nhận ra cột.</summary>
    public string? Sample { get; set; }

    /// <summary>Tiêu đề cột trong nội dung dán (nếu có copy hàng tiêu đề).</summary>
    public string? Header { get; set; }
}

/// <summary>Kết quả dán: dữ liệu xem trước (dùng chung màn xem trước nhập Excel) + cách ghép cột.</summary>
public class WorkReportPastePreviewDto
{
    /// <summary>ITEMS | MATERIALS.</summary>
    public string Kind { get; set; } = WorkReportPasteKinds.Items;

    public int FormId { get; set; }

    /// <summary>Dữ liệu xem trước; kiểm tra lại / lưu như nhập file (POST paste/validate, paste/commit).</summary>
    public WorkReportImportPreviewDto Preview { get; set; } = new();

    /// <summary>Cách ghép từng cột dán.</summary>
    public IReadOnlyList<WorkReportPasteColumnDto> Columns { get; set; } = [];

    /// <summary>Cột mẫu chọn được (theo loại dán + giai đoạn), đúng thứ tự file mẫu.</summary>
    public IReadOnlyList<WorkReportPasteFieldDto> Fields { get; set; } = [];

    /// <summary>Có cột đoán chưa chắc / không nhận ra → hiện dải "Cột dán → Cột mẫu".</summary>
    public bool NeedsColumnReview { get; set; }

    /// <summary>Cảnh báo chung, vd "Dữ liệu dán có vẻ của tổ/kíp khác".</summary>
    public IReadOnlyList<string> Warnings { get; set; } = [];
}