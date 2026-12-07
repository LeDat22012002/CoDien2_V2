import {
  CheckCircleFilled,
  DeleteOutlined,
  LoadingOutlined,
  CloseCircleFilled,
  ExclamationCircleFilled,
  MinusCircleFilled,
  WarningOutlined,
} from "@ant-design/icons";
import {
  Alert,
  App,
  Badge,
  Button,
  Checkbox,
  ConfigProvider,
  DatePicker,
  Input,
  Modal,
  Popconfirm,
  Segmented,
  Select,
  Space,
  Table,
  Tabs,
  Tag,
  Tooltip,
  Tour,
  Typography,
  type TableColumnsType,
  type TourProps,
} from "antd";
import type { ColumnType } from "antd/es/table";
import {
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type CSSProperties,
  type HTMLAttributes,
  type ReactNode,
} from "react";
import { LoadingOverlay } from "@/shared/components/LoadingOverlay";
import dayjs from "@/shared/utils/dayjs";
import { formatNumber } from "@/shared/utils/format";
import { notify } from "@/shared/utils/notify";
import { WHOLE_UNIT_LABEL } from "@/modules/workReports/constants/workReportOptions";
import {
  EXCEL_CATEGORY_ROW_CLASS,
  EXCEL_COLORS,
  EXCEL_SHEET_CLASS,
  EXCEL_UNIT_ROW_CLASS,
  SHEET_TABLE_THEME,
} from "@/modules/workReports/constants/sheetTable";
import { wholeGroupLabel } from "@/modules/workReports/utils/workReportUtils";
import {
  useCommitWorkReportImport,
  useCommitWorkReportPaste,
  useValidateWorkReportImport,
  useValidateWorkReportPaste,
} from "@/modules/workReports/hooks/useWorkReportQueries";
import { PasteColumnStrip } from "@/modules/workReports/components/import/PasteColumnStrip";
import {
  toTourSteps,
  useWorkReportGuide,
  WORK_REPORT_GUIDES,
} from "@/modules/workReports/components/guide/WorkReportGuide";
import { GUIDE_TARGET } from "@/modules/workReports/constants/workReportGuides";
import type {
  WorkCategory,
  WorkReportImportCounts,
  WorkReportImportForm,
  WorkReportImportItemRow,
  WorkReportImportMaterialRow,
  WorkReportImportPreview,
  WorkReportImportRowBase,
  WorkReportImportStatus,
  WorkReportPasteColumn,
  WorkReportPasteField,
  WorkReportPasteKind,
} from "@/modules/workReports/types/workReports";

/**
 * Trạng thái dòng: đúng (Mới / Sửa / Không đổi) dấu tích xanh, lỗi dấu X đỏ, xung đột dấu ! cam, bỏ qua dấu – xám.
 * Biểu tượng kèm chữ ngắn (không chỉ dựa vào màu); rê chuột xem chi tiết.
 */
const STATUS_META: Record<
  WorkReportImportStatus,
  { label: string; hint: string; icon: ReactNode }
> = {
  NEW: {
    label: "Mới",
    hint: "",
    icon: <CheckCircleFilled className="text-success" />,
  },
  UPDATE: {
    label: "Sửa",
    hint: "",
    icon: <CheckCircleFilled className="text-success" />,
  },
  UNCHANGED: {
    label: "Không đổi",
    hint: "",
    icon: <CheckCircleFilled className="text-success opacity-50" />,
  },
  ERROR: {
    label: "Lỗi",
    hint: "",
    icon: <CloseCircleFilled className="text-error" />,
  },
  CONFLICT: {
    label: "Xung đột",
    hint: "",
    icon: <ExclamationCircleFilled className="text-warning" />,
  },
  SKIPPED: {
    label: "Bỏ qua",
    hint: "",
    icon: <MinusCircleFilled className="text-text-secondary" />,
  },
};

/**
 * Cột như file Excel (WorkReportExcelBuilder): số cột (n), tiêu đề tầng 1 / tầng 2, độ rộng (đơn vị ký tự Excel).
 * Có field = ô nhập; computed = ô tự tính (nền xám như file): TT, Tổ thực hiện, Chênh lệch.
 */
interface SheetColumn<T> {
  no: number;
  /** Tiêu đề cột 1 tầng, hoặc tiêu đề nhóm khi có sub. */
  group: string;
  sub?: string;
  excelWidth: number;
  field?: keyof T & string;
  computed?: "tt" | "unit" | "diff";
  multiline?: boolean;
  /** Chỉ xem. */
  readOnly?: boolean;
  /** Căn trái như file (Hạng mục, Tổ thực hiện, Tên VT); còn lại căn giữa. */
  left?: boolean;
}

const STAFF_GROUP = "Nhân sự thực hiện (Người)";
const MINUTES_GROUP = "Giờ công thực hiện (phút)";

/** Độ rộng cột Excel (ký tự) → px. */
const excelPx = (width: number) => Math.round(width * 7 + 10);

const itemColumnsOf = (
  isPlan: boolean,
): SheetColumn<WorkReportImportItemRow>[] => [
  { no: 1, group: "TT", excelWidth: 7, computed: "tt" },
  {
    no: 2,
    group: "Tổ thực hiện",
    excelWidth: 23.4,
    computed: "unit",
    left: true,
  },
  {
    no: 3,
    group: "Công việc thực hiện",
    excelWidth: 15.4,
    field: "categoryCode",
  },
  { no: 4, group: "Mã công việc", excelWidth: 23, field: "code" },
  { no: 5, group: "Equipment", excelWidth: 27.6, field: "equipment" },
  {
    no: 6,
    group: "Hạng mục công việc",
    excelWidth: 51.3,
    field: "description",
    multiline: true,
    left: true,
  },
  { no: 7, group: "Ngày thực hiện", excelWidth: 17.7, field: "dates" },
  {
    no: 8,
    group: STAFF_GROUP,
    sub: "Số người thực hiện",
    excelWidth: 10.3,
    field: "workerCount",
    // Kế hoạch: (9) trống thì gõ số người (chưa biết ai làm); có tên thì tự đếm (chỉ xem)
    readOnly: !isPlan,
  },
  {
    no: 9,
    group: STAFF_GROUP,
    sub: "Tên người thực hiện",
    excelWidth: 32.1,
    field: "workers",
    multiline: true,
  },
  {
    no: 10,
    group: STAFF_GROUP,
    sub: "Tên KTV phụ trách",
    excelWidth: 20.4,
    field: "engineers",
  },
  ...(isPlan
    ? ([
        // File mẫu phiên bản 3 (30/11/2026): kế hoạch thêm (12) GPLV, (13) 5S; Ghi chú thành (14)
        {
          no: 11,
          group: MINUTES_GROUP,
          sub: "Theo kế hoạch",
          excelWidth: 31.1,
          field: "plannedMinutes",
        },
        { no: 12, group: "GPLV", excelWidth: 12, field: "workPermit" },
        {
          no: 13,
          group: "5S",
          excelWidth: 22.6,
          field: "fiveS",
          multiline: true,
        },
        {
          no: 14,
          group: "Ghi chú",
          excelWidth: 37.4,
          field: "note",
          multiline: true,
          left: true,
        },
      ] as SheetColumn<WorkReportImportItemRow>[])
    : ([
        {
          no: 11,
          group: MINUTES_GROUP,
          sub: "Theo kế hoạch",
          excelWidth: 11,
          field: "plannedMinutes",
        },
        {
          no: 12,
          group: MINUTES_GROUP,
          sub: "Theo thực tế",
          excelWidth: 11,
          field: "actualMinutes",
        },
        {
          no: 13,
          group: MINUTES_GROUP,
          sub: "Chênh lệch",
          excelWidth: 11,
          computed: "diff",
        },
        {
          no: 14,
          group: "Kết quả thực hiện thực tế (%)",
          excelWidth: 15.4,
          field: "resultPercent",
        },
        { no: 15, group: "GPLV", excelWidth: 12, field: "workPermit" },
        {
          no: 16,
          group: "5S",
          excelWidth: 22.6,
          field: "fiveS",
          multiline: true,
        },
        {
          no: 17,
          group:
            "Diễn giải (Phương án, biện pháp xử lý, lý do chưa hoàn thành)",
          excelWidth: 33.6,
          field: "explanation",
          multiline: true,
          left: true,
        },
        {
          no: 18,
          group: "Ghi chú",
          excelWidth: 37.4,
          field: "note",
          multiline: true,
          left: true,
        },
      ] as SheetColumn<WorkReportImportItemRow>[])),
];

/**
 * Sheet VẬT TƯ SỬ DỤNG: số cột (n) như file để đối chiếu. Kế hoạch: Số lượng (kế hoạch); báo cáo: chỉ Số lượng thực tế
 * (cột kế hoạch (6) của file không hiện). KTV phụ trách: đúng chữ trong file / nội dung dán (03/12/2026), không lưu;
 * Server báo lỗi (chặn lưu dòng) nếu có tên không phải KTV của dòng công việc mã CV đó. Mục đích: gõ tự do (khác danh mục
 * thì lưu dạng chữ, Server cảnh báo).
 */
const materialColumnsOf = (
  isPlan: boolean,
): SheetColumn<WorkReportImportMaterialRow>[] => {
  const after = isPlan ? 7 : 8;
  return [
    { no: 1, group: "TT", excelWidth: 6.9, computed: "tt" },
    {
      no: 2,
      group: "Mã công việc",
      excelWidth: 25.3,
      field: "workItemCode",
    },
    { no: 3, group: "Mã VT", excelWidth: 23.4, field: "materialCode" },
    {
      no: 4,
      group: "Tên VT\n(Tên ngắn)",
      excelWidth: 45,
      field: "materialName",
      multiline: true,
      left: true,
    },
    { no: 5, group: "ĐVT", excelWidth: 10.4, field: "uom" },
    isPlan
      ? {
          no: 6,
          group: "Số lượng kế hoạch",
          excelWidth: 12,
          field: "plannedQuantity",
        }
      : {
          no: 7,
          group: "Số lượng thực tế",
          excelWidth: 12,
          field: "actualQuantity",
        },
    {
      no: after,
      group: "KTV phụ trách",
      excelWidth: 20.4,
      field: "engineers",
    },
    {
      no: after + 1,
      group: "Ghi chú",
      excelWidth: 40,
      field: "note",
      multiline: true,
      left: true,
    },
    {
      no: after + 2,
      group: "Ngày sử dụng",
      excelWidth: 16.4,
      field: "usageDate",
    },
    {
      no: after + 3,
      group: "Mục đích sử dụng",
      excelWidth: 16,
      field: "purposeCode",
    },
  ];
};

/**
 * Dòng hiển thị như sheet: dòng tổ/kíp (vàng), dòng đầu mục (xanh lá) — ô (1) nhãn I / A, ô (2) tên gộp tới hết bảng —
 * rồi các dòng dữ liệu (TT đánh lại trong nhóm).
 */
type SheetRow<T> =
  | { kind: "unit" | "category"; key: string; label: string; name: string }
  | { kind: "data"; key: string; row: T; tt: number };

const categoryKey = (code?: string | null) => (code ?? "").trim().toUpperCase();

/** Sheet tổ/kíp: dòng tổ/kíp → từng đầu mục (thứ tự danh mục, như file) → dòng theo thứ tự hàng trong file. */
const itemSheetRows = (
  rows: WorkReportImportItemRow[],
  form: WorkReportImportForm,
  categories: WorkCategory[],
): SheetRow<WorkReportImportItemRow>[] => {
  if (rows.length === 0) return [];
  const byCategory = new Map<string, WorkReportImportItemRow[]>();
  [...rows]
    .sort((a, b) => a.sheetRow - b.sheetRow)
    .forEach((row) => {
      const key = categoryKey(row.categoryCode || row.webValues.categoryCode);
      byCategory.set(key, [...(byCategory.get(key) ?? []), row]);
    });

  const result: SheetRow<WorkReportImportItemRow>[] = [
    {
      kind: "unit",
      key: `unit-${form.formId}`,
      label: form.orderLabel ?? "",
      name: form.unitName,
    },
  ];
  const pushGroup = (
    key: string,
    label: string,
    name: string,
    groupRows: WorkReportImportItemRow[],
  ) => {
    result.push({
      kind: "category",
      key: `cat-${form.formId}-${key}`,
      label,
      name,
    });
    groupRows.forEach((row, index) =>
      result.push({ kind: "data", key: row.key, row, tt: index + 1 }),
    );
  };

  categories.forEach((category) => {
    const key = categoryKey(category.code);
    const groupRows = byCategory.get(key);
    if (!groupRows) return;
    pushGroup(key, category.groupLetter, category.name, groupRows);
    byCategory.delete(key);
  });
  // Mã đầu mục không có trong danh mục (lỗi ở ô (3)) / chưa chọn: nhóm riêng cuối sheet
  byCategory.forEach((groupRows, key) =>
    pushGroup(
      key || "none",
      "?",
      key ? `Đầu mục "${key}" (không có trong danh mục)` : "Chưa chọn đầu mục",
      groupRows,
    ),
  );
  return result;
};

/** Sheet vật tư: mỗi tổ/kíp 1 dòng vàng rồi vật tư của tổ (TT đánh lại trong tổ). */
const materialSheetRows = (
  rows: WorkReportImportMaterialRow[],
  forms: WorkReportImportForm[],
): SheetRow<WorkReportImportMaterialRow>[] => {
  const result: SheetRow<WorkReportImportMaterialRow>[] = [];
  const formIds = [
    ...forms.map((form) => form.formId),
    ...rows.map((row) => row.formId),
  ];
  [...new Set(formIds)].forEach((formId) => {
    const unitRows = rows
      .filter((row) => row.formId === formId)
      .sort((a, b) => a.sheetRow - b.sheetRow);
    if (unitRows.length === 0) return;
    const form = forms.find((x) => x.formId === formId);
    result.push({
      kind: "unit",
      key: `unit-${formId}`,
      label: form?.orderLabel ?? "",
      name: form?.unitName ?? unitRows[0].sheetName,
    });
    unitRows.forEach((row, index) =>
      result.push({ kind: "data", key: row.key, row, tt: index + 1 }),
    );
  });
  return result;
};

/** Số trong ô (vd "1.285", "1285,5", "450") → số; trống / sai → undefined. */
const parseCellNumber = (text?: string | null) => {
  const raw = (text ?? "").replace(/\s/g, "");
  if (!raw) return undefined;
  const normalized = /^-?\d{1,3}(\.\d{3})+(,\d+)?$/.test(raw)
    ? raw.replace(/\./g, "").replace(",", ".")
    : raw.replace(",", ".");
  const value = Number(normalized);
  return Number.isFinite(value) ? value : undefined;
};

/** Giá trị ô (chuỗi) → các mục đã chọn: "Cả tổ", "Cả tổ Lò cao 1, 2" (theo tổ gợi ý) hoặc từng tên. */
const workerValues = (text: string, form?: WorkReportImportForm) => {
  const value = text.trim();
  if (!value) return [];
  if (value.toLowerCase().startsWith(WHOLE_UNIT_LABEL.toLowerCase())) {
    const groups = groupLabels(form).filter((label) =>
      value.toLowerCase().includes(label.toLowerCase()),
    );
    return groups.length > 0 ? groups : [WHOLE_UNIT_LABEL];
  }
  return splitNames(value);
};

/** Nhãn "Cả tổ …" của từng tổ gợi ý (đơn vị gộp nhiều tổ); không có tổ gợi ý = []. */
const groupLabels = (form?: WorkReportImportForm) => [
  ...new Set(
    (form?.members ?? [])
      .filter((member) => member.groupName)
      .map((member) => wholeGroupLabel(member.groupName!)),
  ),
];

/** Số người: "Cả tổ" = nhân viên tổ/kíp (tổ gợi ý: cộng các tổ đã chọn), còn lại = số tên. */
const countWorkers = (values: string[], form?: WorkReportImportForm) => {
  const members = form?.members ?? [];
  if (values.includes(WHOLE_UNIT_LABEL)) return members.length;
  const groups = values.filter((value) => groupLabels(form).includes(value));
  if (groups.length > 0)
    return members.filter(
      (member) =>
        member.groupName && groups.includes(wholeGroupLabel(member.groupName)),
    ).length;
  return values.length;
};

/** Ngày trong ô (7) "dd/MM/yyyy" (hoặc khoảng ngày cũ) → [bắt đầu, kết thúc] dạng yyyy-MM-dd. */
const dateRangeOf = (text?: string | null): [string, string] | undefined => {
  const found = [
    ...(text ?? "").matchAll(/(\d{1,2})\/(\d{1,2})\/(\d{4})/g),
  ].map(
    ([, day, month, year]) =>
      `${year}-${month.padStart(2, "0")}-${day.padStart(2, "0")}`,
  );
  return found.length > 0 ? [found[0], found[found.length - 1]] : undefined;
};

/** Định dạng ngày trong ô như file Excel. */
const CELL_DATE_FORMAT = "DD/MM/YYYY";

/** yyyy-MM-dd → "dd/MM/yyyy" (ghi lại vào ô như gõ tay trong file). */
const cellDateText = (iso: string) => dayjs(iso).format(CELL_DATE_FORMAT);

/**
 * Ô ngày → [bắt đầu, kết thúc] yyyy-MM-dd cho lịch chọn; hiểu cả khoảng thiếu năm ở ngày đầu
 * ("16/11 – 18/11/2026": năm lấy theo ngày cuối).
 */
const pickerRangeOf = (text?: string | null): [string, string] | undefined => {
  const found = [
    ...(text ?? "").matchAll(/(\d{1,2})\/(\d{1,2})(?:\/(\d{4}))?/g),
  ];
  const year = [...found].reverse().find((match) => match[3])?.[3];
  if (found.length === 0 || !year) return undefined;
  const dates = found.map(
    ([, day, month, ofYear]) =>
      `${ofYear ?? year}-${month.padStart(2, "0")}-${day.padStart(2, "0")}`,
  );
  return [dates[0], dates[dates.length - 1]];
};

/** Báo cáo: họ tên nhân viên tổ/kíp vắng (tab Nhân sự tổ) trong ngày của dòng → chữ đỏ ở ô (9). */
const absentNamesOf = (
  form: WorkReportImportForm | undefined,
  dates: string | null | undefined,
) => {
  const range = dateRangeOf(dates);
  if (!form || !range) return new Set<string>();
  return new Set(
    form.members
      .filter((member) =>
        (member.absentDates ?? []).some(
          (date) => date >= range[0] && date <= range[1],
        ),
      )
      .map((member) => member.fullName),
  );
};

/** "A, B" → ["A", "B"]. */
const splitNames = (value: string) =>
  value
    .split(/[,;\n+]/)
    .map((name) => name.trim())
    .filter(Boolean);

/** Dòng cần xem: có thay đổi, lỗi, xung đột, bị bỏ qua (dòng không đổi ẩn khi lọc). */
const isNoteworthy = (row: WorkReportImportRowBase) =>
  row.status !== "UNCHANGED" || row.warnings.length > 0;

const countText = (counts: WorkReportImportCounts) =>
  [
    counts.new && `${counts.new} mới`,
    counts.update && `${counts.update} sửa`,
    counts.error && `${counts.error} lỗi`,
    counts.conflict && `${counts.conflict} xung đột`,
    counts.skipped && `${counts.skipped} bỏ qua`,
    counts.unchanged && `${counts.unchanged} không đổi`,
  ]
    .filter(Boolean)
    .join(" · ") || "Không có dòng";

/**
 * Ô (9) Tên người thực hiện: các thẻ tên xếp liền trên 1 dòng, hết chỗ mới xuống dòng (bỏ lề trái/phải của ô chọn,
 * khoảng cách giữa các thẻ nhỏ) — như chữ trong ô Excel.
 */
const WORKER_SELECT_CLASS = [
  "w-full px-0!",
  "[&_.ant-select-content]:me-0!",
  "[&_.ant-select-content-item]:max-w-full",
].join(" ");

/** Ô chú thích màu (như ô Excel). */
/**
 * Modal toàn màn hình, không bo góc; chỉ thân bảng cuộn (modal không có thanh cuộn).
 * Chuỗi flex: .ant-modal → khung (antd 6: .ant-modal-container, cũ: .ant-modal-content) → .ant-modal-body → Tabs → bảng.
 */
const FULLSCREEN_MODAL_CLASS = [
  "[&_.ant-modal-wrap]:overflow-hidden!",
  "[&_.ant-modal]:top-0! [&_.ant-modal]:m-0! [&_.ant-modal]:max-w-none! [&_.ant-modal]:p-0! [&_.ant-modal]:h-dvh",
  "[&_.ant-modal-container]:flex [&_.ant-modal-container]:h-dvh [&_.ant-modal-container]:flex-col [&_.ant-modal-container]:rounded-none!",
  "[&_.ant-modal-content]:flex [&_.ant-modal-content]:h-dvh [&_.ant-modal-content]:flex-col [&_.ant-modal-content]:rounded-none!",
  "[&_.ant-modal-header]:shrink-0 [&_.ant-modal-footer]:shrink-0",
  "[&_.ant-modal-body]:flex [&_.ant-modal-body]:min-h-0 [&_.ant-modal-body]:flex-1 [&_.ant-modal-body]:flex-col [&_.ant-modal-body]:overflow-hidden",
  // Bảng, nút tab cũng vuông góc
  "[&_.ant-table]:rounded-none! [&_.ant-table-container]:rounded-none! [&_.ant-table-title]:rounded-none!",
  "[&_.ant-table-thead>tr>th]:rounded-none!",
].join(" ");

/**
 * Tab sheet ở đáy (như Excel): cao hết phần còn lại, nội dung tab đang mở là khung flex cho bảng.
 * Tab đang chọn nền xanh nhạt, chữ + viền màu chính, chữ đậm; tab khác nền xám.
 * Tắt hiệu ứng chuyển màu của antd (bảng lớn làm hiệu ứng bị trễ ~1s): đổi màu cùng lúc với đổi bảng.
 */
const SHEET_TABS_CLASS = [
  "flex min-h-0 flex-1 flex-col",
  "[&>.ant-tabs-nav]:mt-1! [&>.ant-tabs-nav]:mb-0!",
  "[&>.ant-tabs-body-holder]:flex [&>.ant-tabs-body-holder]:min-h-0 [&>.ant-tabs-body-holder]:flex-1 [&>.ant-tabs-body-holder]:flex-col",
  "[&>.ant-tabs-body-holder>.ant-tabs-body]:flex [&>.ant-tabs-body-holder>.ant-tabs-body]:min-h-0 [&>.ant-tabs-body-holder>.ant-tabs-body]:flex-1 [&>.ant-tabs-body-holder>.ant-tabs-body]:flex-col",
  "[&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:flex [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:min-h-0 [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:flex-1 [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:flex-col",
  // antd cũ: .ant-tabs-content-holder > .ant-tabs-content > .ant-tabs-tabpane-active
  "[&>.ant-tabs-content-holder]:flex [&>.ant-tabs-content-holder]:min-h-0 [&>.ant-tabs-content-holder]:flex-1 [&>.ant-tabs-content-holder]:flex-col",
  "[&>.ant-tabs-content-holder>.ant-tabs-content]:h-full [&_.ant-tabs-tabpane-active]:flex [&_.ant-tabs-tabpane-active]:h-full [&_.ant-tabs-tabpane-active]:flex-col",
  "[&_.ant-tabs-tab]:rounded-none! [&_.ant-tabs-tab]:bg-(--ant-color-fill-tertiary)! [&_.ant-tabs-tab]:px-4!",
  "[&_.ant-tabs-tab]:transition-none! [&_.ant-tabs-tab-btn]:transition-none!",
  "[&_.ant-tabs-tab-active]:bg-(--ant-color-primary-bg)! [&_.ant-tabs-tab-active]:border-(--ant-color-primary-border)!",
  "[&_.ant-tabs-tab-active_.ant-tabs-tab-btn]:text-(--ant-color-primary)! [&_.ant-tabs-tab-active_.ant-tabs-tab-btn]:font-semibold",
].join(" ");

/**
 * Khung bảng cao hết chỗ còn lại: đo chiều cao khung trừ tiêu đề sheet + hàng tiêu đề cột → scroll.y,
 * để chỉ thân bảng cuộn (đo lại khi đổi cỡ màn hình / mở tab).
 */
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
    // Đổi cỡ khung (đổi cỡ màn hình, tab ẩn → hiện): render lại để đo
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

/** Dán từ Excel: cách ghép cột + đọc lại theo cách ghép người dùng chọn. */
export interface PasteReview {
  kind: WorkReportPasteKind;
  columns: WorkReportPasteColumn[];
  fields: WorkReportPasteField[];
  /** Có cột đoán chưa chắc → hiện dải "Cột dán → Cột mẫu". */
  needsColumnReview: boolean;
  warnings: string[];
  /** Đọc lại nội dung dán với cách ghép cột mới (cha gọi API rồi dựng lại modal). */
  onRemap: (mapping: (number | null)[]) => void;
  /** Đang đọc lại. */
  remapping?: boolean;
}

interface ImportPreviewModalProps {
  /** Kết quả xem trước lần đầu (đổi file → component được dựng lại bằng key). */
  preview: WorkReportImportPreview;
  onClose: () => void;
  /**
   * Dán từ Excel (03/12/2026): chỉ 1 tab (tổ/kíp đang dán hoặc VẬT TƯ), dải ghép cột khi cần; kiểm tra lại / lưu qua
   * API paste/*. Không có = nhập file.
   */
  paste?: PasteReview;
}

/**
 * Bước 3–4 nhập Excel: xem trước theo bố cục file Excel (03/12/2026) — mỗi tổ/kíp 1 sheet (tab dưới như Excel) + VẬT TƯ:
 * tiêu đề sheet, tiêu đề cột 2 tầng nền xanh + hàng số cột (1)…(n), dòng tổ/kíp vàng, dòng đầu mục xanh lá, ô tự tính /
 * theo kế hoạch nền xám, ô phẳng (không khung) như ô Excel.
 * Ô khác web nền xanh nhạt (rê chuột: giá trị web), ô lỗi viền đỏ, ô chỉ xem (dòng báo cáo lấy từ kế hoạch: cột
 * (3)–(11)) không sửa được. Sửa trực tiếp ô → tự kiểm tra lại sau 600ms ngừng gõ. Dòng mới: nút xóa khỏi lần nhập;
 * dòng có sẵn: Bỏ qua; dòng xung đột (web sửa sau khi tải file): Ghi đè. Lưu: chỉ dòng mới / sửa hợp lệ, 1 lần (lỗi giữa
 * chừng thì không lưu gì).
 */
export const ImportPreviewModal = ({
  preview,
  onClose,
  paste,
}: ImportPreviewModalProps) => {
  const { modal } = App.useApp();
  const [data, setData] = useState(preview);
  // Hướng dẫn "Nhập Excel" / "Dán từ Excel" phần 2 (sau phần 1): chờ bảng vẽ xong rồi chỉ vào cột Trạng thái…
  const guide = useWorkReportGuide();
  const guideKey = paste ? "paste-excel" : "import-excel";
  const [guideSteps, setGuideSteps] = useState<TourProps["steps"]>();
  const [guideStep, setGuideStep] = useState(0);
  const startGuide = guide.previewPendingFor(guideKey);
  useEffect(() => {
    if (!startGuide) return;
    // Dựng bước lúc mở (bỏ bước tùy chọn không có trên màn, vd dải chọn cột)
    const timer = window.setTimeout(
      () => setGuideSteps(toTourSteps(WORK_REPORT_GUIDES[guideKey].preview)),
      500,
    );
    return () => window.clearTimeout(timer);
  }, [startGuide, guideKey]);
  const closeGuide = () => {
    setGuideSteps(undefined);
    guide.finishPreview();
  };
  /** Đã sửa sau lần kiểm tra gần nhất (trạng thái / lỗi đang hiện có thể chưa đúng). */
  const [isDirty, setIsDirty] = useState(false);
  // Mặc định xem đủ sheet như file; "Thay đổi / lỗi" để rà nhanh
  const [filter, setFilter] = useState<"noteworthy" | "all">("all");
  // Nhập file / dán từ Excel: cùng logic kiểm tra + lưu ở Server, khác API (dán chỉ cần quyền thêm / sửa)
  const fileValidate = useValidateWorkReportImport();
  const fileCommit = useCommitWorkReportImport();
  const pasteValidate = useValidateWorkReportPaste();
  const pasteCommit = useCommitWorkReportPaste();
  const validateMutation = paste ? pasteValidate : fileValidate;
  const commitMutation = paste ? pasteCommit : fileCommit;
  const isPlan = data.phase === "PLAN";
  const isBusy = commitMutation.isPending;
  const validate = validateMutation.mutateAsync;
  /** Lần sửa gần nhất: kết quả kiểm tra của lần sửa cũ hơn (đã gõ tiếp) bị bỏ. */
  const editVersionRef = useRef(0);

  // Sửa ô / bỏ qua / ghi đè / xóa dòng → tự kiểm tra lại sau 600ms ngừng gõ (không cần bấm nút)
  useEffect(() => {
    if (!isDirty) return undefined;
    const version = ++editVersionRef.current;
    const timer = window.setTimeout(() => {
      validate(data)
        .then((result) => {
          if (version !== editVersionRef.current) return;
          setData((current) => ({
            ...result,
            fileName: current.fileName,
            sourceWeekLabel: current.sourceWeekLabel,
          }));
          setIsDirty(false);
        })
        .catch((error: unknown) => {
          if (version === editVersionRef.current) notify.apiError(error);
        });
    }, 600);
    return () => window.clearTimeout(timer);
  }, [data, isDirty, validate]);

  const formOf = (formId: number) =>
    data.forms.find((form) => form.formId === formId);

  /** Lựa chọn người thực hiện như trên lưới: "Cả tổ" (kèm số người) / "Cả tổ" từng tổ gợi ý, rồi nhân viên tổ/kíp. */
  const workerOptionsOf = (
    formId: number,
    current: string[],
    /** Dòng báo cáo lấy từ kế hoạch: chỉ đổi người, không chọn "Cả tổ". */
    withoutWhole = false,
  ) => {
    const form = formOf(formId);
    const groups = groupLabels(form);
    const wholeOptions = withoutWhole
      ? []
      : groups.length > 0
        ? groups.map((label) => ({
            value: label,
            label: `${label} (${countWorkers([label], form)} người)`,
          }))
        : [
            {
              value: WHOLE_UNIT_LABEL,
              label: `${WHOLE_UNIT_LABEL} (${form?.members.length ?? 0} người)`,
            },
          ];
    const names = [
      ...new Set([
        ...(form?.members ?? []).map((member) => member.fullName),
        ...current,
      ]),
    ].filter((name) => !wholeOptions.some((option) => option.value === name));
    return [
      ...(wholeOptions.length > 0
        ? [{ label: "Cả tổ", options: wholeOptions }]
        : []),
      {
        label: "Nhân viên tổ/kíp (gõ tên khác rồi Enter nếu không có)",
        options: names.map((name) => ({ value: name, label: name })),
      },
    ];
  };

  /** Lựa chọn KTV của tổ/kíp (kèm tên đang ghi trong file để hiện đúng, kể cả tên chưa khớp → Server báo lỗi). */
  const engineerOptionsOf = (formId: number, current: string[]) => {
    const names = [
      ...(
        data.forms.find((form) => form.formId === formId)?.engineers ?? []
      ).map((engineer) => engineer.fullName),
      ...current,
    ];
    return [...new Set(names)].map((name) => ({ value: name, label: name }));
  };

  const patchItem = (key: string, patch: Partial<WorkReportImportItemRow>) => {
    setData((current) => ({
      ...current,
      items: current.items.map((row) =>
        row.key === key ? { ...row, ...patch } : row,
      ),
    }));
    setIsDirty(true);
  };
  const patchMaterial = (
    key: string,
    patch: Partial<WorkReportImportMaterialRow>,
  ) => {
    setData((current) => ({
      ...current,
      materials: current.materials.map((row) =>
        row.key === key ? { ...row, ...patch } : row,
      ),
    }));
    setIsDirty(true);
  };

  /** Xóa dòng mới khỏi lần nhập (dòng có sẵn trên web không xóa ở đây: tích Bỏ qua). */
  const removeItem = (key: string) => {
    setData((current) => ({
      ...current,
      items: current.items.filter((row) => row.key !== key),
    }));
    setIsDirty(true);
  };
  const removeMaterial = (key: string) => {
    setData((current) => ({
      ...current,
      materials: current.materials.filter((row) => row.key !== key),
    }));
    setIsDirty(true);
  };

  const commit = async () => {
    try {
      const result = await commitMutation.mutateAsync(data);
      const parts = [
        result.createdItems && `thêm ${result.createdItems} dòng`,
        result.updatedItems && `sửa ${result.updatedItems} dòng`,
        result.createdMaterials && `thêm ${result.createdMaterials} vật tư`,
        result.updatedMaterials && `sửa ${result.updatedMaterials} vật tư`,
      ].filter(Boolean);
      notify.success(
        `${paste ? "Đã lưu dữ liệu dán" : "Đã nhập Excel"}: ${parts.join(", ") || "không có thay đổi"}.` +
          (result.notSaved ? ` ${result.notSaved} dòng không lưu.` : ""),
      );
      onClose();
    } catch (error) {
      notify.apiError(error);
    }
  };

  const confirmCommit = () => {
    const counts = [data.itemCounts, data.materialCounts];
    const willSave = counts.reduce((sum, x) => sum + x.new + x.update, 0);
    const notSaved = counts.reduce(
      (sum, x) => sum + x.error + x.conflict + x.skipped,
      0,
    );
    modal.confirm({
      title: "Lưu dữ liệu nhập từ Excel?",
      content: (
        <Space orientation="vertical" size={4}>
          {isDirty ? (
            <Typography.Text>
              Bạn đã sửa sau lần kiểm tra gần nhất: hệ thống kiểm tra lại toàn
              bộ khi lưu.
            </Typography.Text>
          ) : (
            <Typography.Text>
              Sẽ lưu {willSave} dòng (mới / sửa).
              {notSaved > 0 &&
                ` ${notSaved} dòng lỗi, xung đột hoặc bỏ qua sẽ không được lưu.`}
            </Typography.Text>
          )}
          <Typography.Text type="secondary">
            Có lỗi khi lưu thì không dòng nào được lưu.
          </Typography.Text>
        </Space>
      ),
      okText: "Lưu",
      cancelText: "Đóng",
      onOk: commit,
    });
  };

  /**
   * Trạng thái 1 ô nhập: giá trị đang hiện (ô chỉ xem: giá trị web sẽ giữ), lỗi, khác web, chỉ xem.
   * (8) Số người: đếm tên ở (9); (9) trống thì số người nhập tay (kế hoạch).
   */
  const cellState = <T extends WorkReportImportRowBase>(
    row: T,
    def: SheetColumn<T>,
  ) => {
    const field = def.field!;
    const namedCount =
      field === "workerCount"
        ? countWorkers(
            workerValues(
              ((row as unknown as WorkReportImportItemRow).workers ?? "") ||
                (row.webValues.workers ?? ""),
              formOf(row.formId),
            ),
            formOf(row.formId),
          )
        : 0;
    const raw =
      field === "workerCount" && namedCount > 0
        ? String(namedCount)
        : ((row[field] as string | null | undefined) ?? "");
    const web = row.webValues[field];
    const isFieldLocked = row.lockedFields.includes(field);
    const isLocked =
      !!def.readOnly ||
      (field === "workerCount" && namedCount > 0) ||
      isFieldLocked ||
      row.skip;
    return {
      value: raw,
      /** Ô chỉ xem: giá trị sẽ giữ (web), file trống thì cũng là web. */
      shown: (isFieldLocked ? web : raw) || raw || web || "",
      web,
      errors: row.errors[field],
      isChanged: row.changedFields.includes(field),
      isFieldLocked,
      isLocked,
    };
  };

  /** Nền / viền ô dữ liệu như Excel: xám = tự tính / chỉ xem, xanh nhạt = khác web, viền đỏ = lỗi. */
  const cellStyle = <T extends WorkReportImportRowBase>(
    row: T,
    def: SheetColumn<T>,
  ): CSSProperties | undefined => {
    if (def.computed) return { background: EXCEL_COLORS.computed };
    const state = cellState(row, def);
    return {
      background: state.errors
        ? undefined
        : state.isChanged
          ? EXCEL_COLORS.changed
          : state.isLocked
            ? EXCEL_COLORS.computed
            : undefined,
      boxShadow: state.errors
        ? `inset 0 0 0 2px ${EXCEL_COLORS.red}`
        : undefined,
    };
  };

  /** Ô tự tính: TT, Tổ thực hiện, (13) Chênh lệch = kế hoạch − thực tế (âm = vượt giờ kế hoạch: chữ đỏ như file). */
  const renderComputed = <T extends WorkReportImportRowBase>(
    record: Extract<SheetRow<T>, { kind: "data" }>,
    def: SheetColumn<T>,
  ) => {
    if (def.computed === "tt") return record.tt;
    if (def.computed === "unit") return formOf(record.row.formId)?.unitName;
    const item = record.row as unknown as WorkReportImportItemRow;
    const shown = (field: "plannedMinutes" | "actualMinutes") =>
      item.lockedFields.includes(field)
        ? item.webValues[field] || item[field]
        : item[field];
    const planned = parseCellNumber(shown("plannedMinutes"));
    const actual = parseCellNumber(shown("actualMinutes"));
    if (planned === undefined || actual === undefined) return null;
    const diff = planned - actual;
    return (
      <span style={diff < 0 ? { color: EXCEL_COLORS.red } : undefined}>
        {formatNumber(diff, 2)}
      </span>
    );
  };

  /** Ô nhập như ô Excel: chỉ xem / đã bỏ qua → chữ; còn lại ô phẳng (không khung) sửa được. */
  const renderCell = <T extends WorkReportImportRowBase>(
    row: T,
    def: SheetColumn<T>,
    onChange: (value: string) => void,
  ) => {
    const state = cellState(row, def);
    const align = def.left ? "text-left" : "text-center";
    const tooltip = [
      state.isChanged && `Trên web: ${state.web || "(trống)"}`,
      state.isFieldLocked && !def.readOnly && "Hợp lệ.",
    ]
      .filter(Boolean)
      .join(" · ");

    const content = state.isLocked ? (
      <div className={`whitespace-pre-line wrap-break-word ${align}`}>
        {state.shown}
      </div>
    ) : def.field === "workers" ? (
      // Người thực hiện như trên lưới: "Cả tổ" và người lẻ loại trừ nhau; gõ tên ngoài danh sách = tên tự do.
      // Báo cáo: người vắng ngày của dòng chữ đỏ (như file); dòng lấy từ kế hoạch chỉ đổi người (không "Cả tổ")
      <Select
        mode="tags"
        variant="borderless"
        aria-label={def.sub ?? def.group}
        // Tên nằm trên 1 dòng, chỉ xuống dòng khi vượt độ rộng cột: thẻ tên gọn, bỏ mũi tên và lề thừa để đủ chỗ
        className={WORKER_SELECT_CLASS}
        suffixIcon={null}
        placeholder="Chọn hoặc gõ tên"
        value={workerValues(state.value, formOf(row.formId))}
        options={workerOptionsOf(
          row.formId,
          workerValues(state.value, formOf(row.formId)),
          !isPlan && row.lockedFields.includes("plannedMinutes"),
        )}
        tagRender={({ label, value: tagValue, closable, onClose }) => {
          const absent = absentNamesOf(
            formOf(row.formId),
            (row as unknown as WorkReportImportItemRow).dates ||
              row.webValues.dates,
          ).has(String(tagValue));
          return (
            <Tag
              closable={closable}
              onClose={onClose}
              title={
                absent ? "Nhân sự vắn vui lòng đổi người khác!" : undefined
              }
              style={
                absent
                  ? { color: EXCEL_COLORS.red, borderColor: EXCEL_COLORS.red }
                  : undefined
              }
              className="m-0! me-0.5! px-1! text-xs! leading-5!"
            >
              {label}
            </Tag>
          );
        }}
        onChange={(next: string[]) => {
          const current = workerValues(state.value, formOf(row.formId));
          const isWhole = (item: string) =>
            item === WHOLE_UNIT_LABEL ||
            groupLabels(formOf(row.formId)).includes(item);
          const added = next.find((item) => !current.includes(item));
          const kept =
            added === undefined
              ? next
              : isWhole(added)
                ? next.filter(
                    (item) =>
                      isWhole(item) &&
                      (added !== WHOLE_UNIT_LABEL || item === added),
                  )
                : next.filter((item) => !isWhole(item));
          onChange(kept.join(", "));
        }}
      />
    ) : def.field === "engineers" ? (
      // KTV: chọn nhiều trong kỹ sư được phân công tổ/kíp + người nhập; dòng công việc trống = người nhập file,
      // vật tư trống = không kiểm tra (KTV theo dòng công việc)
      <Select
        mode="multiple"
        variant="borderless"
        aria-label={def.sub ?? def.group}
        className="w-full"
        placeholder={
          "workItemCode" in row ? "Theo dòng công việc" : "Người nhập"
        }
        value={splitNames(state.value)}
        options={engineerOptionsOf(row.formId, splitNames(state.value))}
        onChange={(names: string[]) => onChange(names.join(", "))}
      />
    ) : def.field === "dates" || def.field === "usageDate" ? (
      // Ngày: chọn trên lịch (không gõ tay), ghi vào ô dạng dd/MM/yyyy như file. Ô cũ ghi khoảng ngày → chọn khoảng
      (() => {
        const range = pickerRangeOf(state.value);
        const isRange = !!range && range[0] !== range[1];
        return isRange ? (
          <DatePicker.RangePicker
            variant="borderless"
            aria-label={def.sub ?? def.group}
            format={CELL_DATE_FORMAT}
            inputReadOnly
            allowClear={false}
            className="w-full px-0!"
            value={[dayjs(range[0]), dayjs(range[1])]}
            onChange={(values) =>
              onChange(
                values?.[0] && values[1]
                  ? values[0].isSame(values[1], "day")
                    ? cellDateText(values[0].format("YYYY-MM-DD"))
                    : `${cellDateText(values[0].format("YYYY-MM-DD"))} - ${cellDateText(values[1].format("YYYY-MM-DD"))}`
                  : "",
              )
            }
          />
        ) : (
          <DatePicker
            variant="borderless"
            aria-label={def.sub ?? def.group}
            format={CELL_DATE_FORMAT}
            inputReadOnly
            placeholder="Chọn ngày"
            className="w-full px-0!"
            value={range ? dayjs(range[0]) : null}
            onChange={(value) =>
              onChange(value ? value.format(CELL_DATE_FORMAT) : "")
            }
          />
        );
      })()
    ) : def.multiline ? (
      <Input.TextArea
        variant="borderless"
        aria-label={def.sub ?? def.group}
        value={state.value}
        className={`!px-0 ${align}`}
        autoSize={{ minRows: 1, maxRows: 4 }}
        onChange={(event) => onChange(event.target.value)}
      />
    ) : (
      <Input
        variant="borderless"
        aria-label={def.sub ?? def.group}
        value={state.value}
        className={`!px-0 ${align}`}
        onChange={(event) => onChange(event.target.value)}
      />
    );

    return (
      <Tooltip title={tooltip || undefined}>
        <div>
          {content}
          {state.errors && (
            <div className="mt-0.5 text-left text-xs text-error">
              {state.errors.join(" ")}
            </div>
          )}
        </div>
      </Tooltip>
    );
  };

  /**
   * Cột như file: tiêu đề 2 tầng (nhóm gộp ngang; cột 1 tầng gộp dọc) + hàng số cột (n) nghiêng. Dòng tổ/kíp / đầu mục:
   * ô (1) nhãn, ô (2) tên gộp tới cột cuối.
   */
  const sheetColumns = <T extends WorkReportImportRowBase>(
    defs: SheetColumn<T>[],
    onChange: (key: string, patch: Partial<T>) => void,
  ): TableColumnsType<SheetRow<T>> => {
    const leaf = (
      def: SheetColumn<T>,
      index: number,
    ): ColumnType<SheetRow<T>> => ({
      key: `c${def.no}`,
      title: `(${def.no})`,
      width: excelPx(def.excelWidth),
      align: def.left ? "left" : "center",
      // Hàng số cột (n) luôn căn giữa (kể cả cột chữ căn trái như Tên VT, Ghi chú, Hạng mục)
      onHeaderCell: () => ({
        className: "!py-0.5 !text-[11px] !text-center italic",
      }),
      onCell: (record) =>
        record.kind !== "data"
          ? {
              colSpan: index === 0 ? 1 : index === 1 ? defs.length - 1 : 0,
              className: index === 1 ? "!text-left" : undefined,
            }
          : { style: cellStyle(record.row, def) },
      render: (_, record) => {
        if (record.kind !== "data")
          return index === 0 ? record.label : index === 1 ? record.name : null;
        if (def.computed) return renderComputed(record, def);
        return renderCell(record.row, def, (value) =>
          onChange(record.row.key, { [def.field!]: value } as Partial<T>),
        );
      },
    });

    const hasSub = defs.some((def) => def.sub);
    const result: TableColumnsType<SheetRow<T>> = [];
    let index = 0;
    while (index < defs.length) {
      const def = defs[index];
      if (!def.sub) {
        const column = leaf(def, index);
        result.push(
          hasSub
            ? {
                // Cột 1 tầng: tiêu đề gộp 2 hàng (hàng nhóm + hàng tầng 2), hàng tầng 2 của cột này ẩn
                key: `g${def.no}`,
                title: def.group,
                onHeaderCell: () => ({ rowSpan: 2 }),
                children: [
                  {
                    key: `s${def.no}`,
                    title: null,
                    onHeaderCell: () => ({ rowSpan: 0 }),
                    children: [column],
                  },
                ],
              }
            : { key: `g${def.no}`, title: def.group, children: [column] },
        );
        index++;
        continue;
      }

      const start = index;
      const groupDefs: SheetColumn<T>[] = [];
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
  };

  /** Cột đầu: hàng trong file (ghim trái, nền xám như số hàng của Excel). */
  const rowNumberColumn = <
    T extends WorkReportImportRowBase,
  >(): TableColumnsType<SheetRow<T>>[number] => ({
    title: "Hàng",
    key: "sheetRow",
    width: 56,
    fixed: "left",
    align: "center",
    onCell: () => ({ style: { background: EXCEL_COLORS.computed } }),
    render: (_, record) =>
      record.kind === "data" ? record.row.sheetRow : null,
  });

  /**
   * Cột cuối (ghim phải): trạng thái (tích xanh / X đỏ / ! cam / – xám, rê chuột xem lý do, cảnh báo) và lựa chọn:
   * "Bỏ qua" = không lưu dòng này (vd dòng lỗi không cần nhập); dòng xung đột có thêm "Ghi đè".
   */
  const statusColumn = <T extends WorkReportImportRowBase>(
    patch: (key: string, value: Partial<T>) => void,
    remove: (key: string) => void,
  ): TableColumnsType<SheetRow<T>>[number] => ({
    title: "Trạng thái",
    key: "status",
    width: 120,
    fixed: "right",
    onHeaderCell: () =>
      ({
        "data-tour": GUIDE_TARGET.importStatus,
      }) as HTMLAttributes<HTMLElement>,
    align: "center",
    render: (_, record) => {
      if (record.kind !== "data") return null;
      const row = record.row;
      const meta = STATUS_META[row.status] ?? STATUS_META.UNCHANGED;
      const errorText = Object.values(row.errors).flat();
      const notes = [
        meta.hint,
        row.message,
        ...errorText,
        ...row.warnings,
      ].filter(Boolean);
      return (
        <Space orientation="vertical" size={2} align="center">
          <span className="inline-flex items-center gap-1">
            <Tooltip
              title={
                notes.length > 0
                  ? notes.map((note) => <div key={note}>{note}</div>)
                  : undefined
              }
            >
              <span
                tabIndex={0}
                role="img"
                aria-label={`${meta.label}: ${notes.join(" ")}`}
                className="inline-flex  items-center gap-1 text-lg leading-none"
              >
                {meta.icon}
                {row.warnings.length > 0 && (
                  <WarningOutlined className="text-sm text-warning" />
                )}
              </span>
            </Tooltip>
            {row.id == null && !row.isDuplicate && !row.forceAdd && (
              <Popconfirm
                title="Xóa dòng này khỏi lần nhập?"
                description="Chỉ bỏ khỏi file đang nhập, không ảnh hưởng dữ liệu web."
                okText="Xóa"
                okButtonProps={{ danger: true }}
                cancelText="Hủy"
                onConfirm={() => remove(row.key)}
              >
                <Button
                  type="text"
                  size="small"
                  danger
                  aria-label={`Xóa dòng ${row.sheetRow} khỏi lần nhập`}
                  icon={<DeleteOutlined />}
                  disabled={isBusy}
                />
              </Popconfirm>
            )}
          </span>
          {/* Dòng giống hệt web (nhập lại file cũ): tự bỏ qua, không cần tích gì */}
          {row.autoMatched && row.status === "UNCHANGED" && (
            <span className="text-xs text-text-secondary">Đã có trên web</span>
          )}
          {/* Bỏ qua chỉ có tác dụng với dòng Sửa (dòng có ID từ file mẫu); dòng tự ghép khác web chỉ có Ghi đè */}
          {row.id != null &&
            !row.autoMatched &&
            (row.status === "UPDATE" || row.skip) && (
              <Tooltip title="Không lưu dòng này (dữ liệu web giữ nguyên).">
                <Checkbox
                  checked={row.skip}
                  disabled={isBusy}
                  onChange={(event) =>
                    patch(row.key, { skip: event.target.checked } as Partial<T>)
                  }
                >
                  Bỏ qua
                </Checkbox>
              </Tooltip>
            )}
          {/* Nhập lại file cũ: dòng mới giống dòng đã có / đã xóa trên web bị bỏ qua; tích để vẫn thêm */}
          {row.id == null && (row.isDuplicate || row.forceAdd) && (
            <Tooltip title="">
              <Checkbox
                checked={!!row.forceAdd}
                disabled={isBusy}
                onChange={(event) =>
                  patch(row.key, {
                    forceAdd: event.target.checked,
                  } as Partial<T>)
                }
              >
                Vẫn thêm
              </Checkbox>
            </Tooltip>
          )}
          {(row.status === "CONFLICT" || row.overwrite) && (
            <Checkbox
              checked={row.overwrite}
              disabled={isBusy}
              onChange={(event) =>
                patch(row.key, {
                  overwrite: event.target.checked,
                } as Partial<T>)
              }
            >
              Ghi đè
            </Checkbox>
          )}
        </Space>
      );
    },
  });

  const itemDefs = itemColumnsOf(isPlan);
  const itemColumns: TableColumnsType<SheetRow<WorkReportImportItemRow>> = [
    rowNumberColumn<WorkReportImportItemRow>(),
    ...sheetColumns(itemDefs, patchItem),
    statusColumn<WorkReportImportItemRow>(patchItem, removeItem),
  ];

  const materialDefs = materialColumnsOf(isPlan);
  const materialColumns: TableColumnsType<
    SheetRow<WorkReportImportMaterialRow>
  > = [
    rowNumberColumn<WorkReportImportMaterialRow>(),
    ...sheetColumns(materialDefs, patchMaterial),
    statusColumn<WorkReportImportMaterialRow>(patchMaterial, removeMaterial),
  ];

  /** Rộng bảng = cột Hàng + các cột như file + Trạng thái. */
  const scrollX = (defs: SheetColumn<never>[]) =>
    56 + 120 + defs.reduce((total, def) => total + excelPx(def.excelWidth), 0);

  const visible = <T extends WorkReportImportRowBase>(rows: T[]) =>
    filter === "all" ? rows : rows.filter(isNoteworthy);

  const problemCount = (rows: WorkReportImportRowBase[]) =>
    rows.filter((row) => row.status === "ERROR" || row.status === "CONFLICT")
      .length;

  const weekText = data.weekText ?? data.weekLabel;

  /** Bảng 1 sheet: tiêu đề sheet in hoa (như dòng 1 của file), dòng nhóm tô màu như file. */
  const sheetTable = <T extends WorkReportImportRowBase>(
    title: string,
    rows: SheetRow<T>[],
    columns: TableColumnsType<SheetRow<T>>,
    width: number,
    empty: string,
  ) => (
    <FillTable>
      {(scrollY) => (
        <ConfigProvider theme={SHEET_TABLE_THEME}>
          <Table<SheetRow<T>>
            rowKey="key"
            size="small"
            bordered
            className={EXCEL_SHEET_CLASS}
            title={() => (
              <div className="text-center text-base font-bold uppercase">
                {title}
              </div>
            )}
            columns={columns}
            dataSource={rows}
            pagination={false}
            tableLayout="fixed"
            scroll={{ x: width, y: scrollY }}
            rowClassName={(record) => {
              if (record.kind !== "data")
                return record.kind === "unit"
                  ? EXCEL_UNIT_ROW_CLASS
                  : EXCEL_CATEGORY_ROW_CLASS;
              return record.row.skip || record.row.status === "SKIPPED"
                ? "opacity-60"
                : "";
            }}
            locale={{ emptyText: empty }}
          />
        </ConfigProvider>
      )}
    </FillTable>
  );

  const unitTabs = data.forms.map((form) => {
    const rows = data.items.filter((row) => row.formId === form.formId);
    return {
      key: `form-${form.formId}`,
      label: (
        <Badge count={problemCount(rows)} size="small" offset={[8, -2]}>
          <span>{form.sheetName}</span>
        </Badge>
      ),
      children: (
        <div className="flex min-h-0 flex-1 flex-col gap-2">
          {form.message && (
            <Alert type="warning" showIcon title={form.message} />
          )}
          {sheetTable(
            `${isPlan ? "Kế hoạch công việc tuần tiếp theo" : "Báo cáo công việc"} – ${form.unitName} – ${data.workshopName} – ${weekText}`,
            itemSheetRows(visible(rows), form, data.categories ?? []),
            itemColumns,
            scrollX(itemDefs as SheetColumn<never>[]),
            filter === "all"
              ? "Tổ/kíp này không có dòng nào trong file."
              : 'Không có dòng thay đổi / lỗi (chọn "Tất cả" để xem mọi dòng).',
          )}
        </div>
      ),
    };
  });

  // Thứ tự tab như file: VẬT TƯ SỬ DỤNG rồi các tổ/kíp; mở sẵn tổ/kíp đầu tiên
  const allTabs = [
    {
      key: "materials",
      label: (
        <Badge
          count={problemCount(data.materials)}
          size="small"
          offset={[8, -2]}
        >
          <span>VẬT TƯ SỬ DỤNG</span>
        </Badge>
      ),
      children: sheetTable(
        `${isPlan ? "Thống kê vật tư sử dụng tuần tiếp theo" : "Báo cáo vật tư sử dụng"} – ${data.workshopName} – ${weekText}`,
        materialSheetRows(visible(data.materials), data.forms),
        materialColumns,
        scrollX(materialDefs as SheetColumn<never>[]),
        filter === "all"
          ? "File không có vật tư."
          : "Không có vật tư thay đổi / lỗi.",
      ),
    },
    ...unitTabs,
  ];
  // Dán: chỉ tab đúng loại đang dán (công việc của 1 tổ/kíp, hoặc vật tư)
  const tabs = paste
    ? allTabs.filter((tab) =>
        paste.kind === "MATERIALS"
          ? tab.key === "materials"
          : tab.key !== "materials",
      )
    : allTabs;
  // Dán (03/12/2026): luôn hiện cách nhận cột (công việc và vật tư) để người dùng thấy cột nào hệ thống đoán
  const showColumnStrip =
    !!paste && paste.columns.some((column) => column.confidence !== "EMPTY");

  return (
    <Modal
      open
      title={
        paste
          ? `Xem trước dữ liệu dán ${paste.kind === "MATERIALS" ? "vật tư" : "công việc"} ${isPlan ? "kế hoạch" : "báo cáo"} – ${data.forms[0]?.unitName ?? data.workshopName}`
          : `Xem trước nhập Excel ${isPlan ? "kế hoạch" : "báo cáo"} – ${data.workshopName}`
      }
      width="100vw"
      rootClassName={FULLSCREEN_MODAL_CLASS}
      onCancel={isBusy ? undefined : onClose}
      maskClosable={false}
      destroyOnHidden
      footer={
        <div className="flex flex-wrap items-center justify-end gap-2">
          <Button onClick={onClose} disabled={isBusy}>
            Đóng
          </Button>
          <Button
            type="primary"
            data-tour={GUIDE_TARGET.importSave}
            onClick={confirmCommit}
            loading={commitMutation.isPending}
            disabled={!data.canCommit && !isDirty}
          >
            Lưu
          </Button>
        </div>
      }
    >
      {/* Lưu: loading dùng chung như trang đăng nhập */}
      <LoadingOverlay
        show={commitMutation.isPending}
        message="Đang lưu dữ liệu..."
      />
      <div className="flex shrink-0 flex-col gap-2 pb-2">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <Typography.Text>
            {data.weekLabel}
            {data.fileName && (
              <Typography.Text type="secondary">
                {" "}
                · {data.fileName}
              </Typography.Text>
            )}
          </Typography.Text>
          <Segmented
            value={filter}
            onChange={(value) => setFilter(value as typeof filter)}
            options={[
              { label: "Tất cả", value: "all" },
              { label: "Thay đổi / lỗi", value: "noteworthy" },
            ]}
          />
        </div>
        <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1">
          <Typography.Text type="secondary">
            Công việc: {countText(data.itemCounts)}. Vật tư:{" "}
            {countText(data.materialCounts)}.
            {(isDirty || validateMutation.isPending) && (
              <span className="ms-2 text-xs" aria-live="polite">
                <LoadingOutlined /> Đang kiểm tra lại…
              </span>
            )}
          </Typography.Text>
          <Typography.Text
            type="secondary"
            className="flex flex-wrap gap-x-3 text-xs"
            data-tour={GUIDE_TARGET.importLegend}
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
            <span style={{ color: EXCEL_COLORS.red }}>Tên đỏ: người vắng</span>
          </Typography.Text>
        </div>
        {/* Nhắc cách nhập (06/12/2026): file cũ / nhiều KS cùng 1 tổ/kíp */}
        <Typography.Text type="secondary" className="text-xs">
          {!paste && "Nên tải file mẫu mới ngay trước khi nhập. "}Ô (10) KTV để
          trống = người nhập; dòng đã có của KTV khác được bỏ qua. Dòng giống
          hệt web tự bỏ qua; dòng đã có mà sửa thì tích Ghi đè để lưu.
        </Typography.Text>
        {/* 1 file dùng nhiều tuần (07/12/2026): file mẫu của tuần khác */}
        {data.sourceWeekLabel && (
          <Alert
            type="info"
            showIcon
            title={`File của ${data.sourceWeekLabel}, đang nhập vào ${data.weekText || data.weekLabel}: mọi dòng được thêm mới. Dòng ngày ngoài tuần / tổ không có ở tuần này báo lỗi, khi lưu tự bỏ qua (hoặc bấm xóa dòng).`}
          />
        )}
        {paste?.warnings.map((warning) => (
          <Alert key={warning} type="warning" showIcon title={warning} />
        ))}
        {showColumnStrip && paste && (
          <div data-tour={GUIDE_TARGET.pasteColumns}>
            <PasteColumnStrip
              columns={paste.columns}
              fields={paste.fields}
              disabled={paste.remapping || isBusy}
              onChange={paste.onRemap}
            />
          </div>
        )}
      </div>
      <Tabs
        type="card"
        tabPlacement="bottom"
        defaultActiveKey={
          tabs.find((tab) => tab.key !== "materials")?.key ?? tabs[0]?.key
        }
        items={tabs}
        // Chỉ dựng bảng của tab đang mở (dữ liệu nằm ở state data, đổi tab không mất): chuyển tab nhanh, không trễ
        destroyOnHidden
        className={SHEET_TABS_CLASS}
      />
      <Tour
        open={!!guideSteps}
        current={guideStep}
        onChange={setGuideStep}
        onClose={closeGuide}
        onFinish={closeGuide}
        steps={guideSteps}
      />
    </Modal>
  );
};
