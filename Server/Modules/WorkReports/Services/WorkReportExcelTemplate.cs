using ClosedXML.Excel;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;

namespace Server.Modules.WorkReports.Services;

/// <summary>1 tổ/kíp trong file mẫu nhập: form, dòng đã có (báo cáo: gồm dòng tự đồng bộ từ kế hoạch), nhân viên.</summary>
public sealed record WorkReportTemplateForm(
    WeeklyFormDto Form,
    IReadOnlyList<WorkItemDtoBase> Items,
    IReadOnlyList<WorkerOptionDto> Members);

/// <summary>Dữ liệu dựng file mẫu nhập (1 xưởng, 1 tuần, 1 giai đoạn; chỉ tổ/kíp người tải được nhập).</summary>
public sealed record WorkReportTemplateData(
    string Phase,
    int WorkshopId,
    string WorkshopName,
    WorkWeekDto Week,
    IReadOnlyList<WorkCategoryDto> Categories,
    IReadOnlyList<WorkCategoryDto> SummaryColumns,
    IReadOnlyList<WorkReportTemplateForm> Forms,
    IReadOnlyList<WorkMaterialDto> Materials,
    IReadOnlyList<MaterialPurposeDto> Purposes,
    DateTime GeneratedAt,
    string? GeneratedBy);

/// <summary>
/// Bố cục file mẫu nhập (dùng chung cho bước đọc file khi nhập): tên sheet, hàng bắt đầu dữ liệu, cột ẩn, loại dòng.
/// </summary>
public static class WorkReportTemplateLayout
{
    /// <summary>Tăng khi đổi cấu trúc mẫu; file mẫu khác phiên bản bị từ chối khi nhập.</summary>
    /// <remarks>
    /// 2 (29/11/2026): bỏ dòng gợi ý KH, báo cáo thêm cột (19) Lý do hủy.
    /// 3 (30/11/2026): kế hoạch thêm (12) GPLV, (13) 5S, Ghi chú thành (14); ô ngày dạng chữ (Excel không tự đổi ngày/tháng).
    /// 4 (01/12/2026): bỏ chức năng hủy — báo cáo bỏ cột (19) Lý do hủy; (9) của dòng lấy từ kế hoạch nhập được (đổi người).
    /// </remarks>
    public const int Version = 4;

    public const string FileType = "WORK_REPORT_IMPORT";
    public const string GuideSheetName = "HD NHẬP LIỆU";
    public const string MemberSheetName = "DS NHÂN SỰ";
    public const string ListSheetName = "_DM";
    public const string MetaSheetName = "_META";

    /// <summary>Sheet tổ/kíp: dòng 1 tiêu đề, 2–3 tiêu đề cột, 4 số cột; dữ liệu (kể cả dòng nhóm) từ dòng 5.</summary>
    public const int UnitDataStartRow = 5;

    /// <summary>Sheet Vật tư: dòng 1 tiêu đề, 2 tiêu đề cột, 3 số cột; dữ liệu từ dòng 4.</summary>
    public const int MaterialDataStartRow = 4;

    /// <summary>Cột ẩn sau cột cuối (tính từ cột cuối + 1): ID dòng, rowVersion, loại dòng.</summary>
    public const int HiddenIdOffset = 1;
    public const int HiddenRowVersionOffset = 2;
    public const int HiddenKindOffset = 3;

    /// <summary>Loại dòng ở cột ẩn: dòng đã có trên web; trống = dòng mới.</summary>
    public const string KindWeb = "WEB";

    /// <summary>Báo cáo: cột cuối (18) Ghi chú.</summary>
    public const int ReportNoteColumn = 18;

    /// <summary>Kế hoạch: (12) GPLV, (13) 5S, (14) Ghi chú (từ phiên bản 3).</summary>
    public const int PlanWorkPermitColumn = 12;
    public const int PlanFiveSColumn = 13;
    public const int PlanNoteColumn = 14;

    /// <summary>Số cột nhập của sheet tổ/kíp (không gồm cột ẩn): kế hoạch 14, báo cáo 18.</summary>
    public static int UnitColumnCount(bool isPlan) => isPlan ? PlanNoteColumn : ReportNoteColumn;

    /// <summary>
    /// Định dạng chữ cho ô ngày: gõ "1/12/2026" được giữ nguyên chữ. Ô định dạng ngày / General thì Excel trên máy cài kiểu
    /// tháng/ngày/năm tự đổi thành 12/01/2026.
    /// </summary>
    public const string TextFormat = "@";

    /// <summary>Số cột nhập của sheet vật tư (không gồm cột ẩn): kế hoạch 10, báo cáo 11.</summary>
    public static int MaterialColumnCount(bool isPlan) => isPlan ? 10 : 11;

    /// <summary>_META: hàng bắt đầu bảng form (Tên sheet | FormId | UnitId | Tên tổ/kíp).</summary>
    public const int MetaFormTableRow = 10;
}

/// <summary>
/// File mẫu nhập = file xuất + phần để nhập ngược lại: cột ẩn ID / rowVersion / loại dòng, sheet ẩn _META (xưởng, tuần,
/// giai đoạn, form từng sheet), _DM (danh mục cho dropdown), DS NHÂN SỰ (ẩn), HD NHẬP LIỆU; dropdown đầu mục, GPLV,
/// mục đích; dòng trống sẵn định dạng (3 dòng mỗi đầu mục, 5 dòng vật tư mỗi tổ); công thức sống: số người (8),
/// chênh lệch (13), sheet TỔNG HỢP (SUMIFS đúng sheet từng tổ) + biểu đồ tròn. Không khóa sheet: ô xám (tự tính) sửa
/// cũng bị bỏ qua khi nhập. Excel tính lại toàn bộ công thức khi mở.
/// </summary>
public static partial class WorkReportExcelBuilder
{
    private static readonly XLColor ComputedFill = XLColor.FromHtml("#F2F2F2");
    private const int BlankItemRows = 3;
    private const int BlankMaterialRows = 5;

    /// <summary>Số hàng (kể cả hàng người dùng chèn thêm) được gắn dropdown dưới bảng.</summary>
    private const int ValidationExtraRows = 300;

    public static string BuildTemplateFileName(string phase, string workshopName, WorkWeekDto week) =>
        "Mẫu nhập - " + BuildFileName(phase, workshopName, week);

    public static byte[] BuildTemplate(WorkReportTemplateData data)
    {
        using var workbook = new XLWorkbook();
        workbook.Style.Font.FontName = FontName;
        workbook.Style.Font.FontSize = BodyFontSize;
        // Công thức ClosedXML ghi không kèm kết quả: buộc Excel tính lại khi mở
        workbook.FullCalculationOnLoad = true;

        // Thứ tự tab: HD → Tổng hợp → Vật tư → tổ/kíp → DS nhân sự (ẩn) → _DM, _META (ẩn hẳn)
        var guide = workbook.Worksheets.Add(WorkReportTemplateLayout.GuideSheetName);
        var summary = workbook.Worksheets.Add(SummarySheetName);
        var materialSheet = workbook.Worksheets.Add(MaterialSheetName);
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            WorkReportTemplateLayout.GuideSheetName, SummarySheetName, MaterialSheetName,
            WorkReportTemplateLayout.MemberSheetName, WorkReportTemplateLayout.ListSheetName,
            WorkReportTemplateLayout.MetaSheetName,
        };
        var unitSheets = data.Forms
            .Select(form => (Form: form, Sheet: workbook.Worksheets.Add(UniqueSheetName(form.Form.UnitName, usedNames))))
            .ToList();
        var members = workbook.Worksheets.Add(WorkReportTemplateLayout.MemberSheetName);
        var lists = workbook.Worksheets.Add(WorkReportTemplateLayout.ListSheetName);
        var meta = workbook.Worksheets.Add(WorkReportTemplateLayout.MetaSheetName);

        var listRanges = BuildListSheet(lists, data);
        foreach (var (form, sheet) in unitSheets)
        {
            BuildTemplateUnitSheet(sheet, data, form, listRanges);
        }

        var materialBlocks = BuildTemplateMaterialSheet(materialSheet, data, listRanges);
        var pieChart = BuildTemplateSummarySheet(
            summary, data, unitSheets.Select(x => (x.Form, x.Sheet.Name)).ToList(), materialBlocks);
        BuildGuideSheet(guide, data);
        BuildMemberSheet(members, data);
        BuildMetaSheet(meta, data, unitSheets.Select(x => (x.Form.Form, x.Sheet.Name)).ToList());

        members.Visibility = XLWorksheetVisibility.Hidden;
        lists.Visibility = XLWorksheetVisibility.VeryHidden;
        meta.Visibility = XLWorksheetVisibility.VeryHidden;
        guide.SetTabActive();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        FixConditionalNumberFormatIds(stream);
        if (pieChart is not null)
        {
            WorkReportExcelChart.AddPieChart(stream, pieChart);
        }

        return stream.ToArray();
    }

    // ===== Sheet tổ/kíp (mẫu nhập) =====

    /// <summary>Cột sheet tổ/kíp của file mẫu: như file xuất.</summary>
    private static Column[] TemplateColumns(bool isPlan) =>
        isPlan ? PlanColumns : ReportColumns;

    private sealed record ListRanges(IXLRange? Categories, IXLRange? Purposes);

    private static void BuildTemplateUnitSheet(
        IXLWorksheet sheet, WorkReportTemplateData data, WorkReportTemplateForm export, ListRanges lists)
    {
        var isPlan = IsPlan(data.Phase);
        var columns = TemplateColumns(isPlan);
        var lastColumn = columns.Length;
        var form = export.Form;
        var idColumn = lastColumn + WorkReportTemplateLayout.HiddenIdOffset;
        var rowVersionColumn = lastColumn + WorkReportTemplateLayout.HiddenRowVersionOffset;
        var kindColumn = lastColumn + WorkReportTemplateLayout.HiddenKindOffset;

        WriteTitle(sheet, lastColumn, 54,
            $"{(isPlan ? "KẾ HOẠCH CÔNG VIỆC TUẦN TIẾP THEO" : "BÁO CÁO CÔNG VIỆC")} – {form.UnitName} – " +
            $"{data.WorkshopName} – {WeekText(data.Week)}");
        WriteColumnHeader(sheet, columns, headerRow: 2);
        for (var index = 0; index < columns.Length; index++)
        {
            sheet.Column(index + 1).Width = columns[index].Width;
        }

        // Cột ẩn: tên ở hàng 3 để bước đọc file kiểm tra đúng mẫu
        sheet.Cell(3, idColumn).Value = "ID";
        sheet.Cell(3, rowVersionColumn).Value = "ROWVERSION";
        sheet.Cell(3, kindColumn).Value = "LOAI";

        var row = WorkReportTemplateLayout.UnitDataStartRow;
        WriteGroupRow(sheet, row++, lastColumn, form.OrderLabel, form.UnitName, UnitFill);

        var itemsByCategory = export.Items.ToLookup(x => x.WorkCategoryId);
        var memberCount = export.Members.Count;
        foreach (var category in data.Categories.Where(x => x.IsActive || itemsByCategory[x.Id].Any()))
        {
            WriteGroupRow(sheet, row++, lastColumn, category.GroupLetter, category.Name, CategoryFill);
            foreach (var item in itemsByCategory[category.Id])
            {
                WriteTemplateItemRow(sheet, row, isPlan, form, item, memberCount);
                sheet.Cell(row, idColumn).Value = item.Id;
                sheet.Cell(row, rowVersionColumn).Value = item.RowVersion;
                sheet.Cell(row, kindColumn).Value = WorkReportTemplateLayout.KindWeb;
                row++;
            }

            for (var blank = 0; blank < BlankItemRows; blank++)
            {
                WriteTemplateBlankRow(sheet, row++, isPlan, form, category, memberCount);
            }
        }

        var lastRow = Math.Max(row - 1, WorkReportTemplateLayout.UnitDataStartRow);
        var body = sheet.Range(WorkReportTemplateLayout.UnitDataStartRow, 1, lastRow, lastColumn);
        ApplyBorders(body);
        body.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        // Dropdown: (3) đầu mục; (15) GPLV báo cáo / (12) GPLV kế hoạch. Gắn cả phần dưới bảng cho dòng người dùng chèn thêm
        var validationEnd = lastRow + ValidationExtraRows;

        // (7) Ngày: ô chữ cả phần dưới bảng (dòng chèn thêm) để Excel không đổi ngày/tháng
        sheet.Range(WorkReportTemplateLayout.UnitDataStartRow, 7, validationEnd, 7).Style.NumberFormat.Format =
            WorkReportTemplateLayout.TextFormat;
        if (lists.Categories is not null)
        {
            var categoryValidation = sheet.Range(WorkReportTemplateLayout.UnitDataStartRow + 1, 3, validationEnd, 3)
                .CreateDataValidation();
            categoryValidation.List(lists.Categories, true);
            categoryValidation.ErrorStyle = XLErrorStyle.Warning;
            categoryValidation.ErrorTitle = "Đầu mục";
            categoryValidation.ErrorMessage = "Chọn đầu mục trong danh sách (BT-LV1, BT Phản ứng…).";
        }

        {
            var permitColumn = isPlan ? WorkReportTemplateLayout.PlanWorkPermitColumn : 15;
            var permit = sheet.Range(WorkReportTemplateLayout.UnitDataStartRow + 1, permitColumn, validationEnd, permitColumn)
                .CreateDataValidation();
            permit.List($"\"{string.Join(",", WorkPermitValues.All)}\"", true);
            permit.ErrorStyle = XLErrorStyle.Warning;
            permit.ErrorTitle = "GPLV";
            permit.ErrorMessage = $"Chọn {string.Join(" / ", WorkPermitValues.All)} (hoặc để trống).";
        }

        // (11) Giờ KH, (12) Thực tế, (13) Chênh lệch: người dùng gõ / công thức nên định dạng theo giá trị lúc hiển thị
        // (số nguyên không có dấu phẩy thừa "60,"), cả phần dưới bảng cho dòng chèn thêm
        var numberStart = WorkReportTemplateLayout.UnitDataStartRow + 1;
        ApplySmartNumberFormat(sheet.Range(numberStart, 11, validationEnd, 11));
        if (!isPlan)
        {
            ApplySmartNumberFormat(sheet.Range(numberStart, 12, validationEnd, 12));
            ApplySmartNumberFormat(sheet.Range(numberStart, 13, validationEnd, 13), redNegative: true);
        }

        sheet.Column(idColumn).Hide();
        sheet.Column(rowVersionColumn).Hide();
        sheet.Column(kindColumn).Hide();
        sheet.SheetView.FreezeRows(4);
        SetupPrint(sheet, headerRows: 4);
    }

    /// <summary>
    /// Dòng đã có: giá trị như web; ô tự tính (xám) dùng công thức; giờ TT ghi đúng giá trị đã nhập (trống = chưa nhập).
    /// Báo cáo: dòng lấy từ kế hoạch tô xám (4), (11) (theo kế hoạch, bỏ qua khi nhập); (3)–(10) sửa được (07/12/2026).
    /// </summary>
    private static void WriteTemplateItemRow(
        IXLWorksheet sheet, int row, bool isPlan, WeeklyFormDto form, WorkItemDtoBase item, int memberCount)
    {
        WriteTemplateRowFrame(sheet, row, isPlan, form, item.IsWholeUnit ? item.WorkerCount : memberCount);
        Set(sheet.Cell(row, 1), item.Tt);

        sheet.Cell(row, 3).Value = item.CategoryCode;
        sheet.Cell(row, 4).Value = item.Code;
        sheet.Cell(row, 5).Value = item.EquipmentCode ?? item.EquipmentName ?? string.Empty;
        sheet.Cell(row, 6).Value = item.Description;
        // Ô chữ (không phải ô ngày) để người dùng sửa ngày không bị Excel đảo ngày/tháng
        sheet.Cell(row, 7).Value = WorkReportImportParser.FormatDateRange(item.StartDate, item.EndDate);
        sheet.Cell(row, 9).Value = WorkersText(item);
        if (item.ManualWorkerCount is { } manualCount)
        {
            // (8) Số người nhập tay (chưa ghi tên ở (9)); báo cáo: số người kế hoạch phải chọn. Ghi số thay cho công thức
            var countCell = sheet.Cell(row, 8);
            countCell.Clear(XLClearOptions.Contents);
            countCell.Value = manualCount;
        }

        sheet.Cell(row, 10).Value = item.Engineers.Count > 0
            ? string.Join(", ", item.Engineers.Select(x => x.FullName))
            : form.EngineerNames ?? string.Empty;

        switch (item)
        {
            case WorkPlanItemDto plan when isPlan:
                SetNumber(sheet.Cell(row, 11), plan.PlannedMinutes);
                sheet.Cell(row, WorkReportTemplateLayout.PlanWorkPermitColumn).Value = plan.WorkPermit ?? string.Empty;
                SetFiveS(sheet.Cell(row, WorkReportTemplateLayout.PlanFiveSColumn), plan.FiveS, form.FiveSInMinutes);
                sheet.Cell(row, WorkReportTemplateLayout.PlanNoteColumn).Value = plan.Note ?? string.Empty;
                break;
            case WorkReportItemDto report:
                SetNumber(sheet.Cell(row, 11), report.PlannedMinutes);
                if (!report.IsUnplanned)
                {
                    // Dòng lấy từ kế hoạch: (3)–(10) sửa được như việc phát sinh (07/12/2026); mã (4), giờ KH (11) theo kế hoạch
                    foreach (var column in new[] { 4, 11 })
                    {
                        sheet.Cell(row, column).Style.Fill.BackgroundColor = ComputedFill;
                    }

                    // Người vắng ngày làm (tab Nhân sự tổ): chữ đỏ, phải đổi người
                    if (report.Workers.Any(x => x.AbsentDates.Count > 0))
                    {
                        sheet.Cell(row, 9).Style.Font.FontColor = XLColor.Red;
                    }
                }

                SetNumber(sheet.Cell(row, 12), report.ActualMinutes);
                if (report.ResultPercent is { } percent)
                {
                    sheet.Cell(row, 14).Value = (double)(percent / 100);
                }

                sheet.Cell(row, 15).Value = report.WorkPermit ?? string.Empty;
                SetFiveS(sheet.Cell(row, 16), report.FiveS, form.FiveSInMinutes);
                sheet.Cell(row, 17).Value = report.Explanation ?? string.Empty;
                sheet.Cell(row, 18).Value = report.Note ?? string.Empty;
                break;
        }
    }

    /// <summary>Dòng trống sẵn định dạng dưới mỗi đầu mục: (3) điền sẵn mã đầu mục, công thức (8) và (13).</summary>
    private static void WriteTemplateBlankRow(
        IXLWorksheet sheet, int row, bool isPlan, WeeklyFormDto form, WorkCategoryDto category, int memberCount)
    {
        WriteTemplateRowFrame(sheet, row, isPlan, form, memberCount);
        sheet.Cell(row, 3).Value = category.Code;
    }

    /// <summary>Định dạng chung 1 dòng nhập: căn giữa, xuống dòng; ô tự tính nền xám + công thức; số / % / ngày.</summary>
    private static void WriteTemplateRowFrame(IXLWorksheet sheet, int row, bool isPlan, WeeklyFormDto form, int wholeUnitCount)
    {
        var lastColumn = WorkReportTemplateLayout.UnitColumnCount(isPlan);
        var cells = sheet.Range(row, 1, row, lastColumn);
        cells.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        cells.Style.Alignment.WrapText = true;
        sheet.Cell(row, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        sheet.Cell(row, 7).Style.NumberFormat.Format = WorkReportTemplateLayout.TextFormat;

        // Ô tự tính: TT, Tổ thực hiện, Số người, Chênh lệch.
        // Kế hoạch: (8) Số người gõ được khi (9) trống (chưa biết ai làm) nên không tô xám
        foreach (var column in isPlan
                     ? new[] { 1, 2 }
                     : new[] { 1, 2, 8, 13 })
        {
            sheet.Cell(row, column).Style.Fill.BackgroundColor = ComputedFill;
        }

        var unit = sheet.Cell(row, 2);
        unit.Value = form.UnitName;
        unit.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

        // (8) Số người: đếm tên cách nhau dấu phẩy ở (9); "Cả tổ…" = số người của tổ/kíp.
        // Kế hoạch: (9) trống thì gõ đè số người vào ô này
        sheet.Cell(row, 8).FormulaA1 =
            $"IF(TRIM(I{row})=\"\",\"\",IF(ISNUMBER(SEARCH(\"{WholeUnitLabel}\",I{row})),{wholeUnitCount}," +
            $"LEN(TRIM(I{row}))-LEN(SUBSTITUTE(TRIM(I{row}),\",\",\"\"))+1))";
        sheet.Cell(row, 11).Style.NumberFormat.Format = NumberFormat;

        if (!isPlan)
        {
            sheet.Cell(row, 12).Style.NumberFormat.Format = NumberFormat;
            // (13) Chênh lệch = kế hoạch − thực tế; thực tế trống (chưa nhập) → trống
            var diff = sheet.Cell(row, 13);
            diff.FormulaA1 = $"IF(L{row}=\"\",\"\",N(K{row})-N(L{row}))";
            diff.Style.NumberFormat.Format = $"{NumberFormat};[Red]-{NumberFormat}";
            sheet.Cell(row, 14).Style.NumberFormat.Format = "0%";
        }
    }

    // ===== Sheet VẬT TƯ (mẫu nhập) =====

    /// <summary>Vùng dữ liệu vật tư của từng form (để Tổng hợp đếm số mã VT).</summary>
    private sealed record MaterialBlock(int FirstRow, int LastRow);

    private static Dictionary<int, MaterialBlock> BuildTemplateMaterialSheet(
        IXLWorksheet sheet, WorkReportTemplateData data, ListRanges lists)
    {
        var isPlan = IsPlan(data.Phase);
        string[] headers = isPlan
            ? ["TT", "Mã công việc", "Mã VT", "Tên VT\n(Tên ngắn)", "ĐVT", "Số lượng", "KTV phụ trách", "Ghi chú",
                "Ngày sử dụng", "Mục đích sử dụng"]
            : ["TT", "Mã công việc", "Mã VT", "Tên VT\n(Tên ngắn)", "ĐVT", "Số lượng kế hoạch", "Số lượng thực tế",
                "KTV phụ trách", "Ghi chú", "Ngày sử dụng", "Mục đích sử dụng"];
        double[] widths = isPlan
            ? [6.9, 25.3, 23.4, 53.4, 10.4, 12, 26.7, 57.7, 16.4, 16]
            : [6.9, 25.3, 23.4, 53.4, 10.4, 12, 12, 26.7, 57.7, 16.4, 16];
        var lastColumn = headers.Length;
        var plannedColumn = 6;
        var actualColumn = isPlan ? 6 : 7;
        var engineerColumn = actualColumn + 1;
        var noteColumn = engineerColumn + 1;
        var dateColumn = noteColumn + 1;
        var purposeColumn = dateColumn + 1;
        var idColumn = lastColumn + WorkReportTemplateLayout.HiddenIdOffset;
        var rowVersionColumn = lastColumn + WorkReportTemplateLayout.HiddenRowVersionOffset;

        WriteTitle(sheet, lastColumn, 40,
            $"{(isPlan ? "THỐNG KÊ VẬT TƯ SỬ DỤNG TUẦN TIẾP THEO" : "BÁO CÁO VẬT TƯ SỬ DỤNG")} – " +
            $"{data.WorkshopName} – {WeekText(data.Week)}");
        for (var index = 0; index < headers.Length; index++)
        {
            sheet.Cell(2, index + 1).Value = headers[index];
            sheet.Cell(3, index + 1).Value = $"({index + 1})";
            sheet.Column(index + 1).Width = widths[index];
        }

        sheet.Cell(2, idColumn).Value = "ID";
        sheet.Cell(2, rowVersionColumn).Value = "ROWVERSION";
        StyleHeader(sheet.Range(2, 1, 2, lastColumn), sheet.Range(3, 1, 3, lastColumn));
        sheet.Row(2).Height = 39.75;

        var blocks = new Dictionary<int, MaterialBlock>();
        var row = WorkReportTemplateLayout.MaterialDataStartRow;
        var materialsByForm = data.Materials.ToLookup(x => x.WeeklyFormId);
        foreach (var export in data.Forms)
        {
            var form = export.Form;
            WriteGroupRow(sheet, row++, lastColumn, form.OrderLabel, form.UnitName, UnitFill);
            var firstRow = row;
            var tt = 1;
            foreach (var material in materialsByForm[form.FormId]
                         .OrderBy(x => x.WorkItemCode, StringComparer.Ordinal).ThenBy(x => x.Id))
            {
                WriteMaterialRowFrame(sheet, row, isPlan, lastColumn, plannedColumn, actualColumn, engineerColumn, dateColumn);
                Set(sheet.Cell(row, 1), tt++);
                sheet.Cell(row, 2).Value = material.WorkItemCode;
                sheet.Cell(row, 3).Value = material.MaterialCode ?? string.Empty;
                sheet.Cell(row, 4).Value = material.MaterialName;
                sheet.Cell(row, 5).Value = material.Uom ?? string.Empty;
                SetNumber(sheet.Cell(row, plannedColumn), material.PlannedQuantity);
                if (!isPlan)
                {
                    // Thực tế ghi đúng giá trị đã nhập (trống = bằng kế hoạch)
                    SetNumber(sheet.Cell(row, actualColumn), material.ActualQuantity);
                }

                sheet.Cell(row, engineerColumn).Value = material.EngineerNames ?? form.EngineerNames ?? string.Empty;
                sheet.Cell(row, noteColumn).Value = material.Note ?? string.Empty;
                if (material.UsageDate is { } date)
                {
                    // Chữ dd/MM/yyyy (ô định dạng chữ): Excel không đảo ngày/tháng khi sửa
                    sheet.Cell(row, dateColumn).Value = date.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
                }

                sheet.Cell(row, purposeColumn).Value = material.MaterialPurposeLabel ?? string.Empty;
                sheet.Cell(row, idColumn).Value = material.Id;
                sheet.Cell(row, rowVersionColumn).Value = material.RowVersion;
                row++;
            }

            for (var blank = 0; blank < BlankMaterialRows; blank++)
            {
                // KTV để trống: khi nhập, KTV ghi ở vật tư phải thuộc KTV của dòng công việc (ghi sẵn KTV tổ dễ sai)
                WriteMaterialRowFrame(sheet, row, isPlan, lastColumn, plannedColumn, actualColumn, engineerColumn, dateColumn);
                row++;
            }

            blocks[form.FormId] = new MaterialBlock(firstRow, row - 1);
        }

        var lastRow = Math.Max(row - 1, WorkReportTemplateLayout.MaterialDataStartRow);
        var body = sheet.Range(WorkReportTemplateLayout.MaterialDataStartRow, 1, lastRow, lastColumn);
        ApplyBorders(body);
        body.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        // Số lượng (KH / thực tế): định dạng theo giá trị lúc hiển thị (0,5 hiện số lẻ; 2 không có dấu phẩy thừa)
        var quantityEnd = lastRow + ValidationExtraRows;
        ApplySmartNumberFormat(sheet.Range(WorkReportTemplateLayout.MaterialDataStartRow, plannedColumn, quantityEnd, plannedColumn));
        if (actualColumn != plannedColumn)
        {
            ApplySmartNumberFormat(sheet.Range(WorkReportTemplateLayout.MaterialDataStartRow, actualColumn, quantityEnd, actualColumn));
        }

        // Ngày sử dụng: ô chữ cả phần dưới bảng (dòng chèn thêm) để Excel không đổi ngày/tháng
        sheet.Range(WorkReportTemplateLayout.MaterialDataStartRow, dateColumn, lastRow + ValidationExtraRows, dateColumn)
            .Style.NumberFormat.Format = WorkReportTemplateLayout.TextFormat;

        if (lists.Purposes is not null)
        {
            var purpose = sheet.Range(WorkReportTemplateLayout.MaterialDataStartRow, purposeColumn,
                    lastRow + ValidationExtraRows, purposeColumn)
                .CreateDataValidation();
            purpose.List(lists.Purposes, true);
            // Gợi ý danh sách nhưng vẫn cho gõ mục đích khác (xưởng ghi theo cách riêng: lưu dạng chữ)
            purpose.ErrorStyle = XLErrorStyle.Information;
            purpose.ErrorTitle = "Mục đích sử dụng";
            purpose.ErrorMessage = "Mục đích không có trong danh sách (BTBD, BTSC…): vẫn lưu dạng chữ.";
        }

        sheet.Column(idColumn).Hide();
        sheet.Column(rowVersionColumn).Hide();
        sheet.SheetView.FreezeRows(3);
        SetupPrint(sheet, headerRows: 3);
        return blocks;
    }

    private static void WriteMaterialRowFrame(
        IXLWorksheet sheet, int row, bool isPlan, int lastColumn, int plannedColumn, int actualColumn,
        int engineerColumn, int dateColumn)
    {
        var cells = sheet.Range(row, 1, row, lastColumn);
        cells.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        cells.Style.Alignment.WrapText = true;
        sheet.Cell(row, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        sheet.Cell(row, 1).Style.Fill.BackgroundColor = ComputedFill;
        sheet.Cell(row, plannedColumn).Style.NumberFormat.Format = NumberFormat;
        sheet.Cell(row, actualColumn).Style.NumberFormat.Format = NumberFormat;
        sheet.Cell(row, dateColumn).Style.NumberFormat.Format = WorkReportTemplateLayout.TextFormat;
        if (!isPlan)
        {
            // Báo cáo: số lượng kế hoạch chỉ xem
            sheet.Cell(row, plannedColumn).Style.Fill.BackgroundColor = ComputedFill;
        }
    }

    // ===== Sheet TỔNG HỢP (công thức sống) =====

    private static ExcelPieChart? BuildTemplateSummarySheet(
        IXLWorksheet sheet,
        WorkReportTemplateData data,
        IReadOnlyList<(WorkReportTemplateForm Form, string SheetName)> units,
        IReadOnlyDictionary<int, MaterialBlock> materialBlocks)
    {
        var isPlan = IsPlan(data.Phase);
        var columns = data.SummaryColumns;
        var totalColumn = 5 + columns.Count;
        var manpowerColumn = totalColumn + 1;
        var noteColumn = totalColumn + 2;

        WriteTitle(sheet, noteColumn, 40,
            $"TỔNG HỢP DỮ LIỆU {(isPlan ? "KẾ HOẠCH TUẦN TIẾP THEO" : "BÁO CÁO")} – " +
            $"{data.WorkshopName} – {WeekText(data.Week)}",
            titleSize: 16);

        var headers = new List<string> { "STT", "Tổ thực hiện", "KTV phụ trách", "Số lượng đầu MVT" };
        headers.AddRange(columns.Select(x => $"{x.Code}\n(Phút)"));
        headers.AddRange(["Tổng giờ công\n(Phút)", "Tổng nhân lực (người)", "Ghi chú"]);
        for (var index = 0; index < headers.Count; index++)
        {
            sheet.Cell(2, index + 1).Value = headers[index];
            sheet.Cell(3, index + 1).Value = $"({index + 1})";
        }

        StyleHeader(sheet.Range(2, 1, 2, noteColumn), sheet.Range(3, 1, 3, noteColumn));
        sheet.Row(2).Height = 45.75;

        var materialSheet = Quote(MaterialSheetName);
        var row = 4;
        var firstDataRow = row;
        var index2 = 1;
        foreach (var (export, sheetName) in units)
        {
            var form = export.Form;
            var unitSheet = Quote(sheetName);
            Set(sheet.Cell(row, 1), index2++);
            var unit = sheet.Cell(row, 2);
            unit.Value = form.UnitName;
            unit.Style.Fill.BackgroundColor = UnitFill;
            unit.Style.Font.Bold = true;
            unit.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            sheet.Cell(row, 3).Value = form.EngineerNames ?? string.Empty;

            // (4) Số mã VT khác nhau trong vùng vật tư của tổ (kể cả dòng chèn thêm trong vùng)
            if (materialBlocks.TryGetValue(form.FormId, out var block) && block.LastRow >= block.FirstRow)
            {
                var range = $"{materialSheet}!$C${block.FirstRow}:$C${block.LastRow}";
                sheet.Cell(row, 4).FormulaA1 = $"SUMPRODUCT(({range}<>\"\")/COUNTIF({range},{range}&\"\"))";
            }

            // Phút theo đầu mục: SUMIFS trên đúng sheet của tổ theo cột (3)
            for (var column = 0; column < columns.Count; column++)
            {
                var code = columns[column].Code.Replace("\"", "\"\"");
                var formula = isPlan
                    ? $"SUMIFS({unitSheet}!$K:$K,{unitSheet}!$C:$C,\"{code}\")"
                    // Báo cáo: thực tế đã nhập (trống = chưa tính)
                    : $"SUMIFS({unitSheet}!$L:$L,{unitSheet}!$C:$C,\"{code}\")";
                if (form.FiveSInMinutes && IsFiveSCategory(columns[column].Code))
                {
                    // Xưởng nhập 5S bằng phút (08/12/2026): + phút 5S mọi dòng (báo cáo: dòng đã nhập (12))
                    var fiveS = XLHelper.GetColumnLetterFromNumber(
                        isPlan ? WorkReportTemplateLayout.PlanFiveSColumn : 16);
                    formula += isPlan
                        ? $"+SUM({unitSheet}!${fiveS}:${fiveS})"
                        : $"+SUMIFS({unitSheet}!${fiveS}:${fiveS},{unitSheet}!$L:$L,\"<>\")";
                }

                sheet.Cell(row, 5 + column).FormulaA1 = formula;
                sheet.Cell(row, 5 + column).Style.NumberFormat.Format = NumberFormat;
            }

            var first = XLHelper.GetColumnLetterFromNumber(5);
            var last = XLHelper.GetColumnLetterFromNumber(Math.Max(4 + columns.Count, 5));
            var totalCell = sheet.Cell(row, totalColumn);
            totalCell.FormulaA1 = columns.Count > 0 ? $"SUM({first}{row}:{last}{row})" : "0";
            totalCell.Style.NumberFormat.Format = NumberFormat;
            var totalLetter = XLHelper.GetColumnLetterFromNumber(totalColumn);
            var capacity = form.CapacityMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var manpower = sheet.Cell(row, manpowerColumn);
            manpower.FormulaA1 = form.CapacityMinutes > 0 ? $"{totalLetter}{row}/{capacity}" : "0";
            manpower.Style.NumberFormat.Format = "#,##0.00";
            sheet.Cell(row, noteColumn).Value = form.Status == FormPhaseStatuses.Locked ? string.Empty : "Chưa chốt";
            sheet.Row(row).Height = 30;
            row++;
        }

        var lastDataRow = row - 1;
        sheet.Cell(row, 2).Value = "Tổng";
        if (lastDataRow >= firstDataRow)
        {
            for (var column = 4; column <= manpowerColumn; column++)
            {
                var letter = XLHelper.GetColumnLetterFromNumber(column);
                var cell = sheet.Cell(row, column);
                cell.FormulaA1 = $"SUM({letter}{firstDataRow}:{letter}{lastDataRow})";
                cell.Style.NumberFormat.Format = column == manpowerColumn ? "#,##0.00" : NumberFormat;
            }
        }

        // Phút theo đầu mục + tổng (công thức): số nguyên không có dấu phẩy thừa, có phần lẻ thì hiện số lẻ
        if (columns.Count > 0)
        {
            ApplySmartNumberFormat(sheet.Range(firstDataRow, 5, row, totalColumn));
        }

        sheet.Range(row, 1, row, noteColumn).Style.Font.Bold = true;
        var body = sheet.Range(firstDataRow, 1, row, noteColumn);
        ApplyBorders(body);
        body.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        body.Style.Alignment.WrapText = true;
        sheet.Range(firstDataRow, 4, row, noteColumn).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        var noteRow = row + 2;
        string[] notes =
        [
            "*** Sheet tự tính theo các sheet tổ/kíp (không cần sửa; khi nhập lên web sheet này được bỏ qua).",
            "- Cột (4): số mã vật tư khác nhau ở sheet VẬT TƯ SỬ DỤNG của tổ/kíp.",
            isPlan
                ? "- Giờ công: cộng cột (11) Theo kế hoạch theo đầu mục ở cột (3)."
                : "- Giờ công: cộng cột (12) Theo thực tế theo đầu mục ở cột (3); ô thực tế trống (chưa nhập) không tính.",
            "- Tổng nhân lực = tổng giờ công ÷ giờ công hiệu dụng/tuần của tổ/kíp.",
            .. units.Any(x => x.Form.Form.FiveSInMinutes)
                ? [isPlan
                    ? "- Đầu mục 5S: + phút cột 5S của mọi dòng (xưởng nhập 5S bằng số phút)."
                    : "- Đầu mục 5S: + phút cột 5S của các dòng đã nhập (12) (xưởng nhập 5S bằng số phút)."]
                : Array.Empty<string>(),
        ];
        foreach (var note in notes)
        {
            sheet.Cell(noteRow, 1).Value = note;
            sheet.Cell(noteRow++, 1).Style.Font.Italic = true;
        }

        sheet.Column(1).Width = 7;
        sheet.Column(2).Width = 25.4;
        sheet.Column(3).Width = 27.6;
        sheet.Column(4).Width = 11;
        for (var column = 5; column < totalColumn; column++)
        {
            sheet.Column(column).Width = 12.6;
        }

        sheet.Column(totalColumn).Width = 16.3;
        sheet.Column(manpowerColumn).Width = 15.9;
        sheet.Column(noteColumn).Width = 24.7;
        sheet.SheetView.FreezeRows(3);
        SetupPrint(sheet, headerRows: 3);

        // Biểu đồ tròn theo dòng Tổng (bộ nhớ đệm = số hiện có trên web; Excel tính lại khi mở)
        if (columns.Count == 0 || lastDataRow < firstDataRow)
        {
            return null;
        }

        var values = columns
            .Select(column => data.Forms.Sum(form => form.Items
                .Where(item => item.WorkCategoryId == column.Id)
                .Sum(item => item switch
                {
                    WorkReportItemDto report => report.EffectiveActualMinutes,
                    WorkPlanItemDto plan => plan.PlannedMinutes ?? 0,
                    _ => 0m,
                })
                // Xưởng nhập 5S bằng phút: + phút 5S mọi dòng vào đầu mục 5S
                + (form.Form.FiveSInMinutes && IsFiveSCategory(column.Code)
                    ? form.Items.Sum(item => item switch
                    {
                        WorkReportItemDto report => report.ActualMinutes is null ? 0 : WorkItemMapper.FiveSMinutes(report.FiveS),
                        WorkPlanItemDto plan => WorkItemMapper.FiveSMinutes(plan.FiveS),
                        _ => 0m,
                    })
                    : 0)))
            .ToList();
        return new ExcelPieChart(
            SummarySheetName,
            isPlan ? "GIỜ CÔNG KẾ HOẠCH THEO ĐẦU MỤC (PHÚT)" : "GIỜ CÔNG THỰC TẾ THEO ĐẦU MỤC (PHÚT)",
            HeaderRow: 2,
            ValueRow: row,
            FirstColumn: 5,
            Labels: headers.Skip(4).Take(columns.Count).ToList(),
            Values: values,
            AnchorColumn: noteColumn + 1,
            AnchorRow: 1,
            WidthColumns: 8,
            HeightRows: 22);
    }

    // ===== Sheet phụ =====

    /// <summary>_DM: cột A mã đầu mục đang dùng (dropdown (3)), cột C mã mục đích vật tư.</summary>
    private static ListRanges BuildListSheet(IXLWorksheet sheet, WorkReportTemplateData data)
    {
        sheet.Cell(1, 1).Value = "DAU_MUC";
        sheet.Cell(1, 2).Value = "TEN_DAU_MUC";
        sheet.Cell(1, 3).Value = "MUC_DICH";
        sheet.Cell(1, 4).Value = "TEN_MUC_DICH";
        var categories = data.Categories.Where(x => x.IsActive).ToList();
        for (var index = 0; index < categories.Count; index++)
        {
            sheet.Cell(index + 2, 1).Value = categories[index].Code;
            sheet.Cell(index + 2, 2).Value = categories[index].Name;
        }

        var purposes = data.Purposes.Where(x => x.IsActive).ToList();
        for (var index = 0; index < purposes.Count; index++)
        {
            sheet.Cell(index + 2, 3).Value = purposes[index].Code;
            sheet.Cell(index + 2, 4).Value = purposes[index].Name ?? string.Empty;
        }

        return new ListRanges(
            categories.Count > 0 ? sheet.Range(2, 1, categories.Count + 1, 1) : null,
            purposes.Count > 0 ? sheet.Range(2, 3, purposes.Count + 1, 3) : null);
    }

    /// <summary>DS NHÂN SỰ (ẩn): nhân viên từng tổ/kíp để chép đúng tên vào cột (9).</summary>
    private static void BuildMemberSheet(IXLWorksheet sheet, WorkReportTemplateData data)
    {
        string[] headers = ["Tổ/kíp", "Mã NV", "Họ và tên", "Chức danh"];
        for (var index = 0; index < headers.Length; index++)
        {
            sheet.Cell(1, index + 1).Value = headers[index];
        }

        StyleHeader(sheet.Range(1, 1, 1, headers.Length), sheet.Range(1, 1, 1, headers.Length));
        var row = 2;
        foreach (var export in data.Forms)
        {
            foreach (var member in export.Members.OrderBy(x => x.FullName, StringComparer.CurrentCulture))
            {
                sheet.Cell(row, 1).Value = export.Form.UnitName;
                sheet.Cell(row, 2).Value = member.EmpCode;
                sheet.Cell(row, 3).Value = member.FullName;
                sheet.Cell(row, 4).Value = member.LevelName;
                row++;
            }
        }

        if (row > 2)
        {
            ApplyBorders(sheet.Range(2, 1, row - 1, headers.Length));
        }

        sheet.Column(1).Width = 30;
        sheet.Column(2).Width = 12;
        sheet.Column(3).Width = 30;
        sheet.Column(4).Width = 20;
        sheet.SheetView.FreezeRows(1);
    }

    /// <summary>_META (ẩn hẳn): loại file, phiên bản mẫu, xưởng, tuần, giai đoạn; bảng form theo tên sheet.</summary>
    private static void BuildMetaSheet(
        IXLWorksheet sheet, WorkReportTemplateData data, IReadOnlyList<(WeeklyFormDto Form, string SheetName)> units)
    {
        (string Key, XLCellValue Value)[] values =
        [
            ("FileType", WorkReportTemplateLayout.FileType),
            ("Version", WorkReportTemplateLayout.Version),
            ("WorkshopId", data.WorkshopId),
            ("WorkshopName", data.WorkshopName),
            ("WeekId", data.Week.Id),
            ("Phase", data.Phase),
            ("GeneratedAt", data.GeneratedAt.ToString("yyyy-MM-ddTHH:mm:ss")),
            ("GeneratedBy", data.GeneratedBy ?? string.Empty),
        ];
        for (var index = 0; index < values.Length; index++)
        {
            sheet.Cell(index + 1, 1).Value = values[index].Key;
            sheet.Cell(index + 1, 2).Value = values[index].Value;
        }

        var row = WorkReportTemplateLayout.MetaFormTableRow;
        sheet.Cell(row, 1).Value = "SheetName";
        sheet.Cell(row, 2).Value = "FormId";
        sheet.Cell(row, 3).Value = "UnitId";
        sheet.Cell(row, 4).Value = "UnitName";
        foreach (var (form, sheetName) in units)
        {
            row++;
            sheet.Cell(row, 1).Value = sheetName;
            sheet.Cell(row, 2).Value = form.FormId;
            sheet.Cell(row, 3).Value = form.UnitId;
            sheet.Cell(row, 4).Value = form.UnitName;
        }
    }

    /// <summary>HD NHẬP LIỆU: cách điền từng cột và những gì bị bỏ qua khi nhập.</summary>
    private static void BuildGuideSheet(IXLWorksheet sheet, WorkReportTemplateData data)
    {
        var isPlan = IsPlan(data.Phase);
        var title = sheet.Cell(1, 1);
        title.Value = ($"HƯỚNG DẪN NHẬP LIỆU – {(isPlan ? "KẾ HOẠCH CÔNG VIỆC TUẦN TIẾP THEO" : "BÁO CÁO CÔNG VIỆC")} – " +
                       $"{data.WorkshopName} – {WeekText(data.Week)}").ToUpperInvariant();
        title.Style.Font.Bold = true;
        title.Style.Font.FontSize = 16;

        var lines = new List<(string Text, bool Bold)>
        {
            ("1. Cách dùng", true),
            ("- Mỗi tổ/kíp 1 sheet. Điền vào ô nền trắng; ô nền xám hệ thống tự tính, sửa cũng bị bỏ qua khi nhập.", false),
            ("- Thêm việc: điền vào dòng trống dưới đầu mục, hoặc chèn thêm dòng (Insert). Đầu mục lấy theo cột (3), không theo vị trí dòng.", false),
            ("- Dòng không có Hạng mục (6) và Ngày (7) được bỏ qua khi nhập.", false),
            ("- Không xóa / sửa các cột bị ẩn và không đổi tên sheet: hệ thống dùng để nhận ra dòng đã có trên web.", false),
            ("- Khi nhập lên web: ô để trống giữ nguyên giá trị đã có trên web (muốn xóa giá trị thì sửa trên web); không có dòng nào trên web bị xóa.", false),
            ("- Dòng bị người khác sửa trên web sau khi tải file: mặc định giữ bản web (chọn ghi đè ở bước xem trước nếu cần). Nên tải file mẫu mới mỗi lần nhập.", false),
            ("2. Cách ghi từng cột", true),
            ("- (3) Công việc thực hiện: chọn trong danh sách (BT-LV1, BT-LV2, BT Phản ứng…).", false),
            ("- (4) Mã công việc: dòng đã có giữ nguyên mã. Dòng mới: để trống = hệ thống tự cấp mã. Việc làm tiếp ngày khác: chép đúng mã của dòng đã có (cùng đầu mục (3), mỗi mã mỗi ngày 1 dòng). Việc mới làm nhiều ngày trong file: các dòng ghi cùng 1 mã tạm (vd M1) → được cấp chung 1 mã; mã tạm cũng dùng để gắn vật tư.", false),
            ("- (7) Ngày thực hiện: chỉ 1 ngày (vd 18/11/2026), trong tuần đang nhập. Việc làm nhiều ngày thì mỗi ngày 1 dòng.", false),
            ("- (9) Tên người thực hiện: cách nhau dấu phẩy, ghi đúng họ tên (xem sheet DS NHÂN SỰ: chuột phải tên sheet → Unhide); \"Cả tổ\" = cả tổ/kíp. Tên không khớp vẫn được nhập (đánh dấu để kiểm tra).", false),
            ("- (10) Tên KTV phụ trách: họ tên kỹ sư được phân công tổ/kíp (hoặc chính người nhập file), nhiều người cách nhau dấu phẩy; để trống = người nhập file.", false),
            // ("- (11) Giờ công theo kế hoạch: số phút, hoặc 8h (= số người × 8 × 60), hoặc công thức Excel (vd =(2*8*60)/5).", false),
            ("- Ô ngày (cột (7), Ngày sử dụng vật tư) là ô chữ: gõ đúng ngày/tháng/năm (vd 1/12/2026 = ngày 1 tháng 12). Ngày lỡ bị Excel đổi ngày/tháng mà nằm ngoài tuần thì hệ thống tự đổi lại và báo ở bước xem trước.", false),
        };
        if (isPlan)
        {
            lines.AddRange(
            [
                ("- (8) Số người: tự đếm theo tên ở (9). Chưa biết ai làm (người có thể nghỉ hôm đó) thì để trống (9) và gõ số người vào (8) (số nguyên 1–999); đã ghi tên thì (8) luôn theo số tên.", false),
                ("- (12) GPLV: chọn Có GPLV / Không cần GPLV / Chưa có GPLV (hoặc để trống). (13) 5S: ghi tự do. Hai cột này được chép sang báo cáo làm giá trị mặc định.", false),
                ("- (14) Ghi chú: ghi tự do.", false),
            ]);
        }

        if (!isPlan)
        {
            lines.AddRange(
            [
                ("- Dòng lấy từ kế hoạch: sửa được (3)–(10) như việc phát sinh (kế hoạch giữ nguyên); mã (4) và giờ KH (11) (ô nền xám) theo kế hoạch, sửa cũng bị bỏ qua. Xóa dòng: xóa trên web.", false),
                ("- (9) của dòng lấy từ kế hoạch: tên chữ đỏ = người vắng ngày làm (tab Nhân sự tổ), phải đổi người khác.", false),
                ("- Dòng thêm mới ở báo cáo là việc phát sinh: điền đủ các cột, bắt buộc (11) giờ công kế hoạch.", false),
                ("- (12) Giờ công theo thực tế: như (11); để trống = chưa nhập (chưa tính giờ công).", false),
                ("- (14) Kết quả: % (vd 100%). (15) GPLV: chọn Có GPLV / Không cần GPLV / Chưa có GPLV. (16) 5S, (17) Diễn giải: ghi tự do.", false),
                ("- Việc trong kế hoạch không thực hiện: để trống (12) và ghi lý do ở (17) Diễn giải.", false),
            ]);
        }

        lines.AddRange(
        [
            ("3. Vật tư (sheet VẬT TƯ SỬ DỤNG)", true),
            ("- Cột Mã công việc phải trùng mã ở cột (4) của sheet tổ/kíp (kể cả mã tạm của dòng mới); không trùng sẽ báo lỗi khi nhập. Mã có nhiều dòng (nhiều ngày): ghi Ngày sử dụng trùng ngày của dòng cần gắn.", false),
            (isPlan
                ? "- Số lượng: số lượng kế hoạch. Mục đích: chọn trong danh sách (BTBD, BTSC…)."
                : "- Số lượng kế hoạch (xám) chỉ xem; Số lượng thực tế: để trống = bằng kế hoạch, ghi 0 nếu không dùng. Mục đích: chọn trong danh sách.", false),
            ("4. Sheet TỔNG HỢP DỮ LIỆU", true),
            ("- Tự tính theo các sheet tổ/kíp và vật tư; không cần sửa; bỏ qua khi nhập.", false),
            ("5. Nhập lên web", true),
            ("- Báo cáo công việc tuần → chọn đúng xưởng, tuần, giai đoạn → Nhập Excel → chọn file → xem trước (sửa trực tiếp nếu cần) → Lưu.", false),
            ("- Chỉ nhập lại vào đúng xưởng / tuần / giai đoạn của file mẫu.", false),
        ]);

        var row = 3;
        foreach (var (text, bold) in lines)
        {
            // Cách 1 dòng trước mỗi mục (trừ mục đầu)
            if (bold && row > 3)
            {
                row++;
            }

            var cell = sheet.Cell(row++, 1);
            cell.Value = text;
            cell.Style.Font.Bold = bold;
            cell.Style.Alignment.WrapText = true;
        }

        sheet.Column(1).Width = 160;
    }

    /// <summary>'Tên sheet' cho công thức (nháy đơn trong tên nhân đôi).</summary>
    private static string Quote(string sheetName) => $"'{sheetName.Replace("'", "''")}'";
}