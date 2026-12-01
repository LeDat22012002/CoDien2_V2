import { PlusOutlined, StopOutlined, UndoOutlined } from "@ant-design/icons";
import {
  App,
  AutoComplete,
  Button,
  ConfigProvider,
  Form,
  Input,
  InputNumber,
  // Select,
  Table,
  Tooltip,
  Typography,
  type TableColumnsType,
} from "antd";
import {
  useEffect,
  useRef,
  useState,
  type KeyboardEvent,
  type ReactNode,
} from "react";
import { toApiError } from "@/shared/api/axiosClient";
import { useTableScrollY } from "@/shared/hooks/useTableScrollY";
import { applyServerErrors } from "@/shared/utils/formErrors";
import { MinutesInput } from "@/modules/workReports/components/MinutesInput";
import {
  EMPTY_TEXT,
  formatUtcDateTime,
  formatNumber,
} from "@/shared/utils/format";
// import { AttendanceWarning } from "@/modules/workReports/components/attendance/AttendanceWarning";
import { notify } from "@/shared/utils/notify";
import {
  COLLAPSIBLE_TABLE_COMPONENTS,
  collapsibleRowProps,
} from "@/modules/workReports/components/collapsible/CollapsibleTable";
import { ConflictResolveModal } from "@/modules/workReports/components/ConflictResolveModal";
import {
  diffConflictFields,
  type ConflictField,
} from "@/modules/workReports/utils/conflictFields";
import {
  EditingActions,
  ItemActions,
} from "@/modules/workReports/components/grid/GridRowActions";
import { CancelReportItemModal } from "@/modules/workReports/components/grid/CancelReportItemModal";
import {
  SheetGroupHeader,
  SheetSectionHeader,
  SheetUnitHeader,
} from "@/modules/workReports/components/grid/SheetGridHeaders";
import {
  commonConflictFields,
  commonLeadingColumns,
  commonTrailingColumns,
  createGridLeafColumns,
  groupKey,
  isSheetHeaderRow,
  sectionKey,
  headerTitle,
  lastEditText,
  toCommonFormValues,
  toCommonRequest,
  unitKey,
  useSheetEditor,
  useSheetRows,
  wrapText,
  type RowFormValues,
  type SheetRow,
  type SheetSection,
} from "@/modules/workReports/components/grid/sheetGridShared";
import {
  CANCELLED_ROW_CLASS,
  EDITING_ROW_CLASS,
  UNPLANNED_ROW_CLASS,
  SHEET_TABLE_CLASS,
  SHEET_TABLE_THEME,
} from "@/modules/workReports/constants/sheetTable";
import {
  FIVE_S_SUGGESTIONS,
  WORK_PERMIT_OPTIONS,
} from "@/modules/workReports/constants/workReportOptions";
import {
  useCancelReportItem,
  useDeleteReportItem,
  useSaveReportItem,
} from "@/modules/workReports/hooks/useWorkReportQueries";
import type {
  ReportItemRequest,
  WeeklyReportForm,
  WorkReportGrid,
  WorkReportItem,
} from "@/modules/workReports/types/workReports";
import {
  effectiveWorkerCount,
  parseMinutesInput,
} from "@/modules/workReports/utils/workReportUtils";
import { sumColumnWidths } from "@/modules/workReports/utils/sheetTableColumns";

type Row = SheetRow<WorkReportItem, WeeklyReportForm>;

/**
 * Dòng báo cáo đã nhập phần thực hiện (12)(14)–(17) (ghi chú, GPLV, 5S chép từ kế hoạch không tính).
 * Server tính sẵn isResultEntered; thiếu (Server cũ) thì tự tính như trước.
 */
const isFilled = (item: WorkReportItem) =>
  item.isResultEntered ??
  (item.actualMinutes != null ||
    item.resultPercent != null ||
    !!item.workPermit ||
    !!item.fiveS ||
    !!item.explanation);

/**
 * Ô của dòng chưa nhập: bấm (hoặc Enter) để nhập ngay. value: giá trị mặc định chép từ kế hoạch (GPLV, 5S) hiện thay
 * chữ "Nhập".
 */
const FillCell = ({
  label,
  onFill,
  value,
}: {
  label: string;
  onFill: () => void;
  value?: string | null;
}) => (
  <div
    role="button"
    tabIndex={0}
    aria-label={`Nhập ${label}`}
    title={`Bấm để nhập ${label}`}
    onClick={onFill}
    onKeyDown={(event) => {
      if (event.key === "Enter" || event.key === " ") {
        event.preventDefault();
        onFill();
      }
    }}
    className="flex min-h-7 w-full cursor-text items-center justify-center rounded border border-dashed border-border text-text-secondary transition-colors hover:border-primary hover:bg-primary/5 hover:text-primary focus-visible:border-primary focus-visible:outline-none"
  >
    {value ? (
      <span className="whitespace-pre-wrap break-words px-1 text-text">
        {value}
      </span>
    ) : (
      <span className="text-xs">Nhập</span>
    )}
  </div>
);

/** Tooltip của nhãn "Đã hủy": lý do, người hủy. */
const cancelTooltip = (item: WorkReportItem) => (
  <>
    <div className="font-semibold">Đã hủy · {item.code}</div>
    <div>
      Người hủy: {item.cancelledByName ?? item.cancelledBy ?? "không rõ"}
      {item.cancelledAt ? ` · ${formatUtcDateTime(item.cancelledAt)}` : ""}
    </div>
    <div className="whitespace-pre-line">Lý do: {item.cancelReason}</div>
    {/* <div className="opacity-75">Không tính giờ công báo cáo.</div> */}
  </>
);

interface ReportGridTableProps {
  grid: WorkReportGrid;
  /** Tổ/kíp hiển thị (đã lọc), theo thứ tự I, II… */
  forms: WeeklyReportForm[];
  /** Bỏ dòng đầu mục không có dòng nào (bảng chỉ xem, vd tab Hôm nay); mặc định hiện mọi đầu mục đang dùng. */
  hideEmptyGroups?: boolean;
  /** Nhóm cấp trên tổ/kíp (vd mỗi xưởng 1 nhóm khi gộp nhiều xưởng vào 1 bảng); không có = không có cấp này. */
  sections?: SheetSection[];
}

/**
 * Bảng BÁO CÁO tuần (AntD Table, giống sheet Excel). Dòng kế hoạch tự đồng bộ vào báo cáo khi báo cáo mở: chỉ nhập
 * (12)–(18), không xóa, việc không làm thì Hủy kèm lý do (không tính giờ công). Việc phát sinh (nhãn "Phát sinh")
 * thêm / sửa / xóa mọi cột. Quyền theo canCreate/canUpdate/canDelete; dòng lưu xong là trang xem thấy ngay.
 */
export const ReportGridTable = ({
  grid,
  forms,
  hideEmptyGroups = false,
  sections,
}: ReportGridTableProps) => {
  const { modal } = App.useApp();
  const { containerRef, scrollY } = useTableScrollY();
  const { week, categories } = grid;
  const editor = useSheetEditor<WorkReportItem, WeeklyReportForm>(
    forms,
    week,
    "REPORT",
  );
  /** Lưu bị 409: bản mới nhất + các ô khác nhau (chờ chọn dùng bản mới / ghi đè). */
  const [conflict, setConflict] = useState<{
    latest: WorkReportItem;
    fields: ConflictField[];
  }>();
  const { rowForm, editing, editingForm, editingItem, isBusy, collapse } =
    editor;
  const saveMutation = useSaveReportItem();
  const deleteMutation = useDeleteReportItem();
  const cancelMutation = useCancelReportItem();
  /** Dòng đang mở hộp thoại hủy. */
  const [cancelling, setCancelling] = useState<WorkReportItem>();
  /** Ô cần focus sau khi bấm ô trống để nhập (control chỉ có sau khi dòng vào chế độ sửa). */
  const pendingFocusRef = useRef<keyof RowFormValues>(undefined);

  const rows = useSheetRows<WorkReportItem, WeeklyReportForm>({
    forms,
    categories,
    hideEmptyGroups,
    sections,
    editing,
    collapsed: collapse.collapsed,
  });

  const canEditAny = forms.some((form) => form.canEditNow);

  /** Dòng từ kế hoạch đang sửa: cột (1)–(11) chỉ xem. */
  const isPlanRow = (row: Row) => row.kind === "item" && !row.item.isUnplanned;

  useEffect(() => {
    const field = pendingFocusRef.current;
    if (!field || !editor.editing) return;
    pendingFocusRef.current = undefined;
    rowForm.focusField(field);
  }, [editor.editing, rowForm]);

  /**
   * Dòng từ kế hoạch chưa nhập phần thực hiện: bấm thẳng vào ô để nhập (chưa có nút sửa). Đã nhập rồi thì sửa bằng
   * nút bút / double-click.
   */
  const canQuickFill = (row: Row) =>
    row.kind === "item" &&
    !row.item.isUnplanned &&
    !row.item.isCancelled &&
    !isFilled(row.item) &&
    !isBusy &&
    editor.canUpdateItem(row.form, row.item) &&
    !editor.lockOf(row.form.formId, row.item.id);

  const startEdit = (form: WeeklyReportForm, item: WorkReportItem) => {
    if (!editor.canUpdateItem(form, item) || item.isCancelled) return;
    editor.startEdit(form, item, {
      ...toCommonFormValues(item, form),
      plannedMinutes: item.plannedMinutes?.toString() ?? undefined,
      actualMinutes: item.actualMinutes?.toString() ?? undefined,
      resultPercent: item.resultPercent ?? null,
      workPermit: item.workPermit ?? null,
      fiveS: item.fiveS ?? undefined,
      explanation: item.explanation ?? undefined,
    });
  };

  const quickFill = (
    form: WeeklyReportForm,
    item: WorkReportItem,
    field: keyof RowFormValues,
  ) => {
    pendingFocusRef.current = field;
    startEdit(form, item);
  };

  /** Hủy (có lý do) / bỏ hủy dòng từ kế hoạch. */
  const toggleCancel = async (item: WorkReportItem, reason?: string) => {
    try {
      await cancelMutation.mutateAsync({
        id: item.id,
        rowVersion: item.rowVersion,
        reason,
      });
      notify.success(
        reason === undefined
          ? `Đã bỏ hủy ${item.code}.`
          : `Đã hủy ${item.code}: không tính giờ công dòng này.`,
      );
      setCancelling(undefined);
    } catch (error) {
      notify.apiError(error);
    }
  };

  const confirmRestore = (item: WorkReportItem) =>
    modal.confirm({
      title: `Bỏ hủy công việc ${item.code}?`,
      content: "Dòng được tính lại giờ công khi nhập giờ thực tế.",
      okText: "Bỏ hủy",
      cancelText: "Đóng",
      onOk: () => toggleCancel(item),
    });

  /** Ô để so khi xung đột: phần chung + giờ công, kết quả, GPLV, 5S, diễn giải. */
  const conflictFields = (
    values: RowFormValues,
    latest: WorkReportItem,
  ): ConflictField[] => {
    const workerCount = effectiveWorkerCount(
      values.workers,
      values.workerCount,
    );
    const minutes = (raw?: string) =>
      formatNumber(parseMinutesInput(raw, workerCount) ?? null, 2);
    return [
      ...commonConflictFields(
        values,
        latest,
        editingItem?.workers ?? [],
        editor.engineerOptions,
        editingItem?.wholeGroups,
      ),
      ...(latest.isUnplanned
        ? [
            {
              label: "Giờ công KH (phút)",
              mine: minutes(values.plannedMinutes),
              latest: formatNumber(latest.plannedMinutes, 2),
            },
          ]
        : []),
      {
        label: "Giờ công thực tế (phút)",
        mine: minutes(values.actualMinutes),
        latest: formatNumber(latest.actualMinutes, 2),
      },
      {
        label: "Kết quả (%)",
        mine: formatNumber(values.resultPercent ?? null, 2),
        latest: formatNumber(latest.resultPercent, 2),
      },
      {
        label: "GPLV",
        mine: values.workPermit ?? "",
        latest: latest.workPermit ?? "",
      },
      {
        label: "5S",
        mine: values.fiveS?.trim() ?? "",
        latest: latest.fiveS ?? "",
      },
      {
        label: "Diễn giải",
        mine: values.explanation?.trim() ?? "",
        latest: latest.explanation ?? "",
      },
    ];
  };

  /** rowVersionOverride: ghi đè sau xung đột (lưu với rowVersion của bản mới nhất). */
  const save = async (rowVersionOverride?: string) => {
    if (!editingForm) return;
    const workCategoryId = editingItem?.workCategoryId ?? editing?.categoryId;
    if (workCategoryId === undefined) return;
    let values: RowFormValues;
    try {
      values = await rowForm.validateFields();
    } catch {
      return;
    }
    // Dòng từ kế hoạch: cột (1)–(11) không có ô nhập → lấy theo dòng (Server cũng bỏ qua các cột này)
    if (editingItem && !editingItem.isUnplanned)
      values = { ...toCommonFormValues(editingItem, editingForm), ...values };

    const planned = parseMinutesInput(
      values.plannedMinutes,
      effectiveWorkerCount(values.workers, values.workerCount),
    );
    const actual = parseMinutesInput(
      values.actualMinutes,
      effectiveWorkerCount(values.workers, values.workerCount),
    );
    if (planned === undefined || actual === undefined) {
      rowForm.setFields([
        {
          name: planned === undefined ? "plannedMinutes" : "actualMinutes",
          errors: ["Nhập số phút hoặc dạng 8h"],
        },
      ]);
      return;
    }

    const request: ReportItemRequest = {
      ...toCommonRequest(values, workCategoryId),
      // Giờ KH chỉ Server nhận với dòng thêm ở báo cáo; dòng từ kế hoạch giữ giờ KH cũ
      plannedMinutes: planned,
      actualMinutes: actual,
      resultPercent: values.resultPercent ?? null,
      workPermit: values.workPermit ?? null,
      fiveS: values.fiveS?.trim() || null,
      explanation: values.explanation?.trim() || null,
    };
    try {
      if (editingItem) {
        await saveMutation.mutateAsync({
          mode: "update",
          id: editingItem.id,
          request: {
            ...request,
            rowVersion:
              rowVersionOverride ??
              editing?.rowVersion ??
              editingItem.rowVersion,
          },
        });
      } else {
        await saveMutation.mutateAsync({
          mode: "create",
          formId: editingForm.formId,
          request,
        });
      }
      editor.cancelEdit();
      setConflict(undefined);
    } catch (error) {
      const apiError = toApiError(error);
      const latest = apiError.data as WorkReportItem | undefined;
      if (apiError.status === 409 && latest && editingItem) {
        // Người khác vừa sửa: giữ bản đang gõ, cho xem khác nhau ở ô nào rồi chọn
        setConflict({
          latest,
          fields: diffConflictFields(conflictFields(values, latest)),
        });
        return;
      }
      if (apiError.status === 409) {
        notify.warning(apiError.message, {
          toastId: `conflict-${editingItem?.id ?? "draft"}`,
        });
        editor.cancelEdit();
        return;
      }
      if (!applyServerErrors(rowForm, error)) notify.apiError(error);
    }
  };

  const handleSave = () => {
    void save();
  };

  const conflictModal = conflict && (
    <ConflictResolveModal
      open
      subject={`Dòng báo cáo ${conflict.latest.code}`}
      updatedByName={conflict.latest.updatedByName ?? conflict.latest.updatedBy}
      updatedAt={conflict.latest.updatedAt}
      fields={conflict.fields}
      saving={saveMutation.isPending}
      onUseLatest={() => {
        setConflict(undefined);
        editor.cancelEdit();
      }}
      onOverwrite={() => {
        editor.setRowVersion(conflict.latest.rowVersion);
        void save(conflict.latest.rowVersion);
      }}
      onClose={() => setConflict(undefined)}
    />
  );

  const confirmDelete = (item: WorkReportItem) =>
    modal.confirm({
      title: `Xóa dòng báo cáo ${item.code}?`,
      content: "Vật tư báo cáo gắn với dòng này cũng bị xóa.",
      okText: "Xóa",
      okButtonProps: { danger: true },
      cancelText: "Hủy",
      onOk: async () => {
        try {
          await deleteMutation.mutateAsync(item.id);
          notify.success("Đã xóa dòng báo cáo.");
        } catch (error) {
          notify.apiError(error);
        }
      },
    });

  const isHeaderRow = (row: Row) => isSheetHeaderRow(row);
  const isEditingRow = (row: Row) =>
    (row.kind === "item" && editing?.itemId === row.item.id) ||
    row.kind === "draft";
  const itemOf = (row: Row) =>
    row.kind === "item" || row.kind === "suggestion" ? row.item : undefined;
  const reportItemOf = (row: Row) =>
    row.kind === "item" ? row.item : undefined;

  const renderHeader = (row: Row) => {
    if (row.kind === "section") {
      const key = sectionKey(row.section.key);
      return (
        <SheetSectionHeader
          section={row.section}
          expanded={!collapse.collapsed.has(key)}
          onToggle={() => collapse.toggle(key)}
        />
      );
    }
    if (row.kind === "unit") {
      const { form } = row;
      return (
        <SheetUnitHeader
          form={form}
          phase="REPORT"
          expanded={!collapse.collapsed.has(unitKey(form.formId))}
          onToggle={() => collapse.toggle(unitKey(form.formId))}
          collapsedLabel={`${form.itemCount} dòng`}
          editorNames={editor.editorNamesOf(form.formId)}
          // Nhân lực quy đổi vượt số người có mặt (tab Nhân sự tổ): cảnh báo ngay khi nhập
          // extra={<AttendanceWarning attendance={form.attendance} />}
        />
      );
    }
    if (row.kind !== "group") return null;
    const key = groupKey(row.form.formId, row.category.id);
    return (
      <SheetGroupHeader
        category={row.category}
        count={row.count}
        suggestionCount={row.suggestionCount}
        expanded={!collapse.collapsed.has(key)}
        onToggle={() => collapse.toggle(key)}
        canAdd={row.form.canCreate && row.category.isActive && !isBusy}
        onAdd={() => editor.startDraft(row.form, row.category.id)}
      />
    );
  };

  const { leaf, leafColumns } = createGridLeafColumns<
    WorkReportItem,
    WeeklyReportForm
  >();
  const ctx = {
    leaf,
    categories,
    week,
    renderHeader,
    isHeaderRow,
    isEditingRow,
    itemOf,
    renderTt: (row: Row) => {
      // Dòng đã hủy: số TT + chữ H, rê chuột vào H xem người hủy / lý do
      if (row.kind === "item" && row.item.isCancelled)
        return (
          <span className="inline-flex items-center gap-1">
            {row.item.tt}
            <Tooltip title={cancelTooltip(row.item)}>
              <span
                tabIndex={0}
                aria-label={`Đã hủy ${row.item.code}: ${row.item.cancelReason ?? ""}`}
                className="cursor-help font-semibold text-error no-underline"
              >
                H
              </span>
            </Tooltip>
          </span>
        );
      if (row.kind === "item") return row.item.tt;
      return <PlusOutlined className="text-primary" aria-label="Dòng mới" />;
    },
    renderCode: (row: Row) => {
      if (row.kind === "draft")
        return <Typography.Text type="secondary">Tự sinh</Typography.Text>;
      const item = itemOf(row);
      // Báo cáo đánh mã riêng: dòng đưa từ kế hoạch hiện kèm mã KH gốc khi rê chuột
      const planCode =
        row.kind === "item" &&
        row.item.planCode &&
        row.item.planCode !== row.item.code
          ? `Mã KH: ${row.item.planCode}`
          : undefined;
      // Việc phát sinh nhận biết bằng nền dòng; rê chuột mã để thấy chữ
      const unplannedText =
        row.kind === "item" && row.item.isUnplanned
          ? "Việc phát sinh (không có trong kế hoạch)"
          : undefined;
      const editText =
        row.kind === "item" && item ? lastEditText(item) : undefined;
      return (
        // Phát sinh: nền dòng; đã hủy: chữ H ở cột TT (không ghi nhãn ở ô mã)
        <span className="inline-flex items-center">
          <Tooltip
            title={
              planCode || unplannedText || editText ? (
                <>
                  {unplannedText && <div>{unplannedText}</div>}
                  {planCode && <div>{planCode}</div>}
                  {editText && <div>{editText}</div>}
                </>
              ) : undefined
            }
          >
            <span className="font-mono">{item?.code}</span>
          </Tooltip>
        </span>
      );
    },
    categoryIdOf: (row: Row) =>
      row.kind === "item" || row.kind === "suggestion"
        ? row.item.workCategoryId
        : row.kind === "draft"
          ? row.categoryId
          : undefined,
    // Chỉ gọi cho dòng công việc (dòng tiêu đề gộp ô); dòng nhóm cấp trên không có form
    unitNameOf: (row: Row) => (row.kind === "section" ? "" : row.form.unitName),
    unitIdOf: (row: Row) => (row.kind === "section" ? 0 : row.form.unitId),
    laborTypeOf: (row: Row) =>
      row.kind === "section" ? undefined : row.form.laborType,
    engineerNamesOf: (row: Row) =>
      row.kind === "section" ? undefined : row.form.engineerNames,
    engineerOptions: editor.engineerOptions,
    rowForm,
    editingWorkers: editingItem?.workers,
    editingWholeGroups: editingItem?.wholeGroups,
    isLeadingLocked: isPlanRow,
    renderFillable: (
      row: Row,
      field: keyof RowFormValues,
      display: ReactNode,
    ) =>
      canQuickFill(row) && row.kind === "item" && !row.item.note ? (
        <FillCell
          label="ghi chú"
          onFill={() => quickFill(row.form, row.item, field)}
        />
      ) : (
        display
      ),
    onSave: handleSave,
  };

  /**
   * Ô phần thực hiện: đang sửa → control; dòng chưa nhập (sửa được) → ô "Nhập" bấm để nhập ngay ô này;
   * dòng báo cáo → giá trị; tiêu đề → trống.
   */
  const reportCell = (
    row: Row,
    field: keyof RowFormValues,
    label: string,
    control: ReactNode,
    display: (item: WorkReportItem) => ReactNode,
  ) => {
    if (isEditingRow(row)) return control;
    const item = reportItemOf(row);
    if (!item) return null;
    if (canQuickFill(row) && row.kind === "item")
      return (
        <FillCell
          label={label}
          onFill={() => quickFill(row.form, row.item, field)}
          // GPLV / 5S chép từ kế hoạch: hiện giá trị mặc định (vẫn bấm để nhập)
          value={
            field === "workPermit"
              ? row.item.workPermit
              : field === "fiveS"
                ? row.item.fiveS
                : undefined
          }
        />
      );
    return display(item);
  };

  const columns: TableColumnsType<Row> = [
    ...commonLeadingColumns(ctx),
    {
      title: "Giờ công thực hiện (phút)",
      key: "minutes",
      children: [
        leaf({
          title: headerTitle("Theo kế hoạch", 11),
          key: "plannedMinutes",
          width: 110,
          align: "center",
          render: (_, row) => {
            // Dòng thêm ở báo cáo (mới / việc phát sinh): tự điền giờ KH; dòng từ kế hoạch: giữ giờ KH
            const isOwnPlanned =
              row.kind === "draft" ||
              (row.kind === "item" && row.item.isUnplanned);
            if (isEditingRow(row) && isOwnPlanned) {
              return (
                <Form.Item
                  name="plannedMinutes"
                  className="mb-0"
                  rules={[{ required: true, message: "Nhập giờ KH" }]}
                >
                  <MinutesInput
                    aria-label="Giờ công kế hoạch"
                    onPressEnter={handleSave}
                  />
                </Form.Item>
              );
            }
            const item = reportItemOf(row);
            return item ? formatNumber(item.plannedMinutes, 2) : null;
          },
        }),
        leaf({
          title: headerTitle("Theo thực tế", 12),
          key: "actualMinutes",
          width: 110,
          align: "center",
          render: (_, row) =>
            reportCell(
              row,
              "actualMinutes",
              "giờ công thực tế",
              <Form.Item name="actualMinutes" className="mb-0">
                <MinutesInput
                  aria-label="Giờ công thực tế"
                  onPressEnter={handleSave}
                />
              </Form.Item>,
              (item) =>
                item.actualMinutes === null ||
                item.actualMinutes === undefined ? (
                  item.isCancelled ? null : (
                    <Tooltip title="Chưa nhập giờ thực tế: chưa tính giờ công">
                      <span className="text-text-secondary">{EMPTY_TEXT}</span>
                    </Tooltip>
                  )
                ) : (
                  formatNumber(item.actualMinutes, 2)
                ),
            ),
        }),
        leaf({
          title: headerTitle("Chênh lệch", 13),
          key: "diff",
          width: 90,
          align: "center",
          render: (_, row) => {
            const item = reportItemOf(row);
            if (
              !item ||
              isEditingRow(row) ||
              item.diffMinutes === null ||
              item.diffMinutes === undefined
            )
              return null;
            const diff = item.diffMinutes;
            return (
              // Chênh lệch = kế hoạch − thực tế: âm = làm vượt giờ kế hoạch (đỏ), dương = ít hơn kế hoạch (xanh)
              <span
                className={
                  diff < 0 ? "text-error" : diff > 0 ? "text-success" : ""
                }
              >
                {formatNumber(diff, 2)}
              </span>
            );
          },
        }),
      ],
    },
    leaf({
      title: headerTitle("Kết quả thực hiện", 14),
      key: "resultPercent",
      width: 100,
      align: "center",
      render: (_, row) =>
        reportCell(
          row,
          "resultPercent",
          "kết quả thực hiện",
          <Form.Item name="resultPercent" className="mb-0">
            <InputNumber
              aria-label="Kết quả thực hiện"
              min={0}
              max={100}
              className="w-full"
              suffix="%"
            />
          </Form.Item>,
          (item) =>
            item.resultPercent === null || item.resultPercent === undefined
              ? EMPTY_TEXT
              : `${formatNumber(item.resultPercent, 2)}%`,
        ),
    }),
    leaf({
      title: headerTitle("GPLV", 15),
      key: "workPermit",
      width: 150,
      align: "center",
      render: (_, row) =>
        reportCell(
          row,
          "workPermit",
          "GPLV",
          <Form.Item
            name="workPermit"
            className="mb-0"
            // Cột DB 20 ký tự: 3 lựa chọn hoặc chữ ngắn
            rules={[{ max: 20, message: "Tối đa 20 ký tự" }]}
          >
            <AutoComplete
              aria-label="Giấy phép làm việc"
              allowClear
              options={WORK_PERMIT_OPTIONS}
              filterOption={(inputValue, option) =>
                String(option?.label ?? option?.value ?? "")
                  .toLowerCase()
                  .includes(inputValue.toLowerCase())
              }
            />
          </Form.Item>,
          (item) => wrapText(item.workPermit), // Hoặc giữ item.workPermit ?? EMPTY_TEXT tùy độ dài text
        ),
    }),
    leaf({
      title: headerTitle("5S", 16),
      key: "fiveS",
      width: 150,
      align: "center",
      render: (_, row) =>
        reportCell(
          row,
          "fiveS",
          "5S",
          <Form.Item
            name="fiveS"
            className="mb-0"
            rules={[{ max: 255, message: "Tối đa 255 ký tự" }]}
          >
            <AutoComplete aria-label="5S" options={FIVE_S_SUGGESTIONS} />
          </Form.Item>,
          (item) => wrapText(item.fiveS),
        ),
    }),
    leaf({
      title: headerTitle(
        "Diễn giải (Phương án, biện pháp xử lý, lý do chưa hoàn thành)",
        17,
      ),
      key: "explanation",
      width: 220,
      align: "center",
      render: (_, row) =>
        reportCell(
          row,
          "explanation",
          "diễn giải",
          <Form.Item
            name="explanation"
            className="mb-0"
            rules={[{ max: 1000, message: "Tối đa 1000 ký tự" }]}
          >
            <Input.TextArea
              aria-label="Diễn giải"
              autoSize={{ minRows: 1, maxRows: 4 }}
            />
          </Form.Item>,
          (item) => wrapText(item.explanation),
        ),
    }),
    ...commonTrailingColumns(ctx),
    ...(canEditAny
      ? [
          leaf({
            title: "Thao tác",
            key: "actions",
            width: 76,
            fixed: "right",
            align: "center",
            render: (_, row) => {
              if (isEditingRow(row))
                return (
                  <EditingActions
                    saving={saveMutation.isPending}
                    onSave={handleSave}
                    onCancel={editor.cancelEdit}
                  />
                );
              const item = reportItemOf(row);
              if (!item || row.kind === "section") return null;
              // Dòng từ kế hoạch: không xóa, có Hủy / Bỏ hủy; dòng đã hủy không sửa
              const canChange = editor.canUpdateItem(row.form, item);
              return (
                <ItemActions
                  code={item.code}
                  // Dòng từ kế hoạch chưa nhập: bấm thẳng vào ô để nhập, chưa hiện nút sửa
                  canUpdate={
                    canChange &&
                    !item.isCancelled &&
                    (item.isUnplanned || isFilled(item))
                  }
                  canDelete={
                    item.isUnplanned && editor.canDeleteItem(row.form, item)
                  }
                  disabled={isBusy}
                  lockedBy={editor.lockOf(row.form.formId, item.id)?.fullName}
                  onEdit={() => startEdit(row.form, item)}
                  onDelete={() => confirmDelete(item)}
                  extra={
                    canChange && !item.isUnplanned ? (
                      item.isCancelled ? (
                        <Tooltip title="Bỏ hủy">
                          <Button
                            type="text"
                            size="small"
                            aria-label={`Bỏ hủy dòng ${item.code}`}
                            icon={<UndoOutlined className="text-primary" />}
                            disabled={isBusy || cancelMutation.isPending}
                            onClick={() => confirmRestore(item)}
                          />
                        </Tooltip>
                      ) : (
                        <Tooltip title="Hủy (việc không thực hiện)">
                          <Button
                            type="text"
                            size="small"
                            danger
                            aria-label={`Hủy dòng ${item.code}`}
                            icon={<StopOutlined />}
                            disabled={isBusy || cancelMutation.isPending}
                            onClick={() => setCancelling(item)}
                          />
                        </Tooltip>
                      )
                    ) : undefined
                  }
                />
              );
            },
          }),
        ]
      : []),
  ];

  return (
    <Form<RowFormValues> form={rowForm} component={false}>
      <ConfigProvider theme={SHEET_TABLE_THEME}>
        <div
          ref={containerRef}
          onKeyDown={(event: KeyboardEvent<HTMLDivElement>) => {
            if (event.key === "Escape") editor.cancelEdit();
          }}
          className="min-h-72 flex-1 overflow-hidden"
        >
          <Table<Row>
            rowKey="key"
            size="small"
            bordered
            columns={columns}
            dataSource={rows}
            pagination={false}
            components={COLLAPSIBLE_TABLE_COMPONENTS}
            tableLayout="fixed"
            scroll={{ x: sumColumnWidths(leafColumns), y: scrollY }}
            title={() => (
              <div className="text-center text-sm font-bold uppercase">
                {grid.title}
              </div>
            )}
            className={SHEET_TABLE_CLASS}
            onRow={(row) => ({
              ...collapsibleRowProps(row.collapsed),
              onDoubleClick: () => {
                if (row.kind !== "item" || isBusy) return;
                const lock = editor.lockOf(row.form.formId, row.item.id);
                if (lock && editor.canUpdateItem(row.form, row.item)) {
                  notify.info(`${lock.fullName} đang sửa dòng này.`, {
                    toastId: `lock-${row.item.id}`,
                  });
                  return;
                }
                startEdit(row.form, row.item);
              },
            })}
            rowClassName={(row) =>
              isEditingRow(row)
                ? EDITING_ROW_CLASS
                : row.kind === "item" && row.item.isCancelled
                  ? CANCELLED_ROW_CLASS
                  : row.kind === "item" && row.item.isUnplanned
                    ? UNPLANNED_ROW_CLASS
                    : ""
            }
            locale={{
              emptyText: "Chưa có đầu mục công việc áp dụng cho xưởng.",
            }}
          />
        </div>
      </ConfigProvider>
      {conflictModal}
      <CancelReportItemModal
        item={cancelling}
        saving={cancelMutation.isPending}
        onSubmit={(reason) => {
          if (cancelling) void toggleCancel(cancelling, reason);
        }}
        onClose={() => setCancelling(undefined)}
      />
    </Form>
  );
};
