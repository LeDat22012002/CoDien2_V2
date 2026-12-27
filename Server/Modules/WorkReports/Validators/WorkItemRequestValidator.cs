using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Services;
using Server.Shared.Exceptions;
using Server.Shared.Extensions;

namespace Server.Modules.WorkReports.Validators;

/// <summary>Kiểm tra dữ liệu 1 dòng kế hoạch / báo cáo (đã chuẩn hóa ở Service).</summary>
public static class WorkItemRequestValidator
{
    public const int DescriptionMaxLength = 1000;
    public const int EquipmentCodeMaxLength = 50;
    public const int CodeMaxLength = 50;
    public const int EquipmentNameMaxLength = 255;
    public const int WorkerNameMaxLength = 100;
    public const int MaxWorkers = 50;
    public const int FiveSMaxLength = 255;
    public const int ExplanationMaxLength = 1000;
    public const int NoteMaxLength = 500;

    /// <summary>Giờ công tối đa 1 dòng (phút) để chặn gõ nhầm: 50 người × 7 ngày × 24 giờ.</summary>
    public const decimal MaxMinutes = 504000m;

    /// <summary>
    /// Tổ HC làm thứ 2 → thứ 7: khoảng ngày có Chủ nhật mà không phải đúng 1 ngày Chủ nhật là sai
    /// (vd T7–CN, T2–CN); CN–CN và mọi khoảng trong T2–T7 hợp lệ.
    /// </summary>
    public static bool IsInvalidHcRange(DateOnly startDate, DateOnly endDate)
    {
        if (startDate == endDate)
        {
            return false;
        }

        for (var day = startDate; day <= endDate; day = day.AddDays(1))
        {
            if (day.DayOfWeek == DayOfWeek.Sunday)
            {
                return true;
            }
        }

        return false;
    }

    /// <param name="laborType">Loại giờ công của form (HC / KIP): tổ HC không được vắt khoảng ngày qua Chủ nhật.</param>
    public static void ValidatePlan(PlanItemRequest request, WorkWeek week, string laborType)
    {
        var errors = CollectCommon(request, week, laborType, allowManualWorkerCount: true);
        CheckMinutes(errors, "plannedMinutes", request.PlannedMinutes, "Giờ công kế hoạch", required: true);
        CheckPermitAndFiveS(errors, request.WorkPermit, request.FiveS);
        errors.ThrowIfInvalid();
    }

    /// <param name="laborType">Loại giờ công của form (HC / KIP): tổ HC không được vắt khoảng ngày qua Chủ nhật.</param>
    /// <param name="isUnplanned">Dòng thêm ở báo cáo: bắt buộc tự điền giờ công kế hoạch.</param>
    public static void ValidateReport(ReportItemRequest request, WorkWeek week, string laborType, bool isUnplanned)
    {
        var errors = CollectCommon(request, week, laborType, allowManualWorkerCount: false);
        if (isUnplanned)
        {
            CheckMinutes(errors, "plannedMinutes", request.PlannedMinutes, "Giờ công kế hoạch", required: true);
        }

        CollectReportResult(errors, request, WorkReportDefaults.UsesCompletionPercent(week.StartDate));
        errors.ThrowIfInvalid();
    }

    /// <summary>
    /// Dòng báo cáo lấy từ kế hoạch: chỉ kiểm tra các cột được nhập (9)(12)(14)–(18).
    /// <paramref name="requiredWorkerCount"/>: số người kế hoạch (null = không giới hạn, "Cả tổ" thì không kiểm (9)).
    /// </summary>
    /// <param name="requireResultPercent">
    /// Báo cáo xưởng từ tuần 53/2026 (27/12/2026): nhập (12) thì bắt buộc (14). Form cá nhân: false.
    /// </param>
    public static void ValidateReportResult(
        ReportItemRequest request, int? requiredWorkerCount, bool checkWorkers, bool requireResultPercent = false)
    {
        var errors = new Dictionary<string, string[]>();
        if (checkWorkers)
        {
            CheckWorkers(errors, request.Workers);
            if (!errors.ContainsKey("workers") && (request.Workers?.Count ?? 0) == 0)
            {
                // (8) không được trống: dòng từ kế hoạch (không phải "Cả tổ") phải ghi tên người thực hiện
                errors["workers"] = [WorkerCountRequiredReportMessage];
            }
            else if (!errors.ContainsKey("workers") && requiredWorkerCount is { } required && request.Workers.Count != required)
            {
                errors["workers"] =
                [
                    $"Kế hoạch {required} người: chọn đúng {required} người thực hiện (đang chọn {request.Workers.Count}).",
                ];
            }
        }

        CollectReportResult(errors, request, requireResultPercent);
        if (request.Note?.Length > NoteMaxLength)
        {
            errors["note"] = [$"Ghi chú tối đa {NoteMaxLength} ký tự."];
        }

        errors.ThrowIfInvalid();
    }

    /// <summary>
    /// Form báo cáo theo cá nhân (13/12/2026): (3) nội dung, ghi chú, thứ tự; báo cáo thêm (7) thực tế, (9) kết quả %…
    /// Ngày làm / phút mỗi ngày / người thực hiện đã kiểm ở WorkItemSupport.PreparePersonalAsync (lỗi gộp vào errors).
    /// </summary>
    public static void ValidatePersonal(Dictionary<string, string[]> errors, WorkItemRequestBase request)
    {
        if (string.IsNullOrWhiteSpace(request.Description))
        {
            errors["description"] = ["Nội dung công việc không được để trống."];
        }
        else if (request.Description.Length > DescriptionMaxLength)
        {
            errors["description"] = [$"Nội dung công việc tối đa {DescriptionMaxLength} ký tự."];
        }

        if (request.Note?.Length > NoteMaxLength)
        {
            errors["note"] = [$"Ghi chú tối đa {NoteMaxLength} ký tự."];
        }

        if (request.SortOrder is < 0)
        {
            errors["sortOrder"] = ["Thứ tự không được âm."];
        }

        if (request is ReportItemRequest report)
        {
            CollectReportResult(errors, report);
        }

        errors.ThrowIfInvalid();
    }

    /// <summary>Nhập (12) mà để trống (14) (báo cáo xưởng từ tuần 53/2026).</summary>
    public const string ResultPercentRequiredMessage = "Đã nhập giờ thực tế: nhập kết quả thực hiện (%).";

    private static void CollectReportResult(
        Dictionary<string, string[]> errors, ReportItemRequest request, bool requireResultPercent = false)
    {
        CheckMinutes(errors, "actualMinutes", request.ActualMinutes, "Giờ công thực tế", required: false);

        if (request.ResultPercent is < 0 or > 100)
        {
            errors["resultPercent"] = ["Kết quả thực hiện từ 0 đến 100%."];
        }
        else if (requireResultPercent && request.ActualMinutes is not null && request.ResultPercent is null)
        {
            // % hoàn thành (27/12/2026, Server/Docs/HUONG_DAN_PHAN_TRAM_HOAN_THANH.md)
            errors["resultPercent"] = [ResultPercentRequiredMessage];
        }

        CheckPermitAndFiveS(errors, request.WorkPermit, request.FiveS);

        if (request.Explanation?.Length > ExplanationMaxLength)
        {
            errors["explanation"] = [$"Diễn giải tối đa {ExplanationMaxLength} ký tự."];
        }
    }

    /// <summary>Xưởng nhập 5S bằng số phút: ô 5S không phải số.</summary>
    public const string FiveSMinutesMessage = "5S nhập số phút (vd 30), không ghi chữ.";

    /// <summary>
    /// Xưởng nhập (16) 5S bằng số phút (08/12/2026): chuẩn hóa ô 5S thành số ("30,5" → "30.5"); không phải số / quá lớn →
    /// lỗi ở fiveS. Gọi sau Normalize, trước khi lưu.
    /// </summary>
    public static string? ApplyFiveSMinutes(string? fiveS, bool fiveSInMinutes, Dictionary<string, string[]>? errors = null)
    {
        if (!fiveSInMinutes)
        {
            return fiveS;
        }

        string? message = null;
        if (!WorkItemMapper.TryParseFiveSMinutes(fiveS, out var minutes))
        {
            message = FiveSMinutesMessage;
        }
        else if (minutes > MaxMinutes)
        {
            message = $"Phút 5S tối đa {MaxMinutes:N0}.";
        }

        if (message is null)
        {
            return WorkItemMapper.NormalizeFiveSMinutes(fiveS);
        }

        if (errors is not null)
        {
            errors["fiveS"] = [message];
            return fiveS;
        }

        throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]> { ["fiveS"] = [message] });
    }

    /// <summary>(15) GPLV: chọn 1 trong 3 lựa chọn hoặc gõ chữ ngắn (cột DB 20 ký tự); (16) 5S tối đa 255 ký tự.</summary>
    private static void CheckPermitAndFiveS(Dictionary<string, string[]> errors, string? workPermit, string? fiveS)
    {
        if (workPermit?.Length > WorkPermitValues.MaxLength)
        {
            errors["workPermit"] =
            [
                $"GPLV tối đa {WorkPermitValues.MaxLength} ký tự (chọn {string.Join(" / ", WorkPermitValues.All)}).",
            ];
        }

        if (fiveS?.Length > FiveSMaxLength)
        {
            errors["fiveS"] = [$"5S tối đa {FiveSMaxLength} ký tự."];
        }
    }

    /// <summary>(8) Số người nhập tay tối đa.</summary>
    public const int MaxWorkerCount = 999;

    /// <summary>Kế hoạch: (8) trống khi (9) trống và chưa gõ số người.</summary>
    public const string WorkerCountRequiredPlanMessage =
        "Số người (8) không được để trống.";

    /// <summary>Báo cáo: (8) đếm theo (9) nên (9) phải có tên (hoặc "Cả tổ").</summary>
    public const string WorkerCountRequiredReportMessage =
        "Số người (8) không được để trống.";

    /// <param name="allowManualWorkerCount">
    /// Kế hoạch: (9) trống thì gõ số người ở (8). Báo cáo: (8) đếm theo (9) nên bắt buộc có tên / "Cả tổ".
    /// </param>
    private static Dictionary<string, string[]> CollectCommon(
        WorkItemRequestBase request, WorkWeek week, string laborType, bool allowManualWorkerCount)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.WorkCategoryId <= 0)
        {
            errors["workCategoryId"] = ["Vui lòng chọn công việc thực hiện (đầu mục)."];
        }

        if (string.IsNullOrWhiteSpace(request.Description))
        {
            errors["description"] = ["Hạng mục công việc không được để trống."];
        }
        else if (request.Description.Length > DescriptionMaxLength)
        {
            errors["description"] = [$"Hạng mục công việc tối đa {DescriptionMaxLength} ký tự."];
        }

        var weekRange = $"{week.StartDate:dd/MM/yyyy} – {week.EndDate:dd/MM/yyyy}";
        if (request.StartDate is not { } startDate)
        {
            errors["startDate"] = ["Vui lòng nhập ngày bắt đầu."];
        }
        else if (startDate < week.StartDate || startDate > week.EndDate)
        {
            errors["startDate"] = [$"Ngày bắt đầu phải trong tuần {weekRange}."];
        }
        else if (request.EndDate is { } endDate && endDate != startDate)
        {
            // 01/12/2026: mỗi dòng chỉ 1 ngày (dòng cũ nhiều ngày giữ nguyên tới khi sửa)
            errors["endDate"] = ["Thời gian thực hiện chỉ chọn 1 ngày (việc nhiều ngày thì mỗi ngày 1 dòng)."];
        }

        if (request.Code?.Length > CodeMaxLength)
        {
            errors["code"] = [$"Mã công việc tối đa {CodeMaxLength} ký tự."];
        }

        if (request.EquipmentCode?.Length > EquipmentCodeMaxLength)
        {
            errors["equipmentCode"] = [$"Mã thiết bị tối đa {EquipmentCodeMaxLength} ký tự."];
        }

        if (request.EquipmentName?.Length > EquipmentNameMaxLength)
        {
            errors["equipmentName"] = [$"Tên thiết bị tối đa {EquipmentNameMaxLength} ký tự."];
        }

        CheckWorkers(errors, request.Workers);

        if (request.Note?.Length > NoteMaxLength)
        {
            errors["note"] = [$"Ghi chú tối đa {NoteMaxLength} ký tự."];
        }

        if (request.SortOrder is < 0)
        {
            errors["sortOrder"] = ["Thứ tự không được âm."];
        }

        // (8) Số người nhập tay khi chưa ghi tên ở (9)
        if (request.WorkerCount is { } count && count is < 1 or > MaxWorkerCount)
        {
            errors["workerCount"] = [$"Số người từ 1 đến {MaxWorkerCount}."];
        }

        // 02/12/2026: (8) Số người bắt buộc — có tên / "Cả tổ" ở (9), hoặc (kế hoạch) gõ số người khi (9) trống
        var hasWorkers = request.IsWholeUnit || request.Workers?.Count > 0;
        if (!hasWorkers && !errors.ContainsKey("workers"))
        {
            if (!allowManualWorkerCount)
            {
                errors["workers"] = [WorkerCountRequiredReportMessage];
            }
            else if (request.WorkerCount is null && !errors.ContainsKey("workerCount"))
            {
                errors["workerCount"] = [WorkerCountRequiredPlanMessage];
            }
        }

        return errors;
    }

    private static void CheckWorkers(Dictionary<string, string[]> errors, List<WorkItemWorkerRequest>? list)
    {
        var workers = list ?? [];
        if (workers.Count > MaxWorkers)
        {
            errors["workers"] = [$"Tối đa {MaxWorkers} người thực hiện."];
        }
        else if (workers.Any(x => x.EmployeeId is null && string.IsNullOrWhiteSpace(x.DisplayName)))
        {
            errors["workers"] = ["Tên người thực hiện không được để trống."];
        }
        else if (workers.Any(x => x.DisplayName?.Length > WorkerNameMaxLength))
        {
            errors["workers"] = [$"Tên người thực hiện tối đa {WorkerNameMaxLength} ký tự."];
        }
    }

    private static void CheckMinutes(
        Dictionary<string, string[]> errors, string key, decimal? value, string label, bool required)
    {
        if (value is null)
        {
            if (required)
            {
                errors[key] = [$"Vui lòng nhập {label.ToLowerInvariant()} (phút)."];
            }
        }
        else if (value < 0 || value > MaxMinutes)
        {
            errors[key] = [$"{label} phải từ 0 đến {MaxMinutes:N0} phút."];
        }
    }
}