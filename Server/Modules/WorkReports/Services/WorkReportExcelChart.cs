using System.Globalization;
using System.Security;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Server.Modules.WorkReports.Services;

/// <summary>Biểu đồ tròn cần chèn: sheet, ô tên đầu mục (hàng tiêu đề), ô số (dòng Tổng), vị trí.</summary>
/// <param name="SheetName">Tên sheet chứa dữ liệu (cũng là sheet đặt biểu đồ).</param>
/// <param name="Title">Tiêu đề biểu đồ.</param>
/// <param name="HeaderRow">Hàng chứa tên đầu mục (1-based).</param>
/// <param name="ValueRow">Hàng chứa số phút (dòng Tổng, 1-based).</param>
/// <param name="FirstColumn">Cột đầu mục đầu tiên (1-based).</param>
/// <param name="Labels">Tên đầu mục (bộ nhớ đệm, để biểu đồ hiện ngay khi mở).</param>
/// <param name="Values">Số phút từng đầu mục (bộ nhớ đệm).</param>
/// <param name="AnchorColumn">Góc trên trái của biểu đồ: cột (0-based).</param>
/// <param name="AnchorRow">Góc trên trái: hàng (0-based).</param>
/// <param name="WidthColumns">Rộng theo số cột.</param>
/// <param name="HeightRows">Cao theo số hàng.</param>
public sealed record ExcelPieChart(
    string SheetName,
    string Title,
    int HeaderRow,
    int ValueRow,
    int FirstColumn,
    IReadOnlyList<string> Labels,
    IReadOnlyList<decimal> Values,
    int AnchorColumn,
    int AnchorRow,
    int WidthColumns,
    int HeightRows);

/// <summary>
/// Chèn biểu đồ tròn vào file .xlsx đã lưu bằng ClosedXML (ClosedXML không vẽ được biểu đồ) bằng DocumentFormat.OpenXml
/// (thư viện ClosedXML dùng sẵn). Biểu đồ tham chiếu ô của sheet nên sửa số trong Excel thì biểu đồ đổi theo; kèm bộ nhớ
/// đệm số liệu để hiện ngay khi mở (kể cả trình xem không tính lại công thức). Nhãn: tên đầu mục, số phút, %.
/// </summary>
public static class WorkReportExcelChart
{
    /// <summary>Chèn biểu đồ vào gói xlsx trong stream (stream mở được đọc / ghi, vị trí bất kỳ).</summary>
    public static void AddPieChart(Stream stream, ExcelPieChart chart)
    {
        if (chart.Labels.Count == 0)
        {
            return;
        }

        stream.Position = 0;
        using var document = SpreadsheetDocument.Open(stream, true);
        var workbookPart = document.WorkbookPart!;
        var sheet = workbookPart.Workbook.Sheets!.Elements<Sheet>().First(x => x.Name == chart.SheetName);
        var worksheetPart = (WorksheetPart)workbookPart.GetPartById(sheet.Id!);

        var drawingsPart = worksheetPart.DrawingsPart ?? worksheetPart.AddNewPart<DrawingsPart>();
        var chartPart = drawingsPart.AddNewPart<ChartPart>();
        Write(chartPart, ChartXml(chart));
        Write(drawingsPart, DrawingXml(chart, drawingsPart.GetIdOfPart(chartPart)));

        // <drawing r:id> phải đứng trước legacyDrawing / tableParts / extLst theo thứ tự lược đồ của worksheet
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

    private static string ColumnLetter(int column)
    {
        var letters = string.Empty;
        while (column > 0)
        {
            var remainder = (column - 1) % 26;
            letters = (char)('A' + remainder) + letters;
            column = (column - 1) / 26;
        }

        return letters;
    }

    /// <summary>'Tên sheet'!$E$2:$M$2 (nháy đơn trong tên sheet nhân đôi).</summary>
    private static string RangeRef(string sheetName, int row, int firstColumn, int lastColumn) =>
        $"'{sheetName.Replace("'", "''")}'!${ColumnLetter(firstColumn)}${row}:${ColumnLetter(lastColumn)}${row}";

    /// <summary>Vị trí đặt biểu đồ (twoCellAnchor theo ô) trỏ tới chart rId.</summary>
    private static string DrawingXml(ExcelPieChart chart, string chartRelationshipId) =>
        $"""
         <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
         <xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><xdr:twoCellAnchor editAs="oneCell"><xdr:from><xdr:col>{chart.AnchorColumn}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{chart.AnchorRow}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>{chart.AnchorColumn + chart.WidthColumns}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{chart.AnchorRow + chart.HeightRows}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to><xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="{Escape(chart.Title)}"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" r:id="{chartRelationshipId}"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor></xdr:wsDr>
         """;

    /// <summary>
    /// Biểu đồ tròn 1 dãy: tên đầu mục ở hàng tiêu đề, số ở dòng Tổng; màu tự theo bảng màu Office (varyColors);
    /// nhãn "tên, số phút, %" đặt ngoài lát có đường dẫn; chú thích ở dưới.
    /// </summary>
    private static string ChartXml(ExcelPieChart chart)
    {
        var lastColumn = chart.FirstColumn + chart.Labels.Count - 1;
        var categoryRef = RangeRef(chart.SheetName, chart.HeaderRow, chart.FirstColumn, lastColumn);
        var valueRef = RangeRef(chart.SheetName, chart.ValueRow, chart.FirstColumn, lastColumn);
        var count = chart.Labels.Count;

        var labelCache = new StringBuilder();
        var valueCache = new StringBuilder();
        for (var index = 0; index < count; index++)
        {
            labelCache.Append($"<c:pt idx=\"{index}\"><c:v>{Escape(chart.Labels[index])}</c:v></c:pt>");
            valueCache.Append(
                $"<c:pt idx=\"{index}\"><c:v>{chart.Values[index].ToString(CultureInfo.InvariantCulture)}</c:v></c:pt>");
        }

        const string textStyle =
            "<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"{0}\" b=\"{1}\"><a:solidFill><a:srgbClr val=\"404040\"/></a:solidFill><a:latin typeface=\"Times New Roman\"/><a:cs typeface=\"Times New Roman\"/></a:defRPr></a:pPr><a:endParaRPr lang=\"vi-VN\"/></a:p></c:txPr>";
        var titleStyle = string.Format(CultureInfo.InvariantCulture, textStyle, 1400, 1);
        var labelStyle = string.Format(CultureInfo.InvariantCulture, textStyle, 900, 0);
        var legendStyle = string.Format(CultureInfo.InvariantCulture, textStyle, 900, 0);

        return $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><c:date1904 val="0"/><c:lang val="vi-VN"/><c:roundedCorners val="0"/><c:chart><c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz="1400" b="1"/></a:pPr><a:r><a:rPr lang="vi-VN" sz="1400" b="1"><a:solidFill><a:srgbClr val="404040"/></a:solidFill><a:latin typeface="Times New Roman"/><a:cs typeface="Times New Roman"/></a:rPr><a:t>{Escape(chart.Title)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title><c:autoTitleDeleted val="0"/><c:plotArea><c:layout/><c:pieChart><c:varyColors val="1"/><c:ser><c:idx val="0"/><c:order val="0"/><c:spPr><a:ln w="19050"><a:solidFill><a:srgbClr val="FFFFFF"/></a:solidFill></a:ln></c:spPr><c:dLbls><c:spPr><a:noFill/><a:ln><a:noFill/></a:ln></c:spPr>{labelStyle}<c:dLblPos val="bestFit"/><c:showLegendKey val="0"/><c:showVal val="1"/><c:showCatName val="1"/><c:showSerName val="0"/><c:showPercent val="1"/><c:showBubbleSize val="0"/><c:separator>, </c:separator><c:showLeaderLines val="1"/></c:dLbls><c:cat><c:strRef><c:f>{Escape(categoryRef)}</c:f><c:strCache><c:ptCount val="{count}"/>{labelCache}</c:strCache></c:strRef></c:cat><c:val><c:numRef><c:f>{Escape(valueRef)}</c:f><c:numCache><c:formatCode>#,##0</c:formatCode><c:ptCount val="{count}"/>{valueCache}</c:numCache></c:numRef></c:val></c:ser><c:firstSliceAng val="0"/></c:pieChart><c:spPr><a:noFill/><a:ln><a:noFill/></a:ln></c:spPr></c:plotArea><c:legend><c:legendPos val="b"/><c:overlay val="0"/>{legendStyle}</c:legend><c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart><c:spPr><a:solidFill><a:srgbClr val="FFFFFF"/></a:solidFill><a:ln w="9525"><a:solidFill><a:srgbClr val="D9D9D9"/></a:solidFill></a:ln></c:spPr><c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr><a:latin typeface="Times New Roman"/></a:defRPr></a:pPr><a:endParaRPr lang="vi-VN"/></a:p></c:txPr></c:chartSpace>
                """;
    }
}