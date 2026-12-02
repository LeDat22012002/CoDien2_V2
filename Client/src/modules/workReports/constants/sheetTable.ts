/**
 * Giao diện chung của các bảng dạng sheet Excel trong module (Bảng công việc, Vật tư xưởng):
 * chữ nhỏ, viền rõ từng ô, tiêu đề cột nền đặc, dòng tiêu đề tổ/kíp (vàng) và đầu mục (xanh).
 */

/** Cỡ chữ bảng (nhỏ hơn mặc định của app cho giống sheet Excel). */
export const SHEET_TABLE_THEME = {
  token: { fontSize: 12 },
  components: { Table: { cellPaddingBlockSM: 4, cellPaddingInlineSM: 6 } },
};

/** className của Table: thanh tiêu đề, viền ô, nền tiêu đề cột đặc (nội dung cuộn không lộ qua). */
export const SHEET_TABLE_CLASS = [
  "[&_.ant-table-title]:bg-warning/25",
  "[&_.ant-table-cell]:border-[color-mix(in_srgb,var(--app-color-text)_25%,transparent)]",
  "[&_.ant-table-container]:border-[color-mix(in_srgb,var(--app-color-text)_25%,transparent)]",
  "[&_.ant-table-title]:border-[color-mix(in_srgb,var(--app-color-text)_25%,transparent)]",
  "[&_.ant-table-thead_th]:bg-[color-mix(in_srgb,var(--app-color-primary)_12%,var(--app-color-bg-container))]",
  "[&_.ant-table-thead_th]:text-center [&_.ant-table-thead_th]:align-middle [&_.ant-table-thead_th]:font-semibold",
  "[&_.ant-table-thead_th]:whitespace-normal",
  "[&_.ant-form-item-extra]:min-h-0 [&_.ant-form-item-extra]:text-xs",
  "[&_.ant-table-tbody_td]:align-middle",
].join(" ");

/** Nền đặc (không trong suốt) cho dòng tiêu đề: ô ghim trái phải che được nội dung cuộn bên dưới. */
/** Dòng tiêu đề nhóm cấp trên tổ/kíp (xưởng, tab Hôm nay): nền xanh dương nhạt, đậm hơn tổ/kíp. */
export const SECTION_ROW_BG =
  "bg-[color-mix(in_srgb,var(--app-color-primary)_14%,var(--app-color-bg-container))]";
export const UNIT_ROW_BG =
  "bg-[color-mix(in_srgb,var(--app-color-warning)_15%,var(--app-color-bg-container))]";
export const GROUP_ROW_BG =
  "bg-[color-mix(in_srgb,var(--app-color-success)_10%,var(--app-color-bg-container))]";

/**
 * Màu đúng như file Excel mẫu nhập / xuất (WorkReportExcelBuilder): tiêu đề cột xanh dương, dòng tổ/kíp vàng, dòng đầu
 * mục xanh lá, ô tự tính / theo kế hoạch xám, chữ đỏ (chênh lệch âm, người vắng). Dùng cho màn xem trước nhập Excel.
 */
export const EXCEL_COLORS = {
  header: "#B4C6E7",
  unit: "#FFF2CC",
  category: "#C6E0B4",
  computed: "#F2F2F2",
  /** Ô khác web (sẽ lưu): xanh nhạt như tô ô trong Excel. */
  changed: "#DDEBF7",
  red: "#FF0000",
  border: "#8C8C8C",
} as const;

/** Bảng dạng sheet Excel: tiêu đề cột nền xanh đậm chữ, viền ô xám đậm như lưới Excel, thân căn giữa dọc. */
export const EXCEL_SHEET_CLASS = [
  "[&_.ant-table-thead_th]:!bg-[#B4C6E7] [&_.ant-table-thead_th]:!font-bold [&_.ant-table-thead_th]:!text-black",
  "[&_.ant-table-thead_th]:text-center [&_.ant-table-thead_th]:align-middle [&_.ant-table-thead_th]:whitespace-pre-line",
  "[&_.ant-table-cell]:!border-[#8C8C8C] [&_.ant-table-container]:!border-[#8C8C8C]",
  "[&_.ant-table-title]:!border-[#8C8C8C] [&_.ant-table-title]:!bg-white",
  "[&_.ant-table-tbody_td]:align-middle",
].join(" ");

/** Dòng tổ/kíp (vàng) và dòng đầu mục (xanh lá) như file Excel: tô cả ô ghim. */
export const EXCEL_UNIT_ROW_CLASS = "[&>td]:!bg-[#FFF2CC] [&>td]:!font-bold";
export const EXCEL_CATEGORY_ROW_CLASS = "[&>td]:!bg-[#C6E0B4] [&>td]:!font-bold";

/** Dòng việc phát sinh (báo cáo): nền cam nhạt đặc, tô từng ô như dòng đang sửa (kèm nhãn "Phát sinh" ở cột Mã CV). */
export const UNPLANNED_ROW_CLASS =
  "[&>td]:bg-[color-mix(in_srgb,var(--app-color-warning)_8%,var(--app-color-bg-container))]";

/** Dòng đang sửa: tô từng ô (ô ghim trái có nền riêng nên tô cả dòng không thấy). */
export const EDITING_ROW_CLASS =
  "[&>td]:bg-[color-mix(in_srgb,var(--app-color-primary)_6%,var(--app-color-bg-container))]";
