using ClosedXML.Excel;
using Server.Modules.Identity.DTOs;

namespace Server.Modules.Identity.Services;

/// <summary>Dựng file Excel danh sách tài khoản. Chỉ dùng UserDto nên không bao giờ có mật khẩu / hash.</summary>
public static class UserExcelExporter
{
    private const string SheetName = "Tài khoản";
    private const string DateTimeFormat = "dd/MM/yyyy HH:mm";

    private static readonly string[] Headers =
    [
        "STT", "Mã NV (tên đăng nhập)", "Họ và tên", "Email", "Số điện thoại", "Chức danh", "Đơn vị",
        "Vai trò", "Trạng thái tài khoản", "Đang bị khóa", "Khóa đến", "Đăng nhập lần cuối", "Ngày tạo",
        "Trạng thái nhân viên",
    ];

    public static byte[] Build(IReadOnlyList<UserDto> users)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(SheetName);

        // Tiêu đề
        var title = sheet.Range(1, 1, 1, Headers.Length).Merge();
        title.FirstCell().Value = "DANH SÁCH TÀI KHOẢN";
        title.Style.Font.SetBold().Font.SetFontSize(14)
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

        var subtitle = sheet.Range(2, 1, 2, Headers.Length).Merge();
        subtitle.FirstCell().Value =
            $"Ngày xuất: {DateTime.Now.ToString(DateTimeFormat)} — Tổng số: {users.Count} tài khoản";
        subtitle.Style.Font.SetItalic()
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

        // Dòng tên cột
        const int headerRow = 4;
        for (var i = 0; i < Headers.Length; i++)
        {
            sheet.Cell(headerRow, i + 1).Value = Headers[i];
        }

        var header = sheet.Range(headerRow, 1, headerRow, Headers.Length);
        header.Style.Font.SetBold()
            .Fill.SetBackgroundColor(XLColor.FromHtml("#D9E1F2"))
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
            .Alignment.SetVertical(XLAlignmentVerticalValues.Center)
            .Alignment.SetWrapText();

        // Dữ liệu
        var row = headerRow + 1;
        for (var i = 0; i < users.Count; i++, row++)
        {
            var u = users[i];
            var col = 1;
            sheet.Cell(row, col++).Value = i + 1;
            sheet.Cell(row, col++).SetValue(u.EmpCode); // giữ dạng chữ (không mất số 0 đầu)
            sheet.Cell(row, col++).Value = u.FullName;
            sheet.Cell(row, col++).Value = u.Email ?? string.Empty;
            sheet.Cell(row, col++).SetValue(u.Phone ?? string.Empty);
            sheet.Cell(row, col++).Value = u.JobTitle is null ? string.Empty
                : u.IsActing ? $"{u.JobTitle} (quyền)" : u.JobTitle;
            sheet.Cell(row, col++).Value = u.OrgUnitName ?? string.Empty;
            sheet.Cell(row, col++).Value = string.Join(", ", u.Roles.Select(r => r.Name));
            sheet.Cell(row, col++).Value = u.IsActive ? "Hoạt động" : "Ngừng";
            sheet.Cell(row, col++).Value = u.IsLocked ? "Có" : string.Empty;
            // LockoutEnd lưu UTC → đổi sang giờ Việt Nam
            SetDate(sheet.Cell(row, col++), u.IsLocked ? u.LockoutEnd?.AddHours(7) : null);
            // LastLoginAt đã là giờ Việt Nam
            SetDate(sheet.Cell(row, col++), u.LastLoginAt);
            SetDate(sheet.Cell(row, col++), u.CreatedAt);
            sheet.Cell(row, col).Value = u.EmployeeStatus;
        }

        var lastRow = Math.Max(row - 1, headerRow);
        var table = sheet.Range(headerRow, 1, lastRow, Headers.Length);
        table.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin)
            .Border.SetInsideBorder(XLBorderStyleValues.Thin);
        if (users.Count > 0)
        {
            sheet.Range(headerRow + 1, 1, lastRow, 1).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        }

        table.SetAutoFilter();
        sheet.SheetView.FreezeRows(headerRow);
        sheet.Columns(1, Headers.Length).AdjustToContents(headerRow, lastRow, 8, 50);
        sheet.Row(headerRow).Height = 30;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void SetDate(IXLCell cell, DateTime? value)
    {
        if (value is null)
        {
            return;
        }

        cell.Value = value.Value;
        cell.Style.DateFormat.Format = DateTimeFormat;
    }
}