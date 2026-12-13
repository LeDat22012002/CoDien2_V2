namespace Server.Modules.WorkReports.DTOs;

/// <summary>
/// Có mặt so với nhân lực quy đổi của 1 tổ/kíp (hoặc tổng xưởng) trong 1 khoảng ngày (01/12/2026).
/// Có mặt = quân số − vắng; quy đổi ngày = phút công việc ngày đó ÷ công ngày (HC 450, KIP ≈ 352,49).
/// Khoảng nhiều ngày: có mặt bình quân = quân số − lượt vắng ÷ số ngày làm (HC bỏ Chủ nhật).
/// Vượt (IsOverloaded) khi quy đổi cả khoảng > có mặt bình quân (03/12/2026: không tính ngày lẻ bên trong khoảng;
/// từng ngày xem Days[].IsOverloaded hoặc lọc đúng 1 ngày).
/// </summary>
public class WorkAttendanceDto
{
    /// <summary>Quân số (tổng xưởng: cộng các tổ/kíp có quân số). Null = chưa có (form cũ) → không cảnh báo.</summary>
    public int? MemberCount { get; set; }

    /// <summary>Lượt vắng trong các ngày làm của khoảng.</summary>
    public int AbsenceCount { get; set; }

    /// <summary>
    /// Số ngày tính bình quân có mặt (tối thiểu 1): HC = ngày làm (bỏ Chủ nhật); KIP cả tuần = 7 ngày, KIP lọc ngày = số
    /// ngày có việc.
    /// </summary>
    public int WorkdayCount { get; set; }

    /// <summary>Vắng bình quân = lượt vắng ÷ số ngày làm.</summary>
    public decimal AverageAbsent { get; set; }

    /// <summary>Có mặt bình quân = quân số − vắng bình quân.</summary>
    public decimal? AveragePresent { get; set; }

    /// <summary>Nhân lực quy đổi của khoảng (như cột Tổng hợp).</summary>
    public decimal Manpower { get; set; }

    public bool IsOverloaded { get; set; }

    /// <summary>Từng ngày trong khoảng (theo thứ tự ngày).</summary>
    public IReadOnlyList<WorkAttendanceDayDto> Days { get; set; } = [];
}

public class WorkAttendanceDayDto
{
    public DateOnly Date { get; set; }

    /// <summary>Ngày làm: KIP mọi ngày; HC thứ 2 → thứ 7.</summary>
    public bool IsWorkday { get; set; }

    public int Absent { get; set; }

    /// <summary>Quân số − vắng; null khi chưa có quân số.</summary>
    public int? Present { get; set; }

    /// <summary>Phút công việc của ngày (dòng nhiều ngày chia đều cho các ngày làm).</summary>
    public decimal Minutes { get; set; }

    /// <summary>Quy đổi ngày = phút ÷ công ngày.</summary>
    public decimal Manpower { get; set; }

    public bool IsOverloaded { get; set; }
}

/// <summary>Tab "Nhân sự tổ" (báo cáo): danh sách nhân sự từng tổ/kíp, ngày vắng, thống kê có mặt / quy đổi.</summary>
public class WorkReportAttendanceSheetDto
{
    public int WorkshopId { get; init; }
    public string WorkshopName { get; init; } = string.Empty;

    /// <summary>Vd "NHÂN SỰ TỔ – X.CĐNĐ1 · Tuần 49 Tháng 11/2026".</summary>
    public string Title { get; init; } = string.Empty;

    public WorkWeekDto Week { get; init; } = null!;

    /// <summary>7 ngày thứ 2 → Chủ nhật của tuần.</summary>
    public IReadOnlyList<DateOnly> Dates { get; init; } = [];

    public IReadOnlyList<WorkAttendanceUnitDto> Units { get; init; } = [];

    /// <summary>Cả xưởng (các tổ/kíp đang hiện), cả tuần.</summary>
    public WorkAttendanceDto Total { get; init; } = new();

    /// <summary>
    /// Nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): mỗi đơn vị = 1 KS; tiêu đề "NHÂN SỰ – …", web ẩn dòng Vắng / Có mặt /
    /// Quy đổi và tên đơn vị khi chỉ có 1 người.
    /// </summary>
    public bool IsPersonal { get; init; }
}

public class WorkAttendanceUnitDto
{
    public int FormId { get; set; }
    public int UnitId { get; set; }

    /// <summary>I, II, III… theo thứ tự tổ/kíp trong xưởng.</summary>
    public string OrderLabel { get; set; } = string.Empty;

    public string UnitName { get; set; } = string.Empty;

    /// <summary>HC | KIP.</summary>
    public string LaborType { get; set; } = string.Empty;

    /// <summary>Người gọi tick / bỏ tick vắng được (quyền sửa báo cáo của tổ + báo cáo đang mở).</summary>
    public bool CanEdit { get; set; }

    /// <summary>Trạng thái báo cáo (OPEN / LOCKED / NOT_STARTED…).</summary>
    public string Status { get; set; } = string.Empty;

    public IReadOnlyList<WorkAttendanceMemberDto> Members { get; set; } = [];

    /// <summary>Cả tuần.</summary>
    public WorkAttendanceDto Attendance { get; set; } = new();
}

public class WorkAttendanceMemberDto
{
    public int EmployeeId { get; set; }
    public string EmpCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? LevelName { get; set; }
    public string? OrgUnitName { get; set; }

    /// <summary>False = không còn thuộc tổ/kíp trên sơ đồ nhưng có ngày vắng trong tuần (vd đã điều chuyển).</summary>
    public bool IsCurrentMember { get; set; } = true;

    /// <summary>Ngày vắng trong tuần.</summary>
    public IReadOnlyList<DateOnly> AbsentDates { get; set; } = [];
}

public class WorkReportAttendanceRequest
{
    public int WorkshopId { get; set; }
    public int WeekId { get; set; }

    /// <summary>Chỉ các tổ/kíp này, Id cách dấu phẩy ("12,15"); trống = mọi tổ/kíp xem được.</summary>
    public string? UnitIds { get; set; }
}

/// <summary>Tick / bỏ tick vắng 1 người 1 ngày ở form báo cáo của tổ/kíp.</summary>
public class SetWorkAbsenceRequest
{
    public int EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public bool IsAbsent { get; set; }
}