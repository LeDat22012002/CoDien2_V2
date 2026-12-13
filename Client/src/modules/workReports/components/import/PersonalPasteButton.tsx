import {
  CheckCircleFilled,
  CloseCircleFilled,
  DeleteOutlined,
  MinusCircleFilled,
  SnippetsOutlined,
  WarningOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Badge,
  Button,
  Checkbox,
  ConfigProvider,
  Input,
  InputNumber,
  Modal,
  Popconfirm,
  Radio,
  Segmented,
  Select,
  Space,
  Table,
  Tabs,
  Tooltip,
  Typography,
  type TableColumnsType,
} from "antd";
import {
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type CSSProperties,
  type ReactNode,
} from "react";
import dayjs from "@/shared/utils/dayjs";
import { formatNumber } from "@/shared/utils/format";
import { notify } from "@/shared/utils/notify";
import { useAuthStore } from "@/stores/authStore";
import { PasteColumnStrip } from "@/modules/workReports/components/import/PasteColumnStrip";
import {
  EXCEL_CATEGORY_ROW_CLASS,
  EXCEL_COLORS,
  EXCEL_SHEET_CLASS,
  SHEET_TABLE_THEME,
} from "@/modules/workReports/constants/sheetTable";
import { useQueryClient } from "@tanstack/react-query";
import { httpPost } from "@/shared/api/axiosClient";
import { WORK_REPORT_QUERY_KEYS } from "@/modules/workReports/hooks/useWorkReportQueries";
import type {
  WeeklyForm,
  WorkGrid,
  WorkPlanItem,
  WorkReportItem,
  WorkReportPasteColumn,
  WorkReportPasteConfidence,
  WorkReportPasteField,
  WorkReportRole,
} from "@/modules/workReports/types/workReports";

type PersonalItem = WorkPlanItem | WorkReportItem;

const MANAGER_ROLES: WorkReportRole[] = [
  "ADMIN",
  "WORKSHOP_MANAGER",
  "TEAM_MANAGER",
];
const MAX_PLANNED = 10080;
/** Người thực hiện của dòng nhóm (đội trưởng / phó nhập): gửi engineerIds rỗng = người nhập. */
const GROUP_ASSIGNEE = 0;
const DAILY = "DAILY";
const WEEKDAY_LABELS = ["T2", "T3", "T4", "T5", "T6", "T7", "CN"];

// ---------- Đọc vùng dán ----------

/** Tách vùng copy từ Excel (TSV): ô có xuống dòng / tab / nháy kép được Excel bọc trong "...". */
const splitCells = (text: string): string[][] => {
  const rows: string[][] = [];
  let row: string[] = [];
  let cell = "";
  let quoted = false;
  const source = text.replace(/\r\n?/g, "\n");
  for (let index = 0; index < source.length; index++) {
    const char = source[index];
    if (quoted) {
      if (char === '"' && source[index + 1] === '"') {
        cell += '"';
        index++;
      } else if (char === '"') {
        quoted = false;
      } else {
        cell += char;
      }
    } else if (char === '"' && cell === "") {
      quoted = true;
    } else if (char === "\t") {
      row.push(cell);
      cell = "";
    } else if (char === "\n") {
      row.push(cell);
      rows.push(row);
      row = [];
      cell = "";
    } else {
      cell += char;
    }
  }
  if (cell !== "" || row.length > 0) {
    row.push(cell);
    rows.push(row);
  }
  return rows.map((cells) => cells.map((x) => x.replace(/ /g, " ").trim()));
};

/** So khớp tên / nội dung: bỏ dấu, chữ thường, gộp khoảng trắng. */
const normalize = (value: string) =>
  value
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/đ/g, "d")
    .replace(/Đ/g, "D")
    .toLowerCase()
    .replace(/\s+/g, " ")
    .trim();

/** "Hằng ngày", "Định kỳ hằng ngày", "Hàng tuần"… = việc hằng ngày (T2–T7). */
const isDailyText = (value: string) => /hang|dinh ky/.test(normalize(value));

/** Số: "1.440", "1,440", "1440" → 1440; "=4*60" không đọc được (copy giá trị từ Excel ra số). */
const parseNumber = (value: string): number | undefined => {
  const text = value.replace(/\s/g, "");
  if (!text) return undefined;
  const cleaned = /^\d{1,3}([.,]\d{3})+$/.test(text)
    ? text.replace(/[.,]/g, "")
    : text.replace(",", ".");
  const number = Number(cleaned);
  return Number.isFinite(number) ? number : undefined;
};

/** Kết quả %: "100%" → 100; "1" / "0,9" (ô định dạng % copy ra số thô) → 100 / 90; "90" → 90. */
const parsePercent = (value: string): number | undefined => {
  const text = value.trim();
  if (!text) return undefined;
  const hasPercent = text.endsWith("%");
  const number = parseNumber(text.replace("%", ""));
  if (number === undefined) return undefined;
  return !hasPercent && number <= 1 ? Math.round(number * 100) : number;
};

/** Ngày: "7/12/2026", "07/12/2026", "2026-12-07", "7/12" (năm của tuần) → "YYYY-MM-DD". */
const parseDate = (value: string, year: number): string | undefined => {
  const text = value.trim().split(/[ T]/)[0];
  let match = /^(\d{4})-(\d{1,2})-(\d{1,2})$/.exec(text);
  if (match) {
    const date = dayjs(
      `${match[1]}-${match[2].padStart(2, "0")}-${match[3].padStart(2, "0")}`,
    );
    return date.isValid() ? date.format("YYYY-MM-DD") : undefined;
  }
  match = /^(\d{1,2})[/.-](\d{1,2})(?:[/.-](\d{2,4}))?$/.exec(text);
  if (!match) return undefined;
  const fullYear = match[3]
    ? match[3].length === 2
      ? 2000 + Number(match[3])
      : Number(match[3])
    : year;
  const date = dayjs(
    `${fullYear}-${match[2].padStart(2, "0")}-${match[1].padStart(2, "0")}`,
  );
  return date.isValid() ? date.format("YYYY-MM-DD") : undefined;
};

/** Dòng tiêu đề / số cột / đầu mục (A, B, I, II…) của file mẫu: bỏ qua. */
const isHeaderOrSection = (cells: string[]) => {
  const joined = normalize(cells.join(" "));
  const filled = cells.filter((x) => x).length;
  return (
    /^(a|b|i|ii|iii|iv)$/i.test(cells[0] ?? "") ||
    (joined.includes("nguoi thuc hien") &&
      joined.includes("noi dung cong viec")) ||
    /^\(1\)/.test(cells[0] ?? "") ||
    (filled <= 2 &&
      (joined.startsWith("bao cao cong viec") ||
        joined.startsWith("ke hoach cong viec")))
  );
};

/** Đánh dấu phần của file mẫu: A = báo cáo tuần, B = kế hoạch tuần tiếp theo. */
const partOf = (cells: string[]): "A" | "B" | undefined => {
  // Dòng đầu mục chỉ có 1–2 ô (chữ cái + tên phần); dòng việc có nội dung "báo cáo công việc tuần" không tính
  if (cells.filter((x) => x).length > 2) return undefined;
  const first = (cells[0] ?? "").toUpperCase();
  const joined = normalize(cells.join(" "));
  if (first === "B" || joined.includes("ke hoach cong viec tuan tiep theo"))
    return "B";
  if (first === "A" || joined.includes("bao cao cong viec tuan")) return "A";
  return undefined;
};

// ---------- Nhận cột ----------

/** Cột của file mẫu KHTH; số = số cột (n) của mẫu (dùng cho dải "Cách nhận cột" như dán của xưởng). */
type FieldKey =
  | "tt"
  | "assignee"
  | "description"
  | "start"
  | "end"
  | "planned"
  | "actual"
  | "diff"
  | "percent"
  | "explanation"
  | "note";

const FIELDS: { key: FieldKey; no: number; label: string }[] = [
  { key: "tt", no: 1, label: "(1) TT" },
  { key: "assignee", no: 2, label: "(2) Người thực hiện" },
  { key: "description", no: 3, label: "(3) Nội dung công việc" },
  { key: "start", no: 4, label: "(4) Ngày thực hiện" },
  { key: "end", no: 5, label: "(5) Ngày kết thúc" },
  { key: "planned", no: 6, label: "(6) Theo kế hoạch (phút)" },
  { key: "actual", no: 7, label: "(7) Theo thực tế (phút)" },
  { key: "diff", no: 8, label: "(8) Chênh lệch" },
  { key: "percent", no: 9, label: "(9) Kết quả thực hiện" },
  { key: "explanation", no: 10, label: "(10) Diễn giải" },
  { key: "note", no: 11, label: "(11) Ghi chú" },
];
const FIELD_BY_NO = new Map(FIELDS.map((field) => [field.no, field.key]));
const NO_BY_FIELD = new Map(FIELDS.map((field) => [field.key, field.no]));

/** Nhận cột theo chữ ở hàng tiêu đề (nếu copy kèm tiêu đề). */
const fieldFromHeader = (header: string): FieldKey | undefined => {
  const text = normalize(header);
  if (!text) return undefined;
  if (text === "tt" || text === "stt") return "tt";
  if (text.includes("nguoi thuc hien")) return "assignee";
  if (text.includes("noi dung")) return "description";
  if (text.includes("ngay thuc hien") || text.includes("ngay bat dau"))
    return "start";
  if (text.includes("ngay ket thuc")) return "end";
  if (text.includes("chenh lech")) return "diff";
  if (text.includes("ke hoach")) return "planned";
  if (text.includes("thuc te") && !text.includes("ket qua")) return "actual";
  if (text.includes("ket qua")) return "percent";
  if (text.includes("dien giai")) return "explanation";
  if (text.includes("ghi chu")) return "note";
  return undefined;
};

/** 1 cột dán: trường đã nhận (null = bỏ qua) + độ chắc (như dán của xưởng). */
interface ColumnMap {
  field: FieldKey | null;
  confidence: WorkReportPasteConfidence;
  reason?: string;
}

// ---------- Dòng ----------

/** Mục của báo cáo: I. Công việc cố định / II. Công việc khác; kế hoạch: 1 mục. */
type SectionKey = "FIXED" | "OTHER" | "PLAN";

const CREATE = "create";
const SKIP = "skip";
/** "create" | "skip" | "update:<id dòng đã có>". */
type Choice = string;

/** Giá trị 1 dòng (đọc từ ô dán theo cách nhận cột, rồi người dùng sửa ở bảng xem trước). */
interface Draft {
  /** "formId:employeeId" (employeeId 0 = dòng nhóm); trống = chưa nhận ra người. */
  assigneeKey?: string;
  description: string;
  /** "DAILY" hoặc "YYYY-MM-DD"; trống = chưa đọc được. */
  start?: string;
  end?: string;
  planned?: number;
  actual?: number;
  percent?: number;
  explanation: string;
  note: string;
}

type DraftField = keyof Draft;

interface RawRow {
  key: number;
  line: number;
  cells: string[];
  /** Đầu mục I / II đứng trên dòng (dán cả sheet). */
  marker?: SectionKey;
}

interface Candidate {
  item: PersonalItem;
  score: number;
}

type RowStatus = "NEW" | "UPDATE" | "UNCHANGED" | "ERROR" | "SKIPPED";

interface ReviewedRow {
  key: number;
  line: number;
  draft: Draft;
  rawAssignee: string;
  rawStart: string;
  section: SectionKey;
  choice: Choice;
  form?: WeeklyForm;
  assigneeId?: number;
  candidates: Candidate[];
  item?: PersonalItem;
  /** Báo cáo: cập nhật việc từ kế hoạch (có PlanItemId) → chỉ (7)(9)(10)(11). */
  resultOnly: boolean;
  isGuess: boolean;
  score?: number;
  /** Lỗi theo ô ("general" = lỗi chung của dòng). */
  errors: Partial<Record<DraftField | "general", string[]>>;
  /** Ô khác dữ liệu web (dòng cập nhật). */
  changed: Set<DraftField>;
  status: RowStatus;
}

/** Dòng của bảng xem trước: tiêu đề người (vàng), đầu mục (xanh lá), dòng dữ liệu. */
type SheetRow =
  | { kind: "category"; key: string; label: string; name: string }
  | { kind: "data"; key: string; tt: number; row: ReviewedRow };

/** Độ giống nội dung (0–1): Dice theo từ đã bỏ dấu; nội dung này chứa nội dung kia → tối thiểu 0,8. */
const similarity = (a: string, b: string) => {
  const left = normalize(a);
  const right = normalize(b);
  if (!left || !right) return 0;
  if (left === right) return 1;
  const leftWords = left.split(" ");
  const rightWords = new Set(right.split(" "));
  const common = leftWords.filter((word) => rightWords.has(word)).length;
  const dice = (2 * common) / (leftWords.length + rightWords.size);
  return Math.max(dice, left.includes(right) || right.includes(left) ? 0.8 : 0);
};

/** Tự chọn cập nhật khi giống từ mức này. */
const AUTO_MATCH = 0.6;

const percentText = (score: number) => `${Math.round(score * 100)}%`;

/** Biểu tượng trạng thái như màn xem trước của xưởng (kèm chữ khi rê chuột). */
const STATUS_META: Record<RowStatus, { label: string; icon: ReactNode }> = {
  NEW: { label: "Mới", icon: <CheckCircleFilled className="text-success" /> },
  UPDATE: {
    label: "Sửa",
    icon: <CheckCircleFilled className="text-success" />,
  },
  UNCHANGED: {
    label: "Không đổi",
    icon: <CheckCircleFilled className="text-success opacity-50" />,
  },
  ERROR: { label: "Lỗi", icon: <CloseCircleFilled className="text-error" /> },
  SKIPPED: {
    label: "Bỏ qua",
    icon: <MinusCircleFilled className="text-text-secondary" />,
  },
};

/** Độ rộng cột theo đơn vị ký tự Excel (như file mẫu KHTH) → px. */
const excelPx = (width: number) => Math.round(width * 7 + 10);

/** Modal toàn màn hình như màn xem trước của xưởng (không bo góc; chỉ thân bảng cuộn). */
const FULLSCREEN_MODAL_CLASS = [
  "[&_.ant-modal-wrap]:overflow-hidden!",
  "[&_.ant-modal]:top-0! [&_.ant-modal]:m-0! [&_.ant-modal]:max-w-none! [&_.ant-modal]:p-0! [&_.ant-modal]:h-dvh",
  "[&_.ant-modal-container]:flex [&_.ant-modal-container]:h-dvh [&_.ant-modal-container]:flex-col [&_.ant-modal-container]:rounded-none!",
  "[&_.ant-modal-content]:flex [&_.ant-modal-content]:h-dvh [&_.ant-modal-content]:flex-col [&_.ant-modal-content]:rounded-none!",
  "[&_.ant-modal-header]:shrink-0 [&_.ant-modal-footer]:shrink-0",
  "[&_.ant-modal-body]:flex [&_.ant-modal-body]:min-h-0 [&_.ant-modal-body]:flex-1 [&_.ant-modal-body]:flex-col [&_.ant-modal-body]:overflow-hidden",
  "[&_.ant-table]:rounded-none! [&_.ant-table-container]:rounded-none! [&_.ant-table-title]:rounded-none!",
  "[&_.ant-table-thead>tr>th]:rounded-none!",
].join(" ");

/** Tab sheet ở đáy như Excel (giống màn xem trước của xưởng). */
const SHEET_TABS_CLASS = [
  "flex min-h-0 flex-1 flex-col",
  "[&>.ant-tabs-nav]:mt-1! [&>.ant-tabs-nav]:mb-0!",
  "[&>.ant-tabs-body-holder]:flex [&>.ant-tabs-body-holder]:min-h-0 [&>.ant-tabs-body-holder]:flex-1 [&>.ant-tabs-body-holder]:flex-col",
  "[&>.ant-tabs-body-holder>.ant-tabs-body]:flex [&>.ant-tabs-body-holder>.ant-tabs-body]:min-h-0 [&>.ant-tabs-body-holder>.ant-tabs-body]:flex-1 [&>.ant-tabs-body-holder>.ant-tabs-body]:flex-col",
  "[&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:flex [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:min-h-0 [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:flex-1 [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:flex-col",
  "[&>.ant-tabs-content-holder]:flex [&>.ant-tabs-content-holder]:min-h-0 [&>.ant-tabs-content-holder]:flex-1 [&>.ant-tabs-content-holder]:flex-col",
  "[&>.ant-tabs-content-holder>.ant-tabs-content]:h-full [&_.ant-tabs-tabpane-active]:flex [&_.ant-tabs-tabpane-active]:h-full [&_.ant-tabs-tabpane-active]:flex-col",
  "[&_.ant-tabs-tab]:rounded-none! [&_.ant-tabs-tab]:bg-(--ant-color-fill-tertiary)! [&_.ant-tabs-tab]:px-4!",
  "[&_.ant-tabs-tab-active]:bg-(--ant-color-primary-bg)! [&_.ant-tabs-tab-active]:border-(--ant-color-primary-border)!",
  "[&_.ant-tabs-tab-active_.ant-tabs-tab-btn]:text-(--ant-color-primary)! [&_.ant-tabs-tab-active_.ant-tabs-tab-btn]:font-semibold",
].join(" ");

/** Khung bảng cao hết chỗ còn lại: đo khung trừ tiêu đề sheet + hàng tiêu đề cột → scroll.y (như xưởng). */
const FillTable = ({
  children,
}: {
  children: (scrollY: number) => ReactNode;
}) => {
  const containerRef = useRef<HTMLDivElement>(null);
  const [scrollY, setScrollY] = useState(300);

  useLayoutEffect(() => {
    const container = containerRef.current;
    if (!container) return;
    const fixed = [".ant-table-title", ".ant-table-header", ".ant-table-thead"]
      .slice(0, container.querySelector(".ant-table-header") ? 2 : 3)
      .reduce(
        (sum, selector) =>
          sum +
          (container.querySelector<HTMLElement>(selector)?.offsetHeight ?? 0),
        0,
      );
    const next = Math.max(container.clientHeight - fixed - 2, 120);
    if (next !== scrollY) setScrollY(next);
  });

  useEffect(() => {
    const container = containerRef.current;
    if (!container) return undefined;
    const observer = new ResizeObserver(() =>
      setScrollY((value) => value + 0.001),
    );
    observer.observe(container);
    return () => observer.disconnect();
  }, []);

  return (
    <div ref={containerRef} className="min-h-0 flex-1 overflow-hidden">
      {children(Math.round(scrollY))}
    </div>
  );
};

const LegendSwatch = ({
  style,
  label,
}: {
  style: CSSProperties;
  label: string;
}) => (
  <span className="inline-flex items-center gap-1">
    <span
      className="inline-block h-3.5 w-5 border border-solid"
      style={{ borderColor: EXCEL_COLORS.border, ...style }}
    />
    {label}
  </span>
);

interface PersonalPasteButtonProps {
  grid: WorkGrid;
}

/**
 * Dán từ Excel cho form báo cáo theo cá nhân (nhóm KHTH, 13/12/2026), cùng giao diện / cách làm với dán của xưởng:
 * 1. Dán vùng copy (có / không TT, tiêu đề; cả sheet: báo cáo lấy phần A, kế hoạch lấy phần B) và chọn mục
 *    (báo cáo): I. Công việc cố định hoặc II. Công việc khác.
 * 2. Xem trước toàn màn hình dạng sheet như xưởng: dải "Cách nhận cột" (đoán theo tiêu đề / thứ tự file mẫu, chọn lại
 *    được), bảng 11 cột (1)–(11) có dòng người (vàng), đầu mục I / II (xanh lá); ô xám = tự tính / theo kế hoạch,
 *    ô xanh nhạt = khác web (sẽ lưu), viền đỏ = lỗi. Đoán dòng nào là việc đã có của cùng người, cùng mục (giống ≥ 60%
 *    → cập nhật); dòng giống hệt web tự bỏ qua. Sửa được từng ô, đổi mục và cách xử lý từng dòng (cột Xử lý).
 * 3. Lưu: đúng API thêm / sửa dòng của lưới (Server kiểm tra quyền, khóa, ngày trong tuần như nhập tay).
 * Báo cáo: việc từ kế hoạch chỉ cập nhật (7)(9)(10)(11); thêm vào mục I = việc cố định (isFixed), mục II = phát sinh.
 */
export const PersonalPasteButton = ({ grid }: PersonalPasteButtonProps) => {
  const currentUser = useAuthStore((state) => state.user);
  const myId = currentUser?.employeeId ?? null;
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [text, setText] = useState("");
  const isReport = grid.phase === "REPORT";
  const [targetSection, setTargetSection] = useState<SectionKey>(
    isReport ? "FIXED" : "PLAN",
  );
  const [rawRows, setRawRows] = useState<RawRow[]>();
  const [columnMaps, setColumnMaps] = useState<ColumnMap[]>([]);
  const [samples, setSamples] = useState<
    { sample?: string; header?: string }[]
  >([]);
  const [edits, setEdits] = useState<Record<number, Partial<Draft>>>({});
  /** Dòng người dùng xóa khỏi lần dán (như nút xóa dòng của xưởng). */
  const [removed, setRemoved] = useState<Set<number>>(new Set());
  const [choices, setChoices] = useState<Record<number, Choice>>({});
  const [filter, setFilter] = useState<"all" | "noteworthy">("all");
  const [saving, setSaving] = useState(false);
  const forms = grid.forms as WeeklyForm[];
  const editableForms = forms.filter(
    (form) => form.canEditNow && (form.canCreate || form.canUpdate),
  );

  if (editableForms.length === 0) return null;

  const weekStart = grid.week.startDate.slice(0, 10);
  const weekEnd = grid.week.endDate.slice(0, 10);
  const weekYear = dayjs(weekStart).year();
  const weekDays = Array.from({ length: 7 }, (_, index) => {
    const day = dayjs(weekStart).add(index, "day");
    return {
      value: day.format("YYYY-MM-DD"),
      label: `${WEEKDAY_LABELS[index]} · ${day.format("DD/MM")}`,
    };
  });
  const mapping = columnMaps.map((column) => column.field);

  const isMember = (form: WeeklyForm) =>
    myId != null && form.engineers.some((x) => x.employeeId === myId);
  const isManager = editableForms.some((form) =>
    MANAGER_ROLES.includes(form.role),
  );

  // Người chọn được: KS của các đơn vị + dòng nhóm (tiền tố đơn vị không phân công KS)
  const assigneeOptions = [
    ...forms.flatMap((form) =>
      form.engineers.map((engineer) => ({
        value: `${form.formId}:${engineer.employeeId}`,
        label: engineer.fullName,
      })),
    ),
    ...forms
      .filter((form) => form.engineers.length === 0)
      .map((form) => ({
        value: `${form.formId}:${GROUP_ASSIGNEE}`,
        label: form.codePrefix,
      })),
  ];
  const assigneeLabel = (key?: string) =>
    assigneeOptions.find((x) => x.value === key)?.label;

  const resolveAssignee = (name: string): string | undefined => {
    const key = normalize(name);
    if (!key) return undefined;
    for (const form of forms) {
      const engineer = form.engineers.find(
        (x) => normalize(x.fullName) === key,
      );
      if (engineer) return `${form.formId}:${engineer.employeeId}`;
    }
    const groupForm =
      forms.find(
        (form) =>
          form.engineers.length === 0 && normalize(form.codePrefix) === key,
      ) ?? forms.find((form) => normalize(form.codePrefix) === key);
    return groupForm ? `${groupForm.formId}:${GROUP_ASSIGNEE}` : undefined;
  };

  const parseAssigneeKey = (value?: string) => {
    if (!value) return undefined;
    const [formId, employeeId] = value.split(":").map(Number);
    const form = forms.find((x) => x.formId === formId);
    return form ? { form, assigneeId: employeeId } : undefined;
  };

  const parseDay = (value: string): string | undefined => {
    if (!value) return undefined;
    if (isDailyText(value)) return DAILY;
    return parseDate(value, weekYear);
  };

  /**
   * Đoán cột theo giá trị (không có hàng tiêu đề), như dán của xưởng:
   * - (2) Người: cột có nhiều ô trùng tên KS / tiền tố nhóm nhất.
   * - (4)(5) Ngày: cột ngày (d/m/yyyy) hoặc "Hằng ngày / Định kỳ…"; cột đầu = ngày thực hiện, cột sau = ngày kết thúc.
   * - (1) TT: cột số nguyên nhỏ, đứng trước cột người.
   * - (3) Nội dung: cột chữ dài nhất (không phải người / ngày / số).
   * - Cột số: có "%" hoặc toàn số ≤ 1 → (9) Kết quả; cột bằng hiệu 2 cột số khác → (8) Chênh lệch;
   *   còn lại theo thứ tự: (6) Kế hoạch, (7) Thực tế.
   * - Cột chữ còn lại theo thứ tự: (10) Diễn giải, (11) Ghi chú (kế hoạch: chỉ Ghi chú).
   * Cột đoán theo thứ tự / tỷ lệ khớp thấp → độ chắc LOW (nền vàng ở dải "Cách nhận cột").
   */
  const guessByValues = (rows: RawRow[], columnCount: number): ColumnMap[] => {
    const valuesOf = (index: number) =>
      rows
        .map((row) => (row.cells[index] ?? "").trim())
        .filter((value) => value);
    const ratio = (index: number, test: (value: string) => boolean) => {
      const values = valuesOf(index);
      return values.length === 0
        ? 0
        : values.filter(test).length / values.length;
    };
    const maps: ColumnMap[] = Array.from(
      { length: columnCount },
      (_, index) => ({
        field: null,
        confidence: valuesOf(index).length === 0 ? "EMPTY" : "LOW",
        reason:
          valuesOf(index).length === 0
            ? undefined
            : "Không nhận ra cột, chọn nếu cần.",
      }),
    );
    const free = (index: number) =>
      maps[index].confidence !== "EMPTY" && maps[index].field === null;
    const set = (
      index: number,
      field: FieldKey,
      rate: number,
      reason: string,
    ) =>
      (maps[index] = {
        field,
        confidence: rate >= 0.8 ? "HIGH" : "LOW",
        reason: `${reason} (${Math.round(rate * 100)}% ô khớp).`,
      });
    const indexes = Array.from({ length: columnCount }, (_, index) => index);

    const isDay = (value: string) => !!parseDay(value);
    const isNumber = (value: string) =>
      /^-?[\d.,]+%?$/.test(value.replace(/\s/g, "")) &&
      parseNumber(value.replace("%", "")) !== undefined;

    // (2) Người thực hiện
    const nameRates = indexes.map((index) =>
      ratio(index, (value) => !!resolveAssignee(value)),
    );
    const nameColumn = indexes
      .filter(free)
      .sort((a, b) => nameRates[b] - nameRates[a])[0];
    if (nameColumn !== undefined && nameRates[nameColumn] >= 0.5)
      set(
        nameColumn,
        "assignee",
        nameRates[nameColumn],
        "Ô là tên KS trong nhóm",
      );

    // (4)(5) Ngày
    const dayColumns = indexes.filter(
      (index) => free(index) && ratio(index, isDay) >= 0.6,
    );
    if (dayColumns[0] !== undefined)
      set(
        dayColumns[0],
        "start",
        ratio(dayColumns[0], isDay),
        "Ô là ngày / Hằng ngày",
      );
    if (dayColumns[1] !== undefined)
      set(
        dayColumns[1],
        "end",
        ratio(dayColumns[1], isDay),
        "Ô là ngày / Hằng ngày",
      );

    // (1) TT: số nguyên nhỏ, trước cột người
    const ttColumn = indexes.find(
      (index) =>
        free(index) &&
        (nameColumn === undefined || index < nameColumn) &&
        ratio(index, (value) => /^\d{1,4}$/.test(value)) >= 0.8,
    );
    if (ttColumn !== undefined)
      set(
        ttColumn,
        "tt",
        ratio(ttColumn, (value) => /^\d{1,4}$/.test(value)),
        "Cột số thứ tự",
      );

    // Cột số
    const numberColumns = indexes.filter(
      (index) => free(index) && ratio(index, isNumber) >= 0.7,
    );
    // (9) Kết quả: ưu tiên cột có dấu "%"; không có thì cột toàn tỷ lệ 0–1 có ít nhất 1 ô > 0 (100% copy ra 1, 90% ra 0,9).
    // Cột toàn số 0 (vd chênh lệch) không tính là %.
    const percentSignRate = (index: number) =>
      ratio(index, (value) => value.includes("%"));
    const fractionRate = (index: number) =>
      ratio(index, (value) => {
        const number = parseNumber(value);
        return number !== undefined && number >= 0 && number <= 1;
      });
    const hasPositive = (index: number) =>
      valuesOf(index).some(
        (value) => (parseNumber(value.replace("%", "")) ?? 0) > 0,
      );
    const percentColumn =
      [...numberColumns]
        .filter((index) => percentSignRate(index) >= 0.5)
        .sort((a, b) => percentSignRate(b) - percentSignRate(a))[0] ??
      [...numberColumns]
        .reverse()
        .find((index) => fractionRate(index) >= 0.9 && hasPositive(index));
    if (isReport && percentColumn !== undefined)
      set(
        percentColumn,
        "percent",
        Math.max(percentSignRate(percentColumn), fractionRate(percentColumn)),
        percentSignRate(percentColumn) >= 0.5 ? "Ô có dấu %" : "Ô là tỷ lệ 0–1",
      );
    // Cột phút: bỏ cột % (ô có dấu % không bao giờ là phút)
    let minuteColumns = numberColumns.filter(
      (index) =>
        (index !== percentColumn || !isReport) && percentSignRate(index) < 0.5,
    );
    // (8) Chênh lệch: = hiệu 2 cột số khác ở hầu hết dòng
    if (isReport && minuteColumns.length >= 3) {
      const numberAt = (row: RawRow, index: number) =>
        parseNumber((row.cells[index] ?? "").replace("%", "")) ?? 0;
      // Cột chênh lệch đứng sau 2 cột phút (a < b < cột) và = a − b (hoặc b − a); nhiều cột thỏa → chọn cột số nhỏ nhất
      const fitsDiff = (candidate: number) =>
        minuteColumns.some((a) =>
          minuteColumns.some(
            (b) =>
              a < b &&
              b < candidate &&
              (rows.filter(
                (row) =>
                  Math.abs(
                    numberAt(row, candidate) -
                      (numberAt(row, a) - numberAt(row, b)),
                  ) < 0.01,
              ).length >=
                rows.length * 0.8 ||
                rows.filter(
                  (row) =>
                    Math.abs(
                      numberAt(row, candidate) -
                        (numberAt(row, b) - numberAt(row, a)),
                    ) < 0.01,
                ).length >=
                  rows.length * 0.8),
          ),
        );
      const averageAbs = (index: number) =>
        rows.reduce((sum, row) => sum + Math.abs(numberAt(row, index)), 0) /
        Math.max(rows.length, 1);
      const diffColumn = minuteColumns
        .filter(fitsDiff)
        .sort((x, y) => averageAbs(x) - averageAbs(y))[0];
      if (diffColumn !== undefined) {
        set(diffColumn, "diff", 1, "Bằng hiệu 2 cột phút");
        minuteColumns = minuteColumns.filter((index) => index !== diffColumn);
      }
    }
    const minuteFields: FieldKey[] = isReport
      ? ["planned", "actual"]
      : ["planned"];
    minuteColumns.slice(0, minuteFields.length).forEach((index, order) =>
      // Đúng 2 cột phút (đã tách % và chênh lệch): chắc chắn KH trước, thực tế sau
      set(
        index,
        minuteFields[order],
        order === 0 || minuteColumns.length === minuteFields.length ? 0.8 : 0.6,
        order === 0 ? "Cột phút đầu tiên" : "Cột phút thứ hai",
      ),
    );

    // (3) Nội dung: cột chữ dài nhất
    const averageLength = (index: number) => {
      const values = valuesOf(index);
      return values.length === 0
        ? 0
        : values.reduce((sum, value) => sum + value.length, 0) / values.length;
    };
    const textColumns = indexes.filter(
      (index) => free(index) && ratio(index, isNumber) < 0.5,
    );
    const descriptionColumn = [...textColumns].sort(
      (a, b) => averageLength(b) - averageLength(a),
    )[0];
    if (descriptionColumn !== undefined)
      set(descriptionColumn, "description", 0.8, "Cột chữ dài nhất");

    // (10)(11): cột chữ còn lại sau nội dung, theo thứ tự
    const restFields: FieldKey[] = isReport
      ? ["explanation", "note"]
      : ["note"];
    indexes
      .filter(
        (index) =>
          free(index) &&
          (descriptionColumn === undefined || index > descriptionColumn),
      )
      .slice(0, restFields.length)
      .forEach((index, order) =>
        set(
          index,
          restFields[order],
          0.6,
          "Cột chữ còn lại theo thứ tự file mẫu",
        ),
      );
    return maps;
  };

  // ---------- Bước 1: đọc vùng dán, đoán cột ----------

  const analyze = () => {
    const lines = splitCells(text);
    const hasParts = lines.some((cells) => partOf(cells) !== undefined);
    const wantedPart = isReport ? "A" : "B";
    let part: "A" | "B" | undefined;
    let marker: SectionKey | undefined;
    let header: string[] | undefined;
    const rows: RawRow[] = [];

    lines.forEach((cells, index) => {
      const partMarker = partOf(cells);
      if (partMarker) part = partMarker;
      if (cells.every((x) => !x)) return;
      const joined = normalize(cells.join(" "));
      if (joined.includes("nguoi thuc hien") && joined.includes("noi dung")) {
        header = cells;
        return;
      }
      const filled = cells.filter((x) => x);
      if (filled.length <= 2 && /^(i|ii)$/i.test(cells[0] ?? "")) {
        marker = (cells[0] ?? "").toUpperCase() === "I" ? "FIXED" : "OTHER";
        return;
      }
      if (isHeaderOrSection(cells)) return;
      if (hasParts && part !== wantedPart) return;
      rows.push({
        key: index,
        line: index + 1,
        cells,
        marker: isReport ? marker : undefined,
      });
    });

    if (rows.length === 0) {
      notify.error(
        hasParts
          ? `Không có dòng nào ở phần ${wantedPart} (${isReport ? "báo cáo tuần" : "kế hoạch tuần tiếp theo"}).`
          : "Không đọc được dòng nào. Copy vùng từ cột Người thực hiện (hoặc TT) đến Ghi chú.",
      );
      return;
    }

    const columnCount = Math.max(...rows.map((row) => row.cells.length));
    const columnSample = (index: number) =>
      rows.map((row) => row.cells[index]).find((value) => value);
    let maps: ColumnMap[];
    if (header) {
      maps = Array.from({ length: columnCount }, (_, index) => {
        const field = fieldFromHeader(header![index] ?? "") ?? null;
        return {
          field,
          confidence: !columnSample(index) ? "EMPTY" : field ? "HIGH" : "LOW",
          reason: field
            ? `Theo tiêu đề "${header![index]}".`
            : "Tiêu đề không khớp cột nào của mẫu.",
        };
      });
    } else {
      // Không có tiêu đề: đoán theo giá trị từng cột (như dán của xưởng)
      maps = guessByValues(rows, columnCount);
    }

    setSamples(
      Array.from({ length: columnCount }, (_, index) => ({
        sample: columnSample(index),
        header: header?.[index],
      })),
    );
    setColumnMaps(maps);
    setRawRows(rows);
    setEdits({});
    setRemoved(new Set());
    setChoices({});
    setFilter("all");
  };

  // ---------- Bước 2: dòng theo cách nhận cột + chỉnh sửa ----------

  const cellOf = (row: RawRow, field: FieldKey) => {
    const index = mapping.indexOf(field);
    return index < 0 ? "" : (row.cells[index] ?? "");
  };

  /** Không dán cột người: KS = chính mình, đội trưởng / phó không được phân công = dòng nhóm; quản lý tự chọn. */
  const defaultAssigneeKey = (() => {
    if (isManager) return undefined;
    const ownForm = forms.find((form) => isMember(form) && form.canEditNow);
    if (ownForm) return `${ownForm.formId}:${myId}`;
    const groupForm = forms.find(
      (form) => form.engineers.length === 0 && form.canEditNow,
    );
    return groupForm ? `${groupForm.formId}:${GROUP_ASSIGNEE}` : undefined;
  })();

  const baseDraft = (row: RawRow): Draft => {
    const startText = cellOf(row, "start");
    const endText = cellOf(row, "end");
    const start =
      parseDay(startText) ?? (isDailyText(endText) ? DAILY : undefined);
    const end =
      start === DAILY ? undefined : endText ? parseDay(endText) : start;
    return {
      assigneeKey: mapping.includes("assignee")
        ? resolveAssignee(cellOf(row, "assignee"))
        : defaultAssigneeKey,
      description: cellOf(row, "description"),
      start,
      end: end === DAILY ? undefined : end,
      planned: parseNumber(cellOf(row, "planned")),
      actual: parseNumber(cellOf(row, "actual")),
      percent: parsePercent(cellOf(row, "percent")),
      explanation: cellOf(row, "explanation"),
      note: cellOf(row, "note"),
    };
  };

  const sectionMatches = (item: PersonalItem, section: SectionKey) => {
    if (section === "PLAN") return true;
    const fixed = !(item as WorkReportItem).isUnplanned;
    return section === "FIXED" ? fixed : !fixed;
  };

  const candidatesOf = (draft: Draft, section: SectionKey): Candidate[] => {
    const resolved = parseAssigneeKey(draft.assigneeKey);
    if (!resolved || !draft.description) return [];
    const { form, assigneeId } = resolved;
    return (form.items as PersonalItem[])
      .filter((item) => {
        const engineerId = item.engineers[0]?.employeeId;
        const isGroup =
          engineerId === undefined ||
          !form.engineers.some((x) => x.employeeId === engineerId);
        const sameAssignee =
          assigneeId === GROUP_ASSIGNEE ? isGroup : engineerId === assigneeId;
        return sameAssignee && sectionMatches(item, section);
      })
      .map((item) => ({
        item,
        score: similarity(draft.description, item.description),
      }))
      .sort((a, b) => b.score - a.score);
  };

  /** Giá trị web của dòng đã có (để so ô khác web). */
  const webDraft = (item: PersonalItem, form: WeeklyForm): Draft => {
    const report = item as WorkReportItem;
    const engineerId = item.engineers[0]?.employeeId;
    const isGroup =
      engineerId === undefined ||
      !form.engineers.some((x) => x.employeeId === engineerId);
    const dates = item.workDates?.length ? item.workDates : undefined;
    const start =
      item.dayMode === DAILY
        ? DAILY
        : (dates?.[0] ?? item.startDate).slice(0, 10);
    const end =
      item.dayMode === DAILY
        ? undefined
        : (dates?.[dates.length - 1] ?? item.endDate ?? item.startDate).slice(
            0,
            10,
          );
    return {
      assigneeKey: `${form.formId}:${isGroup ? GROUP_ASSIGNEE : engineerId}`,
      description: item.description,
      start,
      end,
      planned: item.plannedMinutes ?? undefined,
      actual: isReport ? (report.actualMinutes ?? undefined) : undefined,
      percent: isReport ? (report.resultPercent ?? undefined) : undefined,
      explanation: isReport ? (report.explanation ?? "") : "",
      note: item.note ?? "",
    };
  };

  const reviewed: ReviewedRow[] = (() => {
    if (!rawRows) return [];
    const guessedIds = new Set<number>();
    const rows = rawRows
      .filter((raw) => !removed.has(raw.key))
      .map((raw): ReviewedRow => {
        const draft = { ...baseDraft(raw), ...edits[raw.key] };
        // Mục: chọn ở bước dán (dán cả sheet: theo đầu mục I / II bên trên dòng)
        const section: SectionKey = isReport
          ? (raw.marker ?? targetSection)
          : "PLAN";
        const resolved = parseAssigneeKey(draft.assigneeKey);
        const candidates = candidatesOf(draft, section);

        let choice = choices[raw.key];
        if (
          !choice ||
          (choice.startsWith("update:") &&
            !candidates.some((x) => `update:${x.item.id}` === choice))
        ) {
          const best = candidates.find((x) => !guessedIds.has(x.item.id));
          choice =
            best && best.score >= AUTO_MATCH
              ? `update:${best.item.id}`
              : CREATE;
        }
        const candidate = choice.startsWith("update:")
          ? candidates.find((x) => `update:${x.item.id}` === choice)
          : undefined;
        if (candidate) guessedIds.add(candidate.item.id);
        const item = candidate?.item;
        const resultOnly =
          isReport && !!item && (item as WorkReportItem).planItemId != null;

        const errors: ReviewedRow["errors"] = {};
        const add = (field: DraftField | "general", message: string) =>
          (errors[field] = [...(errors[field] ?? []), message]);
        if (choice !== SKIP) {
          const rawAssignee = cellOf(raw, "assignee");
          if (!resolved)
            add(
              "assigneeKey",
              rawAssignee
                ? `Không tìm thấy KS "${rawAssignee}" trong nhóm, chọn lại.`
                : "Chọn người thực hiện.",
            );
          else if (
            !isManager &&
            resolved.assigneeId !==
              (isMember(resolved.form) ? myId : GROUP_ASSIGNEE)
          )
            add("assigneeKey", "Chỉ dán được việc của chính mình.");
          else if (!resolved.form.canEditNow)
            add("general", "Đơn vị của người này đang khóa.");
          else if (!item && !resolved.form.canCreate)
            add("general", "Không có quyền thêm dòng.");
          else if (item && !resolved.form.canUpdate)
            add("general", "Không có quyền sửa dòng.");
          if (!draft.description)
            add("description", "Nhập nội dung công việc.");
          if (!resultOnly) {
            if (!draft.start)
              add(
                "start",
                raw && cellOf(raw, "start")
                  ? `Không đọc được ngày "${cellOf(raw, "start")}".`
                  : "Chọn ngày thực hiện.",
              );
            else if (draft.start !== DAILY) {
              const end = draft.end ?? draft.start;
              if (end < draft.start)
                add("end", "Ngày kết thúc trước ngày thực hiện.");
              else if (draft.start < weekStart || end > weekEnd)
                add("start", "Ngày phải trong tuần đang nhập.");
            }
            if (draft.planned === undefined)
              add("planned", "Nhập giờ kế hoạch (phút).");
            else if (draft.planned <= 0 || draft.planned > MAX_PLANNED)
              add("planned", `Từ 1 đến ${formatNumber(MAX_PLANNED)} phút.`);
          }
          if (isReport) {
            if (draft.actual === undefined)
              add("actual", "Nhập giờ thực tế (phút).");
            else if (draft.actual < 0 || draft.actual > MAX_PLANNED)
              add("actual", "Giờ thực tế không hợp lệ.");
            if (
              draft.percent !== undefined &&
              (draft.percent < 0 || draft.percent > 100)
            )
              add("percent", "Từ 0 đến 100%.");
          }
        }

        // Ô khác web (dòng cập nhật): tô xanh nhạt như xưởng; giống hệt web → Không đổi (tự bỏ qua khi lưu)
        const changed = new Set<DraftField>();
        if (item && resolved) {
          const web = webDraft(item, resolved.form);
          const same: Record<DraftField, boolean> = {
            assigneeKey: web.assigneeKey === draft.assigneeKey,
            description:
              normalize(web.description) === normalize(draft.description),
            start: web.start === draft.start,
            end:
              (web.end ?? web.start) === (draft.end ?? draft.start) ||
              draft.start === DAILY,
            planned: web.planned === draft.planned,
            actual: web.actual === draft.actual,
            percent: (web.percent ?? 100) === (draft.percent ?? 100),
            explanation: (web.explanation || "") === (draft.explanation || ""),
            note: (web.note || "") === (draft.note || ""),
          };
          const editable: DraftField[] = resultOnly
            ? ["actual", "percent", "explanation", "note"]
            : [
                "assigneeKey",
                "description",
                "start",
                "end",
                "planned",
                "actual",
                "percent",
                "explanation",
                "note",
              ];
          editable
            .filter(
              (field) =>
                (isReport ||
                  !["actual", "percent", "explanation"].includes(field)) &&
                !same[field],
            )
            .forEach((field) => changed.add(field));
        }

        const hasErrors = Object.keys(errors).length > 0;
        const status: RowStatus =
          choice === SKIP
            ? "SKIPPED"
            : hasErrors
              ? "ERROR"
              : !item
                ? "NEW"
                : changed.size === 0
                  ? "UNCHANGED"
                  : "UPDATE";

        return {
          key: raw.key,
          line: raw.line,
          draft,
          rawAssignee: cellOf(raw, "assignee"),
          rawStart: cellOf(raw, "start"),
          section,
          choice,
          form: resolved?.form,
          assigneeId: resolved?.assigneeId,
          candidates,
          item,
          resultOnly,
          isGuess: !!candidate && candidate.score < 1,
          score: candidate?.score,
          errors,
          changed,
          status,
        };
      });
    const usedBy = new Map<number, number>();
    for (const row of rows) {
      if (!row.item || row.choice === SKIP) continue;
      const first = usedBy.get(row.item.id);
      if (first === undefined) usedBy.set(row.item.id, row.line);
      else {
        row.errors.general = [
          ...(row.errors.general ?? []),
          `Trùng việc cập nhật với hàng ${first}.`,
        ];
        row.status = "ERROR";
      }
    }
    return rows;
  })();

  const savable = reviewed.filter(
    (row) => row.status === "NEW" || row.status === "UPDATE",
  );
  const count = (status: RowStatus) =>
    reviewed.filter((row) => row.status === status).length;
  const guesses = reviewed.filter(
    (row) => row.isGuess && row.status !== "SKIPPED",
  ).length;
  const isNoteworthy = (row: ReviewedRow) =>
    row.status === "ERROR" ||
    row.status === "UPDATE" ||
    row.status === "NEW" ||
    row.isGuess;

  const edit = (key: number, patch: Partial<Draft>) =>
    setEdits((previous) => ({
      ...previous,
      [key]: { ...previous[key], ...patch },
    }));

  // ---------- Bước 3: lưu ----------

  const buildRequest = (row: ReviewedRow) => {
    const form = row.form!;
    const item = row.item;
    const { draft } = row;
    const engineerIds =
      row.assigneeId === GROUP_ASSIGNEE
        ? item?.engineers[0] &&
          !form.engineers.some(
            (x) => x.employeeId === item.engineers[0].employeeId,
          )
          ? [item.engineers[0].employeeId]
          : []
        : [row.assigneeId!];
    const end = draft.end ?? draft.start!;
    const dayFields =
      row.resultOnly && item
        ? {
            dayMode: item.dayMode ?? null,
            workDates: item.workDates ?? null,
            startDate: item.startDate,
            endDate: item.endDate ?? null,
            plannedMinutes: item.plannedMinutes ?? null,
            description: item.description,
          }
        : draft.start === DAILY
          ? {
              dayMode: "DAILY" as const,
              workDates: null,
              startDate: weekStart,
              endDate: null,
              plannedMinutes: draft.planned ?? null,
              description: draft.description,
            }
          : {
              dayMode: "DATES" as const,
              workDates:
                draft.start === end ? [draft.start!] : [draft.start!, end],
              startDate: draft.start!,
              endDate: end,
              plannedMinutes: draft.planned ?? null,
              description: draft.description,
            };
    return {
      workCategoryId: item?.workCategoryId ?? 0,
      workers: [],
      isWholeUnit: false,
      engineerIds,
      note: draft.note || (row.resultOnly && item ? (item.note ?? null) : null),
      sortOrder: item?.sortOrder ?? null,
      minutesPerDay: null,
      ...dayFields,
    };
  };

  const close = () => {
    setOpen(false);
    setRawRows(undefined);
    setText("");
  };

  /** Lưu cả lần dán trong 1 transaction ở Server (như dán của xưởng): lỗi bất kỳ dòng nào thì không lưu dòng nào. */
  const handleSave = async () => {
    const rows = savable.map((row) => {
      const base = buildRequest(row);
      const rowVersion = row.item?.rowVersion ?? "";
      return {
        line: row.line,
        formId: row.form!.formId,
        itemId: row.item?.id ?? null,
        plan: isReport ? null : { ...base, rowVersion },
        report: isReport
          ? {
              ...base,
              rowVersion,
              actualMinutes: row.draft.actual ?? null,
              resultPercent: row.draft.percent ?? 100,
              explanation: row.draft.explanation || null,
              isFixed: row.section === "FIXED",
            }
          : null,
      };
    });
    setSaving(true);
    try {
      await httpPost("/work-reports/paste/personal-commit", {
        workshopId: grid.workshopId,
        weekId: grid.week.id,
        phase: grid.phase,
        rows,
      });
      await queryClient.invalidateQueries({
        queryKey: WORK_REPORT_QUERY_KEYS.data,
      });
      notify.success(`Đã lưu ${rows.length} dòng.`);
      close();
    } catch (error) {
      // Server báo hàng lỗi đầu tiên; chưa dòng nào được lưu
      notify.apiError(error);
    } finally {
      setSaving(false);
    }
  };

  // ---------- Bảng xem trước dạng sheet ----------

  const sectionTitle = (section: SectionKey) =>
    section === "FIXED"
      ? "Công việc cố định"
      : section === "OTHER"
        ? "Công việc khác"
        : "Công việc kế hoạch tuần";

  const visibleRows =
    filter === "all" ? reviewed : reviewed.filter(isNoteworthy);

  /** Dòng bảng: dòng đầu mục I / II (xanh lá), trong mục xếp theo thứ tự người của nhóm rồi theo hàng dán. */
  const sheetRows: SheetRow[] = (() => {
    const order = assigneeOptions.map((x) => x.value);
    const personIndex = (row: ReviewedRow) => {
      const index = order.indexOf(row.draft.assigneeKey ?? "");
      return index < 0 ? order.length : index;
    };
    const sectionKeys: SectionKey[] = isReport ? ["FIXED", "OTHER"] : ["PLAN"];
    const result: SheetRow[] = [];
    sectionKeys.forEach((section, sectionIndex) => {
      const rows = visibleRows
        .filter((row) => row.section === section)
        .sort((a, b) => personIndex(a) - personIndex(b) || a.line - b.line);
      if (rows.length === 0) return;
      result.push({
        kind: "category",
        key: `c-${section}`,
        label: ["I", "II"][sectionIndex],
        name: sectionTitle(section),
      });
      rows.forEach((row, index) =>
        result.push({ kind: "data", key: `d-${row.key}`, tt: index + 1, row }),
      );
    });
    return result;
  })();

  /** Nền / viền ô như xưởng: xám = tự tính / theo kế hoạch, xanh nhạt = khác web, viền đỏ = lỗi. */
  const cellStyle = (
    row: ReviewedRow,
    field?: DraftField,
    computed?: boolean,
  ): CSSProperties | undefined => {
    if (computed) return { background: EXCEL_COLORS.computed };
    if (!field) return undefined;
    const hasError = row.status !== "SKIPPED" && !!row.errors[field]?.length;
    const locked =
      row.resultOnly &&
      ["assigneeKey", "description", "start", "end", "planned"].includes(field);
    return {
      background: hasError
        ? undefined
        : row.changed.has(field)
          ? EXCEL_COLORS.changed
          : locked
            ? EXCEL_COLORS.computed
            : undefined,
      boxShadow: hasError ? `inset 0 0 0 2px ${EXCEL_COLORS.red}` : undefined,
    };
  };

  const errorText = (row: ReviewedRow, field: DraftField) =>
    row.status !== "SKIPPED" && row.errors[field]?.length ? (
      <div className="mt-0.5 text-left text-xs text-error">
        {row.errors[field]!.join(" ")}
      </div>
    ) : null;

  /** Rê chuột ô khác web: giá trị đang có trên web. */
  const webTip = (
    row: ReviewedRow,
    field: DraftField,
    text?: string | number | null,
  ) =>
    row.changed.has(field)
      ? `Trên web: ${text === undefined || text === null || text === "" ? "(trống)" : text}`
      : undefined;

  const dayLabel = (value?: string) =>
    !value
      ? ""
      : value === DAILY
        ? "Hằng ngày"
        : dayjs(value).format("DD/MM/YYYY");

  /** Định nghĩa cột như file mẫu KHTH (số cột, tiêu đề nhóm / tầng 2, độ rộng Excel). */
  interface ColumnDef {
    no: number;
    group: string;
    sub?: string;
    excelWidth: number;
    left?: boolean;
    field?: DraftField;
    computed?: boolean;
    render: (row: ReviewedRow, tt: number) => ReactNode;
  }

  const locked = (row: ReviewedRow, content: ReactNode) => (
    <Tooltip title="Việc theo kế hoạch: chỉ nhập (7)(9)(10)(11)">
      <span>{content}</span>
    </Tooltip>
  );

  const defs: ColumnDef[] = [
    {
      no: 1,
      group: "TT",
      excelWidth: 7,
      computed: true,
      render: (_, tt) => tt,
    },
    {
      no: 2,
      group: "Người thực hiện",
      excelWidth: 22,
      field: "assigneeKey",
      left: true,
      render: (row) =>
        row.resultOnly ? (
          locked(row, assigneeLabel(row.draft.assigneeKey))
        ) : (
          <Tooltip
            title={webTip(
              row,
              "assigneeKey",
              row.item && row.form
                ? assigneeLabel(webDraft(row.item, row.form).assigneeKey)
                : "",
            )}
          >
            <div>
              <Select
                variant="borderless"
                size="small"
                className="w-full px-0!"
                value={row.draft.assigneeKey}
                placeholder={row.rawAssignee || "Chọn người"}
                options={assigneeOptions}
                showSearch={{ optionFilterProp: "label" }}
                onChange={(value: string) =>
                  edit(row.key, { assigneeKey: value })
                }
              />
              {errorText(row, "assigneeKey")}
            </div>
          </Tooltip>
        ),
    },
    {
      no: 3,
      group: "Nội dung công việc",
      excelWidth: 48,
      field: "description",
      left: true,
      render: (row) =>
        row.resultOnly ? (
          locked(row, row.draft.description)
        ) : (
          <Tooltip title={webTip(row, "description", row.item?.description)}>
            <div>
              <Input.TextArea
                variant="borderless"
                autoSize={{ minRows: 1, maxRows: 4 }}
                className="px-0!"
                value={row.draft.description}
                onChange={(event) =>
                  edit(row.key, { description: event.target.value })
                }
              />
              {errorText(row, "description")}
            </div>
          </Tooltip>
        ),
    },
    {
      no: 4,
      group: "Thời gian thực hiện",
      sub: "Ngày thực hiện",
      excelWidth: 16,
      field: "start",
      render: (row) =>
        row.resultOnly ? (
          locked(row, dayLabel(row.draft.start))
        ) : (
          <Tooltip
            title={webTip(
              row,
              "start",
              row.item && row.form
                ? dayLabel(webDraft(row.item, row.form).start)
                : "",
            )}
          >
            <div>
              <Select
                variant="borderless"
                size="small"
                className="w-full px-0!"
                value={row.draft.start}
                placeholder={row.rawStart || "Chọn"}
                options={[{ value: DAILY, label: "Hằng ngày" }, ...weekDays]}
                onChange={(value: string) =>
                  edit(row.key, {
                    start: value,
                    end:
                      value === DAILY ||
                      (row.draft.end && row.draft.end < value)
                        ? undefined
                        : row.draft.end,
                  })
                }
              />
              {errorText(row, "start")}
            </div>
          </Tooltip>
        ),
    },
    {
      no: 5,
      group: "Thời gian thực hiện",
      sub: "Ngày kết thúc",
      excelWidth: 16,
      field: "end",
      render: (row) =>
        row.resultOnly ? (
          locked(row, dayLabel(row.draft.end ?? row.draft.start))
        ) : row.draft.start === DAILY ? (
          "Hằng ngày"
        ) : (
          <div>
            <Select
              variant="borderless"
              size="small"
              className="w-full px-0!"
              allowClear
              value={
                row.draft.end && row.draft.end !== row.draft.start
                  ? row.draft.end
                  : undefined
              }
              placeholder={
                row.draft.start
                  ? dayjs(row.draft.start).format("DD/MM")
                  : "= ngày TH"
              }
              disabled={!row.draft.start}
              options={weekDays.filter(
                (day) => !row.draft.start || day.value >= row.draft.start,
              )}
              onChange={(value?: string) =>
                edit(row.key, { end: value ?? row.draft.start })
              }
            />
            {errorText(row, "end")}
          </div>
        ),
    },
    {
      no: 6,
      group: "Công việc (phút)",
      sub: "Theo kế hoạch",
      excelWidth: 12,
      field: "planned",
      render: (row) =>
        row.resultOnly ? (
          locked(row, formatNumber(row.item?.plannedMinutes ?? 0))
        ) : (
          <Tooltip title={webTip(row, "planned", row.item?.plannedMinutes)}>
            <div>
              <InputNumber
                variant="borderless"
                size="small"
                className="w-full"
                min={1}
                max={MAX_PLANNED}
                precision={0}
                value={row.draft.planned}
                onChange={(value) =>
                  edit(row.key, { planned: value ?? undefined })
                }
              />
              {errorText(row, "planned")}
            </div>
          </Tooltip>
        ),
    },
    ...(isReport
      ? ([
          {
            no: 7,
            group: "Công việc (phút)",
            sub: "Theo thực tế",
            excelWidth: 12,
            field: "actual",
            render: (row: ReviewedRow) => (
              <Tooltip
                title={webTip(
                  row,
                  "actual",
                  (row.item as WorkReportItem | undefined)?.actualMinutes,
                )}
              >
                <div>
                  <InputNumber
                    variant="borderless"
                    size="small"
                    className="w-full"
                    min={0}
                    max={MAX_PLANNED}
                    precision={0}
                    value={row.draft.actual}
                    onChange={(value) =>
                      edit(row.key, { actual: value ?? undefined })
                    }
                  />
                  {errorText(row, "actual")}
                </div>
              </Tooltip>
            ),
          },
          {
            no: 8,
            group: "Công việc (phút)",
            sub: "Chênh lệch",
            excelWidth: 10,
            computed: true,
            render: (row: ReviewedRow) => {
              const planned = row.resultOnly
                ? row.item?.plannedMinutes
                : row.draft.planned;
              if (planned == null || row.draft.actual === undefined)
                return null;
              const diff = planned - row.draft.actual;
              return (
                <span
                  style={diff < 0 ? { color: EXCEL_COLORS.red } : undefined}
                >
                  {formatNumber(diff)}
                </span>
              );
            },
          },
          {
            no: 9,
            group: "Kết quả thực hiện",
            excelWidth: 11,
            field: "percent",
            render: (row: ReviewedRow) => (
              <Tooltip
                title={webTip(
                  row,
                  "percent",
                  (row.item as WorkReportItem | undefined)?.resultPercent,
                )}
              >
                <div>
                  <InputNumber
                    variant="borderless"
                    size="small"
                    className="w-full"
                    min={0}
                    max={100}
                    precision={0}
                    suffix="%"
                    placeholder="100"
                    value={row.draft.percent}
                    onChange={(value) =>
                      edit(row.key, { percent: value ?? undefined })
                    }
                  />
                  {errorText(row, "percent")}
                </div>
              </Tooltip>
            ),
          },
          {
            no: 10,
            group:
              "Diễn giải (Phương án, biện pháp xử lý, lý do chưa hoàn thành)",
            excelWidth: 28,
            field: "explanation",
            left: true,
            render: (row: ReviewedRow) => (
              <Tooltip
                title={webTip(
                  row,
                  "explanation",
                  (row.item as WorkReportItem | undefined)?.explanation,
                )}
              >
                <div>
                  <Input.TextArea
                    variant="borderless"
                    autoSize={{ minRows: 1, maxRows: 4 }}
                    className="px-0!"
                    value={row.draft.explanation}
                    onChange={(event) =>
                      edit(row.key, { explanation: event.target.value })
                    }
                  />
                </div>
              </Tooltip>
            ),
          },
        ] as ColumnDef[])
      : []),
    {
      no: 11,
      group: "Ghi chú",
      excelWidth: 24,
      field: "note",
      left: true,
      render: (row) => (
        <Tooltip title={webTip(row, "note", row.item?.note)}>
          <div>
            <Input.TextArea
              variant="borderless"
              autoSize={{ minRows: 1, maxRows: 4 }}
              className="px-0!"
              value={row.draft.note}
              onChange={(event) => edit(row.key, { note: event.target.value })}
            />
          </div>
        </Tooltip>
      ),
    },
  ];

  /** Cột như file: tiêu đề nhóm / tầng 2, hàng số cột (n); dòng người / đầu mục gộp từ cột TT. */
  const leaf = (
    def: ColumnDef,
    index: number,
  ): TableColumnsType<SheetRow>[number] => ({
    key: `c${def.no}`,
    title: `(${def.no})`,
    width: excelPx(def.excelWidth),
    align: def.left ? "left" : "center",
    onHeaderCell: () => ({
      className: "!py-0.5 !text-[11px] !text-center italic",
    }),
    onCell: (record) =>
      record.kind !== "data"
        ? {
            colSpan: index === 0 ? 1 : index === 1 ? defs.length - 1 : 0,
            className: index === 1 ? "!text-left" : undefined,
          }
        : { style: cellStyle(record.row, def.field, def.computed) },
    render: (_, record) => {
      if (record.kind !== "data")
        return index === 0 ? record.label : index === 1 ? record.name : null;
      return def.render(record.row, record.tt);
    },
  });

  const dataColumns: TableColumnsType<SheetRow> = (() => {
    const result: TableColumnsType<SheetRow> = [];
    let index = 0;
    while (index < defs.length) {
      const def = defs[index];
      if (!def.sub) {
        result.push({
          key: `g${def.no}`,
          title: def.group,
          onHeaderCell: () => ({ rowSpan: 2 }),
          children: [
            {
              key: `s${def.no}`,
              title: null,
              onHeaderCell: () => ({ rowSpan: 0 }),
              children: [leaf(def, index)],
            },
          ],
        });
        index++;
        continue;
      }
      const start = index;
      const groupDefs: ColumnDef[] = [];
      while (
        index < defs.length &&
        defs[index].sub &&
        defs[index].group === def.group
      ) {
        groupDefs.push(defs[index]);
        index++;
      }
      result.push({
        key: `g${def.no}`,
        title: def.group,
        children: groupDefs.map((groupDef, offset) => ({
          key: `s${groupDef.no}`,
          title: groupDef.sub,
          children: [leaf(groupDef, start + offset)],
        })),
      });
    }
    return result;
  })();

  const columns: TableColumnsType<SheetRow> = [
    {
      title: "Hàng",
      key: "line",
      width: 56,
      fixed: "left",
      align: "center",
      onCell: () => ({ style: { background: EXCEL_COLORS.computed } }),
      render: (_, record) => (record.kind === "data" ? record.row.line : null),
    },
    ...dataColumns,
    {
      title: "Trạng thái",
      key: "status",
      width: 120,
      fixed: "right",
      align: "center",
      render: (_, record) => {
        if (record.kind !== "data") return null;
        const row = record.row;
        const meta = STATUS_META[row.status];
        const notes = [
          meta.label,
          ...Object.values(row.errors).flat(),
          row.isGuess && row.item
            ? `Đoán giống ${percentText(row.score ?? 0)} với việc trên web: "${row.item.description}".`
            : undefined,
        ].filter(Boolean);
        return (
          <Space orientation="vertical" size={2} align="center">
            <Tooltip
              title={notes.map((note) => (
                <div key={note}>{note}</div>
              ))}
            >
              <span
                tabIndex={0}
                role="img"
                aria-label={notes.join(" ")}
                className="inline-flex items-center gap-1 text-lg leading-none"
              >
                {meta.icon}
                {row.isGuess && row.status !== "SKIPPED" && (
                  <WarningOutlined className="text-sm text-warning" />
                )}
              </span>
            </Tooltip>
            <Popconfirm
              title="Xóa dòng này khỏi lần dán?"
              description="Chỉ bỏ khỏi lần dán, không ảnh hưởng dữ liệu web."
              okText="Xóa"
              okButtonProps={{ danger: true }}
              cancelText="Hủy"
              onConfirm={() =>
                setRemoved((previous) => new Set(previous).add(row.key))
              }
            >
              <Button
                type="text"
                size="small"
                danger
                aria-label={`Xóa hàng ${row.line} khỏi lần dán`}
                icon={<DeleteOutlined />}
                disabled={saving}
              />
            </Popconfirm>
            {row.isGuess && row.status !== "SKIPPED" && (
              <span className="text-xs text-warning">
                Đoán {percentText(row.score ?? 0)}
              </span>
            )}
            {row.status === "UNCHANGED" && (
              <span className="text-xs text-text-secondary">
                Đã có trên web
              </span>
            )}
            {/* Dòng khớp việc đã có (cập nhật): tích để vẫn thêm thành dòng mới, như "Vẫn thêm" của xưởng */}
            {(row.item || choices[row.key] === CREATE) && (
              <Tooltip title="Không cập nhật việc đã có, thêm thành dòng mới.">
                <Checkbox
                  checked={choices[row.key] === CREATE}
                  disabled={saving}
                  onChange={(event) =>
                    setChoices((previous) => {
                      const next = { ...previous };
                      if (event.target.checked) next[row.key] = CREATE;
                      else delete next[row.key];
                      return next;
                    })
                  }
                >
                  Vẫn thêm
                </Checkbox>
              </Tooltip>
            )}
          </Space>
        );
      },
    },
  ];

  const scrollX =
    56 + 120 + defs.reduce((total, def) => total + excelPx(def.excelWidth), 0);
  const errorCount = count("ERROR");

  const columnStrip: WorkReportPasteColumn[] = columnMaps.map(
    (column, index) => ({
      index,
      fieldNo: column.field ? NO_BY_FIELD.get(column.field) : null,
      confidence: column.confidence,
      reason: column.reason,
      sample: samples[index]?.sample,
      header: samples[index]?.header,
    }),
  );
  const stripFields: WorkReportPasteField[] = FIELDS.filter(
    (field) =>
      isReport ||
      !["actual", "diff", "percent", "explanation"].includes(field.key),
  ).map((field) => ({ no: field.no, key: field.key, label: field.label }));
  const remap = (next: (number | null)[]) =>
    setColumnMaps((previous) =>
      next.map((fieldNo, index) => {
        const field =
          fieldNo == null ? null : (FIELD_BY_NO.get(fieldNo) ?? null);
        return field === previous[index]?.field
          ? previous[index]
          : { field, confidence: "USER" as const, reason: "Bạn đã chọn." };
      }),
    );

  return (
    <>
      <Tooltip title="Dán vùng copy từ file Excel KHTH">
        <Button icon={<SnippetsOutlined />} onClick={() => setOpen(true)}>
          <span className="max-sm:hidden">Dán từ Excel</span>
        </Button>
      </Tooltip>

      {/* Bước 1: dán vùng copy (cùng bố cục với hộp Dán của xưởng) */}
      <Modal
        open={open && !rawRows}
        title={`Dán công việc từ Excel – ${isReport ? "báo cáo" : "kế hoạch"}`}
        width={760}
        onCancel={close}
        destroyOnHidden
        footer={
          <div className="flex justify-end gap-2">
            <Button onClick={close}>Đóng</Button>
            <Button type="primary" disabled={!text.trim()} onClick={analyze}>
              Xem trước
            </Button>
          </div>
        }
      >
        <div className="flex flex-col gap-3">
          {isReport && (
            <div className="flex flex-col gap-1">
              <Typography.Text strong>Mục</Typography.Text>
              <Radio.Group
                value={targetSection}
                onChange={(event) =>
                  setTargetSection(event.target.value as SectionKey)
                }
                options={[
                  { value: "FIXED", label: "I. Công việc cố định" },
                  { value: "OTHER", label: "II. Công việc khác (phát sinh)" },
                ]}
              />
            </div>
          )}
          <div className="flex flex-col gap-1">
            <Typography.Text strong>Nội dung dán</Typography.Text>
            <Input.TextArea
              aria-label="Nội dung dán từ Excel"
              autoFocus
              rows={10}
              value={text}
              onChange={(event) => setText(event.target.value)}
              className="font-mono text-xs!"
              wrap="off"
            />
            {text.trim() && (
              <Typography.Text type="secondary" className="text-xs">
                {text.trim().split(/\r?\n/).length} dòng ·{" "}
                {Math.max(
                  ...text
                    .trim()
                    .split(/\r?\n/)
                    .map((line) => line.split("\t").length),
                )}{" "}
                cột
              </Typography.Text>
            )}
          </div>
          <Alert
            type="info"
            showIcon
            title={
              <ul className="m-0 list-disc ps-4 text-sm">
                <li>
                  Copy từ <b>file Excel KHTH</b> của đúng tuần +{" "}
                  {isReport ? "báo cáo" : "kế hoạch"} → Ctrl+C → Ctrl+V vào ô
                  trên.
                </li>
              </ul>
            }
          />
        </div>
      </Modal>

      {/* Bước 2: xem trước toàn màn hình như dán của xưởng */}
      <Modal
        open={open && !!rawRows}
        title={`Xem trước dữ liệu dán công việc ${isReport ? "báo cáo" : "kế hoạch"} – ${grid.workshopName}`}
        width="100vw"
        rootClassName={FULLSCREEN_MODAL_CLASS}
        onCancel={saving ? undefined : close}
        mask={{ closable: false }}
        destroyOnHidden
        footer={
          <div className="flex flex-wrap items-center justify-end gap-2">
            <Button disabled={saving} onClick={() => setRawRows(undefined)}>
              Dán lại
            </Button>
            <Button disabled={saving} onClick={close}>
              Đóng
            </Button>
            <Button
              type="primary"
              loading={saving}
              disabled={savable.length === 0}
              onClick={() => void handleSave()}
            >
              Lưu{savable.length > 0 ? ` ${savable.length} dòng` : ""}
            </Button>
          </div>
        }
      >
        <div className="flex shrink-0 flex-col gap-2 pb-2">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <Typography.Text>
              Tuần {grid.week.isoWeek} · Tháng{" "}
              {dayjs(weekStart).format("MM/YYYY")} (
              {dayjs(weekStart).format("DD/MM")} –{" "}
              {dayjs(weekEnd).format("DD/MM/YYYY")})
              <Typography.Text type="secondary">
                {" "}
                · Dán từ Excel
              </Typography.Text>
            </Typography.Text>
            <div className="flex flex-wrap items-center gap-2">
              <Segmented
                value={filter}
                onChange={(value) => setFilter(value as typeof filter)}
                options={[
                  { label: "Tất cả", value: "all" },
                  { label: "Thay đổi / lỗi", value: "noteworthy" },
                ]}
              />
            </div>
          </div>
          <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1">
            <Typography.Text type="secondary">
              Công việc: {count("NEW")} mới, {count("UPDATE")} sửa
              {count("UNCHANGED") > 0 && `, ${count("UNCHANGED")} không đổi`}
              {guesses > 0 && `, ${guesses} đoán (nên xem lại)`}
              {errorCount > 0 && `, ${errorCount} lỗi`}
              {count("SKIPPED") > 0 && `, ${count("SKIPPED")} bỏ qua`}.
            </Typography.Text>
            <Typography.Text
              type="secondary"
              className="flex flex-wrap gap-x-3 text-xs"
            >
              <LegendSwatch
                style={{ background: EXCEL_COLORS.computed }}
                label="Tự tính / theo kế hoạch"
              />
              <LegendSwatch
                style={{ background: EXCEL_COLORS.changed }}
                label="Khác web (sẽ lưu)"
              />
              <LegendSwatch
                style={{ boxShadow: `inset 0 0 0 2px ${EXCEL_COLORS.red}` }}
                label="Lỗi"
              />
              <span className="inline-flex items-center gap-1">
                <WarningOutlined className="text-warning" />
                Đoán việc đã có
              </span>
            </Typography.Text>
          </div>
          <Typography.Text type="secondary" className="text-xs">
            {isReport
              ? `Dán vào mục ${targetSection === "FIXED" ? "I. Công việc cố định" : "II. Công việc khác"} (dán cả sheet: theo đầu mục I / II). Việc theo kế hoạch (đã đồng bộ) chỉ nhập (7)(9)(10)(11). `
              : ""}
            Dòng giống hệt web tự bỏ qua; dòng khớp việc đã có (cùng người, nội
            dung giống) thì cập nhật, tích "Vẫn thêm" để thêm mới; còn lại thêm
            mới. Bấm thùng rác để bỏ dòng khỏi lần dán.
          </Typography.Text>
          {columnStrip.some((column) => column.confidence !== "EMPTY") && (
            <PasteColumnStrip
              columns={columnStrip}
              fields={stripFields}
              disabled={saving}
              onChange={remap}
            />
          )}
        </div>
        <Tabs
          type="card"
          tabPlacement="bottom"
          className={SHEET_TABS_CLASS}
          items={[
            {
              key: "items",
              label: (
                <Badge count={errorCount} size="small" offset={[8, -2]}>
                  <span>{grid.workshopName}</span>
                </Badge>
              ),
              children: (
                <FillTable>
                  {(scrollY) => (
                    <ConfigProvider theme={SHEET_TABLE_THEME}>
                      <Table<SheetRow>
                        rowKey="key"
                        size="small"
                        bordered
                        className={EXCEL_SHEET_CLASS}
                        title={() => (
                          <div className="text-center text-base font-bold uppercase">
                            {grid.title}
                          </div>
                        )}
                        columns={columns}
                        dataSource={sheetRows}
                        pagination={false}
                        tableLayout="fixed"
                        scroll={{ x: scrollX, y: scrollY }}
                        rowClassName={(record) =>
                          record.kind === "category"
                            ? EXCEL_CATEGORY_ROW_CLASS
                            : record.row.status === "SKIPPED" ||
                                record.row.status === "UNCHANGED"
                              ? "opacity-60"
                              : ""
                        }
                        locale={{
                          emptyText:
                            filter === "all"
                              ? "Không có dòng."
                              : "Không có dòng thay đổi / lỗi.",
                        }}
                      />
                    </ConfigProvider>
                  )}
                </FillTable>
              ),
            },
          ]}
        />
      </Modal>
    </>
  );
};
