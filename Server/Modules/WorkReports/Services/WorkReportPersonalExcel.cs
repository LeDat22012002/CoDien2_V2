using System.Globalization;
using System.Security;
using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;

namespace Server.Modules.WorkReports.Services;

/// <summary>Dữ liệu 1 file xuất form báo cáo theo cá nhân (nhóm KHTH): báo cáo tuần N + kế hoạch tuần N+1 + tổng hợp.</summary>
/// <param name="WorkshopName">Tên nhóm (vd "Đội Kế hoạch tổng hợp").</param>
/// <param name="ReportWeek">Tuần báo cáo (A).</param>
/// <param name="ReportForms">Đơn vị (mỗi KS 1 đơn vị) + dòng báo cáo tuần N.</param>
/// <param name="PlanWeek">Tuần kế hoạch tiếp theo (B); null = chưa có tuần.</param>
/// <param name="PlanForms">Đơn vị + dòng kế hoạch tuần N+1.</param>
/// <param name="Summary">Tổng hợp báo cáo tuần N theo người (KH, thực tế, định mức).</param>
public sealed record PersonalExportData(
    string WorkshopName,
    WorkWeekDto ReportWeek,
    IReadOnlyList<WorkReportExportForm> ReportForms,
    WorkWeekDto? PlanWeek,
    IReadOnlyList<WorkReportExportForm> PlanForms,
    WorkReportSummaryDto Summary);

/// <summary>
/// Xuất Excel form báo cáo theo cá nhân (nhóm KHTH, 13/12/2026) theo đúng file mẫu "Báo cáo tuần KHTH":
/// <list type="bullet">
/// <item>Sheet "Tổng hợp": Người thực hiện · Kế hoạch (phút) · Thực tế (phút) · Định mức · Ghi chú (ngày vắng), dòng
/// Tổng cộng; biểu đồ thanh ngang "Báo cáo giờ công / tuần" (KH xanh dương, thực tế cam) tham chiếu ô.</item>
/// <item>Sheet "Dữ liệu tuần NN": 11 cột (1)–(11); A. BÁO CÁO CÔNG VIỆC TUẦN (I. Công việc cố định = dòng từ kế hoạch,
/// II. Công việc khác = phát sinh); B. KẾ HOẠCH CÔNG VIỆC TUẦN TIẾP THEO. (8) = (6) − (7) bằng công thức.</item>
/// </list>
/// Dòng sắp như màn hình: theo đơn vị (mỗi KS 1 đơn vị) → thứ tự KS → Hằng ngày trước → ngày thực hiện → thứ tự nhập.
/// Người không được phân công (đội trưởng / phó nhập) hiện tiền tố đơn vị (vd "KHTH").
/// </summary>
public static class WorkReportPersonalExcel
{
    private const string FontName = "Times New Roman";
    private const double BodyFontSize = 12;
    private const string SummarySheetName = "Tổng hợp";
    private const string DailyText = "Hằng ngày";
    private const string DateFormat = "d/m/yyyy";
    private const string NumberFormat = "#,##0";
    private const int LastColumn = 11;

    private static readonly XLColor HeaderFill = XLColor.FromHtml("#DDEBF7");
    private static readonly XLColor PartFill = XLColor.FromHtml("#FCE4D6");
    private static readonly XLColor SectionFill = XLColor.FromHtml("#E2EFDA");

    private static readonly (string Title, double Width)[] Columns =
    [
        ("TT", 7),
        ("Người thực hiện", 24),
        ("Nội dung công việc", 56),
        ("Ngày thực hiện", 16),
        ("Ngày kết thúc", 16),
        ("CV theo kế hoạch\n(phút)", 15),
        ("CV theo thực tế\n(phút)", 15),
        ("Chênh lệch", 12),
        ("Kết quả thực hiện thực tế (%)", 13),
        ("Diễn giải (Phương án, biện pháp xử lý, lý do chưa hoàn thành)", 32),
        ("Ghi chú", 28),
    ];

    private static readonly string[] ColumnNumbers =
        ["(1)", "(2)", "(3)", "(4)", "(5)", "(6)", "(7)", "(8)=(6)-(7)", "(9)", "(10)", "(11)"];

    public static byte[] Build(PersonalExportData data)
    {
        using var workbook = new XLWorkbook();
        workbook.Style.Font.FontName = FontName;
        workbook.Style.Font.FontSize = BodyFontSize;

        var chart = BuildSummarySheet(workbook.Worksheets.Add(SummarySheetName), data);
        BuildDataSheet(workbook.Worksheets.Add($"Dữ liệu tuần {data.ReportWeek.IsoWeek:D2}"), data);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        if (chart is not null)
        {
            AddBarChart(stream, chart);
        }

        return stream.ToArray();
    }

    /// <summary>"Báo cáo công việc - Đội Kế hoạch tổng hợp - Tuần 50 tháng 12 năm 2026.xlsx".</summary>
    public static string BuildFileName(PersonalExportData data) =>
        WorkReportExcelBuilder.BuildFileName(WorkReportPhases.Report, data.WorkshopName, data.ReportWeek);

    // ===== Sheet Dữ liệu tuần =====

    private static void BuildDataSheet(IXLWorksheet sheet, PersonalExportData data)
    {
        for (var index = 0; index < Columns.Length; index++)
        {
            sheet.Column(index + 1).Width = Columns[index].Width;
        }

        var week = data.ReportWeek;
        var title = sheet.Range(1, 1, 1, LastColumn).Merge();
        title.Value = $"BÁO CÁO CÔNG VIỆC TUẦN – {data.WorkshopName.ToUpperInvariant()} · TUẦN {week.IsoWeek:D2} THÁNG {week.LabelMonth:D2}/{week.LabelYear}";
        title.Style.Font.Bold = true;
        title.Style.Font.FontSize = 16;
        title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        title.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        sheet.Row(1).Height = 30;

        for (var index = 0; index < Columns.Length; index++)
        {
            var header = sheet.Cell(2, index + 1);
            header.Value = Columns[index].Title;
            var number = sheet.Cell(3, index + 1);
            number.Value = ColumnNumbers[index];
            number.Style.Font.Italic = true;
        }

        var headerRange = sheet.Range(2, 1, 3, LastColumn);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.BackgroundColor = HeaderFill;
        headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        headerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        headerRange.Style.Alignment.WrapText = true;
        sheet.Row(2).Height = 64;

        var row = 4;
        WritePartRow(sheet, row++, "A", $"BÁO CÁO CÔNG VIỆC TUẦN {week.IsoWeek:D2}");
        var reportItems = Ordered(data.ReportForms).ToList();
        WriteSectionRow(sheet, row++, "I", "CÔNG VIỆC CỐ ĐỊNH");
        row = WriteItems(sheet, row,
            reportItems.Where(x => x.Item is WorkReportItemDto { IsUnplanned: false }).ToList(), isReport: true);
        WriteSectionRow(sheet, row++, "II", "CÔNG VIỆC KHÁC");
        row = WriteItems(sheet, row,
            reportItems.Where(x => x.Item is WorkReportItemDto { IsUnplanned: true }).ToList(), isReport: true);

        var planTitle = data.PlanWeek is { } planWeek
            ? $"KẾ HOẠCH CÔNG VIỆC TUẦN TIẾP THEO (TUẦN {planWeek.IsoWeek:D2})"
            : "KẾ HOẠCH CÔNG VIỆC TUẦN TIẾP THEO";
        WritePartRow(sheet, row++, "B", planTitle);
        row = WriteItems(sheet, row, Ordered(data.PlanForms).ToList(), isReport: false);

        var table = sheet.Range(2, 1, Math.Max(row - 1, 3), LastColumn);
        table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        sheet.SheetView.FreezeRows(3);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
    }

    private static void WritePartRow(IXLWorksheet sheet, int row, string letter, string text)
    {
        sheet.Cell(row, 1).Value = letter;
        sheet.Cell(row, 2).Value = text;
        sheet.Range(row, 2, row, LastColumn).Merge();
        var range = sheet.Range(row, 1, row, LastColumn);
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = PartFill;
        sheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
    }

    private static void WriteSectionRow(IXLWorksheet sheet, int row, string letter, string text)
    {
        sheet.Cell(row, 1).Value = letter;
        sheet.Cell(row, 2).Value = text;
        sheet.Range(row, 2, row, LastColumn).Merge();
        var range = sheet.Range(row, 1, row, LastColumn);
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = SectionFill;
        sheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
    }

    /// <summary>Ghi các dòng việc từ hàng <paramref name="row"/>; trả về hàng kế tiếp.</summary>
    private static int WriteItems(IXLWorksheet sheet, int row, IReadOnlyList<ExportRow> items, bool isReport)
    {
        var tt = 0;
        foreach (var (form, item) in items)
        {
            tt++;
            Center(sheet.Cell(row, 1)).Value = tt;
            sheet.Cell(row, 2).Value = AssigneeName(form, item);
            var description = sheet.Cell(row, 3);
            description.Value = item.Description;
            description.Style.Alignment.WrapText = true;

            if (item.DayMode == WorkDayModes.Daily)
            {
                Center(sheet.Cell(row, 4)).Value = DailyText;
                Center(sheet.Cell(row, 5)).Value = DailyText;
            }
            else
            {
                var (start, end) = Range(item);
                SetDate(sheet.Cell(row, 4), start);
                SetDate(sheet.Cell(row, 5), end);
            }

            var planned = item switch
            {
                WorkReportItemDto report => report.PlannedMinutes,
                WorkPlanItemDto plan => plan.PlannedMinutes,
                _ => null,
            };
            SetNumber(sheet.Cell(row, 6), planned);

            if (isReport && item is WorkReportItemDto reportItem)
            {
                SetNumber(sheet.Cell(row, 7), reportItem.ActualMinutes);
                if (planned is not null && reportItem.ActualMinutes is not null)
                {
                    var diff = sheet.Cell(row, 8);
                    diff.FormulaA1 = $"F{row}-G{row}";
                    diff.Style.NumberFormat.Format = NumberFormat;
                    Center(diff);
                }

                if (reportItem.ResultPercent is { } percent)
                {
                    var result = Center(sheet.Cell(row, 9));
                    result.Value = (double)(percent / 100);
                    result.Style.NumberFormat.Format = "0%";
                }

                var explanation = sheet.Cell(row, 10);
                explanation.Value = reportItem.Explanation ?? string.Empty;
                explanation.Style.Alignment.WrapText = true;
            }

            var note = sheet.Cell(row, 11);
            note.Value = item.Note ?? string.Empty;
            note.Style.Alignment.WrapText = true;
            sheet.Range(row, 1, row, LastColumn).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            row++;
        }

        return row;
    }

    private static IXLCell Center(IXLCell cell)
    {
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        return cell;
    }

    private static void SetDate(IXLCell cell, DateOnly date)
    {
        cell.Value = date.ToDateTime(TimeOnly.MinValue);
        cell.Style.NumberFormat.Format = DateFormat;
        Center(cell);
    }

    private static void SetNumber(IXLCell cell, decimal? value)
    {
        if (value is null)
        {
            return;
        }

        cell.Value = (double)value.Value;
        cell.Style.NumberFormat.Format = NumberFormat;
        Center(cell);
    }

    /// <summary>Ngày đầu / cuối của dòng có ngày: WorkDates (lưu [bắt đầu, kết thúc]) hoặc StartDate / EndDate.</summary>
    private static (DateOnly Start, DateOnly End) Range(WorkItemDtoBase item) =>
        item.WorkDates is { Count: > 0 } dates ? (dates.Min(), dates.Max()) : (item.StartDate, item.EndDate);

    /// <summary>KS được phân công đơn vị → họ tên; người khác (đội trưởng / phó nhập) → tiền tố đơn vị (vd "KHTH").</summary>
    private static string AssigneeName(WeeklyFormDto form, WorkItemDtoBase item)
    {
        var engineer = item.Engineers.FirstOrDefault();
        return engineer is not null && form.Engineers.Any(x => x.EmployeeId == engineer.EmployeeId)
            ? engineer.FullName
            : form.CodePrefix;
    }

    private sealed record ExportRow(WeeklyFormDto Form, WorkItemDtoBase Item);

    /// <summary>Thứ tự như màn hình: đơn vị → thứ tự KS (dòng nhóm cuối) → Hằng ngày trước → ngày thực hiện → thứ tự nhập.</summary>
    private static IEnumerable<ExportRow> Ordered(IReadOnlyList<WorkReportExportForm> forms) =>
        forms.SelectMany((export, formIndex) => export.Items
            .Select(item => new ExportRow(export.Form, item))
            .OrderBy(x => EngineerOrder(export.Form, x.Item))
            .ThenBy(x => x.Item.DayMode == WorkDayModes.Daily ? 0 : 1)
            .ThenBy(x => Range(x.Item).Start)
            .ThenBy(x => x.Item.SortOrder)
            .ThenBy(x => x.Item.Id)
            .Select(x => (formIndex, x)))
            .OrderBy(x => x.formIndex)
            .Select(x => x.x);

    private static int EngineerOrder(WeeklyFormDto form, WorkItemDtoBase item)
    {
        var engineerId = item.Engineers.FirstOrDefault()?.EmployeeId;
        for (var index = 0; index < form.Engineers.Count; index++)
        {
            if (form.Engineers[index].EmployeeId == engineerId)
            {
                return index;
            }
        }

        return int.MaxValue;
    }

    // ===== Sheet Tổng hợp =====

    private static PersonalBarChart? BuildSummarySheet(IXLWorksheet sheet, PersonalExportData data)
    {
        string[] headers = ["Người thực hiện", "Kế hoạch (phút)", "Thực tế (phút)", "Định mức (phút)", "Ghi chú"];
        double[] widths = [26, 16, 16, 16, 18];
        for (var index = 0; index < headers.Length; index++)
        {
            sheet.Cell(1, index + 1).Value = headers[index];
            sheet.Column(index + 1).Width = widths[index];
        }

        var header = sheet.Range(1, 1, 1, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = HeaderFill;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        header.Style.Alignment.WrapText = true;

        // Người (theo tên) trước, dòng nhóm (tiền tố, đội trưởng / phó nhập) cuối
        var persons = data.Summary.Persons
            .OrderBy(x => x.EmployeeId is null ? 1 : 0)
            .ThenBy(x => x.Name, StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), true))
            .ToList();
        var row = 2;
        foreach (var person in persons)
        {
            sheet.Cell(row, 1).Value = person.Name;
            SetNumber(sheet.Cell(row, 2), person.PlannedMinutes);
            SetNumber(sheet.Cell(row, 3), person.ActualMinutes ?? 0);
            SetNumber(sheet.Cell(row, 4), person.NormMinutes);
            if (person.EmployeeId is not null && person.AbsentDays > 0)
            {
                sheet.Cell(row, 5).Value = $"Vắng {person.AbsentDays} ngày";
            }

            row++;
        }

        var lastDataRow = row - 1;
        sheet.Cell(row, 1).Value = "Tổng cộng";
        if (persons.Count > 0)
        {
            for (var column = 2; column <= 4; column++)
            {
                var letter = XLHelper.GetColumnLetterFromNumber(column);
                var cell = Center(sheet.Cell(row, column));
                cell.FormulaA1 = $"SUM({letter}2:{letter}{lastDataRow})";
                cell.Style.NumberFormat.Format = NumberFormat;
            }
        }

        var total = sheet.Range(row, 1, row, headers.Length);
        total.Style.Font.Bold = true;
        total.Style.Fill.BackgroundColor = SectionFill;
        var table = sheet.Range(1, 1, row, headers.Length);
        table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        sheet.Cell(row + 2, 1).Value = "Định mức = 480 phút × (6 ngày T2–T7 − ngày vắng).";
        sheet.Cell(row + 2, 1).Style.Font.Italic = true;

        if (persons.Count == 0 || persons.All(x => x.PlannedMinutes == 0 && (x.ActualMinutes ?? 0) == 0))
        {
            return null;
        }

        return new PersonalBarChart(
            SummarySheetName,
            "Báo cáo giờ công / tuần",
            FirstRow: 2,
            LastRow: lastDataRow,
            Labels: persons.Select(x => x.Name).ToList(),
            Planned: persons.Select(x => x.PlannedMinutes).ToList(),
            Actual: persons.Select(x => x.ActualMinutes ?? 0).ToList(),
            AnchorColumn: headers.Length + 1,
            AnchorRow: 0,
            WidthColumns: 9,
            HeightRows: Math.Max(18, persons.Count * 2 + 6));
    }

    // ===== Biểu đồ thanh ngang (OpenXml, ClosedXML không vẽ biểu đồ) =====

    private sealed record PersonalBarChart(
        string SheetName,
        string Title,
        int FirstRow,
        int LastRow,
        IReadOnlyList<string> Labels,
        IReadOnlyList<decimal> Planned,
        IReadOnlyList<decimal> Actual,
        int AnchorColumn,
        int AnchorRow,
        int WidthColumns,
        int HeightRows);

    private static void AddBarChart(Stream stream, PersonalBarChart chart)
    {
        stream.Position = 0;
        using var document = SpreadsheetDocument.Open(stream, true);
        var workbookPart = document.WorkbookPart!;
        var sheet = workbookPart.Workbook.Sheets!.Elements<Sheet>().First(x => x.Name == chart.SheetName);
        var worksheetPart = (WorksheetPart)workbookPart.GetPartById(sheet.Id!);

        var drawingsPart = worksheetPart.DrawingsPart ?? worksheetPart.AddNewPart<DrawingsPart>();
        var chartPart = drawingsPart.AddNewPart<ChartPart>();
        Write(chartPart, ChartXml(chart));
        Write(drawingsPart, DrawingXml(chart, drawingsPart.GetIdOfPart(chartPart)));

        var worksheet = worksheetPart.Worksheet;
        if (!worksheet.Elements<Drawing>().Any())
        {
            var drawing = new Drawing { Id = worksheetPart.GetIdOfPart(drawingsPart) };
            var before = worksheet.ChildElements.FirstOrDefault(x =>
                x is LegacyDrawing or LegacyDrawingHeaderFooter or Picture or OleObjects or Controls
                    or WebPublishItems or TableParts or WorksheetExtensionList);
            if (before is null)
            {
                worksheet.Append(drawing);
            }
            else
            {
                worksheet.InsertBefore(drawing, before);
            }

            worksheet.Save();
        }
    }

    private static void Write(OpenXmlPart part, string xml)
    {
        using var output = part.GetStream(FileMode.Create, FileAccess.Write);
        var bytes = new UTF8Encoding(false).GetBytes(xml);
        output.Write(bytes, 0, bytes.Length);
    }

    private static string Escape(string text) => SecurityElement.Escape(text) ?? string.Empty;

    private static string SheetRef(string sheetName, string column, int firstRow, int lastRow) =>
        $"'{sheetName.Replace("'", "''")}'!${column}${firstRow}:${column}${lastRow}";

    private static string DrawingXml(PersonalBarChart chart, string chartRelationshipId) =>
        $"""
         <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
         <xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><xdr:twoCellAnchor editAs="oneCell"><xdr:from><xdr:col>{chart.AnchorColumn}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{chart.AnchorRow}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>{chart.AnchorColumn + chart.WidthColumns}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{chart.AnchorRow + chart.HeightRows}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to><xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="{Escape(chart.Title)}"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" r:id="{chartRelationshipId}"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor></xdr:wsDr>
         """;

    /// <summary>1 dãy (KH hoặc thực tế): tên ở hàng tiêu đề, tên người ở cột A, số ở cột của dãy; nhãn số ở đầu thanh.</summary>
    private static string SeriesXml(PersonalBarChart chart, int index, string column, string color, IReadOnlyList<decimal> values)
    {
        var count = chart.Labels.Count;
        var labelCache = new StringBuilder();
        var valueCache = new StringBuilder();
        for (var i = 0; i < count; i++)
        {
            labelCache.Append($"<c:pt idx=\"{i}\"><c:v>{Escape(chart.Labels[i])}</c:v></c:pt>");
            valueCache.Append($"<c:pt idx=\"{i}\"><c:v>{values[i].ToString(CultureInfo.InvariantCulture)}</c:v></c:pt>");
        }

        var name = index == 0 ? "Kế hoạch (phút)" : "Thực tế (phút)";
        var nameRef = $"'{chart.SheetName.Replace("'", "''")}'!${column}$1";
        return $"<c:ser><c:idx val=\"{index}\"/><c:order val=\"{index}\"/><c:tx><c:strRef><c:f>{Escape(nameRef)}</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>{Escape(name)}</c:v></c:pt></c:strCache></c:strRef></c:tx><c:spPr><a:solidFill><a:srgbClr val=\"{color}\"/></a:solidFill></c:spPr><c:invertIfNegative val=\"0\"/>"
            + "<c:dLbls><c:spPr><a:noFill/><a:ln><a:noFill/></a:ln></c:spPr><c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"900\"><a:solidFill><a:srgbClr val=\"404040\"/></a:solidFill><a:latin typeface=\"Times New Roman\"/></a:defRPr></a:pPr><a:endParaRPr lang=\"vi-VN\"/></a:p></c:txPr><c:dLblPos val=\"outEnd\"/><c:showLegendKey val=\"0\"/><c:showVal val=\"1\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/></c:dLbls>"
            + $"<c:cat><c:strRef><c:f>{Escape(SheetRef(chart.SheetName, "A", chart.FirstRow, chart.LastRow))}</c:f><c:strCache><c:ptCount val=\"{count}\"/>{labelCache}</c:strCache></c:strRef></c:cat>"
            + $"<c:val><c:numRef><c:f>{Escape(SheetRef(chart.SheetName, column, chart.FirstRow, chart.LastRow))}</c:f><c:numCache><c:formatCode>#,##0</c:formatCode><c:ptCount val=\"{count}\"/>{valueCache}</c:numCache></c:numRef></c:val></c:ser>";
    }

    /// <summary>
    /// Biểu đồ thanh ngang 2 dãy cạnh nhau (KH xanh dương 0070C0, thực tế cam ED7D31) như file mẫu; người đầu danh sách
    /// ở trên (trục danh mục đảo, trục số nằm dưới); chú thích ở dưới.
    /// </summary>
    private static string ChartXml(PersonalBarChart chart)
    {
        const string axisText =
            "<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"1000\"><a:solidFill><a:srgbClr val=\"404040\"/></a:solidFill><a:latin typeface=\"Times New Roman\"/></a:defRPr></a:pPr><a:endParaRPr lang=\"vi-VN\"/></a:p></c:txPr>";
        var series = SeriesXml(chart, 0, "B", "0070C0", chart.Planned)
            + SeriesXml(chart, 1, "C", "ED7D31", chart.Actual);
        return $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><c:date1904 val="0"/><c:lang val="vi-VN"/><c:roundedCorners val="0"/><c:chart><c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz="1400" b="1"/></a:pPr><a:r><a:rPr lang="vi-VN" sz="1400" b="1"><a:solidFill><a:srgbClr val="404040"/></a:solidFill><a:latin typeface="Times New Roman"/><a:cs typeface="Times New Roman"/></a:rPr><a:t>{Escape(chart.Title)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title><c:autoTitleDeleted val="0"/><c:plotArea><c:layout/><c:barChart><c:barDir val="bar"/><c:grouping val="clustered"/><c:varyColors val="0"/>{series}<c:gapWidth val="80"/><c:axId val="500000001"/><c:axId val="500000002"/></c:barChart><c:catAx><c:axId val="500000001"/><c:scaling><c:orientation val="maxMin"/></c:scaling><c:delete val="0"/><c:axPos val="l"/><c:numFmt formatCode="General" sourceLinked="0"/><c:majorTickMark val="none"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/><c:spPr><a:ln w="9525"><a:solidFill><a:srgbClr val="BFBFBF"/></a:solidFill></a:ln></c:spPr>{axisText}<c:crossAx val="500000002"/><c:crosses val="autoZero"/><c:auto val="1"/><c:lblAlgn val="ctr"/><c:lblOffset val="100"/><c:noMultiLvlLbl val="0"/></c:catAx><c:valAx><c:axId val="500000002"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="b"/><c:majorGridlines><c:spPr><a:ln w="9525"><a:solidFill><a:srgbClr val="E7E6E6"/></a:solidFill><a:prstDash val="dash"/></a:ln></c:spPr></c:majorGridlines><c:numFmt formatCode="#,##0" sourceLinked="0"/><c:majorTickMark val="none"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/><c:spPr><a:ln><a:noFill/></a:ln></c:spPr>{axisText}<c:crossAx val="500000001"/><c:crosses val="max"/><c:crossBetween val="between"/></c:valAx><c:spPr><a:noFill/><a:ln><a:noFill/></a:ln></c:spPr></c:plotArea><c:legend><c:legendPos val="b"/><c:overlay val="0"/>{axisText}</c:legend><c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart><c:spPr><a:solidFill><a:srgbClr val="FFFFFF"/></a:solidFill><a:ln w="9525"><a:solidFill><a:srgbClr val="D9D9D9"/></a:solidFill></a:ln></c:spPr><c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr><a:latin typeface="Times New Roman"/></a:defRPr></a:pPr><a:endParaRPr lang="vi-VN"/></a:p></c:txPr></c:chartSpace>
                """;
    }
}