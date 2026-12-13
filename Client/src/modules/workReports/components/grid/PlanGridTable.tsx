import { PlusOutlined } from "@ant-design/icons";
import {
  App,
  AutoComplete,
  ConfigProvider,
  Form,
  Table,
  Tooltip,
  Typography,
  type TableColumnsType,
} from "antd";
import { useState, type KeyboardEvent } from "react";
import { toApiError } from "@/shared/api/axiosClient";
import { useTableScrollY } from "@/shared/hooks/useTableScrollY";
import { applyServerErrors } from "@/shared/utils/formErrors";
import { MinutesInput } from "@/modules/workReports/components/MinutesInput";
import { formatNumber } from "@/shared/utils/format";
import { notify } from "@/shared/utils/notify";
import { collapsibleRowProps } from "@/modules/workReports/components/collapsible/CollapsibleTable";
import {
  WINDOWED_TABLE_COMPONENTS,
  WindowPaddingProvider,
  useWindowedRows,
  withCellMemo,
} from "@/modules/workReports/components/grid/windowedRows";
import { ConflictResolveModal } from "@/modules/workReports/components/ConflictResolveModal";
import {
  diffConflictFields,
  type ConflictField,
} from "@/modules/workReports/utils/conflictFields";
import {
  EditingActions,
  ItemActions,
} from "@/modules/workReports/components/grid/GridRowActions";
import {
  SheetAddRowButton,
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
  FiveSField,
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
import { useGridColumnFilters } from "@/modules/workReports/components/grid/gridColumnFilters";
import {
  EDITING_ROW_CLASS,
  SHEET_TABLE_CLASS,
  SHEET_TABLE_THEME,
} from "@/modules/workReports/constants/sheetTable";
import { WORK_PERMIT_OPTIONS } from "@/modules/workReports/constants/workReportOptions";
import {
  useDeletePlanItem,
  useSavePlanItem,
} from "@/modules/workReports/hooks/useWorkReportQueries";
import type {
  PlanItemRequest,
  WeeklyPlanForm,
  WorkPlanGrid,
  WorkPlanItem,
} from "@/modules/workReports/types/workReports";
import {
  effectiveWorkerCount,
  parseMinutesInput,
} from "@/modules/workReports/utils/workReportUtils";
import { sumColumnWidths } from "@/modules/workReports/utils/sheetTableColumns";

type Row = SheetRow<WorkPlanItem, WeeklyPlanForm>;

interface PlanGridTableProps {
  grid: WorkPlanGrid;
  /** Tổ/kíp hiển thị (đã lọc), theo thứ tự I, II… */
  forms: WeeklyPlanForm[];
  /** Bỏ dòng đầu mục không có dòng nào (bảng chỉ xem, vd tab Hôm nay); mặc định hiện mọi đầu mục đang dùng. */
  hideEmptyGroups?: boolean;
  /** Nhóm cấp trên tổ/kíp (vd mỗi xưởng 1 nhóm khi gộp nhiều xưởng vào 1 bảng); không có = không có cấp này. */
  sections?: SheetSection[];
}

/**
 * Bảng KẾ HOẠCH tuần (AntD Table, giống sheet Excel): mọi tổ/kíp trong 1 bảng (dòng I, II… tô vàng), mỗi tổ nhóm theo
 * đầu mục (dòng A, B… tô xanh). Thêm / sửa / xóa tự do trong hạn kế hoạch theo quyền (canCreate/canUpdate/canDelete);
 * quá hạn thì khóa, chỉ admin mở khóa. Sửa tại chỗ: double-click hoặc bút; Enter lưu, Esc hủy.
 */
export const PlanGridTable = ({
  grid,
  forms,
  hideEmptyGroups = false,
  sections,
}: PlanGridTableProps) => {
  const { modal } = App.useApp();
  const { containerRef, scrollY } = useTableScrollY();
  const { week, categories } = grid;
  const editor = useSheetEditor<WorkPlanItem, WeeklyPlanForm>(
    forms,
    week,
    "PLAN",
  );
  /** Lưu bị 409: bản mới nhất + các ô khác nhau (chờ chọn dùng bản mới / ghi đè). */
  const [conflict, setConflict] = useState<{
    latest: WorkPlanItem;
    fields: ConflictField[];
  }>();
  const { rowForm, editing, editingForm, editingItem, isBusy, collapse } =
    editor;
  const saveMutation = useSavePlanItem();
  const deleteMutation = useDeletePlanItem();

  // Lọc kiểu Excel ở cột (3), (5), (10): chỉ đổi dòng hiển thị; đang lọc thì ẩn đầu mục / tổ không còn dòng
  const filter = useGridColumnFilters<WorkPlanItem, WeeklyPlanForm>({
    forms,
    categories,
    sections,
    editing,
  });
  const rows = useSheetRows<WorkPlanItem, WeeklyPlanForm>({
    forms: filter.forms,
    categories,
    hideEmptyGroups: hideEmptyGroups || filter.isActive,
    sections: filter.sections,
    editing,
    collapsed: collapse.collapsed,
    // Nút "Thêm" cuối mỗi đầu mục đã có dòng (12/12/2026)
    addRows: true,
  });
  // Xưởng nhiều dòng: chỉ vẽ dòng đang nhìn thấy (cuộn tới đâu vẽ tới đó) — windowedRows.tsx
  const windowed = useWindowedRows(rows, scrollY, [
    isBusy,
    editing,
    editingForm,
    editingItem,
  ]);

  const canEditAny = forms.some((form) => form.canEditNow);

  const startEdit = (form: WeeklyPlanForm, item: WorkPlanItem) => {
    if (!editor.canUpdateItem(form, item)) return;
    editor.startEdit(form, item, {
      ...toCommonFormValues(item, form),
      plannedMinutes: item.plannedMinutes?.toString() ?? undefined,
      workPermit: item.workPermit ?? null,
      fiveS: item.fiveS ?? undefined,
    });
  };

  /** Ô để so khi xung đột: phần chung + giờ công KH. */
  const conflictFields = (
    values: RowFormValues,
    latest: WorkPlanItem,
  ): ConflictField[] => [
    ...commonConflictFields(
      values,
      latest,
      editingItem?.workers ?? [],
      editor.engineerOptions,
      editingItem?.wholeGroups,
    ),
    {
      label: "Giờ công KH (phút)",
      mine: formatNumber(
        parseMinutesInput(
          values.plannedMinutes,
          effectiveWorkerCount(values.workers, values.workerCount),
        ) ?? null,
        2,
      ),
      latest: formatNumber(latest.plannedMinutes, 2),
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
  ];

  /** rowVersionOverride: ghi đè sau xung đột (lưu với rowVersion của bản mới nhất). */
  const save = async (rowVersionOverride?: string) => {
    if (!editingForm) return;
    // Đầu mục cố định theo nhóm: dòng đang sửa giữ đầu mục của nó, dòng mới lấy nhóm đã bấm "Thêm dòng"
    const workCategoryId = editingItem?.workCategoryId ?? editing?.categoryId;
    if (workCategoryId === undefined) return;
    let values: RowFormValues;
    try {
      values = await rowForm.validateFields();
    } catch {
      return;
    }

    const planned = parseMinutesInput(
      values.plannedMinutes,
      effectiveWorkerCount(values.workers, values.workerCount),
    );
    if (planned === undefined) {
      rowForm.setFields([
        { name: "plannedMinutes", errors: ["Nhập số phút hoặc dạng 8h"] },
      ]);
      return;
    }

    const request: PlanItemRequest = {
      ...toCommonRequest(values, workCategoryId),
      plannedMinutes: planned,
      // (15) GPLV, (16) 5S dự kiến: chép sang báo cáo làm giá trị mặc định
      workPermit: values.workPermit ?? null,
      fiveS: values.fiveS?.trim() || null,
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
      const latest = apiError.data as WorkPlanItem | undefined;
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
      subject={`Dòng kế hoạch ${conflict.latest.code}`}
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

  const confirmDelete = (item: WorkPlanItem) =>
    modal.confirm({
      title: `Xóa dòng kế hoạch ${item.code}?`,
      content:
        "Vật tư kế hoạch gắn với dòng này cũng bị xóa. Mã công việc đã cấp không dùng lại.",
      okText: "Xóa",
      okButtonProps: { danger: true },
      cancelText: "Hủy",
      onOk: async () => {
        try {
          await deleteMutation.mutateAsync(item.id);
          notify.success("Đã xóa dòng kế hoạch.");
        } catch (error) {
          notify.apiError(error);
        }
      },
    });

  const isHeaderRow = (row: Row) => isSheetHeaderRow(row);
  const isEditingRow = (row: Row) =>
    (row.kind === "item" && editing?.itemId === row.item.id) ||
    row.kind === "draft";
  const itemOf = (row: Row) => (row.kind === "item" ? row.item : undefined);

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
      return (
        <SheetUnitHeader
          form={row.form}
          phase="PLAN"
          expanded={!collapse.collapsed.has(unitKey(row.form.formId))}
          onToggle={() => collapse.toggle(unitKey(row.form.formId))}
          collapsedLabel={`${row.form.itemCount} dòng`}
          editorNames={editor.editorNamesOf(row.form.formId)}
        />
      );
    }
    if (row.kind !== "group") return null;
    const key = groupKey(row.form.formId, row.category.id);
    return (
      <SheetGroupHeader
        category={row.category}
        count={row.count}
        expanded={!collapse.collapsed.has(key)}
        onToggle={() => collapse.toggle(key)}
        // Đầu mục đã có dòng: nút "Thêm" ở cuối đầu mục (dòng add), không ở tiêu đề
        canAdd={
          row.form.canCreate &&
          row.category.isActive &&
          !isBusy &&
          row.count + row.suggestionCount === 0
        }
        onAdd={() => editor.startDraft(row.form, row.category.id)}
      />
    );
  };

  const { leaf, leafColumns } = createGridLeafColumns<
    WorkPlanItem,
    WeeklyPlanForm
  >();
  const ctx = {
    leaf,
    categories,
    week,
    columnFilter: filter.columnFilter<Row>,
    // (8) Kế hoạch: (9) trống thì gõ số người
    allowManualWorkerCount: true,
    renderHeader,
    isHeaderRow,
    isEditingRow,
    itemOf,
    renderTt: (row: Row) => {
      if (row.kind !== "item")
        return <PlusOutlined className="text-primary" aria-label="Dòng mới" />;
      return row.item.tt;
    },
    renderCode: (row: Row) => {
      if (row.kind === "draft")
        return <Typography.Text type="secondary">Tự sinh</Typography.Text>;
      const item = itemOf(row);
      return (
        <Tooltip title={item ? lastEditText(item) : undefined}>
          <span className="font-mono">{item?.code}</span>
        </Tooltip>
      );
    },
    categoryIdOf: (row: Row) =>
      row.kind === "item"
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
    onSave: handleSave,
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
            if (isHeaderRow(row)) return null;
            if (isEditingRow(row)) {
              return (
                <Form.Item name="plannedMinutes" className="mb-0">
                  <MinutesInput
                    aria-label="Giờ công kế hoạch"
                    onPressEnter={handleSave}
                  />
                </Form.Item>
              );
            }
            return formatNumber(itemOf(row)?.plannedMinutes, 2);
          },
        }),
      ],
    },
    // (15) GPLV, (16) 5S dự kiến (30/11/2026): chép sang báo cáo làm giá trị mặc định
    leaf({
      title: headerTitle("GPLV", 15),
      key: "workPermit",
      ...filter.columnFilter<Row>("workPermit"),
      width: 150,
      align: "center",
      render: (_, row) => {
        if (isHeaderRow(row)) return null;
        if (isEditingRow(row)) {
          return (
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
            </Form.Item>
          );
        }
        const item = itemOf(row);
        return item ? wrapText(item.workPermit) : null;
      },
    }),
    leaf({
      title: headerTitle("5S", 16),
      key: "fiveS",
      ...filter.columnFilter<Row>("fiveS"),
      width: 150,
      align: "center",
      render: (_, row) => {
        if (isHeaderRow(row)) return null;
        if (isEditingRow(row)) {
          return <FiveSField inMinutes={editingForm?.fiveSInMinutes} />;
        }
        const item = itemOf(row);
        return item ? wrapText(item.fiveS) : null;
      },
    }),
    ...commonTrailingColumns(ctx),
    // Thao tác ở cuối, ghim phải; chỉ có khi có tổ/kíp đang nhập
    ...(canEditAny
      ? [
          leaf({
            title: "Thao tác",
            key: "actions",
            width: 76,
            fixed: "right",
            align: "center",
            render: (_, row) => {
              if (row.kind === "add")
                return (
                  <SheetAddRowButton
                    category={row.category}
                    disabled={isBusy}
                    onAdd={() => editor.startDraft(row.form, row.category.id)}
                  />
                );
              if (isEditingRow(row))
                return (
                  <EditingActions
                    saving={saveMutation.isPending}
                    onSave={handleSave}
                    onCancel={editor.cancelEdit}
                  />
                );
              const item = itemOf(row);
              if (!item || row.kind === "section") return null;
              return (
                <ItemActions
                  code={item.code}
                  canUpdate={editor.canUpdateItem(row.form, item)}
                  canDelete={editor.canDeleteItem(row.form, item)}
                  disabled={isBusy}
                  lockedBy={editor.lockOf(row.form.formId, item.id)?.fullName}
                  onEdit={() => startEdit(row.form, item)}
                  onDelete={() => confirmDelete(item)}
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
          <div ref={windowed.ref} className="contents">
            <WindowPaddingProvider value={windowed.padding}>
              <Table<Row>
                rowKey="key"
                size="small"
                bordered
                columns={withCellMemo(columns, windowed.shouldCellUpdate)}
                dataSource={windowed.rows}
                pagination={false}
                components={WINDOWED_TABLE_COMPONENTS}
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
                  isEditingRow(row) ? EDITING_ROW_CLASS : ""
                }
                locale={{
                  emptyText: "Chưa có đầu mục công việc áp dụng cho xưởng.",
                }}
              />
            </WindowPaddingProvider>
          </div>
        </div>
      </ConfigProvider>
      {conflictModal}
    </Form>
  );
};
