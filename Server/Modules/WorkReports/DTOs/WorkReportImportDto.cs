namespace Server.Modules.WorkReports.DTOs;

// ===== Request =====

/// <summary>Tải file mẫu đã điền lên để xem trước (multipart/form-data). Xưởng / tuần / giai đoạn phải khớp file.</summary>
public class WorkReportImportUploadRequest
{
    public int WorkshopId { get; set; }
    public int WeekId { get; set; }

    /// <summary>PLAN | REPORT.</summary>
    public string Phase { get; set; } = string.Empty;

    public IFormFile? File { get; set; }
}

/// <summary>
/// Dữ liệu nhập (đọc từ file, có thể đã sửa ở màn xem trước): gửi lại để kiểm tra lại / lưu.
/// Server luôn kiểm tra lại từ đầu; các trường kết quả (Status, Errors…) do Server điền, gửi lên bị bỏ qua.
/// </summary>
public class WorkReportImportDataDto
{
    public int WorkshopId { get; set; }
    public int WeekId { get; set; }
    public string Phase { get; set; } = string.Empty;
    public string? FileName { get; set; }

    /// <summary>
    /// File mẫu của tuần khác (vd "Tuần 49 (30/11 – 06/12/2026)"): mọi dòng nhập như dòng mới vào tuần đang chọn, dòng
    /// ngoài tuần báo lỗi và không lưu. Null = file đúng tuần. Client gửi lại nguyên khi kiểm tra lại.
    /// </summary>
    public string? SourceWeekLabel { get; set; }

    public List<WorkReportImportItemRow> Items { get; set; } = [];
    public List<WorkReportImportMaterialRow> Materials { get; set; } = [];
}

/// <summary>Phần chung 1 dòng nhập: vị trí trong file, ID web, lựa chọn của người dùng, kết quả kiểm tra.</summary>
public abstract class WorkReportImportRowBase
{
    /// <summary>Khóa dòng trong lần nhập (vd "I:12"), không đổi khi sửa ở màn xem trước.</summary>
    public string Key { get; set; } = string.Empty;

    public int FormId { get; set; }
    public string SheetName { get; set; } = string.Empty;

    /// <summary>Số hàng trong sheet (để báo lỗi "sheet!hàng").</summary>
    public int SheetRow { get; set; }

    /// <summary>ID trên web (cột ẩn); null = dòng mới.</summary>
    public int? Id { get; set; }

    public string? RowVersion { get; set; }

    /// <summary>Người dùng chọn bỏ qua dòng này khi lưu.</summary>
    public bool Skip { get; set; }

    /// <summary>Dòng xung đột (web đã sửa sau khi tải file): người dùng chọn ghi đè bằng file.</summary>
    public bool Overwrite { get; set; }

    /// <summary>
    /// Dòng mới (không ID) tự ghép với dòng đã có trên web vì giống nội dung (nhập lại file cũ, 05/12/2026): Server điền
    /// Id (RowVersion rỗng → khác web thì là Xung đột, mặc định giữ web); Client gửi lại nguyên.
    /// </summary>
    public bool AutoMatched { get; set; }

    /// <summary>Dòng mới giống dòng đã có / đã xóa trên web (mặc định bỏ qua): người dùng chọn vẫn thêm.</summary>
    public bool ForceAdd { get; set; }

    /// <summary>Server điền: dòng mới bị bỏ qua vì giống dòng đã có / đã xóa trên web (Client hiện ô "Vẫn thêm").</summary>
    public bool IsDuplicate { get; set; }

    // ----- Kết quả (Server điền) -----

    /// <summary><see cref="WorkReportImportStatuses"/>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Lỗi theo trường (tên thuộc tính camelCase của dòng).</summary>
    public Dictionary<string, string[]> Errors { get; set; } = [];

    public List<string> Warnings { get; set; } = [];

    /// <summary>Trường có giá trị khác web (dòng sửa) — tô màu ở màn xem trước.</summary>
    public List<string> ChangedFields { get; set; } = [];

    /// <summary>Giá trị web của các trường (để hiện "web → file").</summary>
    public Dictionary<string, string?> WebValues { get; set; } = [];

    /// <summary>Trường chỉ xem (vd cột (3)–(11) của dòng báo cáo lấy từ kế hoạch).</summary>
    public List<string> LockedFields { get; set; } = [];

    /// <summary>Lý do bỏ qua / xung đột.</summary>
    public string? Message { get; set; }
}

/// <summary>1 dòng công việc ở sheet tổ/kíp; giá trị ô dạng chữ như người dùng thấy (Server đọc / chuẩn hóa khi kiểm tra).</summary>
public class WorkReportImportItemRow : WorkReportImportRowBase
{
    /// <summary>(3) Mã đầu mục, vd BT-LV1.</summary>
    public string? CategoryCode { get; set; }

    /// <summary>(4) Mã công việc: dòng có sẵn = mã web; dòng mới = mã tạm (vd M1) để vật tư gắn vào.</summary>
    public string? Code { get; set; }

    /// <summary>(5) Mã thiết bị (hoặc tên khi không có mã).</summary>
    public string? Equipment { get; set; }

    public string? Description { get; set; }

    /// <summary>(7) "18/11/2026" hoặc "16/11 – 18/11/2026".</summary>
    public string? Dates { get; set; }

    /// <summary>(9) Tên cách nhau dấu phẩy, hoặc "Cả tổ" / "Cả tổ Lò cao 1, 2".</summary>
    public string? Workers { get; set; }

    /// <summary>
    /// (8) Số người (kế hoạch, 30/11/2026): chỉ dùng khi (9) trống (chưa biết ai làm); có tên thì (8) đếm theo (9).
    /// </summary>
    public string? WorkerCount { get; set; }

    /// <summary>(10) KTV phụ trách: họ tên cách nhau dấu phẩy (kỹ sư được phân công tổ/kíp hoặc người nhập); trống = người nhập.</summary>
    public string? Engineers { get; set; }

    public string? PlannedMinutes { get; set; }
    public string? ActualMinutes { get; set; }
    public string? ResultPercent { get; set; }
    public string? WorkPermit { get; set; }
    public string? FiveS { get; set; }
    public string? Explanation { get; set; }
    public string? Note { get; set; }
}

/// <summary>1 dòng ở sheet VẬT TƯ SỬ DỤNG.</summary>
public class WorkReportImportMaterialRow : WorkReportImportRowBase
{
    /// <summary>Mã công việc (mã web hoặc mã tạm của dòng mới cùng tổ/kíp trong file).</summary>
    public string? WorkItemCode { get; set; }

    public string? MaterialCode { get; set; }
    public string? MaterialName { get; set; }
    public string? Uom { get; set; }

    /// <summary>Kế hoạch: số lượng; báo cáo: chỉ xem.</summary>
    public string? PlannedQuantity { get; set; }

    /// <summary>Báo cáo: số lượng thực tế.</summary>
    public string? ActualQuantity { get; set; }

    public string? Note { get; set; }
    public string? UsageDate { get; set; }

    /// <summary>Mã mục đích (BTBD, BTSC…).</summary>
    public string? PurposeCode { get; set; }

    /// <summary>
    /// KTV phụ trách (chỉ xem, Server điền khi kiểm tra): theo dòng công việc của mã CV (dòng web, hoặc dòng mới trong
    /// file / nội dung dán), dòng chưa có KTV thì KTV của tổ/kíp. Không đọc từ file.
    /// </summary>
    public string? Engineers { get; set; }
}

// ===== Response =====

/// <summary>Kết quả đọc + kiểm tra (không ghi DB).</summary>
public class WorkReportImportPreviewDto : WorkReportImportDataDto
{
    public string WorkshopName { get; set; } = string.Empty;
    public string WeekLabel { get; set; } = string.Empty;

    /// <summary>"Tuần 49 tháng 11 năm 2026" — như tiêu đề sheet Excel (màn xem trước dựng tiêu đề giống file).</summary>
    public string WeekText { get; set; } = string.Empty;

    /// <summary>Đầu mục (thứ tự như file): màn xem trước chèn dòng đầu mục "A · BT-LV1 – …" như sheet tổ/kíp.</summary>
    public IReadOnlyList<WorkCategoryDto> Categories { get; set; } = [];

    public IReadOnlyList<WorkReportImportFormDto> Forms { get; set; } = [];
    public WorkReportImportCountsDto ItemCounts { get; set; } = new();
    public WorkReportImportCountsDto MaterialCounts { get; set; } = new();

    /// <summary>Có dòng sẽ được lưu (mới / sửa).</summary>
    public bool CanCommit { get; set; }
}

/// <summary>1 tổ/kíp có trong file.</summary>
public class WorkReportImportFormDto
{
    public int FormId { get; set; }
    public int UnitId { get; set; }
    public string UnitName { get; set; } = string.Empty;
    public string SheetName { get; set; } = string.Empty;

    /// <summary>I, II, III… theo thứ tự tổ/kíp trong xưởng (dòng tổ/kíp như file Excel).</summary>
    public string? OrderLabel { get; set; }

    /// <summary>Người nhập đang được thêm / sửa dòng của tổ/kíp (form mở + có quyền).</summary>
    public bool CanImport { get; set; }

    public string? Message { get; set; }

    /// <summary>Lựa chọn cột (10) KTV phụ trách: kỹ sư được phân công tổ/kíp + người nhập.</summary>
    public IReadOnlyList<EngineerOptionDto> Engineers { get; set; } = [];

    /// <summary>
    /// Lựa chọn cột (9) người thực hiện: nhân viên tổ/kíp (đơn vị có tổ gợi ý: kèm tổ của từng người). Báo cáo:
    /// AbsentDates = ngày vắng trong tuần (Client tô đỏ / ẩn người vắng ngày của dòng).
    /// </summary>
    public IReadOnlyList<WorkerOptionDto> Members { get; set; } = [];
}

public class WorkReportImportCountsDto
{
    public int New { get; set; }
    public int Update { get; set; }
    public int Unchanged { get; set; }
    public int Error { get; set; }
    public int Conflict { get; set; }
    public int Skipped { get; set; }
}

/// <summary>Kết quả lưu.</summary>
public class WorkReportImportResultDto
{
    public int CreatedItems { get; set; }
    public int UpdatedItems { get; set; }
    public int CreatedMaterials { get; set; }
    public int UpdatedMaterials { get; set; }

    /// <summary>Dòng không lưu (lỗi, xung đột giữ bản web, bỏ qua, không đổi).</summary>
    public int NotSaved { get; set; }
}

// ===== Giá trị cố định =====

public static class WorkReportImportStatuses
{
    /// <summary>Dòng mới sẽ được thêm.</summary>
    public const string New = "NEW";

    /// <summary>Dòng có sẵn có ô khác web, sẽ được sửa.</summary>
    public const string Update = "UPDATE";

    public const string Unchanged = "UNCHANGED";

    /// <summary>Có lỗi: không lưu tới khi sửa hoặc chọn bỏ qua.</summary>
    public const string Error = "ERROR";

    /// <summary>Web đã sửa sau khi tải file: giữ bản web trừ khi chọn ghi đè.</summary>
    public const string Conflict = "CONFLICT";

    /// <summary>Không lưu (người dùng bỏ qua, không có quyền, dòng đã xóa trên web…).</summary>
    public const string Skipped = "SKIPPED";
}

// ===== Dán từ Excel – form báo cáo theo cá nhân (KHTH, 13/12/2026) =====

/// <summary>
/// Lưu các dòng dán (đã đọc, đoán cột / việc và sửa ở màn xem trước trên web) của nhóm báo cáo theo cá nhân trong 1
/// transaction: lỗi bất kỳ dòng nào thì không lưu dòng nào.
/// </summary>
public class PersonalPasteCommitRequest
{
    public int WorkshopId { get; set; }
    public int WeekId { get; set; }

    /// <summary>PLAN | REPORT.</summary>
    public string Phase { get; set; } = string.Empty;

    public List<PersonalPasteRowRequest> Rows { get; set; } = [];
}

/// <summary>1 dòng dán: thêm vào đơn vị FormId (ItemId trống) hoặc sửa dòng ItemId của đơn vị đó.</summary>
public class PersonalPasteRowRequest
{
    /// <summary>Hàng trong vùng dán (1-based), để báo lỗi.</summary>
    public int Line { get; set; }

    public int FormId { get; set; }
    public int? ItemId { get; set; }

    /// <summary>Kế hoạch: dữ liệu dòng (sửa: kèm RowVersion).</summary>
    public UpdatePlanItemRequest? Plan { get; set; }

    /// <summary>Báo cáo: dữ liệu dòng (sửa: kèm RowVersion; IsFixed = thêm vào mục I).</summary>
    public UpdateReportItemRequest? Report { get; set; }
}