using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Server.Modules.Incidents.Entities;

/// <summary>
/// Đầu mã thiết bị theo xưởng: báo cáo sự cố của xưởng nào thì mã thiết bị phải bắt đầu bằng đầu mã của xưởng đó.
/// Xưởng nhận theo TÊN (bỏ dấu, không phân biệt hoa thường) để không phụ thuộc Id giữa các môi trường.
/// Xưởng không có trong bảng thì không kiểm tra. Thêm / đổi đầu mã: sửa <see cref="Rules"/>.
/// So sánh mã bỏ khoảng trắng, không phân biệt hoa thường ("1 - t06-..." = "1-T06-...").
/// </summary>
public static partial class IncidentEquipmentCodeRules
{
    private sealed record Rule(Regex NamePattern, string[] Prefixes);

    private static readonly Rule[] Rules =
    [
        new(new Regex(@"luyen gang 1\b", RegexOptions.Compiled), ["1-T06"]),
        new(new Regex(@"luyen gang 2\b", RegexOptions.Compiled), ["2-T46"]),
        // Xử lý nước & trạm 110kV dùng chung đầu mã của 2 nhà máy nhiệt điện (đặt trước để không lẫn tên)
        new(new Regex(@"110 ?kv|xu ly nuoc", RegexOptions.Compiled), ["1-T03", "2-T43"]),
        new(new Regex(@"nhiet dien 1\b", RegexOptions.Compiled), ["1-T03"]),
        new(new Regex(@"nhiet dien 2\b", RegexOptions.Compiled), ["2-T43"]),
    ];

    /// <summary>Đầu mã hợp lệ của xưởng; rỗng = xưởng không giới hạn đầu mã.</summary>
    public static IReadOnlyList<string> GetPrefixes(string? workshopName)
    {
        if (string.IsNullOrWhiteSpace(workshopName))
        {
            return [];
        }

        var name = NormalizeName(workshopName);
        return Rules.FirstOrDefault(x => x.NamePattern.IsMatch(name))?.Prefixes ?? [];
    }

    /// <summary>Thông báo lỗi khi mã không khớp đầu mã của xưởng; null = hợp lệ hoặc xưởng không giới hạn.</summary>
    public static string? GetWarning(string? workshopName, string? equipmentCode)
    {
        var prefixes = GetPrefixes(workshopName);
        if (prefixes.Count == 0 || string.IsNullOrWhiteSpace(equipmentCode))
        {
            return null;
        }

        var code = NormalizeCode(equipmentCode);
        if (prefixes.Any(prefix => code.StartsWith(NormalizeCode(prefix), StringComparison.Ordinal)))
        {
            return null;
        }

        return $"Sai mã equipment theo xưởng.";
    }

    private static string NormalizeCode(string value) => WhitespaceRegex().Replace(value, string.Empty).ToUpperInvariant();

    /// <summary>"Xưởng Cơ điện Nhiệt điện 1" → "xuong co dien nhiet dien 1".</summary>
    private static string NormalizeName(string value)
    {
        var decomposed = value.Trim().ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return WhitespaceRegex().Replace(builder.ToString(), " ");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}