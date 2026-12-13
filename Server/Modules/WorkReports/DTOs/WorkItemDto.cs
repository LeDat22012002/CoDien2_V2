namespace Server.Modules.WorkReports.DTOs;

// ===== Response =====

/// <summary>Phần chung của dòng kế hoạch / báo cáo.</summary>
public abstract class WorkItemDtoBase
{
    public int Id { get; set; }
    public int WeeklyFormId { get; set; }

    /// <summary>(1) TT trong nhóm đầu mục của đơn vị (chỉ có ở API lưới).</summary>
    public int? Tt { get; set; }

    public int WorkCategoryId { get; set; }

    /// <summary>(3) Giá trị dropdown đầu mục, vd "BT-LV1".</summary>
    public string CategoryCode { get; set; } = string.Empty;

    public string GroupLetter { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;

    /// <summary>(4) Mã công việc.</summary>
    public string Code { get; set; } = string.Empty;

    public int? EquipmentId { get; set; }
    public string? EquipmentCode { get; set; }
    public string? EquipmentName { get; set; }

    /// <summary>(6) Hạng mục công việc.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>(7) Ngày bắt đầu.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>(7) Ngày kết thúc (bằng ngày bắt đầu = làm trong 1 ngày).</summary>
    public DateOnly EndDate { get; set; }

    /// <summary>(8) Số người = số phần tử Workers.</summary>
    public int WorkerCount { get; set; }

    /// <summary>(8) Số người nhập tay khi (9) trống; null = đếm theo (9). WorkerCount = số tên hoặc số này.</summary>
    public int? ManualWorkerCount { get; set; }

    /// <summary>(9) Người thực hiện.</summary>
    public IReadOnlyList<WorkItemWorkerDto> Workers { get; set; } = [];

    /// <summary>(9) Cả tổ/kíp: hiển thị "Cả tổ"; Workers là danh sách nhân viên tổ/kíp chụp lúc lưu.</summary>
    public bool IsWholeUnit { get; set; }

    /// <summary>(9) "Cả tổ" theo từng tổ (IsWholeUnit = true): các tổ đã chọn; rỗng = cả đơn vị.</summary>
    public IReadOnlyList<OrgUnitOptionDto> WholeGroups { get; set; } = [];

    /// <summary>(10) KTV phụ trách dòng; rỗng = dòng cũ (trước 17/11/2026), Client hiện KTV của form.</summary>
    public IReadOnlyList<EngineerOptionDto> Engineers { get; set; } = [];

    public string? Note { get; set; }
    public int SortOrder { get; set; }

    /// <summary>Form cá nhân (13/12/2026): kiểu ngày (DATES / DAILY), phút/ngày, các ngày làm; null với form xưởng.</summary>
    public string? DayMode { get; set; }
    public decimal? MinutesPerDay { get; set; }
    public IReadOnlyList<DateOnly>? WorkDates { get; set; }

    /// <summary>Base64, gửi lại khi sửa để phát hiện người khác đã sửa trước (409).</summary>
    public string RowVersion { get; set; } = string.Empty;

    public DateTime? UpdatedAt { get; set; }

    /// <summary>Mã NV người sửa cuối (hoặc người tạo).</summary>
    public string? UpdatedBy { get; set; }

    /// <summary>Họ tên người sửa cuối (null nếu mã không còn trong danh sách nhân viên).</summary>
    public string? UpdatedByName { get; set; }
}

/// <summary>Dòng kế hoạch.</summary>
public class WorkPlanItemDto : WorkItemDtoBase
{
    /// <summary>(11)</summary>
    public decimal? PlannedMinutes { get; set; }

    /// <summary>(15) GPLV dự kiến.</summary>
    public string? WorkPermit { get; set; }

    /// <summary>(16) 5S dự kiến.</summary>
    public string? FiveS { get; set; }
}

/// <summary>Dòng báo cáo.</summary>
public class WorkReportItemDto : WorkItemDtoBase
{
    /// <summary>Dòng kế hoạch gốc; null = việc phát sinh.</summary>
    public int? PlanItemId { get; set; }

    /// <summary>Mã công việc của dòng kế hoạch gốc (báo cáo đánh mã riêng; để đối chiếu). Null = việc phát sinh.</summary>
    public string? PlanCode { get; set; }

    /// <summary>Việc phát sinh (không lấy từ kế hoạch, không xếp vào mục cố định): sửa / xóa được mọi cột.</summary>
    public bool IsUnplanned { get; set; }

    /// <summary>Form cá nhân: việc không từ kế hoạch nhưng người nhập xếp vào I. Công việc cố định (sửa / xóa được mọi cột).</summary>
    public bool IsFixed { get; set; }

    /// <summary>Dòng từ kế hoạch đã sửa (3)–(10) ở báo cáo: không theo kế hoạch các cột này nữa (07/12/2026).</summary>
    public bool IsPlanEdited { get; set; }

    /// <summary>(11) Giờ công kế hoạch.</summary>
    public decimal? PlannedMinutes { get; set; }

    /// <summary>(12) Giá trị đã nhập (null = chưa nhập, chưa tính giờ công).</summary>
    public decimal? ActualMinutes { get; set; }

    /// <summary>(12) dùng để cộng: thực tế đã nhập; chưa nhập = 0.</summary>
    public decimal EffectiveActualMinutes { get; set; }

    /// <summary>(13) Chênh lệch = kế hoạch − thực tế (âm = làm vượt giờ kế hoạch); null khi chưa nhập thực tế.</summary>
    public decimal? DiffMinutes { get; set; }

    /// <summary>
    /// Dòng từ kế hoạch (không "Cả tổ"): số người thực hiện phải chọn ở báo cáo = số người kế hoạch (số tên hoặc số nhập
    /// tay). Null = không giới hạn (việc phát sinh, "Cả tổ", kế hoạch không ghi người).
    /// </summary>
    public int? RequiredWorkerCount { get; set; }

    public decimal? ResultPercent { get; set; }
    public string? WorkPermit { get; set; }
    public string? FiveS { get; set; }
    public string? Explanation { get; set; }

    /// <summary>
    /// Đã nhập phần thực hiện (12)(14)–(17) ở báo cáo. GPLV / 5S chép từ kế hoạch mà chưa sửa không tính
    /// (Client dùng để hiện ô "Nhập" hay nút sửa).
    /// </summary>
    public bool IsResultEntered { get; set; }
}

public class WorkItemWorkerDto
{
    /// <summary>Null = tên gõ tự do.</summary>
    public int? EmployeeId { get; set; }

    public string? EmpCode { get; set; }

    /// <summary>Tên hiện tại của nhân viên (nếu có Id) hoặc tên đã gõ.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Chỉ dòng báo cáo (01/12/2026): ngày vắng (tab Nhân sự tổ) trong khoảng ngày (7) của dòng. Có ngày vắng = tên hiện đỏ,
    /// phải đổi người mới lưu được.
    /// </summary>
    public IReadOnlyList<DateOnly> AbsentDates { get; set; } = [];
}

/// <summary>1 KTV (kỹ sư) để hiển thị / chọn ở cột (10).</summary>
public class EngineerOptionDto
{
    public int EmployeeId { get; set; }
    public string FullName { get; set; } = string.Empty;
}

/// <summary>Gợi ý người thực hiện.</summary>
public class WorkerOptionDto
{
    public int EmployeeId { get; set; }
    public string EmpCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string OrgUnitName { get; set; } = string.Empty;
    public string LevelName { get; set; } = string.Empty;

    /// <summary>Đơn vị có tổ gợi ý: tổ của người này (Client chia nhóm theo tổ); null = không chia nhóm.</summary>
    public int? GroupOrgUnitId { get; set; }

    public string? GroupName { get; set; }

    /// <summary>
    /// Có startDate (01/12/2026): người vắng mọi ngày làm trong khoảng của dòng (tab Nhân sự tổ) → Client ẩn khỏi danh
    /// sách chọn.
    /// </summary>
    public bool IsAbsent { get; set; }

    /// <summary>Ngày vắng của người này trong khoảng của dòng.</summary>
    public IReadOnlyList<DateOnly> AbsentDates { get; set; } = [];
}

// ===== Request =====

/// <summary>Dữ liệu chung 1 dòng: (3)(5)(6)(7)(9)(18). Đầu mục cố định theo nhóm trên bảng.</summary>
public abstract class WorkItemRequestBase
{
    public int WorkCategoryId { get; set; }

    /// <summary>
    /// (4) Mã công việc (05/12/2026). Thêm dòng: trống = tự sinh; ghi mã ĐANG CÓ của tổ/kíp (cùng tuần, giai đoạn) = dùng
    /// lại mã đó cho việc làm tiếp ngày khác (cùng đầu mục, mỗi mã mỗi ngày 1 dòng). Sửa dòng: trống / đúng mã hiện tại =
    /// giữ mã (đổi đầu mục thì cấp mã mới); mã đang có khác = chuyển sang dùng chung mã đó.
    /// Dòng báo cáo lấy từ kế hoạch: bỏ qua (mã theo kế hoạch).
    /// </summary>
    public string? Code { get; set; }

    /// <summary>Có trong danh mục thiết bị thì tự gắn EquipmentId; không có = gõ tự do.</summary>
    public string? EquipmentCode { get; set; }

    /// <summary>Trống + mã có trong danh mục = lấy tên trong danh mục.</summary>
    public string? EquipmentName { get; set; }

    public string Description { get; set; } = string.Empty;

    public DateOnly? StartDate { get; set; }

    /// <summary>Trống = bằng ngày bắt đầu.</summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>Bỏ qua khi IsWholeUnit = true.</summary>
    public List<WorkItemWorkerRequest> Workers { get; set; } = [];

    /// <summary>
    /// (8) Số người nhập tay (1–999) khi chưa ghi tên ở (9) (kế hoạch chưa biết ai làm). Có tên / "Cả tổ" thì bỏ qua.
    /// </summary>
    public int? WorkerCount { get; set; }

    /// <summary>Cả tổ/kíp: Server tự lấy toàn bộ nhân viên của tổ/kíp trên sơ đồ làm người thực hiện.</summary>
    public bool IsWholeUnit { get; set; }

    /// <summary>
    /// Cùng IsWholeUnit = true, đơn vị có tổ gợi ý: "Cả tổ" của các tổ này (Server lấy nhân viên các tổ đó).
    /// Trống = cả đơn vị.
    /// </summary>
    public List<int>? WholeGroupOrgUnitIds { get; set; }

    /// <summary>(10) KTV phụ trách (Id nhân viên): kỹ sư được phân công tổ/kíp hoặc người nhập. Trống = người nhập.</summary>
    public List<int>? EngineerIds { get; set; }

    public string? Note { get; set; }

    /// <summary>Null khi thêm = xếp cuối.</summary>
    public int? SortOrder { get; set; }

    /// <summary>
    /// Form cá nhân (13/12/2026): kiểu ngày (DATES / DAILY), phút/ngày, các ngày làm (DATES). Form xưởng bỏ qua.
    /// </summary>
    public string? DayMode { get; set; }
    public decimal? MinutesPerDay { get; set; }
    public List<DateOnly>? WorkDates { get; set; }
}

public class WorkItemWorkerRequest
{
    /// <summary>Null = tên gõ tự do.</summary>
    public int? EmployeeId { get; set; }

    /// <summary>Bắt buộc khi gõ tự do; chọn nhân viên thì để trống = lấy họ tên nhân viên.</summary>
    public string? DisplayName { get; set; }
}

/// <summary>Thêm dòng kế hoạch: thêm (11), (15) GPLV, (16) 5S.</summary>
public class PlanItemRequest : WorkItemRequestBase
{
    public decimal? PlannedMinutes { get; set; }

    /// <summary>"Có GPLV" | "Không cần GPLV" | "Chưa có GPLV" | null (nhận cả cách viết tắt "co", "chưa có"…).</summary>
    public string? WorkPermit { get; set; }

    public string? FiveS { get; set; }
}

public class UpdatePlanItemRequest : PlanItemRequest
{
    /// <summary>RowVersion (base64) nhận được lần đọc trước.</summary>
    public string RowVersion { get; set; } = string.Empty;
}

/// <summary>
/// Dòng báo cáo. Việc phát sinh: nhận mọi cột, (11) bắt buộc. Dòng từ kế hoạch: chỉ nhận (9) Workers (đúng số người kế
/// hoạch; "Cả tổ" thì bỏ qua) và (12)(14)–(18), các cột khác theo kế hoạch (bỏ qua giá trị gửi lên).
/// </summary>
public class ReportItemRequest : WorkItemRequestBase
{
    /// <summary>(11) Giờ công kế hoạch người nhập tự điền cho dòng thêm ở báo cáo (bắt buộc); bỏ qua với dòng từ kế hoạch.</summary>
    public decimal? PlannedMinutes { get; set; }

    /// <summary>(12) Trống = chưa nhập, chưa tính giờ công.</summary>
    public decimal? ActualMinutes { get; set; }
    public decimal? ResultPercent { get; set; }

    /// <summary>"Có GPLV" | "Không cần GPLV" | "Chưa có GPLV" | null (nhận cả cách viết tắt).</summary>
    public string? WorkPermit { get; set; }

    public string? FiveS { get; set; }
    public string? Explanation { get; set; }

    /// <summary>Form cá nhân: true = xếp vào I. Công việc cố định (việc không từ kế hoạch); null = giữ như cũ (sửa) / phát sinh (thêm).</summary>
    public bool? IsFixed { get; set; }
}

public class UpdateReportItemRequest : ReportItemRequest
{
    public string RowVersion { get; set; } = string.Empty;
}

/// <summary>Admin mở khóa kế hoạch / báo cáo đã quá hạn tới thời điểm Until; Until null = khóa lại ngay.</summary>
public class UnlockFormRequest
{
    public DateTime? Until { get; set; }
}

public class WorkerOptionFilterRequest
{
    public int UnitId { get; set; }

    /// <summary>UNIT (tổ/kíp) | TEAM (cả đội) | WORKSHOP (cả xưởng). Mặc định UNIT.</summary>
    public string? Scope { get; set; }

    /// <summary>Tìm theo họ tên / mã NV, không phân biệt dấu.</summary>
    public string? Keyword { get; set; }

    /// <summary>Khoảng ngày của dòng đang sửa: có thì đánh dấu người vắng (IsAbsent, AbsentDates).</summary>
    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }
}

// ===== Giá trị cố định =====

public static class WorkerOptionScopes
{
    public const string Unit = "UNIT";
    public const string Team = "TEAM";
    public const string Workshop = "WORKSHOP";

    public static readonly IReadOnlyCollection<string> All = [Unit, Team, Workshop];
}