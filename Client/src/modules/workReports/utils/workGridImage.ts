import type {
  WeeklyForm,
  WorkCategory,
  WorkGrid,
  WorkItemBase,
  WorkPlanItem,
  WorkReportItem,
} from "@/modules/workReports/types/workReports";
import { WHOLE_UNIT_LABEL } from "@/modules/workReports/constants/workReportOptions";
import {
  formatDateRange,
  wholeGroupLabel,
} from "@/modules/workReports/utils/workReportUtils";

/**
 * Vẽ bảng công việc (kế hoạch / báo cáo) ra ảnh PNG bằng canvas, không cần thư viện chụp ảnh.
 * Giống bảng trên web: dòng tổ/kíp (vàng), dòng đầu mục (xanh), các cột (1)–(18) và Tuần; không có cột Thao tác.
 */

type Align = "left" | "center" | "right";

interface ImageColumn {
  key: string;
  /** Tiêu đề cột lá, vd "Số người (8)". */
  header: string;
  /** Tiêu đề gộp phía trên (cột cùng nhóm liền nhau). */
  group?: string;
  width: number;
  align: Align;
  value: (item: WorkItemBase, form: WeeklyForm) => string;
}

export interface WorkGridImageOptions {
  /** Tổ/kíp đang lọc; rỗng = mọi tổ/kíp. */
  unitIds: number[];
  /** Khoảng ngày lọc theo cột (7) "YYYY-MM-DD". */
  dateRange?: [string, string];
}

const FONT_FAMILY = '"Segoe UI", Roboto, Arial, sans-serif';
const FONT_SIZE = 13;
const LINE_HEIGHT = 18;
const PADDING_X = 6;
const PADDING_Y = 5;
const MARGIN = 16;
const TITLE_HEIGHT = 30;
const SUBTITLE_HEIGHT = 22;
/** Giới hạn cạnh canvas của trình duyệt (~32767px): ảnh dài thì giảm độ nét thay vì lỗi. */
const MAX_CANVAS_SIDE = 32000;

const COLORS = {
  text: "#1f1f1f",
  muted: "#8c8c8c",
  border: "#bfbfbf",
  headerBg: "#d9e1f2",
  unitBg: "#fff2cc",
  groupBg: "#ddebf7",
  cancelledBg: "#f5f5f5",
  negative: "#cf1322",
  white: "#ffffff",
};

const DASH = "–";

const numberFormat = new Intl.NumberFormat("vi-VN", {
  maximumFractionDigits: 2,
});
const formatNum = (value?: number | null) =>
  value === null || value === undefined ? "" : numberFormat.format(value);

const toDate = (value: string) => {
  const [year, month, day] = value.slice(0, 10).split("-");
  return `${day}/${month}/${year}`;
};

const workersText = (item: WorkItemBase) => {
  if (item.isWholeUnit) {
    return item.wholeGroups.length > 0
      ? item.wholeGroups.map((group) => wholeGroupLabel(group.name)).join("\n")
      : WHOLE_UNIT_LABEL;
  }
  return item.workers.map((worker) => worker.displayName).join(", ");
};

const engineersText = (item: WorkItemBase, form: WeeklyForm) =>
  item.engineers.length > 0
    ? item.engineers.map((engineer) => engineer.fullName).join(", ")
    : (form.engineerNames ?? "");

const asReport = (item: WorkItemBase) => item as WorkReportItem;
const asPlan = (item: WorkItemBase) => item as WorkPlanItem;

const commonStart = (): ImageColumn[] => [
  {
    key: "tt",
    header: "TT (1)",
    width: 44,
    align: "center",
    value: (item) => (item.tt ? String(item.tt) : ""),
  },
  {
    key: "unit",
    header: "Tổ thực hiện (2)",
    width: 130,
    align: "center",
    value: (_, form) => form.unitName,
  },
  {
    key: "category",
    header: "Công việc thực hiện (3)",
    width: 100,
    align: "center",
    value: (item) => item.categoryCode,
  },
  {
    key: "code",
    header: "Mã công việc (4)",
    width: 130,
    align: "center",
    value: (item) => item.code,
  },
  {
    key: "equipment",
    header: "Equipment (5)",
    width: 120,
    align: "center",
    value: (item) => item.equipmentCode ?? "",
  },
  {
    key: "description",
    header: "Hạng mục công việc (6)",
    width: 300,
    align: "left",
    value: (item) => item.description,
  },
  {
    key: "dates",
    header: "Thời gian thực hiện (7)",
    width: 120,
    align: "center",
    value: (item) => formatDateRange(item.startDate, item.endDate),
  },
  {
    key: "workerCount",
    group: "Nhân sự thực hiện (Người)",
    header: "Số người (8)",
    width: 64,
    align: "center",
    value: (item) => (item.workerCount ? String(item.workerCount) : ""),
  },
  {
    key: "workers",
    group: "Nhân sự thực hiện (Người)",
    header: "Tên người thực hiện (9)",
    width: 190,
    align: "left",
    value: workersText,
  },
  {
    key: "engineers",
    group: "Nhân sự thực hiện (Người)",
    header: "KS phụ trách (10)",
    width: 140,
    align: "center",
    value: engineersText,
  },
];

const commonEnd = (weekLabel: string): ImageColumn[] => [
  {
    key: "note",
    header: "Ghi chú (18)",
    width: 160,
    align: "left",
    value: (item) => item.note ?? "",
  },
  {
    key: "week",
    header: "Tuần",
    width: 70,
    align: "center",
    value: () => weekLabel,
  },
];

const MINUTES_GROUP = "Giờ công thực hiện (phút)";

const planColumns = (weekLabel: string): ImageColumn[] => [
  ...commonStart(),
  {
    key: "planned",
    group: MINUTES_GROUP,
    header: "Theo kế hoạch (11)",
    width: 90,
    align: "right",
    value: (item) => formatNum(asPlan(item).plannedMinutes),
  },
  {
    key: "workPermit",
    header: "GPLV (15)",
    width: 90,
    align: "center",
    value: (item) => asPlan(item).workPermit ?? "",
  },
  {
    key: "fiveS",
    header: "5S (16)",
    width: 90,
    align: "center",
    value: (item) => asPlan(item).fiveS ?? "",
  },
  ...commonEnd(weekLabel),
];

const reportColumns = (weekLabel: string): ImageColumn[] => [
  ...commonStart(),
  {
    key: "planned",
    group: MINUTES_GROUP,
    header: "Theo kế hoạch (11)",
    width: 90,
    align: "right",
    value: (item) => formatNum(asReport(item).plannedMinutes),
  },
  {
    key: "actual",
    group: MINUTES_GROUP,
    header: "Theo thực tế (12)",
    width: 90,
    align: "right",
    value: (item) =>
      asReport(item).isCancelled ? "" : formatNum(asReport(item).actualMinutes),
  },
  {
    key: "diff",
    group: MINUTES_GROUP,
    header: "Chênh lệch (13)",
    width: 90,
    align: "right",
    value: (item) => formatNum(asReport(item).diffMinutes),
  },
  {
    key: "result",
    header: "Kết quả thực hiện (14)",
    width: 90,
    align: "center",
    value: (item) => {
      const percent = asReport(item).resultPercent;
      return percent === null || percent === undefined
        ? ""
        : `${formatNum(percent)}%`;
    },
  },
  {
    key: "workPermit",
    header: "GPLV (15)",
    width: 90,
    align: "center",
    value: (item) => asReport(item).workPermit ?? "",
  },
  {
    key: "fiveS",
    header: "5S (16)",
    width: 90,
    align: "center",
    value: (item) => asReport(item).fiveS ?? "",
  },
  {
    key: "explanation",
    header: "Diễn giải (17)",
    width: 220,
    align: "left",
    value: (item) => {
      const report = asReport(item);
      if (report.isCancelled) {
        return `Hủy${report.cancelReason ? `: ${report.cancelReason}` : ""}`;
      }
      return report.explanation ?? "";
    },
  },
  ...commonEnd(weekLabel),
];

/** Dòng có khoảng ngày giao với khoảng lọc (chuỗi YYYY-MM-DD so theo thứ tự chữ). */
const inRange = (item: WorkItemBase, range?: [string, string]) => {
  if (!range) return true;
  const start = item.startDate.slice(0, 10);
  const end = (item.endDate || item.startDate).slice(0, 10);
  return start <= range[1] && end >= range[0];
};

type Row =
  | { kind: "unit"; form: WeeklyForm }
  | { kind: "group"; category: WorkCategory; count: number }
  | { kind: "item"; form: WeeklyForm; item: WorkItemBase }
  | { kind: "empty" };

/** Dòng ảnh: tổ/kíp → đầu mục (theo thứ tự danh mục) → dòng công việc. Đầu mục trống thì bỏ. */
const buildRows = (grid: WorkGrid, options: WorkGridImageOptions): Row[] => {
  const forms = (grid.forms as WeeklyForm[]).filter(
    (form) =>
      options.unitIds.length === 0 || options.unitIds.includes(form.unitId),
  );
  const rows: Row[] = [];
  for (const form of forms) {
    const items = (form.items as WorkItemBase[]).filter((item) =>
      inRange(item, options.dateRange),
    );
    rows.push({ kind: "unit", form });
    if (items.length === 0) {
      rows.push({ kind: "empty" });
      continue;
    }
    const known = new Set(grid.categories.map((category) => category.id));
    for (const category of grid.categories) {
      const groupItems = items.filter(
        (item) => item.workCategoryId === category.id,
      );
      if (groupItems.length === 0) continue;
      rows.push({ kind: "group", category, count: groupItems.length });
      groupItems.forEach((item) => rows.push({ kind: "item", form, item }));
    }
    // Đầu mục không còn trong danh mục (đã xóa): vẫn in, không để mất dòng
    items
      .filter((item) => !known.has(item.workCategoryId))
      .forEach((item) => rows.push({ kind: "item", form, item }));
  }
  return rows;
};

const font = (bold = false, size = FONT_SIZE) =>
  `${bold ? "600 " : ""}${size}px ${FONT_FAMILY}`;

/** Ngắt dòng theo độ rộng (giữ xuống dòng có sẵn; từ quá dài thì cắt theo ký tự). */
const wrap = (
  ctx: CanvasRenderingContext2D,
  text: string,
  maxWidth: number,
): string[] => {
  if (!text) return [""];
  const lines: string[] = [];
  for (const paragraph of text.split(/\r?\n/)) {
    let line = "";
    for (const word of paragraph.split(/\s+/).filter(Boolean)) {
      const candidate = line ? `${line} ${word}` : word;
      if (ctx.measureText(candidate).width <= maxWidth) {
        line = candidate;
        continue;
      }
      if (line) lines.push(line);
      line = "";
      let chunk = "";
      for (const char of word) {
        if (ctx.measureText(chunk + char).width > maxWidth && chunk) {
          lines.push(chunk);
          chunk = "";
        }
        chunk += char;
      }
      line = chunk;
    }
    lines.push(line);
  }
  return lines;
};

const drawLines = (
  ctx: CanvasRenderingContext2D,
  lines: string[],
  x: number,
  y: number,
  width: number,
  height: number,
  align: Align,
) => {
  const textHeight = lines.length * LINE_HEIGHT;
  let top = y + (height - textHeight) / 2;
  ctx.textAlign = align;
  const textX =
    align === "left"
      ? x + PADDING_X
      : align === "right"
        ? x + width - PADDING_X
        : x + width / 2;
  for (const line of lines) {
    ctx.fillText(line, textX, top + LINE_HEIGHT / 2);
    top += LINE_HEIGHT;
  }
};

const strokeRect = (
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  width: number,
  height: number,
) => {
  ctx.strokeRect(x + 0.5, y + 0.5, width, height);
};

const sum = (values: (number | null | undefined)[]) =>
  values.reduce<number>((total, value) => total + (value ?? 0), 0);

/** Vẽ bảng và trả về canvas (đã nhân độ nét). */
export const renderWorkGridImage = (
  grid: WorkGrid,
  options: WorkGridImageOptions,
): HTMLCanvasElement => {
  const weekLabel = `Tuần ${String(grid.week.isoWeek).padStart(2, "0")}`;
  const isReport = grid.phase === "REPORT";
  const columns = isReport ? reportColumns(weekLabel) : planColumns(weekLabel);
  const rows = buildRows(grid, options);

  const measure = document.createElement("canvas").getContext("2d")!;
  const tableWidth = columns.reduce((total, column) => total + column.width, 0);
  const lefts = columns.reduce<number[]>((acc, _column, index) => {
    acc.push(index === 0 ? MARGIN : acc[index - 1] + columns[index - 1].width);
    return acc;
  }, []);

  // ===== Đo chiều cao =====
  measure.font = font(true);
  const leafHeaderHeight =
    Math.max(
      ...columns.map(
        (column) =>
          wrap(measure, column.header, column.width - PADDING_X * 2).length,
      ),
    ) *
      LINE_HEIGHT +
    PADDING_Y * 2;
  const groupHeaderHeight = LINE_HEIGHT + PADDING_Y * 2;
  const headerHeight = groupHeaderHeight + leafHeaderHeight;

  measure.font = font();
  const cellLines = rows.map((row) =>
    row.kind === "item"
      ? columns.map((column) =>
          wrap(
            measure,
            column.value(row.item, row.form),
            column.width - PADDING_X * 2,
          ),
        )
      : [],
  );
  const rowHeights = rows.map((row, index) => {
    if (row.kind !== "item") return LINE_HEIGHT + PADDING_Y * 2;
    return (
      Math.max(...cellLines[index].map((lines) => lines.length)) * LINE_HEIGHT +
      PADDING_Y * 2
    );
  });

  const subtitle = options.dateRange
    ? `Thời gian thực hiện: ${
        options.dateRange[0] === options.dateRange[1]
          ? toDate(options.dateRange[0])
          : `${toDate(options.dateRange[0])} – ${toDate(options.dateRange[1])}`
      }`
    : `${toDate(grid.week.startDate)} – ${toDate(grid.week.endDate)}`;

  const width = tableWidth + MARGIN * 2;
  const height =
    MARGIN +
    TITLE_HEIGHT +
    SUBTITLE_HEIGHT +
    headerHeight +
    rowHeights.reduce((a, b) => a + b, 0) +
    MARGIN;

  const scale = Math.max(
    1,
    Math.min(2, MAX_CANVAS_SIDE / height, MAX_CANVAS_SIDE / width),
  );
  const canvas = document.createElement("canvas");
  canvas.width = Math.floor(width * scale);
  canvas.height = Math.floor(height * scale);
  const ctx = canvas.getContext("2d")!;
  ctx.scale(scale, scale);
  ctx.textBaseline = "middle";
  ctx.lineWidth = 1;
  ctx.strokeStyle = COLORS.border;

  ctx.fillStyle = COLORS.white;
  ctx.fillRect(0, 0, width, height);

  // ===== Tiêu đề =====
  let y = MARGIN;
  ctx.fillStyle = COLORS.text;
  ctx.font = font(true, 18);
  ctx.textAlign = "left";
  ctx.fillText(grid.title, MARGIN, y + TITLE_HEIGHT / 2);
  y += TITLE_HEIGHT;
  ctx.font = font(false, 13);
  ctx.fillStyle = COLORS.muted;
  ctx.fillText(
    `${grid.workshopName} · ${weekLabel} · ${subtitle}`,
    MARGIN,
    y + SUBTITLE_HEIGHT / 2 - 4,
  );
  y += SUBTITLE_HEIGHT;

  // ===== Tiêu đề cột (2 tầng: cột có nhóm thì nhóm ở trên, không nhóm thì gộp 2 tầng) =====
  ctx.font = font(true);
  let index = 0;
  while (index < columns.length) {
    const column = columns[index];
    const x = lefts[index];
    if (!column.group) {
      ctx.fillStyle = COLORS.headerBg;
      ctx.fillRect(x, y, column.width, headerHeight);
      strokeRect(ctx, x, y, column.width, headerHeight);
      ctx.fillStyle = COLORS.text;
      drawLines(
        ctx,
        wrap(ctx, column.header, column.width - PADDING_X * 2),
        x,
        y,
        column.width,
        headerHeight,
        "center",
      );
      index += 1;
      continue;
    }
    let end = index;
    while (end + 1 < columns.length && columns[end + 1].group === column.group)
      end += 1;
    const groupWidth = sum(
      columns.slice(index, end + 1).map((item) => item.width),
    );
    ctx.fillStyle = COLORS.headerBg;
    ctx.fillRect(x, y, groupWidth, headerHeight);
    strokeRect(ctx, x, y, groupWidth, groupHeaderHeight);
    ctx.fillStyle = COLORS.text;
    drawLines(
      ctx,
      [column.group],
      x,
      y,
      groupWidth,
      groupHeaderHeight,
      "center",
    );
    for (let leaf = index; leaf <= end; leaf += 1) {
      const leafColumn = columns[leaf];
      strokeRect(
        ctx,
        lefts[leaf],
        y + groupHeaderHeight,
        leafColumn.width,
        leafHeaderHeight,
      );
      drawLines(
        ctx,
        wrap(ctx, leafColumn.header, leafColumn.width - PADDING_X * 2),
        lefts[leaf],
        y + groupHeaderHeight,
        leafColumn.width,
        leafHeaderHeight,
        "center",
      );
    }
    index = end + 1;
  }
  y += headerHeight;

  // ===== Thân bảng =====

  rows.forEach((row, rowIndex) => {
    const rowHeight = rowHeights[rowIndex];
    if (row.kind === "unit") {
      ctx.fillStyle = COLORS.unitBg;
      ctx.fillRect(MARGIN, y, tableWidth, rowHeight);
      strokeRect(ctx, MARGIN, y, tableWidth, rowHeight);
      ctx.fillStyle = COLORS.text;
      ctx.font = font(true);
      ctx.textAlign = "left";
      ctx.fillText(
        `${row.form.orderLabel}. ${row.form.unitName}`,
        MARGIN + PADDING_X,
        y + rowHeight / 2,
      );
    } else if (row.kind === "group") {
      ctx.fillStyle = COLORS.groupBg;
      ctx.fillRect(MARGIN, y, tableWidth, rowHeight);
      strokeRect(ctx, MARGIN, y, tableWidth, rowHeight);
      ctx.fillStyle = COLORS.text;
      ctx.font = font(true);
      ctx.textAlign = "left";
      const label = `${row.category.groupLetter}. ${row.category.name}`;
      ctx.fillText(label, MARGIN + PADDING_X, y + rowHeight / 2);
      ctx.font = font();
      ctx.fillStyle = COLORS.muted;
      const labelWidth = (() => {
        ctx.font = font(true);
        const measured = ctx.measureText(label).width;
        ctx.font = font();
        return measured;
      })();
      ctx.fillText(
        ` (${row.category.code}) · ${row.count} dòng`,
        MARGIN + PADDING_X + labelWidth,
        y + rowHeight / 2,
      );
    } else if (row.kind === "empty") {
      strokeRect(ctx, MARGIN, y, tableWidth, rowHeight);
      ctx.fillStyle = COLORS.muted;
      ctx.font = font();
      ctx.textAlign = "left";
      ctx.fillText("Không có công việc", MARGIN + PADDING_X, y + rowHeight / 2);
    } else {
      const cancelled = isReport && asReport(row.item).isCancelled;
      if (cancelled) {
        ctx.fillStyle = COLORS.cancelledBg;
        ctx.fillRect(MARGIN, y, tableWidth, rowHeight);
      }
      ctx.font = font();
      columns.forEach((column, columnIndex) => {
        const x = lefts[columnIndex];
        strokeRect(ctx, x, y, column.width, rowHeight);
        const lines = cellLines[rowIndex][columnIndex];
        const empty = lines.length === 1 && lines[0] === "";
        const negative =
          column.key === "diff" && (asReport(row.item).diffMinutes ?? 0) < 0;
        ctx.fillStyle = cancelled
          ? COLORS.muted
          : negative
            ? COLORS.negative
            : empty
              ? COLORS.muted
              : COLORS.text;
        drawLines(
          ctx,
          empty ? [DASH] : lines,
          x,
          y,
          column.width,
          rowHeight,
          empty ? "center" : column.align,
        );
      });
    }
    y += rowHeight;
  });

  return canvas;
};

/** Tên file: "BaoCao_<Xưởng>_Tuan49[_TenTo][_01-12_03-12].png". */
export const workGridImageFileName = (
  grid: WorkGrid,
  options: WorkGridImageOptions,
) => {
  const slug = (value: string) =>
    value
      .normalize("NFD")
      .replace(/[̀-ͯ]/g, "")
      .replace(/đ/g, "d")
      .replace(/Đ/g, "D")
      .replace(/[^a-zA-Z0-9]+/g, "")
      .slice(0, 40);
  const parts = [
    grid.phase === "REPORT" ? "BaoCao" : "KeHoach",
    slug(grid.workshopName),
    `Tuan${String(grid.week.isoWeek).padStart(2, "0")}`,
  ];
  if (options.unitIds.length === 1) {
    const form = (grid.forms as WeeklyForm[]).find(
      (item) => item.unitId === options.unitIds[0],
    );
    if (form) parts.push(slug(form.unitName));
  }
  if (options.dateRange) {
    const short = (value: string) =>
      `${value.slice(8, 10)}-${value.slice(5, 7)}`;
    parts.push(
      options.dateRange[0] === options.dateRange[1]
        ? short(options.dateRange[0])
        : `${short(options.dateRange[0])}_${short(options.dateRange[1])}`,
    );
  }
  return `${parts.join("_")}.png`;
};
