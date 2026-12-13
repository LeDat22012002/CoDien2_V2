namespace Server.Modules.WorkReports.Entities;

/// <summary>
/// Dòng báo cáo tuần. Dòng kế hoạch tự đồng bộ sang báo cáo khi báo cáo mở (<c>WorkReportPlanSync</c>): cột (1)–(11) theo
/// kế hoạch, kỹ sư nhập (9) và (12)–(18). Từ 07/12/2026 dòng từ kế hoạch sửa (3)–(10) / xóa được như việc phát sinh
/// (kế hoạch giữ nguyên): đã sửa thì <see cref="IsPlanEdited"/>, đã xóa thì đồng bộ không tạo lại. (11) luôn theo kế hoạch.
/// Việc phát sinh (PlanItemId null) thêm/sửa/xóa tự do.
/// </summary>
public class WorkReportItem : WorkItemBase<WorkReportItemWorker>
{
    /// <summary>Dòng kế hoạch gốc; null = việc phát sinh (không có trong kế hoạch).</summary>
    public int? PlanItemId { get; set; }

    /// <summary>
    /// Dòng từ kế hoạch đã sửa (3)–(10) ở báo cáo (07/12/2026): đồng bộ không chép (3)–(10) từ kế hoạch nữa (chỉ (11) giờ KH,
    /// GPLV / 5S mặc định); mã báo cáo cấp như việc phát sinh. Vẫn giữ PlanItemId (tính là việc theo kế hoạch).
    /// </summary>
    public bool IsPlanEdited { get; set; }

    /// <summary>
    /// Form cá nhân (KHTH, 13/12/2026): việc phát sinh (không có PlanItemId) người nhập xếp vào I. Công việc cố định
    /// (nhập tay / dán vào mục I khi không lập kế hoạch trên web). Sửa / xóa như việc phát sinh. Xưởng luôn false.
    /// </summary>
    public bool IsFixed { get; set; }

    /// <summary>(11) Giờ công kế hoạch: dòng từ kế hoạch = bản chụp của kế hoạch; việc phát sinh = người nhập tự điền.</summary>
    public decimal? PlannedMinutes { get; set; }

    /// <summary>(12) Giờ công thực tế (phút); null = chưa nhập, chưa tính giờ công.</summary>
    public decimal? ActualMinutes { get; set; }

    /// <summary>
    /// Dấu (8)(9) của dòng kế hoạch đã chép sang lần đồng bộ gần nhất (01/12/2026): "Cả tổ", số người nhập tay, danh sách
    /// người. Kế hoạch đổi người / số người (dấu khác) → người thực hiện báo cáo lấy lại theo kế hoạch; không đổi → giữ
    /// người kỹ sư đã chọn lại ở báo cáo. Null = dòng cũ (chưa có dấu) → lần đồng bộ sau chép theo kế hoạch.
    /// </summary>
    public string? PlanWorkersKey { get; set; }

    /// <summary>(14) Kết quả thực hiện 0–100.</summary>
    public decimal? ResultPercent { get; set; }

    /// <summary>(15) GPLV: "Có GPLV" | "Không cần GPLV" | "Chưa có GPLV" | null (dữ liệu cũ "Có" / "Không").</summary>
    public string? WorkPermit { get; set; }

    /// <summary>(16) 5S (chữ).</summary>
    public string? FiveS { get; set; }

    /// <summary>
    /// GPLV của dòng kế hoạch đã chép sang lần đồng bộ gần nhất (30/11/2026). WorkPermit còn bằng giá trị này = chưa sửa ở
    /// báo cáo → kế hoạch đổi thì đổi theo, không tính là "đã nhập số liệu"; khác = kỹ sư đã nhập ở báo cáo.
    /// </summary>
    public string? PlanWorkPermit { get; set; }

    /// <summary>5S của dòng kế hoạch đã chép sang lần đồng bộ gần nhất (cùng quy tắc <see cref="PlanWorkPermit"/>).</summary>
    public string? PlanFiveS { get; set; }

    /// <summary>(17) Diễn giải.</summary>
    public string? Explanation { get; set; }
}

public class WorkReportItemWorker : WorkItemWorkerBase
{
    public int WorkReportItemId { get; set; }

    public WorkReportItem WorkReportItem { get; set; } = null!;
}

// ===== Giá trị cố định =====

/// <summary>
/// (15) GPLV: 3 lựa chọn trên web / file mẫu (khớp Client WORK_PERMIT_OPTIONS). Cột lưu chữ (tối đa 20 ký tự) nên vẫn nhận
/// chữ khác (dữ liệu cũ "Có" / "Không" giữ nguyên).
/// </summary>
public static class WorkPermitValues
{
    public const string Granted = "Có GPLV";
    public const string NotRequired = "Không cần GPLV";
    public const string Pending = "Chưa có GPLV";

    public const int MaxLength = 20;

    public static readonly IReadOnlyCollection<string> All = [Granted, NotRequired, Pending];
}