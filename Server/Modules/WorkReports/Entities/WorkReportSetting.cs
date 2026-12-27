using Server.Shared.Entities;

namespace Server.Modules.WorkReports.Entities;

// ===== Entity =====

/// <summary>Cấu hình chung của báo cáo tuần (chỉ 1 dòng, seeder tạo sẵn).</summary>
public class WorkReportSetting : BaseEntity
{
    /// <summary>Giờ công hiệu dụng/tuần của tổ hành chính (phút): 7.5 × 60 × 6 = 2700.</summary>
    public decimal HcMinutesPerWeek { get; set; } = WorkReportDefaults.HcMinutesPerWeek;

    /// <summary>Giờ công hiệu dụng/tuần của kíp (phút): ((2×10×7/3 × 4.33) − 24) / 4.33 × 60 ≈ 2467.44.</summary>
    public decimal ShiftMinutesPerWeek { get; set; } = WorkReportDefaults.ShiftMinutesPerWeek;

    /// <summary>
    /// Hạn nộp tính bằng số ngày kể từ thứ 2 của tuần: 7 = thứ 2 tuần sau (mặc định), 5 = thứ 7 cùng tuần.
    /// Hạn báo cáo tuần N = T2(N) + offset; hạn kế hoạch tuần N = hạn báo cáo tuần N−1 = T2(N) + offset − 7.
    /// </summary>
    public int DeadlineDayOffset { get; set; } = WorkReportDefaults.DeadlineDayOffset;

    /// <summary>Giờ khóa trong ngày hạn (giờ địa phương), mặc định 11:00.</summary>
    public TimeOnly DeadlineTime { get; set; } = WorkReportDefaults.DeadlineTime;

    /// <summary>Cảnh báo trên web trước hạn bao nhiêu ngày (mặc định 2: thứ 7 và Chủ nhật).</summary>
    public int WarnDaysBefore { get; set; } = WorkReportDefaults.WarnDaysBefore;

    /// <summary>
    /// Xưởng (OrgUnit.Id đơn vị cấp 1) hiện trên trang công khai /work-reports, theo thứ tự sơ đồ; xưởng khác tạm ẩn.
    /// Rỗng = mọi xưởng.
    /// </summary>
    public List<int> PublicWorkshopIds { get; set; } = [];

    /// <summary>
    /// Xưởng nhập cột (16) 5S bằng số phút (08/12/2026, Luyện Gang 1, 2): phút 5S của mọi dòng cộng vào đầu mục mã "5S" ở
    /// Tổng hợp (kế hoạch: 5S của dòng KH; báo cáo: 5S của dòng đã nhập (12)). Xưởng khác: 5S là chữ, không tính.
    /// </summary>
    public List<int> FiveSMinutesWorkshopIds { get; set; } = [];

    /// <summary>
    /// Nhóm báo cáo theo cá nhân (13/12/2026, nhóm KHTH): form riêng – mỗi dòng 1 KS, ngày làm / phút mỗi ngày, Tổng hợp
    /// theo người. Không hiện ở công việc hằng ngày, kế hoạch ngày mai, dashboard, tổng hợp toàn nhà máy.
    /// </summary>
    public List<int> PersonalWorkshopIds { get; set; } = [];

    /// <summary>
    /// Xưởng hiện cột "% hoàn thành" ở Tổng hợp báo cáo + file Excel xuất (27/12/2026,
    /// Server/Docs/HUONG_DAN_PHAN_TRAM_HOAN_THANH.md). Chỉ ẩn / hiện: % luôn được tính cho mọi xưởng.
    /// </summary>
    public List<int> CompletionPercentWorkshopIds { get; set; } = [];
}

// ===== Giá trị mặc định =====

public static class WorkReportDefaults
{
    public const decimal HcMinutesPerWeek = 2700m;
    public const decimal ShiftMinutesPerWeek = 2467.44m;

    /// <summary>
    /// Công 1 ca của kíp (phút/người): ca 12 giờ tính 10 giờ hiệu dụng. Dùng khi xem theo ngày / khoảng ngày
    /// (Server/Docs/HUONG_DAN_GIO_CONG_KIP.md); cả tuần vẫn dùng <see cref="ShiftMinutesPerWeek"/>.
    /// </summary>
    public const decimal ShiftMinutesPerShift = 600m;
    public const int DeadlineDayOffset = 7;
    public const int WarnDaysBefore = 2;
    public static readonly TimeOnly DeadlineTime = new(11, 0);

    /// <summary>
    /// Từ tuần bắt đầu ngày này (tuần 53/2026): báo cáo xưởng nhập (12) thì bắt buộc nhập (14), Tổng hợp tính % hoàn
    /// thành (tuần trước đó "-"). So theo ngày bắt đầu tuần (27/12/2026).
    /// </summary>
    public static readonly DateOnly CompletionPercentFrom = new(2026, 12, 28);

    /// <summary>Tuần bắt đầu <paramref name="weekStart"/> áp dụng bắt buộc (14) / % hoàn thành.</summary>
    public static bool UsesCompletionPercent(DateOnly weekStart) => weekStart >= CompletionPercentFrom;
}