namespace Server.Modules.WorkReports.DTOs;

// ===== Response =====

/// <summary>Form tuần của 1 đơn vị (1 nhóm cấp 1 trên lưới), kèm trạng thái giai đoạn và quyền của người gọi.</summary>
public abstract class WeeklyFormDto
{
    public int FormId { get; set; }
    public int UnitId { get; set; }
    public int WorkWeekId { get; set; }
    public int WorkshopId { get; set; }

    /// <summary>Thứ tự trong xưởng (1, 2…) và nhãn La Mã (I, II…).</summary>
    public int OrderNo { get; set; }

    public string OrderLabel { get; set; } = string.Empty;
    public string UnitName { get; set; } = string.Empty;
    public string CodePrefix { get; set; } = string.Empty;
    public string LaborType { get; set; } = string.Empty;
    public decimal CapacityMinutes { get; set; }
    public string? EngineerNames { get; set; }

    /// <summary>Kỹ sư đang được phân công tổ/kíp: lựa chọn cho cột (10) KTV phụ trách khi nhập.</summary>
    public IReadOnlyList<EngineerOptionDto> Engineers { get; set; } = [];

    /// <summary>NOT_STARTED | OPEN | LOCKED của giai đoạn đang xem.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Hạn hiệu lực của giai đoạn đang xem (đã tính hạn riêng xưởng / mở khóa).</summary>
    public DateTime DeadlineAt { get; set; }

    public string PlanStatus { get; set; } = string.Empty;
    public DateTime PlanDeadlineAt { get; set; }
    public string ReportStatus { get; set; } = string.Empty;
    public DateTime ReportDeadlineAt { get; set; }

    /// <summary>Vai trò của người gọi trên đơn vị (WorkReportRoles).</summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>Thêm / sửa / xóa dòng (và vật tư) được ngay lúc này ở giai đoạn đang xem (đã tính trạng thái mở/khóa).</summary>
    public bool CanCreate { get; set; }

    public bool CanUpdate { get; set; }
    public bool CanDelete { get; set; }

    /// <summary>Một trong 3 quyền trên.</summary>
    public bool CanEditNow => CanCreate || CanUpdate || CanDelete;

    /// <summary>Admin: mở khóa / khóa lại giai đoạn đang xem khi đã quá hạn.</summary>
    public bool CanUnlock { get; set; }

    /// <summary>Đã quá hạn nhưng đang được admin mở khóa (tới DeadlineAt).</summary>
    public bool IsUnlocked { get; set; }

    public int ItemCount { get; set; }

    /// <summary>Tổng (11) của các dòng đang hiện.</summary>
    public decimal TotalPlannedMinutes { get; set; }

    /// <summary>Tổng (12) (thực tế, trống = kế hoạch) của các dòng đang hiện; kế hoạch = tổng (11).</summary>
    public decimal TotalActualMinutes { get; set; }

    /// <summary>
    /// Xưởng nhập (16) 5S bằng số phút (08/12/2026): ô 5S là số phút, Tổng hợp cộng vào đầu mục mã "5S".
    /// </summary>
    public bool FiveSInMinutes { get; set; }

    /// <summary>Form báo cáo theo cá nhân (nhóm KHTH, 13/12/2026): lưới, tổng hợp riêng theo người.</summary>
    public bool IsPersonal { get; set; }
}

public class WeeklyPlanFormDto : WeeklyFormDto
{
    /// <summary>Dòng kế hoạch theo thứ tự đầu mục rồi thứ tự dòng.</summary>
    public IReadOnlyList<WorkPlanItemDto> Items { get; set; } = [];
}

public class WeeklyReportFormDto : WeeklyFormDto
{
    /// <summary>Dòng báo cáo (gồm dòng tự đồng bộ từ kế hoạch) theo thứ tự đầu mục rồi thứ tự dòng.</summary>
    public IReadOnlyList<WorkReportItemDto> Items { get; set; } = [];

    /// <summary>
    /// Có mặt so với nhân lực quy đổi cả tuần (01/12/2026): lưới cảnh báo ngày quy đổi vượt số người có mặt.
    /// </summary>
    public WorkAttendanceDto? Attendance { get; set; }
}

/// <summary>Bảng công việc của 1 xưởng trong 1 tuần (mọi tổ/kíp người gọi xem được).</summary>
public class WorkGridDto<TForm> where TForm : WeeklyFormDto
{
    public int WorkshopId { get; init; }
    public string WorkshopName { get; init; } = string.Empty;

    /// <summary>PLAN | REPORT.</summary>
    public string Phase { get; init; } = string.Empty;

    /// <summary>Vd "BÁO CÁO CÔNG VIỆC – X.CĐNĐ1 · Tuần 46 Tháng 11/2026".</summary>
    public string Title { get; init; } = string.Empty;

    public WorkWeekDto Week { get; init; } = null!;

    /// <summary>Đầu mục dùng được ở xưởng (đang dùng) + đầu mục đã ngừng nhưng có dòng, theo thứ tự nhóm.</summary>
    public IReadOnlyList<WorkCategoryDto> Categories { get; init; } = [];

    public IReadOnlyList<TForm> Forms { get; init; } = [];
}

/// <summary>Sheet Tổng hợp: mỗi đơn vị 1 dòng.</summary>
public class WorkReportSummaryDto
{
    public int WorkshopId { get; init; }
    public string WorkshopName { get; init; } = string.Empty;
    public string Phase { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public WorkWeekDto Week { get; init; } = null!;

    /// <summary>Cột phút công theo đầu mục (ShowInSummary).</summary>
    public IReadOnlyList<WorkCategoryDto> Columns { get; init; } = [];

    public IReadOnlyList<WorkReportSummaryRowDto> Rows { get; init; } = [];

    /// <summary>Dòng tổng cộng.</summary>
    public WorkReportSummaryRowDto Total { get; init; } = null!;

    /// <summary>
    /// Bảng phụ "Giờ công Chủ nhật" (06/12/2026, Server/Docs/HUONG_DAN_CHU_NHAT_HC.md): tổ HC có phút Chủ nhật &gt; 0 trong
    /// khoảng đang xem; phút theo đầu mục của dòng Chủ nhật, Manpower = phút ÷ công ngày HC (450). Rỗng = ẩn bảng phụ.
    /// </summary>
    public IReadOnlyList<WorkReportSummaryRowDto> SundayRows { get; init; } = [];

    /// <summary>Dòng tổng cộng của bảng phụ Chủ nhật; null khi không có tổ nào.</summary>
    public WorkReportSummaryRowDto? SundayTotal { get; init; }

    /// <summary>Form báo cáo theo cá nhân (nhóm KHTH): FE hiện bảng theo người thay bảng theo tổ/đầu mục.</summary>
    public bool IsPersonal { get; init; }

    /// <summary>
    /// Hiện cột "% hoàn thành" (27/12/2026): báo cáo của xưởng được chọn ở cài đặt (CompletionPercentWorkshopIds). Chỉ ẩn /
    /// hiện, số liệu luôn tính.
    /// </summary>
    public bool ShowCompletionPercent { get; init; }

    /// <summary>Theo người (chỉ form cá nhân).</summary>
    public IReadOnlyList<PersonalSummaryRowDto> Persons { get; init; } = [];

    public PersonalSummaryRowDto? PersonTotal { get; init; }
}

/// <summary>Tổng hợp theo người của form cá nhân (nhóm KHTH, 13/12/2026).</summary>
public class PersonalSummaryRowDto
{
    /// <summary>Người thực hiện; null = dòng của nhóm (trưởng nhóm / người không phân công).</summary>
    public int? EmployeeId { get; init; }

    /// <summary>Họ tên; dòng của trưởng nhóm hiện tiền tố đơn vị (vd "KHTH").</summary>
    public string Name { get; init; } = string.Empty;

    public decimal PlannedMinutes { get; init; }

    /// <summary>Thực tế (báo cáo); kế hoạch = null.</summary>
    public decimal? ActualMinutes { get; init; }

    /// <summary>KH − thực tế (báo cáo), giống chênh lệch của xưởng.</summary>
    public decimal? DiffMinutes { get; init; }

    /// <summary>Số ngày vắng T2–T7 (tab Nhân sự).</summary>
    public int AbsentDays { get; init; }

    /// <summary>Định mức = 480 × (6 − ngày vắng); null với dòng của nhóm.</summary>
    public decimal? NormMinutes { get; init; }

    /// <summary>% so với định mức: báo cáo = thực tế, kế hoạch = KH.</summary>
    public decimal? NormPercent { get; init; }

    public int ItemCount { get; init; }
}

public class WorkReportSummaryRowDto
{
    public int? FormId { get; init; }
    public int? UnitId { get; init; }
    public string OrderLabel { get; init; } = string.Empty;
    public string UnitName { get; init; } = string.Empty;
    public string? LaborType { get; init; }
    public string? EngineerNames { get; init; }

    /// <summary>Số đầu mã vật tư (đếm mã khác nhau, không cộng số lượng).</summary>
    public int MaterialCodeCount { get; init; }

    /// <summary>Phút công theo Id đầu mục (kế hoạch: cột 11; báo cáo: cột 12, trống = kế hoạch).</summary>
    public IReadOnlyDictionary<int, decimal> MinutesByCategory { get; init; } = new Dictionary<int, decimal>();

    public decimal TotalMinutes { get; init; }

    /// <summary>
    /// Giờ công hiệu dụng (phút) dùng quy đổi: không lọc ngày = cả tuần (HC 2.700, KIP 2.467,44); lọc ngày = công ngày ×
    /// số ngày trong khoảng lọc (<see cref="DailyCapacityMinutes"/> × <see cref="CapacityDays"/>).
    /// </summary>
    public decimal CapacityMinutes { get; init; }

    /// <summary>Công ngày (phút/người): HC = tuần ÷ 6 (450), KIP = 1 ca 600. Chỉ có khi lọc ngày; dòng tổng để trống.</summary>
    public decimal? DailyCapacityMinutes { get; init; }

    /// <summary>
    /// Số ngày tính giờ công trong khoảng lọc: HC = ngày làm T2 → T7 (khoảng chỉ có Chủ nhật = 0, Chủ nhật tính riêng ở
    /// <see cref="SundayManpower"/>); KIP = số <b>ngày có việc</b> (có dòng phút &gt; 0 phủ, có thể 0). Null = không lọc ngày.
    /// </summary>
    public int? CapacityDays { get; init; }

    /// <summary>Nhân lực quy đổi = tổng phút ÷ giờ công hiệu dụng (cả tuần hoặc theo ngày lọc); dòng tổng = cộng các dòng.</summary>
    public decimal Manpower { get; init; }

    /// <summary>
    /// Tổ HC (06/12/2026): phút của dòng Chủ nhật (không nằm trong <see cref="MinutesByCategory"/> / <see cref="TotalMinutes"/>
    /// của bảng chính). KIP = 0. Dòng tổng = cộng các tổ.
    /// </summary>
    public decimal SundayMinutes { get; init; }

    /// <summary>
    /// Cột "Nhân lực CN": phút Chủ nhật ÷ công ngày HC (450), làm tròn 2 số. Null ("-") = KIP, hoặc tổ HC không có phút Chủ
    /// nhật trong khoảng đang xem. Dòng tổng = cộng các tổ HC (null khi không tổ nào có).
    /// </summary>
    public decimal? SundayManpower { get; init; }

    /// <summary>
    /// Báo cáo (01/12/2026): có mặt so với nhân lực quy đổi trong khoảng lọc; IsOverloaded = tô đỏ ô Nhân lực quy đổi.
    /// Kế hoạch: null.
    /// </summary>
    public WorkAttendanceDto? Attendance { get; set; }

    public int ItemCount { get; init; }

    /// <summary>
    /// % hoàn thành (27/12/2026, Server/Docs/HUONG_DAN_PHAN_TRAM_HOAN_THANH.md) = Σ (14) ÷ số dòng, (14) trống tính 0%;
    /// dòng tổng = Σ mọi dòng ÷ tổng số dòng. Null ("-") = kế hoạch, tuần trước 28/12/2026 hoặc không có dòng.
    /// </summary>
    public decimal? CompletionPercent { get; init; }

    /// <summary>Số dòng tính % hoàn thành (không gồm dòng phụ 5S).</summary>
    public int? CompletionItemCount { get; init; }

    /// <summary>Số dòng chưa nhập (14) (tính 0%).</summary>
    public int? CompletionMissingCount { get; init; }

    /// <summary>NOT_STARTED | OPEN | LOCKED; dòng tổng để trống.</summary>
    public string? Status { get; init; }
}

// ===== Request =====

/// <summary>Lọc lưới / tổng hợp / vật tư xưởng (giai đoạn theo đường dẫn API: /plan hoặc /report).</summary>
public class WorkReportGridRequest
{
    public int WorkshopId { get; set; }
    public int WeekId { get; set; }

    /// <summary>Chỉ lấy 1 đơn vị báo cáo.</summary>
    public int? UnitId { get; set; }

    /// <summary>
    /// Tổng hợp (30/11/2026): chỉ lấy các đơn vị này, Id cách dấu phẩy ("12,15"); trống = mọi đơn vị xem được.
    /// </summary>
    public string? UnitIds { get; set; }

    /// <summary>Tổng hợp: chỉ cộng dòng có cột (7) (ngày bắt đầu → kết thúc) giao với [FromDate, ToDate]; trống = cả tuần.</summary>
    public DateOnly? FromDate { get; set; }

    public DateOnly? ToDate { get; set; }

    /// <summary>Id đơn vị trong <see cref="UnitIds"/>; null = không lọc.</summary>
    public IReadOnlySet<int>? ParseUnitIds()
    {
        var ids = (UnitIds ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => int.TryParse(x, out var id) ? id : 0)
            .Where(x => x > 0)
            .ToHashSet();
        return ids.Count > 0 ? ids : null;
    }

    public bool HasDateFilter => FromDate is not null || ToDate is not null;

    /// <summary>Dòng có khoảng ngày [start, end] giao với khoảng lọc (không lọc ngày → luôn true).</summary>
    public bool InDateRange(DateOnly start, DateOnly end) =>
        (FromDate is not { } from || end >= from) && (ToDate is not { } to || start <= to);
}