import type {
  WeeklyForm,
  WorkGrid,
  WorkMaterial,
} from "@/modules/workReports/types/workReports";

/**
 * Vẽ bảng vật tư (tab Vật tư) ra ảnh PNG bằng canvas, cùng kiểu ảnh bảng công việc: tiêu đề, hàng tiêu đề cột xanh,
 * dòng tổ/kíp vàng, ô chữ dài tự xuống dòng; không có cột Thao tác. Theo lọc tổ/kíp + ngày sử dụng đang chọn.
 */

type Align = "left" | "center" | "right";

interface MaterialColumn {
  header: string;
  width: number;
  align: Align;
  value: (material: WorkMaterial, tt: number, form: WeeklyForm) => string;
}

export interface MaterialImageOptions {
  /** Tổ/kíp đang lọc; rỗng = mọi tổ/kíp. */
  unitIds: number[];
  /** Khoảng ngày sử dụng "YYYY-MM-DD" (vật tư chưa ghi ngày sử dụng bị ẩn khi lọc). */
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
const MAX_CANVAS_SIDE = 32000;

const COLORS = {
  text: "#1f1f1f",
  muted: "#8c8c8c",
  border: "#bfbfbf",
  headerBg: "#d9e1f2",
  unitBg: "#fff2cc",
  white: "#ffffff",
};

const DASH = "–";

const numberFormat = new Intl.NumberFormat("vi-VN", {
  maximumFractionDigits: 3,
});
const formatNum = (value?: number | null) =>
  value === null || value === undefined ? "" : numberFormat.format(value);

const toDate = (value?: string | null) => {
  if (!value) return "";
  const [year, month, day] = value.slice(0, 10).split("-");
  return `${day}/${month}/${year}`;
};

/** Vật tư có ngày sử dụng trong khoảng lọc (không lọc: mọi vật tư). */
export const materialInRange = (
  material: WorkMaterial,
  range?: [string, string],
) => {
  if (!range) return true;
  const date = material.usageDate?.slice(0, 10);
  return !!date && date >= range[0] && date <= range[1];
};

const columnsOf = (isReport: boolean): MaterialColumn[] => [
  { header: "TT", width: 44, align: "center", value: (_, tt) => String(tt) },
  {
    header: "Mã công việc",
    width: 150,
    align: "center",
    value: (m) => m.workItemCode,
  },
  {
    header: "Mã vật tư",
    width: 120,
    align: "center",
    value: (m) => m.materialCode ?? "",
  },
  {
    header: "Tên vật tư",
    width: 280,
    align: "left",
    value: (m) => m.materialName,
  },
  { header: "ĐVT", width: 64, align: "center", value: (m) => m.uom ?? "" },
  isReport
    ? {
        // Như tab Vật tư: chưa nhập thực tế = số lượng kế hoạch
        header: "Số lượng thực tế",
        width: 90,
        align: "center",
        value: (m) => formatNum(m.actualQuantity ?? m.effectiveActualQuantity),
      }
    : {
        header: "Số lượng KH",
        width: 90,
        align: "center",
        value: (m) => formatNum(m.plannedQuantity),
      },
  {
    header: "KS phụ trách",
    width: 160,
    align: "center",
    value: (m, _, form) =>
      (m.engineerNames ?? form.engineerNames ?? "").split(", ").join("\n"),
  },
  {
    header: "Ngày sử dụng",
    width: 100,
    align: "center",
    value: (m) => toDate(m.usageDate),
  },
  {
    header: "Mục đích",
    width: 90,
    align: "center",
    value: (m) => m.materialPurposeCode ?? "",
  },
  { header: "Ghi chú", width: 220, align: "left", value: (m) => m.note ?? "" },
];

type Row =
  | { kind: "unit"; form: WeeklyForm }
  | { kind: "empty" }
  | { kind: "material"; form: WeeklyForm; material: WorkMaterial; tt: number };

const font = (bold = false, size = FONT_SIZE) =>
  `${bold ? "600 " : ""}${size}px ${FONT_FAMILY}`;

const wrap = (
  ctx: CanvasRenderingContext2D,
  text: string,
  maxWidth: number,
) => {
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
  let top = y + (height - lines.length * LINE_HEIGHT) / 2;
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
  w: number,
  h: number,
) => ctx.strokeRect(x + 0.5, y + 0.5, w, h);

/** Vẽ bảng vật tư theo thứ tự tổ/kíp của lưới; trả về canvas. */
export const renderMaterialImage = (
  grid: WorkGrid,
  materials: WorkMaterial[],
  options: MaterialImageOptions,
): HTMLCanvasElement => {
  const isReport = grid.phase === "REPORT";
  const weekLabel = `Tuần ${String(grid.week.isoWeek).padStart(2, "0")}`;
  const columns = columnsOf(isReport);
  const forms = (grid.forms as WeeklyForm[]).filter(
    (form) =>
      options.unitIds.length === 0 || options.unitIds.includes(form.unitId),
  );

  const rows: Row[] = [];
  for (const form of forms) {
    const list = materials.filter(
      (material) =>
        material.weeklyFormId === form.formId &&
        materialInRange(material, options.dateRange),
    );
    rows.push({ kind: "unit", form });
    if (list.length === 0) rows.push({ kind: "empty" });
    list.forEach((material, index) =>
      rows.push({ kind: "material", form, material, tt: index + 1 }),
    );
  }

  const measure = document.createElement("canvas").getContext("2d")!;
  const tableWidth = columns.reduce((total, column) => total + column.width, 0);
  const lefts: number[] = [];
  columns.forEach((column, index) =>
    lefts.push(
      index === 0 ? MARGIN : lefts[index - 1] + columns[index - 1].width,
    ),
  );

  measure.font = font(true);
  const headerHeight =
    Math.max(
      ...columns.map(
        (c) => wrap(measure, c.header, c.width - PADDING_X * 2).length,
      ),
    ) *
      LINE_HEIGHT +
    PADDING_Y * 2;
  measure.font = font();
  const cellLines = rows.map((row) =>
    row.kind === "material"
      ? columns.map((c) =>
          wrap(
            measure,
            c.value(row.material, row.tt, row.form),
            c.width - PADDING_X * 2,
          ),
        )
      : [],
  );
  const rowHeights = rows.map((row, index) =>
    row.kind === "material"
      ? Math.max(...cellLines[index].map((lines) => lines.length)) *
          LINE_HEIGHT +
        PADDING_Y * 2
      : LINE_HEIGHT + PADDING_Y * 2,
  );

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

  // Tiêu đề
  let y = MARGIN;
  ctx.fillStyle = COLORS.text;
  ctx.font = font(true, 18);
  ctx.textAlign = "left";
  ctx.fillText(
    `${isReport ? "BÁO CÁO VẬT TƯ SỬ DỤNG" : "THỐNG KÊ VẬT TƯ SỬ DỤNG TUẦN TIẾP THEO"} – ${grid.workshopName.toUpperCase()}`,
    MARGIN,
    y + TITLE_HEIGHT / 2,
  );
  y += TITLE_HEIGHT;
  const range = options.dateRange;
  const rangeText = range
    ? `Ngày sử dụng: ${range[0] === range[1] ? toDate(range[0]) : `${toDate(range[0])} – ${toDate(range[1])}`}`
    : `${toDate(grid.week.startDate)} – ${toDate(grid.week.endDate)}`;
  ctx.font = font(false, 13);
  ctx.fillStyle = COLORS.muted;
  ctx.fillText(
    `${weekLabel} · ${rangeText}`,
    MARGIN,
    y + SUBTITLE_HEIGHT / 2 - 4,
  );
  y += SUBTITLE_HEIGHT;

  // Hàng tiêu đề cột
  ctx.font = font(true);
  columns.forEach((column, index) => {
    ctx.fillStyle = COLORS.headerBg;
    ctx.fillRect(lefts[index], y, column.width, headerHeight);
    strokeRect(ctx, lefts[index], y, column.width, headerHeight);
    ctx.fillStyle = COLORS.text;
    drawLines(
      ctx,
      wrap(ctx, column.header, column.width - PADDING_X * 2),
      lefts[index],
      y,
      column.width,
      headerHeight,
      "center",
    );
  });
  y += headerHeight;

  // Thân bảng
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
    } else if (row.kind === "empty") {
      strokeRect(ctx, MARGIN, y, tableWidth, rowHeight);
      ctx.fillStyle = COLORS.muted;
      ctx.font = font();
      ctx.textAlign = "left";
      ctx.fillText("Không có vật tư", MARGIN + PADDING_X, y + rowHeight / 2);
    } else {
      ctx.font = font();
      columns.forEach((column, columnIndex) => {
        strokeRect(ctx, lefts[columnIndex], y, column.width, rowHeight);
        const lines = cellLines[rowIndex][columnIndex];
        const empty = lines.length === 1 && lines[0] === "";
        ctx.fillStyle = empty ? COLORS.muted : COLORS.text;
        drawLines(
          ctx,
          empty ? [DASH] : lines,
          lefts[columnIndex],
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

/** Tên file: "VatTu_BaoCao_<Xưởng>_Tuan49[_<Tổ>][_dd-MM[_dd-MM]].png". */
export const materialImageFileName = (
  grid: WorkGrid,
  options: MaterialImageOptions,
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
    "VatTu",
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
