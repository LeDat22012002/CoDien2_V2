namespace Server.Modules.WorkReports.DTOs;

// ===== Response =====

public class WorkReportSettingDto
{
    public decimal HcMinutesPerWeek { get; init; }
    public decimal ShiftMinutesPerWeek { get; init; }

    /// <summary>Số ngày kể từ thứ 2 của tuần tới ngày hạn: 7 = thứ 2 tuần sau, 5 = thứ 7 cùng tuần.</summary>
    public int DeadlineDayOffset { get; init; }

    public TimeOnly DeadlineTime { get; init; }
    public int WarnDaysBefore { get; init; }

    /// <summary>Mô tả dễ đọc, vd "Báo cáo: Thứ 2 tuần sau 11:00 · Kế hoạch tuần tới: cùng lúc".</summary>
    public string DeadlineDescription { get; init; } = string.Empty;

    /// <summary>Xưởng hiện trên trang công khai; rỗng = mọi xưởng.</summary>
    public IReadOnlyList<int> PublicWorkshopIds { get; init; } = [];

    /// <summary>Xưởng nhập 5S bằng số phút (cộng vào đầu mục 5S ở Tổng hợp); rỗng = không xưởng nào.</summary>
    public IReadOnlyList<int> FiveSMinutesWorkshopIds { get; init; } = [];

    /// <summary>Nhóm báo cáo theo cá nhân (form KHTH); rỗng = không nhóm nào.</summary>
    public IReadOnlyList<int> PersonalWorkshopIds { get; init; } = [];

    /// <summary>Xưởng hiện cột % hoàn thành (Tổng hợp báo cáo, Excel); rỗng = không xưởng nào.</summary>
    public IReadOnlyList<int> CompletionPercentWorkshopIds { get; init; } = [];
}

// ===== Request =====

public class UpdateWorkReportSettingRequest
{
    public decimal HcMinutesPerWeek { get; set; }
    public decimal ShiftMinutesPerWeek { get; set; }
    public int DeadlineDayOffset { get; set; }
    public TimeOnly DeadlineTime { get; set; }
    public int WarnDaysBefore { get; set; }

    /// <summary>Xưởng hiện trên trang công khai (Id đơn vị cấp 1 trên sơ đồ); null = giữ nguyên, rỗng = mọi xưởng.</summary>
    public List<int>? PublicWorkshopIds { get; set; }

    /// <summary>Xưởng nhập 5S bằng số phút; null = giữ nguyên, rỗng = không xưởng nào.</summary>
    public List<int>? FiveSMinutesWorkshopIds { get; set; }

    /// <summary>Nhóm báo cáo theo cá nhân; null = giữ nguyên, rỗng = không nhóm nào.</summary>
    public List<int>? PersonalWorkshopIds { get; set; }

    /// <summary>Xưởng hiện cột % hoàn thành; null = giữ nguyên, rỗng = không xưởng nào.</summary>
    public List<int>? CompletionPercentWorkshopIds { get; set; }
}