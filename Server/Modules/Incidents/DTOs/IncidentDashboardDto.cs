namespace Server.Modules.Incidents.DTOs;

// ===== Response =====

/// <summary>Dashboard báo cáo sự cố của 1 năm (theo thời điểm nhập), toàn nhà máy hoặc 1 xưởng.</summary>
public class IncidentDashboardDto
{
    public int Year { get; set; }

    /// <summary>Có giá trị khi xem dashboard của 1 xưởng.</summary>
    public int? WorkshopId { get; set; }

    public string? WorkshopName { get; set; }

    public int TotalCount { get; set; }

    /// <summary>Số báo cáo có ít nhất 1 cảnh báo quá hạn (mỗi báo cáo đếm 1 lần).</summary>
    public int OverdueCount { get; set; }

    public double OverduePercent { get; set; }

    // 3 loại lỗi dưới đây có thể trùng nhau trên 1 báo cáo; OverdueCount mới là số báo cáo

    /// <summary>Số báo cáo quá 7 ngày chưa đủ phân tích.</summary>
    public int AnalysisOverdueCount { get; set; }

    /// <summary>Số báo cáo quá 3 ngày thiếu Số order / Link biên bản.</summary>
    public int SupplementOverdueCount { get; set; }

    /// <summary>Số báo cáo quá 5 ngày chưa có Link báo cáo sự cố.</summary>
    public int IncidentReportOverdueCount { get; set; }

    /// <summary>Số báo cáo dính từ 2 lỗi trở lên (đã đếm 1 lần trong OverdueCount).</summary>
    public int MultiOverdueCount { get; set; }

    /// <summary>Số mã thiết bị có số sự cố trong năm vượt ngưỡng lặp lại.</summary>
    public int RepeatedEquipmentCount { get; set; }

    public int RepeatThreshold { get; set; }

    public List<GroupStatisticDto> ByIncidentType { get; set; } = [];
    public List<GroupStatisticDto> ByShift { get; set; } = [];
    public List<GroupStatisticDto> ByStopLevel { get; set; } = [];
    public ProductionImpactDto ProductionImpact { get; set; } = new();

    /// <summary>Chỉ có khi xem toàn nhà máy.</summary>
    public List<WorkshopStatisticDto> ByWorkshop { get; set; } = [];

    // Thời gian sự cố = Sửa chữa xong − Bắt đầu sửa chữa, chỉ tính báo cáo có đủ 2 mốc

    /// <summary>Tổng thời gian sự cố theo xưởng; chỉ có khi xem toàn nhà máy.</summary>
    public List<DurationStatisticDto> RepairDurationByWorkshop { get; set; } = [];

    public List<DurationStatisticDto> RepairDurationByIncidentType { get; set; } = [];
    public List<DurationStatisticDto> RepairDurationByShift { get; set; } = [];

    /// <summary>Số báo cáo thiếu mốc bắt đầu sửa hoặc sửa xong (không tính vào thời gian sự cố).</summary>
    public int RepairDurationMissingCount { get; set; }
}

/// <summary>Tổng thời gian sự cố của 1 nhóm (xưởng / loại sự cố / kíp); % trên tổng thời gian.</summary>
public class DurationStatisticDto
{
    /// <summary>Chỉ có ở thống kê theo xưởng.</summary>
    public int? WorkshopId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Tổng thời gian sự cố (giờ, làm tròn 1 chữ số).</summary>
    public double TotalHours { get; set; }

    /// <summary>Số báo cáo được tính.</summary>
    public int Count { get; set; }

    public double Percent { get; set; }
}

/// <summary>Tổng giây sửa chữa theo khóa nhóm (repository → service).</summary>
public class DurationRow<TKey>
{
    public TKey Key { get; set; } = default!;
    public long TotalSeconds { get; set; }
    public int Count { get; set; }
}

/// <summary>Dòng thống kê theo nhóm (loại sự cố, kíp, dừng đến cấp); % trên tổng số báo cáo.</summary>
public class GroupStatisticDto
{
    public string Name { get; set; } = string.Empty;
    public int Count { get; set; }
    public double Percent { get; set; }
}

public class ProductionImpactDto
{
    public int AffectedCount { get; set; }
    public double AffectedPercent { get; set; }
    public int NotAffectedCount { get; set; }
    public double NotAffectedPercent { get; set; }
}

public class WorkshopStatisticDto
{
    public int? WorkshopId { get; set; }
    public string? WorkshopName { get; set; }
    public int Count { get; set; }

    /// <summary>% số sự cố của xưởng trên tổng số báo cáo.</summary>
    public double Percent { get; set; }

    public int OverdueCount { get; set; }

    /// <summary>Quá 7 ngày chưa đủ Nguyên nhân / Nguyên nhân gốc / Hành động.</summary>
    public int AnalysisOverdueCount { get; set; }

    /// <summary>Ảnh hưởng sản xuất, quá 3 ngày chưa đủ Số order / Link biên bản.</summary>
    public int SupplementOverdueCount { get; set; }

    /// <summary>Quá 5 ngày chưa có Link báo cáo sự cố.</summary>
    public int IncidentReportOverdueCount { get; set; }

    /// <summary>Số báo cáo dính từ 2 lỗi trở lên (đã đếm 1 lần trong OverdueCount).</summary>
    public int MultiOverdueCount { get; set; }

    /// <summary>% quá hạn trên số sự cố của chính xưởng.</summary>
    public double OverduePercent { get; set; }

    /// <summary>% quá hạn của xưởng trên tổng số báo cáo quá hạn.</summary>
    public double OverdueShareOfTotal { get; set; }
}

public class RepeatedEquipmentDto
{
    public string EquipmentCode { get; set; } = string.Empty;
    public string? EquipmentName { get; set; }
    public string? DeviceName { get; set; }
    public int? WorkshopId { get; set; }
    public string? WorkshopName { get; set; }

    /// <summary>Số lần xảy ra sự cố trong năm.</summary>
    public int Count { get; set; }

    /// <summary>Thời điểm nhập của lần gần nhất.</summary>
    public DateTime? LastReportedAt { get; set; }
}

/// <summary>Dòng đếm theo xưởng (repository → service).</summary>
public class WorkshopCountRow
{
    public int? WorkshopId { get; set; }
    public int Count { get; set; }
    public int OverdueCount { get; set; }
    public int AnalysisOverdueCount { get; set; }
    public int SupplementOverdueCount { get; set; }
    public int IncidentReportOverdueCount { get; set; }
    public int MultiOverdueCount { get; set; }
}

// ===== Request =====

/// <summary>Year bỏ trống = năm hiện tại; WorkshopId bỏ trống = toàn nhà máy.</summary>
public class IncidentDashboardFilterRequest
{
    public int? Year { get; set; }
    public int? WorkshopId { get; set; }
}

/// <summary>Threshold: số lần phải VƯỢT để coi là lặp lại, bỏ trống = 3 (tức từ 4 lần).</summary>
public class RepeatedEquipmentFilterRequest
{
    public int? Year { get; set; }
    public int? WorkshopId { get; set; }
    public int? Threshold { get; set; }
}