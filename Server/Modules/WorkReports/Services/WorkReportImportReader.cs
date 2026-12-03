using System.Globalization;
using ClosedXML.Excel;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Shared.Exceptions;

namespace Server.Modules.WorkReports.Services;

/// <summary>1 tổ/kíp trong _META của file mẫu.</summary>
public sealed record WorkReportImportSheet(string SheetName, int FormId, int UnitId, string UnitName);

/// <summary>Nội dung file mẫu đã đọc: thông tin _META + dòng công việc + vật tư (giá trị ô dạng chữ).</summary>
public sealed record WorkReportImportFile(
    int WorkshopId,
    int WeekId,
    string Phase,
    IReadOnlyList<WorkReportImportSheet> Sheets,
    List<WorkReportImportItemRow> Items,
    List<WorkReportImportMaterialRow> Materials);

/// <summary>
/// Đọc file mẫu nhập (<see cref="WorkReportTemplateLayout"/>): kiểm tra đúng loại / phiên bản, sheet tổ/kíp theo _META,
/// đọc từng ô thành chữ (ngày → dd/MM/yyyy, số → số trần, % → số phần trăm). Không kiểm tra nghiệp vụ.
/// Bỏ qua dòng nhóm, dòng trống (không có ID, Hạng mục, Ngày); sheet Tổng hợp, HD, DS nhân sự không đọc.
/// </summary>
public static class WorkReportImportReader
{
    /// <summary>Tối đa số dòng đọc (công việc + vật tư) mỗi file.</summary>
    public const int MaxRows = 5000;

    public static WorkReportImportFile Read(Stream stream)
    {
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(stream);
        }
        catch (Exception)
        {
            throw new BusinessException("Không đọc được file. Hãy chọn file Excel .xlsx (file mẫu tải từ web).");
        }

        using (workbook)
        {
            if (!workbook.TryGetWorksheet(WorkReportTemplateLayout.MetaSheetName, out var meta))
            {
                throw new BusinessException(
                    "File không phải file mẫu nhập của web (thiếu thông tin ẩn). Hãy tải file mẫu ở bước 1 rồi điền vào đó.");
            }

            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            for (var row = 1; row < WorkReportTemplateLayout.MetaFormTableRow; row++)
            {
                var key = Text(meta.Cell(row, 1));
                if (key is not null)
                {
                    values[key] = Text(meta.Cell(row, 2));
                }
            }

            if (values.GetValueOrDefault("FileType") != WorkReportTemplateLayout.FileType)
            {
                throw new BusinessException("File không phải file mẫu nhập báo cáo công việc tuần.");
            }

            if (values.GetValueOrDefault("Version") != WorkReportTemplateLayout.Version.ToString(CultureInfo.InvariantCulture))
            {
                throw new BusinessException("File mẫu đã cũ (khác phiên bản hiện tại). Hãy tải file mẫu mới rồi điền lại.");
            }

            var phase = values.GetValueOrDefault("Phase")?.Trim().ToUpperInvariant() ?? string.Empty;
            var isPlan = phase == WorkReportPhases.Plan;
            var sheets = ReadSheets(meta);

            var items = new List<WorkReportImportItemRow>();
            foreach (var sheet in sheets)
            {
                // File mẫu cũ (trước 03/12/2026): tên sheet cắt 31 ký tự có thể còn dấu cách cuối mà ô _META đọc lại đã bỏ
                // → so tên bỏ khoảng trắng 2 đầu + chuẩn hóa Unicode, không phân biệt hoa thường
                var worksheet = workbook.TryGetWorksheet(sheet.SheetName, out var exact)
                    ? exact
                    : workbook.Worksheets.FirstOrDefault(x => SameSheetName(x.Name, sheet.SheetName));
                if (worksheet is null)
                {
                    throw new BusinessException(
                        $"Không tìm thấy sheet \"{sheet.SheetName}\" (tổ/kíp {sheet.UnitName}). Không đổi tên / xóa sheet tổ/kíp trong file mẫu.");
                }

                items.AddRange(ReadUnitSheet(worksheet, sheet, isPlan));
            }

            var materials = workbook.TryGetWorksheet(MaterialSheetName, out var materialSheet)
                ? ReadMaterialSheet(materialSheet, sheets, isPlan)
                : [];

            if (items.Count + materials.Count > MaxRows)
            {
                throw new BusinessException($"File có quá nhiều dòng (tối đa {MaxRows:N0} dòng công việc + vật tư).");
            }

            return new WorkReportImportFile(
                ParseInt(values.GetValueOrDefault("WorkshopId")) ?? 0,
                ParseInt(values.GetValueOrDefault("WeekId")) ?? 0,
                phase,
                sheets,
                items,
                materials);
        }
    }

    private const string MaterialSheetName = "VẬT TƯ SỬ DỤNG";

    private static bool SameSheetName(string actual, string expected) =>
        string.Equals(
            actual.Normalize(System.Text.NormalizationForm.FormC).Trim(),
            expected.Normalize(System.Text.NormalizationForm.FormC).Trim(),
            StringComparison.OrdinalIgnoreCase);

    private static List<WorkReportImportSheet> ReadSheets(IXLWorksheet meta)
    {
        var result = new List<WorkReportImportSheet>();
        var lastRow = meta.LastRowUsed()?.RowNumber() ?? 0;
        for (var row = WorkReportTemplateLayout.MetaFormTableRow + 1; row <= lastRow; row++)
        {
            var name = Text(meta.Cell(row, 1));
            var formId = ParseInt(Text(meta.Cell(row, 2)));
            if (name is null || formId is null)
            {
                continue;
            }

            result.Add(new WorkReportImportSheet(
                name, formId.Value, ParseInt(Text(meta.Cell(row, 3))) ?? 0, Text(meta.Cell(row, 4)) ?? name));
        }

        return result;
    }

    private static IEnumerable<WorkReportImportItemRow> ReadUnitSheet(
        IXLWorksheet sheet, WorkReportImportSheet info, bool isPlan)
    {
        var lastColumn = WorkReportTemplateLayout.UnitColumnCount(isPlan);
        var idColumn = lastColumn + WorkReportTemplateLayout.HiddenIdOffset;
        var rowVersionColumn = lastColumn + WorkReportTemplateLayout.HiddenRowVersionOffset;
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;

        for (var row = WorkReportTemplateLayout.UnitDataStartRow; row <= lastRow; row++)
        {
            var id = ParseInt(Text(sheet.Cell(row, idColumn)));
            var description = Text(sheet.Cell(row, 6));
            var dates = DateText(sheet.Cell(row, 7));
            // Dòng nhóm (tổ/kíp, đầu mục) và dòng trống sẵn: không có ID, hạng mục, ngày
            if (id is null && description is null && dates is null)
            {
                continue;
            }

            var item = new WorkReportImportItemRow
            {
                Key = $"{info.SheetName}!{row}",
                FormId = info.FormId,
                SheetName = info.SheetName,
                SheetRow = row,
                Id = id,
                RowVersion = Text(sheet.Cell(row, rowVersionColumn)),
                CategoryCode = Text(sheet.Cell(row, 3)),
                Code = Text(sheet.Cell(row, 4)),
                Equipment = Text(sheet.Cell(row, 5)),
                Description = description,
                Dates = dates,
                Workers = Text(sheet.Cell(row, 9)),
                Engineers = Text(sheet.Cell(row, 10)),
                PlannedMinutes = Text(sheet.Cell(row, 11)),
            };

            if (isPlan)
            {
                // (8) Số người: ô công thức đếm tên ở (9), hoặc số người dùng gõ khi (9) trống
                item.WorkerCount = Text(sheet.Cell(row, 8));
                item.WorkPermit = Text(sheet.Cell(row, WorkReportTemplateLayout.PlanWorkPermitColumn));
                item.FiveS = Text(sheet.Cell(row, WorkReportTemplateLayout.PlanFiveSColumn));
                item.Note = Text(sheet.Cell(row, WorkReportTemplateLayout.PlanNoteColumn));
            }
            else
            {
                item.ActualMinutes = Text(sheet.Cell(row, 12));
                item.ResultPercent = PercentText(sheet.Cell(row, 14));
                item.WorkPermit = Text(sheet.Cell(row, 15));
                item.FiveS = Text(sheet.Cell(row, 16));
                item.Explanation = Text(sheet.Cell(row, 17));
                item.Note = Text(sheet.Cell(row, 18));
            }

            yield return item;
        }
    }

    private static List<WorkReportImportMaterialRow> ReadMaterialSheet(
        IXLWorksheet sheet, IReadOnlyList<WorkReportImportSheet> sheets, bool isPlan)
    {
        var lastColumn = WorkReportTemplateLayout.MaterialColumnCount(isPlan);
        var idColumn = lastColumn + WorkReportTemplateLayout.HiddenIdOffset;
        var rowVersionColumn = lastColumn + WorkReportTemplateLayout.HiddenRowVersionOffset;
        var plannedColumn = 6;
        var actualColumn = isPlan ? 6 : 7;
        var engineerColumn = actualColumn + 1;
        var noteColumn = actualColumn + 2;
        var dateColumn = noteColumn + 1;
        var purposeColumn = dateColumn + 1;
        var formsByName = sheets
            .GroupBy(x => TextNormalizer.ToKey(x.UnitName))
            .ToDictionary(g => g.Key, g => g.First());

        var result = new List<WorkReportImportMaterialRow>();
        WorkReportImportSheet? current = null;
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
        for (var row = WorkReportTemplateLayout.MaterialDataStartRow; row <= lastRow; row++)
        {
            var id = ParseInt(Text(sheet.Cell(row, idColumn)));
            var first = Text(sheet.Cell(row, 1));
            var second = Text(sheet.Cell(row, 2));

            // Dòng tổ/kíp: "I | Tên tổ/kíp" (cột 1 không phải số TT)
            if (id is null && first is not null && !decimal.TryParse(first, NumberStyles.Number, CultureInfo.InvariantCulture, out _)
                && second is not null && formsByName.TryGetValue(TextNormalizer.ToKey(second), out var group))
            {
                current = group;
                continue;
            }

            var code = second;
            var materialCode = Text(sheet.Cell(row, 3));
            var name = Text(sheet.Cell(row, 4));
            if (id is null && code is null && materialCode is null && name is null)
            {
                continue;
            }

            if (current is null)
            {
                throw new BusinessException(
                    $"Sheet {MaterialSheetName} hàng {row}: vật tư không nằm dưới tổ/kíp nào. Không xóa dòng tên tổ/kíp trong sheet vật tư.");
            }

            result.Add(new WorkReportImportMaterialRow
            {
                Key = $"{MaterialSheetName}!{row}",
                FormId = current.FormId,
                SheetName = MaterialSheetName,
                SheetRow = row,
                Id = id,
                RowVersion = Text(sheet.Cell(row, rowVersionColumn)),
                WorkItemCode = code,
                MaterialCode = materialCode,
                MaterialName = name,
                Uom = Text(sheet.Cell(row, 5)),
                PlannedQuantity = Text(sheet.Cell(row, plannedColumn)),
                ActualQuantity = isPlan ? null : Text(sheet.Cell(row, actualColumn)),
                // KTV phụ trách: kiểm tra phải thuộc KTV của dòng công việc (không lưu, KTV theo dòng công việc)
                Engineers = Text(sheet.Cell(row, engineerColumn)),
                Note = Text(sheet.Cell(row, noteColumn)),
                UsageDate = DateText(sheet.Cell(row, dateColumn)),
                PurposeCode = Text(sheet.Cell(row, purposeColumn)),
            });
        }

        return result;
    }

    // ===== Đọc ô =====

    /// <summary>Giá trị ô; ô công thức lấy giá trị đã tính (Excel lưu sẵn), không tính được thì giá trị lưu đệm.</summary>
    private static XLCellValue ValueOf(IXLCell cell)
    {
        try
        {
            return cell.Value;
        }
        catch (Exception)
        {
            return cell.CachedValue;
        }
    }

    /// <summary>Ô thành chữ: trống → null; số → số trần (dấu chấm thập phân); ngày → dd/MM/yyyy.</summary>
    public static string? Text(IXLCell cell)
    {
        var value = ValueOf(cell);
        return value.Type switch
        {
            XLDataType.Blank => null,
            XLDataType.Text => TextNormalizer.TrimToNull(value.GetText()),
            XLDataType.Number => value.GetNumber().ToString("0.##########", CultureInfo.InvariantCulture),
            XLDataType.Boolean => value.GetBoolean() ? "TRUE" : "FALSE",
            XLDataType.DateTime => value.GetDateTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            XLDataType.TimeSpan => value.GetTimeSpan().ToString(),
            _ => null,
        };
    }

    /// <summary>
    /// Ô ngày: ô số có định dạng ngày (Excel lưu số ngày) cũng đổi ra dd/MM/yyyy. Ngày bị Excel đảo ngày/tháng (máy kiểu
    /// tháng/ngày/năm) được sửa ở bước kiểm tra (<see cref="WorkReportImportParser.FixSwappedDayMonth"/>), vì cần biết tuần.
    /// </summary>
    private static string? DateText(IXLCell cell)
    {
        var value = ValueOf(cell);
        if (value.Type == XLDataType.Number && value.GetNumber() is var number and >= 30000 and <= 80000)
        {
            return DateTime.FromOADate(number).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        return Text(cell);
    }

    /// <summary>(14) Kết quả: ô số định dạng % (1 = 100%) → "100"; chữ giữ nguyên để bước kiểm tra đọc.</summary>
    private static string? PercentText(IXLCell cell)
    {
        var value = ValueOf(cell);
        if (value.Type == XLDataType.Number)
        {
            var number = value.GetNumber();
            var isPercentFormat = cell.Style.NumberFormat.Format?.Contains('%') == true
                                  || cell.Style.NumberFormat.NumberFormatId is 9 or 10;
            if (isPercentFormat || number <= 1)
            {
                number *= 100;
            }

            return Math.Round(number, 2).ToString("0.##", CultureInfo.InvariantCulture);
        }

        return Text(cell);
    }

    private static int? ParseInt(string? text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
}