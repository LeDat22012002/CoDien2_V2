using System.Text;
using System.Text.RegularExpressions;
using Server.Modules.WorkReports.DTOs;

namespace Server.Modules.WorkReports.Services;

/// <summary>Dữ liệu tổ/kíp để nhận dạng cột dán (khóa so khớp đã chuẩn hóa bằng <see cref="TextNormalizer.ToKey"/>).</summary>
public sealed record WorkReportPasteContext(
    bool IsPlan,
    bool IsMaterials,
    string UnitName,
    string CodePrefix,
    /// <summary>Khóa mã / tên đầu mục → mã đầu mục (vd "bt-lv1", "bao tri level 1" → "BT-LV1").</summary>
    IReadOnlyDictionary<string, string> CategoryByKey,
    /// <summary>Khóa tên đầu mục (dòng nhóm "A. Bảo trì level 1") → mã đầu mục.</summary>
    IReadOnlyDictionary<string, string> CategoryByName,
    /// <summary>Mã công việc đã có của tổ/kíp (chữ hoa).</summary>
    IReadOnlySet<string> ItemCodes,
    /// <summary>Mã thiết bị của các dòng công việc (chữ hoa): file cũ hay ghi mã thiết bị ở cột Mã CV của vật tư.</summary>
    IReadOnlySet<string> ItemEquipmentCodes,
    IReadOnlySet<string> MemberKeys,
    IReadOnlySet<string> EngineerKeys,
    IReadOnlySet<string> PurposeKeys);

/// <summary>1 dòng công việc đọc từ nội dung dán + đầu mục của dòng nhóm phía trên (dùng khi ô (3) trống).</summary>
public sealed record WorkReportPasteItem(WorkReportImportItemRow Row, string? InheritedCategoryCode);

public sealed record WorkReportPasteResult(
    IReadOnlyList<WorkReportPasteColumnDto> Columns,
    IReadOnlyList<WorkReportPasteFieldDto> Fields,
    IReadOnlyList<WorkReportPasteItem> Items,
    IReadOnlyList<WorkReportImportMaterialRow> Materials,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Đọc nội dung dán từ Excel (03/12/2026, HUONG_DAN mục 33): tách ô (Tab / xuống dòng, ô có ký tự đặc biệt trong dấu
/// ngoặc kép như Excel copy ra) → nhận dạng dòng (tiêu đề cột, dòng tổ/kíp, dòng đầu mục, dòng dữ liệu) → nhận dạng cột
/// theo 3 lớp:
/// 1. Tiêu đề cột / hàng số cột "(1)…(18)" nếu có copy kèm (chắc chắn).
/// 2. Chấm điểm nội dung từng cột với từng cột mẫu (mã đầu mục, mã công việc theo tiền tố tổ, ngày, tên nhân viên, KTV,
///    GPLV, 5S, %, số, chữ tự do…).
/// 3. Ghép giữ đúng thứ tự cột mẫu (quy hoạch động, thưởng cột liền nhau) → cột khó đoán (chữ tự do, số) suy theo vị trí.
/// Người dùng sửa cách ghép được (<see cref="WorkReportPasteRequest.Mapping"/>). Không truy cập DB.
/// </summary>
public static class WorkReportPasteParser
{
    /// <summary>Nội dung dán tối đa (2 triệu ký tự).</summary>
    public const int MaxTextLength = 2_000_000;

    /// <summary>Số cột dán tối đa (file mẫu: 18 cột + 3 cột ẩn).</summary>
    public const int MaxColumns = 40;

    private const int HiddenIdNo = 101;
    private const int HiddenRowVersionNo = 102;
    private const int HiddenKindNo = 103;

    /// <summary>Điểm cột theo tiêu đề (lấn át mọi điểm nội dung).</summary>
    private const double HeaderScore = 5;

    /// <summary>Thưởng khi 2 cột dán liên tiếp ghép vào 2 cột mẫu liên tiếp (giữ khối cột liền như khi copy).</summary>
    private const double ContiguousBonus = 0.35;

    /// <summary>Điểm nội dung từ mức này: cột "chắc" (không cần người dùng xem lại).</summary>
    private const double SureScore = 0.6;

    private enum FieldKind
    {
        Tt, Unit, Category, Code, Equipment, Description, Dates, WorkerCount, Workers, Engineers, Minutes, Diff,
        Percent, WorkPermit, FiveS, FreeText, Id, RowVersion, RowKind,
        ItemCode, MaterialCode, MaterialName, Uom, Quantity, Purpose,
    }

    /// <param name="Ignored">Cột tự tính / chỉ xem trong file (TT, Tổ, Số người báo cáo, Chênh lệch): nhận
    /// dạng để giữ vị trí, không đọc giá trị.</param>
    private sealed record Field(int No, string Key, string Label, FieldKind Kind, string[] Headers, bool Ignored = false);

    private static readonly Field TtField = new(1, "tt", "(1) TT", FieldKind.Tt, ["tt", "stt"], true);

    private static List<Field> ItemFields(bool isPlan)
    {
        var fields = new List<Field>
        {
            TtField,
            new(2, "unit", "(2) Tổ thực hiện", FieldKind.Unit, ["to thuc hien"], true),
            new(3, "categoryCode", "(3) Công việc thực hiện", FieldKind.Category, ["cong viec thuc hien"]),
            new(4, "code", "(4) Mã công việc", FieldKind.Code, ["ma cong viec", "ma cv"]),
            new(5, "equipment", "(5) Equipment", FieldKind.Equipment, ["equipment", "ma thiet bi"]),
            new(6, "description", "(6) Hạng mục công việc", FieldKind.Description, ["hang muc"]),
            new(7, "dates", "(7) Ngày thực hiện", FieldKind.Dates, ["ngay thuc hien", "thoi gian thuc hien"]),
            // Báo cáo: (8) đếm theo (9) (chỉ xem); kế hoạch: gõ số người khi (9) trống
            new(8, "workerCount", "(8) Số người", FieldKind.WorkerCount, ["so nguoi"], !isPlan),
            new(9, "workers", "(9) Tên người thực hiện", FieldKind.Workers, ["ten nguoi", "nguoi thuc hien"]),
            new(10, "engineers", "(10) KTV phụ trách", FieldKind.Engineers, ["ten ktv", "ktv", "ks phu trach"]),
            new(11, "plannedMinutes", "(11) Giờ công kế hoạch", FieldKind.Minutes, ["theo ke hoach"]),
        };
        if (isPlan)
        {
            fields.Add(new(12, "workPermit", "(12) GPLV", FieldKind.WorkPermit, ["gplv"]));
            fields.Add(new(13, "fiveS", "(13) 5S", FieldKind.FiveS, ["5s"]));
            fields.Add(new(14, "note", "(14) Ghi chú", FieldKind.FreeText, ["ghi chu"]));
        }
        else
        {
            fields.Add(new(12, "actualMinutes", "(12) Giờ công thực tế", FieldKind.Minutes, ["theo thuc te"]));
            fields.Add(new(13, "diff", "(13) Chênh lệch", FieldKind.Diff, ["chenh lech"], true));
            fields.Add(new(14, "resultPercent", "(14) Kết quả (%)", FieldKind.Percent, ["ket qua"]));
            fields.Add(new(15, "workPermit", "(15) GPLV", FieldKind.WorkPermit, ["gplv"]));
            fields.Add(new(16, "fiveS", "(16) 5S", FieldKind.FiveS, ["5s"]));
            fields.Add(new(17, "explanation", "(17) Diễn giải", FieldKind.FreeText, ["dien giai"]));
            fields.Add(new(18, "note", "(18) Ghi chú", FieldKind.FreeText, ["ghi chu"]));
        }

        AddHidden(fields);
        return fields;
    }

    private static List<Field> MaterialFields(bool isPlan)
    {
        var fields = new List<Field>
        {
            TtField,
            new(2, "workItemCode", "(2) Mã công việc", FieldKind.ItemCode, ["ma cong viec", "ma cv"]),
            new(3, "materialCode", "(3) Mã VT", FieldKind.MaterialCode, ["ma vt", "ma vat tu"]),
            new(4, "materialName", "(4) Tên VT", FieldKind.MaterialName, ["ten vt", "ten vat tu"]),
            new(5, "uom", "(5) ĐVT", FieldKind.Uom, ["dvt", "don vi tinh"]),
        };
        if (isPlan)
        {
            fields.Add(new(6, "plannedQuantity", "(6) Số lượng", FieldKind.Quantity, ["so luong"]));
        }
        else
        {
            // Báo cáo chỉ nhập số lượng thực tế: cột kế hoạch của file chỉ giữ vị trí
            fields.Add(new(6, "plannedQuantity", "(6) Số lượng kế hoạch", FieldKind.Quantity, ["so luong ke hoach", "sl kh"], true));
            fields.Add(new(7, "actualQuantity", "(7) Số lượng thực tế", FieldKind.Quantity, ["so luong thuc te", "sl tt"]));
        }

        // KTV phụ trách: đọc để kiểm tra phải thuộc KTV của dòng công việc (không lưu, KTV theo dòng công việc)
        var after = isPlan ? 6 : 7;
        fields.Add(new(after + 1, "engineers", $"({after + 1}) KTV phụ trách", FieldKind.Engineers, ["ten ktv", "ktv"]));
        fields.Add(new(after + 2, "note", $"({after + 2}) Ghi chú", FieldKind.FreeText, ["ghi chu"]));
        fields.Add(new(after + 3, "usageDate", $"({after + 3}) Ngày sử dụng", FieldKind.Dates, ["ngay su dung"]));
        fields.Add(new(after + 4, "purposeCode", $"({after + 4}) Mục đích sử dụng", FieldKind.Purpose, ["muc dich"]));
        AddHidden(fields);
        return fields;
    }

    /// <summary>Cột ẩn ngay sau cột cuối của file mẫu (copy cả hàng / kéo qua cột ẩn thì Excel vẫn copy).</summary>
    private static void AddHidden(List<Field> fields)
    {
        fields.Add(new(HiddenIdNo, "id", "Cột ẩn: ID dòng", FieldKind.Id, []));
        fields.Add(new(HiddenRowVersionNo, "rowVersion", "Cột ẩn: phiên bản dòng", FieldKind.RowVersion, []));
        fields.Add(new(HiddenKindNo, "kind", "Cột ẩn: loại dòng", FieldKind.RowKind, [], true));
    }

    // ===== Tách ô =====

    /// <summary>
    /// Text clipboard của Excel → bảng ô: Tab giữa các cột, CRLF/LF giữa các hàng; ô chứa Tab / xuống dòng / ngoặc kép
    /// nằm trong "…" (ngoặc kép bên trong viết đôi ""). Bỏ hàng trống cuối.
    /// </summary>
    public static List<List<string>> SplitCells(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var atCellStart = true;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    cell.Append(c);
                }

                continue;
            }

            switch (c)
            {
                case '"' when atCellStart:
                    inQuotes = true;
                    atCellStart = false;
                    break;
                case '\t':
                    row.Add(cell.ToString());
                    cell.Clear();
                    atCellStart = true;
                    break;
                case '\r' or '\n':
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    row.Add(cell.ToString());
                    cell.Clear();
                    rows.Add(row);
                    row = [];
                    atCellStart = true;
                    break;
                default:
                    cell.Append(c);
                    atCellStart = false;
                    break;
            }
        }

        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add(row);
        }

        while (rows.Count > 0 && rows[^1].All(string.IsNullOrWhiteSpace))
        {
            rows.RemoveAt(rows.Count - 1);
        }

        return rows;
    }

    /// <summary>Ô trống hoặc chỉ có gạch ngang ("-", "–", "—": Excel / web hiện cho ô không có dữ liệu).</summary>
    private static string? Clean(string? value)
    {
        var trimmed = TextNormalizer.TrimToNull(value);
        return trimmed is "-" or "–" or "—" ? null : trimmed;
    }

    // ===== Đọc =====

    private enum RowType { Empty, Header, Unit, Category, Data }

    public static WorkReportPasteResult Parse(string text, IReadOnlyList<int?>? userMapping, WorkReportPasteContext ctx)
    {
        var fields = ctx.IsMaterials ? MaterialFields(ctx.IsPlan) : ItemFields(ctx.IsPlan);
        // Lựa chọn ô "Cột mẫu": cột nhập được + TT / Tổ / KTV… (giữ vị trí), không có cột chỉ giữ chỗ của giai đoạn khác
        var fieldDtos = fields.Where(x => !x.Ignored || (x.No < 100 && x.Key != "plannedQuantity"))
            .Select(x => new WorkReportPasteFieldDto { No = x.No, Key = x.Key, Label = x.Label })
            .ToList();
        var cells = SplitCells(text);
        var columnCount = cells.Count == 0 ? 0 : cells.Max(x => x.Count);
        if (columnCount > MaxColumns)
        {
            throw new Server.Shared.Exceptions.BusinessException(
                $"Nội dung dán có {columnCount} cột (tối đa {MaxColumns}): chỉ copy các cột của bảng công việc / vật tư.");
        }

        foreach (var row in cells)
        {
            while (row.Count < columnCount)
            {
                row.Add(string.Empty);
            }
        }

        var warnings = new List<string>();

        // Hàng tiêu đề / số cột
        var headerByColumn = new Dictionary<int, (Field Field, string Text)>();
        var types = new RowType[cells.Count];
        for (var r = 0; r < cells.Count; r++)
        {
            var values = cells[r].Select(Clean).ToList();
            if (values.All(x => x is null))
            {
                types[r] = RowType.Empty;
                continue;
            }

            // Hàng tiêu đề: ≥ 2 ô khớp tiêu đề, chiếm ≥ nửa số ô có chữ, không có ô ngày (dòng dữ liệu luôn có ngày / chữ lạ)
            var headerHits = MatchHeaders(values, fields);
            var filledCount = values.Count(x => x is not null);
            if (headerHits.Count >= 2 && headerHits.Count * 2 >= filledCount
                                      && !values.Any(x => x is not null && DateRegex().IsMatch(x)))
            {
                types[r] = RowType.Header;
                foreach (var (column, hit) in headerHits)
                {
                    // Hàng số cột "(n)" chắc hơn hàng chữ: ghi đè
                    if (!headerByColumn.ContainsKey(column) || IsNumberHeader(hit.Text))
                    {
                        headerByColumn[column] = hit;
                    }
                }

                continue;
            }

            types[r] = ClassifyGroupRow(values, ctx, out _);
        }

        // Cảnh báo dòng tổ/kíp khác tổ đang chọn
        var unitKey = TextNormalizer.ToKey(ctx.UnitName);
        foreach (var r in Enumerable.Range(0, cells.Count).Where(r => types[r] == RowType.Unit))
        {
            var name = cells[r].Select(Clean).FirstOrDefault(x => x is not null && !IsRoman(x));
            if (name is not null && TextNormalizer.ToKey(name) != unitKey)
            {
                warnings.Add($"Dữ liệu dán có dòng tổ/kíp \"{name}\" khác tổ/kíp đang chọn ({ctx.UnitName}).");
            }
        }

        var dataRows = Enumerable.Range(0, cells.Count).Where(r => types[r] == RowType.Data).ToList();
        var columns = MapColumns(cells, dataRows, columnCount, fields, headerByColumn, userMapping, ctx);
        var fieldByNo = fields.ToDictionary(x => x.No);

        var items = new List<WorkReportPasteItem>();
        var materials = new List<WorkReportImportMaterialRow>();
        string? currentCategory = null;
        for (var r = 0; r < cells.Count; r++)
        {
            switch (types[r])
            {
                case RowType.Category:
                    ClassifyGroupRow(cells[r].Select(Clean).ToList(), ctx, out currentCategory);
                    continue;
                case RowType.Data:
                    break;
                default:
                    continue;
            }

            var values = new Dictionary<string, string?>();
            foreach (var column in columns.Where(x => x.FieldNo is not null))
            {
                var field = fieldByNo[column.FieldNo!.Value];
                if (field.Ignored)
                {
                    continue;
                }

                var value = Clean(cells[r][column.Index]);
                if (value is not null)
                {
                    values[field.Key] = value;
                }
            }

            if (ctx.IsMaterials)
            {
                if (BuildMaterial(values, r) is { } material)
                {
                    materials.Add(material);
                }
            }
            else if (BuildItem(values, r) is { } item)
            {
                items.Add(new WorkReportPasteItem(item, currentCategory));
            }
        }

        return new WorkReportPasteResult(columns, fieldDtos, items, materials, warnings);
    }

    private static WorkReportImportItemRow? BuildItem(IReadOnlyDictionary<string, string?> values, int rowIndex)
    {
        string? Get(string key) => values.GetValueOrDefault(key);
        // Dòng dữ liệu: có hạng mục / ngày / mã / ID (dòng chỉ có TT, số… là dòng trống sẵn của file mẫu)
        if (Get("description") is null && Get("dates") is null && Get("code") is null && Get("id") is null)
        {
            return null;
        }

        return new WorkReportImportItemRow
        {
            Key = $"paste:{rowIndex + 1}",
            SheetRow = rowIndex + 1,
            Id = int.TryParse(Get("id"), out var id) && id > 0 ? id : null,
            RowVersion = Get("rowVersion"),
            CategoryCode = Get("categoryCode"),
            Code = Get("code"),
            Equipment = Get("equipment"),
            Description = Get("description"),
            Dates = Get("dates"),
            WorkerCount = Get("workerCount"),
            Workers = Get("workers"),
            Engineers = Get("engineers"),
            PlannedMinutes = Get("plannedMinutes"),
            ActualMinutes = Get("actualMinutes"),
            ResultPercent = Get("resultPercent"),
            WorkPermit = Get("workPermit"),
            FiveS = Get("fiveS"),
            Explanation = Get("explanation"),
            Note = Get("note"),
        };
    }

    private static WorkReportImportMaterialRow? BuildMaterial(IReadOnlyDictionary<string, string?> values, int rowIndex)
    {
        string? Get(string key) => values.GetValueOrDefault(key);
        if (Get("workItemCode") is null && Get("materialCode") is null && Get("materialName") is null && Get("id") is null)
        {
            return null;
        }

        return new WorkReportImportMaterialRow
        {
            Key = $"paste:{rowIndex + 1}",
            SheetRow = rowIndex + 1,
            Id = int.TryParse(Get("id"), out var id) && id > 0 ? id : null,
            RowVersion = Get("rowVersion"),
            WorkItemCode = Get("workItemCode"),
            MaterialCode = Get("materialCode"),
            MaterialName = Get("materialName"),
            Uom = Get("uom"),
            PlannedQuantity = Get("plannedQuantity"),
            ActualQuantity = Get("actualQuantity"),
            Engineers = Get("engineers"),
            Note = Get("note"),
            UsageDate = Get("usageDate"),
            PurposeCode = Get("purposeCode"),
        };
    }

    // ===== Nhận dạng dòng =====

    private static readonly Regex NumberHeaderRegexPattern = new(@"^\(\s*(\d{1,3})\s*\)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Regex NumberHeaderRegex() => NumberHeaderRegexPattern;

    private static bool IsNumberHeader(string text) => NumberHeaderRegex().IsMatch(text.Trim());

    /// <summary>Ô tiêu đề → cột mẫu: "(n)" theo số; chữ: khóa tiêu đề dài nhất khớp (vd "so nguoi" trước "ten nguoi").</summary>
    private static Dictionary<int, (Field Field, string Text)> MatchHeaders(IReadOnlyList<string?> values, List<Field> fields)
    {
        var hits = new Dictionary<int, (Field, string)>();
        for (var c = 0; c < values.Count; c++)
        {
            if (values[c] is not { } text)
            {
                continue;
            }

            if (NumberHeaderRegex().Match(text) is { Success: true } number)
            {
                var no = int.Parse(number.Groups[1].Value);
                if (fields.FirstOrDefault(x => x.No == no) is { } byNo)
                {
                    hits[c] = (byNo, text);
                }

                continue;
            }

            // Tiêu đề là chữ ngắn (ô dữ liệu dài như hạng mục không coi là tiêu đề)
            if (text.Length > 80)
            {
                continue;
            }

            // Tiêu đề bắt đầu bằng khóa (vd "ten ktv phu trach", "dien giai (phuong an…)"); không dùng "chứa" để ô dữ liệu
            // như "Kiểm tra thiết bị…" không bị coi là tiêu đề
            var key = TextNormalizer.ToKey(text);
            var best = fields
                .SelectMany(f => f.Headers.Select(h => (Field: f, Header: h)))
                .Where(x => key == x.Header || key.StartsWith(x.Header + " ", StringComparison.Ordinal)
                            || key.StartsWith(x.Header + "(", StringComparison.Ordinal))
                .OrderByDescending(x => x.Header.Length)
                .FirstOrDefault();
            if (best.Field is not null)
            {
                hits[c] = (best.Field, text);
            }
        }

        return hits;
    }

    private static readonly Regex GroupLabelRegexPattern = new(@"^(?:[IVXLC]+|[A-Z])\.?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Regex GroupLabelRegex() => GroupLabelRegexPattern;

    private static bool IsRoman(string value) => GroupLabelRegex().IsMatch(value.Trim());

    private static readonly Regex GroupPrefixRegexPattern = new(@"^(?:[IVXLC]+|[A-Z])[\.\)]\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Regex GroupPrefixRegex() => GroupPrefixRegexPattern;

    /// <summary>
    /// Dòng nhóm như file mẫu: tối đa 2 ô có chữ — nhãn ("I", "A") + tên ("Tổ …", "Bảo trì level 1"), hoặc 1 ô
    /// "A. Bảo trì level 1". Dòng đầu mục trả mã đầu mục.
    /// </summary>
    private static RowType ClassifyGroupRow(IReadOnlyList<string?> values, WorkReportPasteContext ctx, out string? categoryCode)
    {
        categoryCode = null;
        var filled = values.Where(x => x is not null).Select(x => x!).ToList();
        if (filled.Count is 0 or > 2)
        {
            return filled.Count == 0 ? RowType.Empty : RowType.Data;
        }

        var names = filled.Where(x => !IsRoman(x)).ToList();
        if (names.Count != 1)
        {
            return RowType.Data;
        }

        var name = GroupPrefixRegex().Replace(names[0], string.Empty);
        var key = TextNormalizer.ToKey(name);
        if (ctx.CategoryByName.TryGetValue(key, out var code))
        {
            categoryCode = code;
            return RowType.Category;
        }

        var unitKey = TextNormalizer.ToKey(ctx.UnitName);
        var isUnitLike = key == unitKey || key.StartsWith("to ", StringComparison.Ordinal)
                         || key.StartsWith("kip ", StringComparison.Ordinal);
        // Dòng tổ/kíp: đúng tên tổ, hoặc có nhãn La Mã + tên bắt đầu "Tổ" / "Kíp"
        return key == unitKey || (isUnitLike && filled.Count == 2) ? RowType.Unit : RowType.Data;
    }

    // ===== Nhận dạng cột =====

    private static List<WorkReportPasteColumnDto> MapColumns(
        List<List<string>> cells,
        List<int> dataRows,
        int columnCount,
        List<Field> fields,
        Dictionary<int, (Field Field, string Text)> headerByColumn,
        IReadOnlyList<int?>? userMapping,
        WorkReportPasteContext ctx)
    {
        var samples = Enumerable.Range(0, columnCount)
            .Select(c => dataRows.Select(r => Clean(cells[r][c])).Where(x => x is not null).Select(x => x!).ToList())
            .ToList();
        var columns = Enumerable.Range(0, columnCount)
            .Select(c => new WorkReportPasteColumnDto
            {
                Index = c,
                Sample = samples[c].FirstOrDefault() is { } sample && sample.Length > 60 ? sample[..60] + "…" : samples[c].FirstOrDefault(),
                Header = headerByColumn.TryGetValue(c, out var header) ? header.Text : null,
            })
            .ToList();

        // Người dùng chọn lại: theo đúng lựa chọn
        if (userMapping is not null)
        {
            var validNos = fields.Select(x => x.No).ToHashSet();
            foreach (var column in columns)
            {
                var chosen = column.Index < userMapping.Count ? userMapping[column.Index] : null;
                column.FieldNo = chosen is { } no && validNos.Contains(no) ? no : null;
                column.Confidence = WorkReportPasteConfidences.User;
                column.Reason = column.FieldNo is null ? "Bỏ qua cột này" : "Bạn đã chọn";
            }

            return columns;
        }

        // Điểm từng cột dán × cột mẫu
        var m = fields.Count;
        var score = new double[columnCount, m];
        var reasons = new string?[columnCount, m];
        for (var c = 0; c < columnCount; c++)
        {
            for (var f = 0; f < m; f++)
            {
                if (headerByColumn.TryGetValue(c, out var header))
                {
                    score[c, f] = header.Field.No == fields[f].No ? HeaderScore : -2;
                    reasons[c, f] = "Theo tiêu đề cột";
                    continue;
                }

                (score[c, f], reasons[c, f]) = samples[c].Count == 0 ? (0, null) : Score(fields[f], samples[c], ctx);
            }
        }

        // Ghép giữ thứ tự: best[c, f] = điểm tốt nhất khi cột dán c ghép cột mẫu f (là cặp ghép cuối)
        var best = new double[columnCount, m];
        var previous = new (int C, int F)?[columnCount, m];
        for (var c = 0; c < columnCount; c++)
        {
            for (var f = 0; f < m; f++)
            {
                var bestPrevious = 0.0;
                (int, int)? from = null;
                for (var pc = 0; pc < c; pc++)
                {
                    for (var pf = 0; pf < f; pf++)
                    {
                        var candidate = best[pc, pf] + (c - pc == f - pf ? ContiguousBonus : 0);
                        if (candidate > bestPrevious)
                        {
                            bestPrevious = candidate;
                            from = (pc, pf);
                        }
                    }
                }

                best[c, f] = score[c, f] + bestPrevious;
                previous[c, f] = from;
            }
        }

        (int C, int F)? end = null;
        var total = 0.0;
        for (var c = 0; c < columnCount; c++)
        {
            for (var f = 0; f < m; f++)
            {
                if (best[c, f] > total)
                {
                    total = best[c, f];
                    end = (c, f);
                }
            }
        }

        var assigned = new int?[columnCount];
        for (var cursor = end; cursor is { } at; cursor = previous[at.C, at.F])
        {
            assigned[at.C] = at.F;
        }

        // Cột không ghép ở giữa 2 cột đã ghép (cùng khoảng cách) / đầu / cuối: ghép theo vị trí (cột trống, cột lạ)
        FillByPosition(assigned, m);

        // Cột có dữ liệu ghép vào cột mẫu không khớp chút nào (điểm âm): bỏ, để người dùng chọn
        for (var c = 0; c < columnCount; c++)
        {
            if (assigned[c] is { } f && samples[c].Count > 0 && score[c, f] < 0)
            {
                assigned[c] = null;
            }
        }

        var sure = new bool[columnCount];
        for (var c = 0; c < columnCount; c++)
        {
            sure[c] = assigned[c] is { } f && score[c, f] >= SureScore;
        }

        for (var c = 0; c < columnCount; c++)
        {
            var column = columns[c];
            if (assigned[c] is not { } f)
            {
                column.FieldNo = null;
                column.Confidence = samples[c].Count == 0 ? WorkReportPasteConfidences.Empty : WorkReportPasteConfidences.Low;
                column.Reason = samples[c].Count == 0 ? "Cột trống" : "Không nhận ra cột: chọn cột mẫu hoặc bỏ qua";
                continue;
            }

            column.FieldNo = fields[f].No;
            if (samples[c].Count == 0)
            {
                column.Confidence = WorkReportPasteConfidences.Empty;
                column.Reason = "Cột trống";
            }
            else if (sure[c])
            {
                column.Confidence = WorkReportPasteConfidences.High;
                column.Reason = reasons[c, f];
            }
            else if (IsAnchored(c, assigned, sure, samples))
            {
                column.Confidence = WorkReportPasteConfidences.High;
                column.Reason = "Theo thứ tự cột (liền với cột đã nhận chắc)";
            }
            else
            {
                column.Confidence = WorkReportPasteConfidences.Low;
                column.Reason = $"{reasons[c, f] ?? "Nội dung chung"}: đoán theo thứ tự cột";
            }
        }

        return columns;
    }

    /// <summary>
    /// Cột chưa ghép nằm giữa 2 cột đã ghép mà số cột dán bằng số cột mẫu ở giữa → ghép lần lượt; trước cột ghép đầu /
    /// sau cột ghép cuối → ghép tiếp theo vị trí nếu còn cột mẫu.
    /// </summary>
    private static void FillByPosition(int?[] assigned, int fieldCount)
    {
        var anchors = Enumerable.Range(0, assigned.Length).Where(c => assigned[c] is not null).ToList();
        if (anchors.Count == 0)
        {
            return;
        }

        for (var i = 0; i + 1 < anchors.Count; i++)
        {
            var (c1, c2) = (anchors[i], anchors[i + 1]);
            var (f1, f2) = (assigned[c1]!.Value, assigned[c2]!.Value);
            if (c2 - c1 == f2 - f1)
            {
                for (var c = c1 + 1; c < c2; c++)
                {
                    assigned[c] = f1 + (c - c1);
                }
            }
        }

        var first = anchors[0];
        for (var c = first - 1; c >= 0 && assigned[first]!.Value - (first - c) >= 0; c--)
        {
            assigned[c] = assigned[first]!.Value - (first - c);
        }

        var last = anchors[^1];
        for (var c = last + 1; c < assigned.Length && assigned[last]!.Value + (c - last) < fieldCount; c++)
        {
            assigned[c] = assigned[last]!.Value + (c - last);
        }
    }

    /// <summary>Cột đoán theo nội dung chung nhưng nằm trong khối cột liền nhau (không đứt quãng) có cột nhận chắc.</summary>
    private static bool IsAnchored(int c, int?[] assigned, bool[] sure, List<List<string>> samples)
    {
        bool Walk(int step)
        {
            var current = c;
            while (true)
            {
                var next = current + step;
                if (next < 0 || next >= assigned.Length || assigned[next] is null
                    || assigned[next]!.Value - assigned[current]!.Value != step)
                {
                    return false;
                }

                if (sure[next] && samples[next].Count > 0)
                {
                    return true;
                }

                current = next;
            }
        }

        // Nằm trong khối cột dán liền nhau ghép vào khối cột mẫu liền nhau, có cột nhận chắc ở 1 phía: người dùng copy 1
        // vùng liền (như thường làm) nên vị trí cột suy ra chắc chắn
        return Walk(-1) || Walk(1);
    }

    // ----- Chấm điểm nội dung -----

    private static readonly Regex NumberRegexPattern = new(@"^-?\d{1,3}(?:[.,\s]\d{3})*(?:[.,]\d+)?$|^-?\d+(?:[.,]\d+)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Regex NumberRegex() => NumberRegexPattern;

    private static readonly Regex DateRegexPattern = new(@"\d{1,2}/\d{1,2}(?:/\d{2,4})?", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Regex DateRegex() => DateRegexPattern;

    private static readonly Regex WorkCodeRegexPattern = new(@"^[A-Z0-9Đ]+(?:[-_.][A-Z0-9Đ]+)*[-_]\d{1,4}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Regex WorkCodeRegex() => WorkCodeRegexPattern;

    private static readonly Regex Base64RegexPattern = new(@"^[A-Za-z0-9+/]{8,}={0,2}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Regex Base64Regex() => Base64RegexPattern;

    private static readonly Regex NameRegexPattern = new(@"^[\p{L}][\p{L}\s.'-]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Regex NameRegex() => NameRegexPattern;

    private static bool IsNumber(string value) => NumberRegex().IsMatch(value.Trim());

    private static bool IsInteger(string value, int min, int max) =>
        int.TryParse(value.Trim(), out var number) && number >= min && number <= max;

    private static bool IsNameLike(string value)
    {
        var words = value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length is >= 2 and <= 6 && NameRegex().IsMatch(value.Trim())
                                         && words.All(w => char.IsUpper(w[0]));
    }

    private static IEnumerable<string> SplitNames(string value) =>
        value.Split(new[] { ',', ';', '\n', '+' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// Điểm = w × tỉ lệ ô khớp − 0,5 × tỉ lệ ô không khớp (w: độ đặc trưng của dấu hiệu). Ô khớp hết: w; không ô nào
    /// khớp: −0,5 (không ghép).
    /// </summary>
    private static (double Score, string? Reason) Score(Field field, List<string> values, WorkReportPasteContext ctx)
    {
        double Rate(Func<string, bool> predicate) => values.Count(predicate) / (double)values.Count;
        (double, string?) Of(double weight, double rate, string reason) => (weight * rate - 0.5 * (1 - rate), reason);

        var prefix = ctx.CodePrefix.Trim().ToUpperInvariant();
        switch (field.Kind)
        {
            case FieldKind.Tt:
                return Of(0.35, Rate(v => IsInteger(v, 1, 999)), "Số thứ tự");
            case FieldKind.Unit:
                {
                    var unitKey = TextNormalizer.ToKey(ctx.UnitName);
                    return Of(1, Rate(v => TextNormalizer.ToKey(v) == unitKey), "Khớp tên tổ/kíp");
                }
            case FieldKind.Category:
                return Of(1, Rate(v => ctx.CategoryByKey.ContainsKey(TextNormalizer.ToKey(v))), "Khớp mã đầu mục");
            case FieldKind.Code:
                {
                    var exact = Rate(v => ctx.ItemCodes.Contains(v.Trim().ToUpperInvariant())
                                          || (prefix.Length > 0 && v.Trim().ToUpperInvariant().StartsWith(prefix + "-", StringComparison.Ordinal)));
                    return exact >= 0.5
                        ? Of(1, exact, "Khớp mã công việc của tổ/kíp")
                        : Of(0.4, Rate(v => WorkCodeRegex().IsMatch(v.Trim().ToUpperInvariant())), "Dạng mã công việc");
                }
            case FieldKind.Equipment:
                return Of(0.7, Rate(v => !v.Contains(' ') && v.Contains('-') && v.Length is >= 4 and <= 40
                                         && (prefix.Length == 0 || !v.ToUpperInvariant().StartsWith(prefix + "-", StringComparison.Ordinal))
                                         && !DateRegex().IsMatch(v)),
                    "Dạng mã thiết bị");
            case FieldKind.Description:
                {
                    var rate = Rate(v => v.Contains(' ') && !IsNumber(v) && !DateRegex().IsMatch(v));
                    var longText = values.Average(v => v.Length) >= 20 ? 0.15 : 0;
                    var (s, _) = Of(0.4, rate, string.Empty);
                    return (s + longText * rate, "Chữ tự do (hạng mục)");
                }
            case FieldKind.Dates:
                return Of(1, Rate(v => DateRegex().IsMatch(v) && !v.Contains("%")), "Dạng ngày");
            case FieldKind.WorkerCount:
                return Of(0.3, Rate(v => IsInteger(v, 0, 99)), "Số người");
            case FieldKind.Workers:
                {
                    var known = Rate(v => TextNormalizer.ToKey(v).StartsWith("ca to", StringComparison.Ordinal)
                                          || SplitNames(v).All(n => ctx.MemberKeys.Contains(TextNormalizer.ToKey(n))));
                    return known >= 0.5
                        ? Of(1, known, "Khớp tên nhân viên tổ/kíp")
                        : Of(0.45, Rate(v => SplitNames(v).All(IsNameLike) || TextNormalizer.ToKey(v).StartsWith("ca to", StringComparison.Ordinal)), "Dạng tên người");
                }
            case FieldKind.Engineers:
                {
                    var known = Rate(v => SplitNames(v).All(n => ctx.EngineerKeys.Contains(TextNormalizer.ToKey(n))));
                    return known >= 0.5
                        ? Of(0.9, known, "Khớp KTV của tổ/kíp")
                        : Of(0.4, Rate(v => SplitNames(v).All(IsNameLike)), "Dạng tên người");
                }
            case FieldKind.Minutes:
                return Of(0.3, Rate(v => IsNumber(v) && !v.TrimStart().StartsWith('-')), "Số (giờ công)");
            case FieldKind.Diff:
                return Of(0.28, Rate(IsNumber), "Số (chênh lệch)");
            case FieldKind.Percent:
                {
                    var withSign = Rate(v => v.Trim().EndsWith('%'));
                    return withSign >= 0.5
                        ? Of(0.9, withSign, "Có dấu %")
                        : Of(0.25, Rate(v => decimal.TryParse(v.Trim().TrimEnd('%'), out var p) && p is >= 0 and <= 100), "Số 0–100");
                }
            case FieldKind.WorkPermit:
                return Of(1, Rate(v => TextNormalizer.ToKey(v).Contains("gplv", StringComparison.Ordinal)), "Có chữ GPLV");
            case FieldKind.FiveS:
                return Of(0.9, Rate(v =>
                {
                    var key = TextNormalizer.ToKey(v);
                    return key.Contains("5s", StringComparison.Ordinal) || key.Contains("ve sinh", StringComparison.Ordinal)
                                                                        || key.Contains("don dep", StringComparison.Ordinal);
                }), "Nội dung 5S");
            case FieldKind.FreeText:
                return Of(0.2, Rate(v => !IsNumber(v)), "Chữ tự do");
            case FieldKind.Id:
                return Of(0.25, Rate(v => IsInteger(v, 1, int.MaxValue)), "Số (ID)");
            case FieldKind.RowVersion:
                return Of(1, Rate(v => Base64Regex().IsMatch(v.Trim()) && !IsNumber(v)), "Mã phiên bản dòng (cột ẩn)");
            case FieldKind.RowKind:
                return Of(1, Rate(v => v.Trim().Equals(WorkReportTemplateLayout.KindWeb, StringComparison.OrdinalIgnoreCase)), "Loại dòng (cột ẩn)");
            case FieldKind.ItemCode:
                {
                    var exact = Rate(v => ctx.ItemCodes.Contains(v.Trim().ToUpperInvariant())
                                          || ctx.ItemEquipmentCodes.Contains(v.Trim().ToUpperInvariant()));
                    return exact >= 0.5
                        ? Of(1, exact, "Khớp mã công việc / thiết bị của tổ/kíp")
                        : Of(0.6, Rate(v => WorkCodeRegex().IsMatch(v.Trim().ToUpperInvariant())), "Dạng mã công việc");
                }
            case FieldKind.MaterialCode:
                return Of(0.5, Rate(v => !v.Contains(' ') && v.Length is >= 3 and <= 40 && v.Any(char.IsDigit)
                                         && !ctx.ItemCodes.Contains(v.Trim().ToUpperInvariant()) && !DateRegex().IsMatch(v)),
                    "Dạng mã vật tư");
            case FieldKind.MaterialName:
                return Of(0.35, Rate(v => !IsNumber(v) && v.Length >= 3), "Chữ (tên vật tư)");
            case FieldKind.Uom:
                return Of(0.6, Rate(v => v.Trim().Length <= 8 && !v.Any(char.IsDigit) && !v.Contains(' ')), "Đơn vị tính ngắn");
            case FieldKind.Quantity:
                // Báo cáo: cột số lượng kế hoạch chỉ giữ vị trí (điểm thấp) → 1 cột số lượng duy nhất ghép vào thực tế
                return Of(field.Ignored ? 0.12 : 0.3, Rate(IsNumber), "Số (số lượng)");
            case FieldKind.Purpose:
                {
                    // Xưởng hay ghi mục đích riêng (không có trong danh mục): khớp danh mục thì chắc, không thì chữ tự do
                    var known = Rate(v => ctx.PurposeKeys.Contains(TextNormalizer.ToKey(v)));
                    return known >= 0.5
                        ? Of(1, known, "Khớp mục đích sử dụng")
                        : Of(0.2, Rate(v => !IsNumber(v) && !DateRegex().IsMatch(v)), "Chữ tự do (mục đích)");
                }
            default:
                return (0, null);
        }
    }
}