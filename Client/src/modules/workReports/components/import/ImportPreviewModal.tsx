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
  Typography,
  type TableColumnsType,
} from "antd";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { COLUMN_WIDTH } from "@/shared/constants/tableColumns";
import { notify } from "@/shared/utils/notify";
import { WHOLE_UNIT_LABEL } from "@/modules/workReports/constants/workReportOptions";
import { wholeGroupLabel } from "@/modules/workReports/utils/workReportUtils";
import {
  useCommitWorkReportImport,
  useValidateWorkReportImport,
} from "@/modules/workReports/hooks/useWorkReportQueries";
import type {
  WorkReportImportCounts,
  WorkReportImportForm,
  WorkReportImportItemRow,
  WorkReportImportMaterialRow,
  WorkReportImportPreview,
  WorkReportImportRowBase,
  WorkReportImportStatus,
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
    hint: "Hợp lệ: sẽ thêm khi Lưu.",
    icon: <CheckCircleFilled className="text-success" />,
  },
  UPDATE: {
    label: "Sửa",
    hint: "Hợp lệ: ô nền xanh sẽ được lưu.",
    icon: <CheckCircleFilled className="text-success" />,
  },
  UNCHANGED: {
    label: "Không đổi",
    hint: "Giống web: không cần lưu.",
    icon: <CheckCircleFilled className="text-success opacity-50" />,
  },
  ERROR: {
    label: "Lỗi",
    hint: "Sửa ô viền đỏ (tự kiểm tra lại), xóa dòng mới hoặc tích Bỏ qua.",
    icon: <CloseCircleFilled className="text-error" />,
  },
  CONFLICT: {
    label: "Xung đột",
    hint: "Web đã sửa sau khi tải file: giữ bản web, tích Ghi đè để lưu bản trong file.",
    icon: <ExclamationCircleFilled className="text-warning" />,
  },
  SKIPPED: {
    label: "Bỏ qua",
    hint: "Không lưu dòng này.",
    icon: <MinusCircleFilled className="text-text-secondary" />,
  },
};

/** Cột ô nhập: trường của dòng, tiêu đề (kèm số cột như file), độ rộng, ô nhiều dòng. */
interface FieldDef<T> {
  field: keyof T & string;
  title: string;
  width: number;
  multiline?: boolean;
  /** Chỉ xem (vd KTV phụ trách). */
  readOnly?: boolean;
}

const itemFields = (isPlan: boolean): FieldDef<WorkReportImportItemRow>[] => [
  { field: "categoryCode", title: "Công việc (3)", width: COLUMN_WIDTH.code },
  { field: "code", title: "Mã CV (4)", width: COLUMN_WIDTH.tag },
  { field: "equipment", title: "Equipment (5)", width: COLUMN_WIDTH.tag },
  {
    field: "description",
    title: "Hạng mục (6)",
    width: COLUMN_WIDTH.longText,
    multiline: true,
  },
  { field: "dates", title: "Thời gian (7)", width: COLUMN_WIDTH.dateTime },
  {
    field: "workerCount",
    title: "Số người (8)",
    width: COLUMN_WIDTH.short,
    // Kế hoạch: (9) trống thì gõ số người (chưa biết ai làm); có tên thì tự đếm (chỉ xem)
    readOnly: !isPlan,
  },
  {
    field: "workers",
    title: "Người thực hiện (9)",
    width: COLUMN_WIDTH.name,
    multiline: true,
  },
  {
    field: "engineers",
    title: "KS phụ trách (10)",
    width: COLUMN_WIDTH.name,
  },
  { field: "plannedMinutes", title: "Giờ KH (11)", width: COLUMN_WIDTH.short },
  ...(isPlan
    ? ([
        // File mẫu phiên bản 3 (30/11/2026): kế hoạch thêm (12) GPLV, (13) 5S; Ghi chú thành (14)
        { field: "workPermit", title: "GPLV (12)", width: COLUMN_WIDTH.short },
        {
          field: "fiveS",
          title: "5S (13)",
          width: COLUMN_WIDTH.code,
          multiline: true,
        },
        {
          field: "note",
          title: "Ghi chú (14)",
          width: COLUMN_WIDTH.text,
          multiline: true,
        },
      ] as FieldDef<WorkReportImportItemRow>[])
    : ([
        {
          field: "actualMinutes",
          title: "Thực tế (12)",
          width: COLUMN_WIDTH.short,
        },
        {
          field: "resultPercent",
          title: "Kết quả % (14)",
          width: COLUMN_WIDTH.short,
        },
        { field: "workPermit", title: "GPLV (15)", width: COLUMN_WIDTH.short },
        {
          field: "fiveS",
          title: "5S (16)",
          width: COLUMN_WIDTH.code,
          multiline: true,
        },
        {
          field: "explanation",
          title: "Diễn giải (17)",
          width: COLUMN_WIDTH.text,
          multiline: true,
        },
        {
          field: "note",
          title: "Ghi chú (18)",
          width: COLUMN_WIDTH.text,
          multiline: true,
        },
      ] as FieldDef<WorkReportImportItemRow>[])),
];

const materialFields = (
  isPlan: boolean,
): FieldDef<WorkReportImportMaterialRow>[] => [
  { field: "workItemCode", title: "Mã CV", width: COLUMN_WIDTH.tag },
  { field: "materialCode", title: "Mã VT", width: COLUMN_WIDTH.code },
  {
    field: "materialName",
    title: "Tên VT",
    width: COLUMN_WIDTH.text,
    multiline: true,
  },
  { field: "uom", title: "ĐVT", width: COLUMN_WIDTH.short },
  {
    field: "plannedQuantity",
    title: isPlan ? "Số lượng" : "SL kế hoạch",
    width: COLUMN_WIDTH.short,
  },
  ...(isPlan
    ? []
    : [
        {
          field: "actualQuantity",
          title: "SL thực tế",
          width: COLUMN_WIDTH.short,
        } as FieldDef<WorkReportImportMaterialRow>,
      ]),
  {
    field: "note",
    title: "Ghi chú",
    width: COLUMN_WIDTH.text,
    multiline: true,
  },
  { field: "usageDate", title: "Ngày SD", width: COLUMN_WIDTH.date },
  { field: "purposeCode", title: "Mục đích", width: COLUMN_WIDTH.code },
];

/** Giá trị ô người thực hiện → các mục đã chọn: "Cả tổ", "Cả tổ Lò cao 1, 2" (theo tổ gợi ý) hoặc từng tên. */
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
  const found = [...(text ?? "").matchAll(/(\d{1,2})\/(\d{1,2})\/(\d{4})/g)].map(
    ([, day, month, year]) =>
      `${year}-${month.padStart(2, "0")}-${day.padStart(2, "0")}`,
  );
  return found.length > 0 ? [found[0], found[found.length - 1]] : undefined;
};

/** Báo cáo: họ tên nhân viên tổ/kíp vắng (tab Nhân sự tổ) trong ngày của dòng → tô đỏ ở ô (9). */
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

interface ImportPreviewModalProps {
  /** Kết quả xem trước lần đầu (đổi file → component được dựng lại bằng key). */
  preview: WorkReportImportPreview;
  onClose: () => void;
}

/**
 * Bước 3–4 nhập Excel: xem trước từng tổ/kíp (tab) + Vật tư. Ô khác web tô xanh (rê chuột: giá trị web), ô lỗi viền đỏ,
 * ô chỉ xem (dòng báo cáo lấy từ kế hoạch: cột (3)–(11)) chữ xám không sửa được. Sửa trực tiếp ô → tự kiểm tra lại
 * sau 600ms ngừng gõ (không có nút). Dòng mới: nút xóa khỏi lần nhập; dòng có sẵn: Bỏ qua.
 * Từng dòng: Bỏ qua; dòng xung đột (web sửa sau khi tải file): Ghi đè. Lưu: chỉ dòng mới / sửa hợp lệ, 1 lần (lỗi giữa
 * chừng thì không lưu gì).
 */
export const ImportPreviewModal = ({
  preview,
  onClose,
}: ImportPreviewModalProps) => {
  const { modal } = App.useApp();
  const [data, setData] = useState(preview);
  /** Đã sửa sau lần kiểm tra gần nhất (trạng thái / lỗi đang hiện có thể chưa đúng). */
  const [isDirty, setIsDirty] = useState(false);
  const [filter, setFilter] = useState<"noteworthy" | "all">("noteworthy");
  const validateMutation = useValidateWorkReportImport();
  const commitMutation = useCommitWorkReportImport();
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
          setData((current) => ({ ...result, fileName: current.fileName }));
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
        `Đã nhập Excel: ${parts.join(", ") || "không có thay đổi"}.` +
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

  /** Ô nhập: chỉ xem / đã bỏ qua → chữ; còn lại ô sửa được (đổi so với web: nền xanh, lỗi: viền đỏ + lời nhắn). */
  const renderCell = <T extends WorkReportImportRowBase>(
    row: T,
    def: FieldDef<T>,
    onChange: (value: string) => void,
  ) => {
    // (8) Số người: đếm tên ở (9); (9) trống thì số người nhập tay (kế hoạch)
    const namedCount =
      def.field === "workerCount"
        ? countWorkers(
            workerValues(
              ((row as unknown as WorkReportImportItemRow).workers ?? "") ||
                (row.webValues.workers ?? ""),
              formOf(row.formId),
            ),
            formOf(row.formId),
          )
        : 0;
    const value =
      def.field === "workerCount" && namedCount > 0
        ? String(namedCount)
        : ((row[def.field] as string | null | undefined) ?? "");
    const web = row.webValues[def.field];
    const errors = row.errors[def.field];
    const isChanged = row.changedFields.includes(def.field);
    const isLocked =
      def.readOnly ||
      (def.field === "workerCount" && namedCount > 0) ||
      row.lockedFields.includes(def.field) ||
      row.skip;
    const tooltip = [
      isChanged && `Trên web: ${web || "(trống)"}`,
      row.lockedFields.includes(def.field) &&
        !def.readOnly &&
        "Chỉ xem: giữ như web (sửa trong file bị bỏ qua)",
    ]
      .filter(Boolean)
      .join(" · ");

    const content = isLocked ? (
      <Typography.Text
        type="secondary"
        className="whitespace-pre-line wrap-break-word"
      >
        {/* Ô chỉ xem: hiện giá trị sẽ giữ (web), file trống thì cũng là web */}
        {(row.lockedFields.includes(def.field) ? web : value) || value || "—"}
      </Typography.Text>
    ) : def.field === "workers" ? (
      // Người thực hiện như trên lưới: "Cả tổ" và người lẻ loại trừ nhau; gõ tên ngoài danh sách = tên tự do.
      // Báo cáo: người vắng ngày của dòng chữ đỏ; dòng lấy từ kế hoạch chỉ đổi người (không "Cả tổ")
      <Select
        mode="tags"
        aria-label={def.title}
        className="w-full"
        placeholder="Chọn hoặc gõ tên"
        value={workerValues(value, formOf(row.formId))}
        status={errors ? "error" : undefined}
        options={workerOptionsOf(
          row.formId,
          workerValues(value, formOf(row.formId)),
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
              color={absent ? "error" : undefined}
              title={absent ? "Vắng ngày này (tab Nhân sự tổ): đổi người khác" : undefined}
              className="me-1"
            >
              {label}
              {absent && " (vắng)"}
            </Tag>
          );
        }}
        onChange={(next: string[]) => {
          const isWhole = (item: string) =>
            item === WHOLE_UNIT_LABEL ||
            groupLabels(formOf(row.formId)).includes(item);
          const added = next.find(
            (item) => !workerValues(value, formOf(row.formId)).includes(item),
          );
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
      // KTV: chọn nhiều trong kỹ sư được phân công tổ/kíp + người nhập; trống = người nhập file
      <Select
        mode="multiple"
        aria-label={def.title}
        className="w-full"
        placeholder="Người nhập"
        value={splitNames(value)}
        status={errors ? "error" : undefined}
        options={engineerOptionsOf(row.formId, splitNames(value))}
        onChange={(names: string[]) => onChange(names.join(", "))}
      />
    ) : def.multiline ? (
      <Input.TextArea
        aria-label={def.title}
        value={value}
        status={errors ? "error" : undefined}
        autoSize={{ minRows: 1, maxRows: 4 }}
        onChange={(event) => onChange(event.target.value)}
      />
    ) : (
      <Input
        aria-label={def.title}
        value={value}
        status={errors ? "error" : undefined}
        onChange={(event) => onChange(event.target.value)}
      />
    );

    return (
      <Tooltip title={tooltip || undefined}>
        <div
          className={
            isChanged
              ? "-m-1 rounded bg-primary/10 p-1 ring-1 ring-primary/40"
              : undefined
          }
        >
          {content}
          {errors && (
            <div className="mt-0.5 text-xs text-error">{errors.join(" ")}</div>
          )}
        </div>
      </Tooltip>
    );
  };

  /** Cột đầu: hàng trong file (ghim trái). */
  const leadingColumns = <
    T extends WorkReportImportRowBase,
  >(): TableColumnsType<T> => [
    {
      title: "Hàng",
      key: "sheetRow",
      width: COLUMN_WIDTH.index,
      fixed: "left",
      align: "center",
      render: (_, row) => row.sheetRow,
    },
  ];

  /**
   * Cột cuối (ghim phải): trạng thái (tích xanh / X đỏ / ! cam / – xám, rê chuột xem lý do, cảnh báo) và lựa chọn:
   * "Bỏ qua" = không lưu dòng này (vd dòng lỗi không cần nhập); dòng xung đột có thêm "Ghi đè".
   */
  const statusColumn = <T extends WorkReportImportRowBase>(
    patch: (key: string, value: Partial<T>) => void,
    remove: (key: string) => void,
  ): TableColumnsType<T>[number] => ({
    title: "Trạng thái",
    key: "status",
    width: COLUMN_WIDTH.tag,
    fixed: "right",
    align: "center",
    render: (_, row) => {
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
              title={notes.map((note) => (
                <div key={note}>{note}</div>
              ))}
            >
              <span
                tabIndex={0}
                role="img"
                aria-label={`${meta.label}: ${notes.join(" ")}`}
                className="inline-flex cursor-help items-center gap-1 text-lg leading-none"
              >
                {meta.icon}
                {row.warnings.length > 0 && (
                  <WarningOutlined className="text-sm text-warning" />
                )}
              </span>
            </Tooltip>
            {row.id == null && (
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
          {row.id != null && (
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

  const itemColumns: TableColumnsType<WorkReportImportItemRow> = [
    ...leadingColumns<WorkReportImportItemRow>(),
    ...itemFields(isPlan).map((def) => ({
      title: def.title,
      key: def.field,
      width: def.width,
      render: (_: unknown, row: WorkReportImportItemRow) =>
        renderCell(row, def, (value) =>
          patchItem(row.key, { [def.field]: value }),
        ),
    })),
    statusColumn<WorkReportImportItemRow>(patchItem, removeItem),
  ];

  const materialColumns: TableColumnsType<WorkReportImportMaterialRow> = [
    ...leadingColumns<WorkReportImportMaterialRow>(),
    {
      title: "Tổ/kíp",
      key: "unit",
      width: COLUMN_WIDTH.text,
      render: (_: unknown, row: WorkReportImportMaterialRow) =>
        data.forms.find((form) => form.formId === row.formId)?.unitName,
    },
    ...materialFields(isPlan).map((def) => ({
      title: def.title,
      key: def.field,
      width: def.width,
      render: (_: unknown, row: WorkReportImportMaterialRow) =>
        renderCell(row, def, (value) =>
          patchMaterial(row.key, { [def.field]: value }),
        ),
    })),
    statusColumn<WorkReportImportMaterialRow>(patchMaterial, removeMaterial),
  ];

  const scrollX = (columns: TableColumnsType<never>) =>
    columns.reduce(
      (total, column) =>
        total + (typeof column.width === "number" ? column.width : 0),
      0,
    );

  const visible = <T extends WorkReportImportRowBase>(rows: T[]) =>
    filter === "all" ? rows : rows.filter(isNoteworthy);

  const problemCount = (rows: WorkReportImportRowBase[]) =>
    rows.filter((row) => row.status === "ERROR" || row.status === "CONFLICT")
      .length;

  const table = <T extends WorkReportImportRowBase>(
    rows: T[],
    columns: TableColumnsType<T>,
    empty: string,
  ) => (
    <Table<T>
      rowKey="key"
      size="small"
      bordered
      columns={columns}
      dataSource={visible(rows)}
      pagination={false}
      tableLayout="fixed"
      scroll={{ x: scrollX(columns as TableColumnsType<never>), y: "52vh" }}
      rowClassName={(row) =>
        row.skip || row.status === "SKIPPED" ? "opacity-60" : ""
      }
      locale={{ emptyText: empty }}
    />
  );

  const tabs = [
    ...data.forms.map((form) => {
      const rows = data.items.filter((row) => row.formId === form.formId);
      return {
        key: `form-${form.formId}`,
        label: (
          <Badge count={problemCount(rows)} size="small" offset={[8, -2]}>
            <span>{form.sheetName}</span>
          </Badge>
        ),
        children: (
          <Space orientation="vertical" size={8} className="w-full">
            {form.message && (
              <Alert type="warning" showIcon title={form.message} />
            )}
            {table(
              rows,
              itemColumns,
              filter === "all"
                ? "Tổ/kíp này không có dòng nào trong file."
                : 'Không có dòng thay đổi / lỗi (chọn "Tất cả" để xem mọi dòng).',
            )}
          </Space>
        ),
      };
    }),
    {
      key: "materials",
      label: (
        <Badge
          count={problemCount(data.materials)}
          size="small"
          offset={[8, -2]}
        >
          <span>Vật tư</span>
        </Badge>
      ),
      children: table(
        data.materials,
        materialColumns,
        filter === "all"
          ? "File không có vật tư."
          : "Không có vật tư thay đổi / lỗi.",
      ),
    },
  ];

  return (
    <Modal
      open
      title={`Xem trước nhập Excel ${isPlan ? "kế hoạch" : "báo cáo"} – ${data.workshopName}`}
      width="min(1600px, 96vw)"
      style={{ top: 16 }}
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
            onClick={confirmCommit}
            loading={commitMutation.isPending}
            disabled={!data.canCommit && !isDirty}
          >
            Lưu
          </Button>
        </div>
      }
    >
      <Space orientation="vertical" size={8} className="w-full">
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
              { label: "Thay đổi / lỗi", value: "noteworthy" },
              { label: "Tất cả", value: "all" },
            ]}
          />
        </div>
        <Typography.Text type="secondary">
          Công việc: {countText(data.itemCounts)}. Vật tư:{" "}
          {countText(data.materialCounts)}.
        </Typography.Text>
        {(isDirty || validateMutation.isPending) && (
          <Typography.Text
            type="secondary"
            className="text-xs"
            aria-live="polite"
          >
            <LoadingOutlined /> Đang kiểm tra lại…
          </Typography.Text>
        )}
        <Tabs items={tabs} />
      </Space>
    </Modal>
  );
};
