import {
  ExclamationCircleFilled,
  ExclamationCircleOutlined,
} from "@ant-design/icons";
import { Alert, Select, Tooltip, Typography } from "antd";
import type {
  WorkReportPasteColumn,
  WorkReportPasteField,
} from "@/modules/workReports/types/workReports";

/** Giá trị "Bỏ qua cột này" trong ô chọn (null không dùng làm value của Select được). */
const SKIP_VALUE = 0;

/** Rút gọn giá trị mẫu để người dùng nhận ra cột. */
const shortSample = (value?: string | null) => {
  const text = (value ?? "").replace(/\s+/g, " ").trim();
  return text.length > 24 ? `${text.slice(0, 24)}…` : text;
};

/**
 * Dải "Cột dán → Cột mẫu" (dán từ Excel): luôn hiện (03/12/2026), nền cảnh báo khi có cột đoán chưa chắc / không
 * nhận ra. Mỗi cột có dữ liệu: "Cột n · giá trị mẫu → [cột mẫu ▾]"; cột đoán chưa chắc nền vàng (rê chuột: lý do).
 * Đổi cột mẫu → onChange(mapping cả hàng) → Server đọc lại nội dung dán theo cách ghép mới.
 */
export const PasteColumnStrip = ({
  columns,
  fields,
  disabled,
  onChange,
}: {
  columns: WorkReportPasteColumn[];
  fields: WorkReportPasteField[];
  disabled?: boolean;
  onChange: (mapping: (number | null)[]) => void;
}) => {
  // Cột ẩn ID / phiên bản dòng (số ≥ 100) không cho chọn tay: người dùng không thấy trong file, hệ thống tự nhận khi
  // copy kèm cột ẩn
  const options = [
    { value: SKIP_VALUE, label: "Bỏ qua cột này" },
    ...fields
      .filter((field) => field.no < 100)
      .map((field) => ({ value: field.no, label: field.label })),
  ];
  /** Cột dán đã được tự nhận là cột ẩn: thêm 1 nhãn chung để ô chọn hiện đúng, vẫn đổi / bỏ qua được. */
  const optionsOf = (fieldNo?: number | null) =>
    fieldNo != null && fieldNo >= 100
      ? [...options, { value: fieldNo, label: "Cột ẩn của file mẫu" }]
      : options;

  const change = (index: number, value: number) =>
    onChange(
      columns.map((column) =>
        column.index === index
          ? value === SKIP_VALUE
            ? null
            : value
          : (column.fieldNo ?? null),
      ),
    );

  const hasGuess = columns.some(
    (column) =>
      column.confidence !== "EMPTY" &&
      (column.confidence === "LOW" || column.fieldNo == null),
  );

  return (
    <Alert
      type={hasGuess ? "warning" : "info"}
      showIcon
      icon={<ExclamationCircleOutlined />}
      title={
        <div className="flex flex-col gap-1">
          <Typography.Text>
            {hasGuess
              ? "Kiểm tra cách nhận cột: ô nền vàng là cột hệ thống đoán theo thứ tự hoặc chưa nhận ra, chọn lại nếu sai."
              : "Cách nhận cột: hệ thống đã nhận đủ các cột, chọn lại nếu sai."}
          </Typography.Text>
          <div className="flex flex-wrap gap-x-3 gap-y-1.5">
            {columns
              .filter((column) => column.confidence !== "EMPTY")
              .map((column) => {
                const unsure =
                  column.confidence === "LOW" || column.fieldNo == null;
                // Không nhận ra (hệ thống không ghép được); người dùng tự chọn "Bỏ qua" thì hiện Bỏ qua như thường
                const unknown =
                  column.fieldNo == null && column.confidence !== "USER";
                return (
                  <Tooltip key={column.index} title={column.reason}>
                    <span
                      className={`inline-flex items-center gap-1 rounded px-1.5 py-0.5 text-xs ${
                        unsure ? "bg-(--ant-color-warning-bg-hover)" : ""
                      }`}
                    >
                      <span className="font-semibold">
                        Cột {column.index + 1}
                      </span>
                      {column.sample && (
                        <span className="text-text-secondary">
                          ({shortSample(column.header ?? column.sample)})
                        </span>
                      )}
                      →
                      {unknown && (
                        <ExclamationCircleFilled
                          className="text-warning"
                          aria-label="Không nhận ra cột"
                        />
                      )}
                      <Select<number>
                        size="small"
                        aria-label={`Cột mẫu của cột dán ${column.index + 1}`}
                        value={
                          unknown ? undefined : (column.fieldNo ?? SKIP_VALUE)
                        }
                        placeholder="Không nhận ra"
                        status={unknown ? "warning" : undefined}
                        options={optionsOf(column.fieldNo)}
                        disabled={disabled}
                        onChange={(value) => change(column.index, value)}
                        className="w-48"
                      />
                    </span>
                  </Tooltip>
                );
              })}
          </div>
        </div>
      }
    />
  );
};
