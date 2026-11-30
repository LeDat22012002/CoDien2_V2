using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Shared.Exceptions;
using Server.Shared.Extensions;

namespace Server.Modules.WorkReports.Validators;

/// <summary>Kiểm tra dữ liệu 1 dòng kế hoạch / báo cáo (đã chuẩn hóa ở Service).</summary>
public static class WorkItemRequestValidator
{
    public const int DescriptionMaxLength = 1000;
    public const int EquipmentCodeMaxLength = 50;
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
        var errors = CollectCommon(request, week, laborType);
        CheckMinutes(errors, "plannedMinutes", request.PlannedMinutes, "Giờ công kế hoạch", required: true);
        CheckPermitAndFiveS(errors, request.WorkPermit, request.FiveS);
        errors.ThrowIfInvalid();
    }

    /// <param name="laborType">Loại giờ công của form (HC / KIP): tổ HC không được vắt khoảng ngày qua Chủ nhật.</param>
    /// <param name="isUnplanned">Dòng thêm ở báo cáo: bắt buộc tự điền giờ công kế hoạch.</param>
    public static void ValidateReport(ReportItemRequest request, WorkWeek week, string laborType, bool isUnplanned)
    {
        var errors = CollectCommon(request, week, laborType);
        if (isUnplanned)
        {
            CheckMinutes(errors, "plannedMinutes", request.PlannedMinutes, "Giờ công kế hoạch", required: true);
        }

        CollectReportResult(errors, request);
        errors.ThrowIfInvalid();
    }

    /// <summary>Dòng báo cáo lấy từ kế hoạch: chỉ kiểm tra các cột được nhập (12)(14)–(18).</summary>
    public static void ValidateReportResult(ReportItemRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        CollectReportResult(errors, request);
        if (request.Note?.Length > NoteMaxLength)
        {
            errors["note"] = [$"Ghi chú tối đa {NoteMaxLength} ký tự."];
        }

        errors.ThrowIfInvalid();
    }

    public const int CancelReasonMaxLength = 500;

    public static void ValidateCancel(CancelReportItemRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["reason"] = ["Vui lòng nhập lý do hủy."],
            });
        }

        if (request.Reason.Length > CancelReasonMaxLength)
        {
            throw new ValidationException("Dữ liệu không hợp lệ.", new Dictionary<string, string[]>
            {
                ["reason"] = [$"Lý do hủy tối đa {CancelReasonMaxLength} ký tự."],
            });
        }
    }

    private static void CollectReportResult(Dictionary<string, string[]> errors, ReportItemRequest request)
    {
        CheckMinutes(errors, "actualMinutes", request.ActualMinutes, "Giờ công thực tế", required: false);

        if (request.ResultPercent is < 0 or > 100)
        {
            errors["resultPercent"] = ["Kết quả thực hiện từ 0 đến 100%."];
        }

        CheckPermitAndFiveS(errors, request.WorkPermit, request.FiveS);

        if (request.Explanation?.Length > ExplanationMaxLength)
        {
            errors["explanation"] = [$"Diễn giải tối đa {ExplanationMaxLength} ký tự."];
        }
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

    private static Dictionary<string, string[]> CollectCommon(
        WorkItemRequestBase request, WorkWeek week, string laborType)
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
        else if (request.EndDate is { } endDate)
        {
            if (endDate < startDate)
            {
                errors["endDate"] = ["Ngày kết thúc không được trước ngày bắt đầu."];
            }
            else if (endDate > week.EndDate)
            {
                errors["endDate"] = [$"Ngày kết thúc phải trong tuần {weekRange}."];
            }
            else if (laborType == LaborTypes.Hc && IsInvalidHcRange(startDate, endDate))
            {
                errors["endDate"] =
                    ["Tổ hành chính: ngày kết thúc không được là Chủ nhật (làm Chủ nhật thì chọn riêng 1 ngày Chủ nhật)."];
            }
        }

        if (request.EquipmentCode?.Length > EquipmentCodeMaxLength)
        {
            errors["equipmentCode"] = [$"Mã thiết bị tối đa {EquipmentCodeMaxLength} ký tự."];
        }

        if (request.EquipmentName?.Length > EquipmentNameMaxLength)
        {
            errors["equipmentName"] = [$"Tên thiết bị tối đa {EquipmentNameMaxLength} ký tự."];
        }

        var workers = request.Workers ?? [];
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

        return errors;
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