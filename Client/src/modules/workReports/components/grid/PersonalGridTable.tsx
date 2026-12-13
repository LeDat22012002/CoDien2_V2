import { PlusOutlined } from "@ant-design/icons";
import {
  App,
  Button,
  ConfigProvider,
  Empty,
  Form,
  Input,
  InputNumber,
  Select,
  Table,
  Tooltip,
  Typography,
  type TableColumnsType,
} from "antd";
import { useState, type KeyboardEvent, type ReactNode } from "react";
import { useTableScrollY } from "@/shared/hooks/useTableScrollY";
import dayjs from "@/shared/utils/dayjs";
import { applyServerErrors } from "@/shared/utils/formErrors";
import { formatNumber } from "@/shared/utils/format";
import { notify } from "@/shared/utils/notify";
import { useAuthStore } from "@/stores/authStore";
import { CollapseToggle } from "@/modules/workReports/components/collapsible/CollapseToggle";
import { FormStatusTag } from "@/modules/workReports/components/FormStatusTag";
import { FormUnlockButton } from "@/modules/workReports/components/grid/FormUnlockButton";
import {
  EditingActions,
  ItemActions,
} from "@/modules/workReports/components/grid/GridRowActions";
import {
  dash,
  headerTitle,
  wrapText,
} from "@/modules/workReports/components/grid/sheetGridShared";
import {
  EDITING_ROW_CLASS,
  GROUP_ROW_BG,
  SHEET_TABLE_CLASS,
  SHEET_TABLE_THEME,
  UNIT_ROW_BG,
  UNPLANNED_ROW_CLASS,
} from "@/modules/workReports/constants/sheetTable";
import { useCollapsedKeys } from "@/modules/workReports/hooks/useCollapsedKeys";
import { useIsPublicWorkReport } from "@/modules/workReports/hooks/workReportViewContext";
import {
  useDeletePlanItem,
  useDeleteReportItem,
  useSavePlanItem,
  useSaveReportItem,
} from "@/modules/workReports/hooks/useWorkReportQueries";
import {
  createSheetLeafColumns,
  sumColumnWidths,
} from "@/modules/workReports/utils/sheetTableColumns";
import { isRowEngineer } from "@/modules/workReports/utils/workReportUtils";
import type {
  WeeklyForm,
  WorkGrid,
  WorkPlanItem,
  WorkReportItem,
  WorkReportRole,
} from "@/modules/workReports/types/workReports";

type PersonalItem = WorkPlanItem | WorkReportItem;

/** Phần của bảng: PLAN = kế hoạch; FIXED = I. Công việc cố định (từ kế hoạch); OTHER = II. Công việc khác (phát sinh). */
type SectionKey = "PLAN" | "FIXED" | "OTHER";

interface SectionInfo {
  key: SectionKey;
  letter: string;
  title: string;
  items: PersonalItem[];
  canAdd: boolean;
}

type Row =
  | { kind: "unit"; key: string; form: WeeklyForm; count: number }
  | { kind: "group"; key: string; form: WeeklyForm; section: SectionInfo }
  | {
      kind: "item";
      key: string;
      form: WeeklyForm;
      item: PersonalItem;
      tt: number;
      section: SectionKey;
    }
  | { kind: "draft"; key: string; form: WeeklyForm; section: SectionKey }
  | { kind: "add"; key: string; form: WeeklyForm; section: SectionKey };

/** Dòng đang sửa / thêm: itemId trống = dòng mới ở section. */
interface Editing {
  formId: number;
  itemId?: number;
  section: SectionKey;
}

interface RowValues {
  assigneeId: number;
  description: string;
  /** Hằng ngày (T2–T7): (6) là phút mỗi ngày, Server nhân số ngày có mặt. */
  /** (4) "DAILY" = Hằng ngày (T2–T7), còn lại ngày "YYYY-MM-DD" trong tuần. */
  start?: string | null;
  /** (5) Ngày kết thúc; trống = bằng ngày thực hiện. Hằng ngày: bỏ qua. */
  end?: string | null;
  /** (6) Tổng phút KH của dòng: người nhập tự tính (kể cả Hằng ngày). */
  planned?: number | null;
  actual?: number | null;
  resultPercent?: number | null;
  explanation?: string | null;
  note?: string | null;
}

/** Ô người thực hiện của dòng nhóm (trưởng nhóm nhập, hiện tiền tố đơn vị "KHTH"). */
const GROUP_ASSIGNEE = 0;
const DAILY_TEXT = "Hằng ngày";
/** Giá trị ô (4) của dòng Hằng ngày. */
const DAILY_VALUE = "DAILY";
const WEEKDAY_LABELS = ["T2", "T3", "T4", "T5", "T6", "T7", "CN"];
const MANAGER_ROLES: WorkReportRole[] = [
  "ADMIN",
  "WORKSHOP_MANAGER",
  "TEAM_MANAGER",
];

const isHeaderRow = (row: Row) =>
  row.kind === "unit" || row.kind === "group" || row.kind === "add";

const isGroupRow = (form: WeeklyForm, item: PersonalItem) =>
  !item.engineers[0] ||
  !form.engineers.some((x) => x.employeeId === item.engineers[0].employeeId);

const assigneeOrder = (form: WeeklyForm, item: PersonalItem) => {
  const index = form.engineers.findIndex(
    (x) => x.employeeId === item.engineers[0]?.employeeId,
  );
  return index < 0 ? Number.MAX_SAFE_INTEGER : index;
};

/** Hằng ngày trước, rồi theo ngày thực hiện. */
const dayOrderKey = (item: PersonalItem) =>
  item.dayMode === "DAILY" ? "0" : `1${itemRange(item)[0]}`;

/** Theo từng người (thứ tự KS được phân công, dòng nhóm cuối) → Hằng ngày trước → ngày thực hiện → thứ tự nhập. */
const sortItems = (form: WeeklyForm, items: PersonalItem[]) =>
  [...items].sort(
    (a, b) =>
      assigneeOrder(form, a) - assigneeOrder(form, b) ||
      dayOrderKey(a).localeCompare(dayOrderKey(b)) ||
      a.sortOrder - b.sortOrder ||
      a.id - b.id,
  );

const minutesView = (value?: number | null) =>
  value == null ? dash : formatNumber(value);

/** Ngày đầu / cuối của dòng "có ngày" (WorkDates lưu [bắt đầu, kết thúc]; dòng cũ lấy StartDate / EndDate). */
const itemRange = (item: PersonalItem): [string, string] => {
  const dates = item.workDates?.length ? item.workDates : null;
  return [
    (dates?.[0] ?? item.startDate).slice(0, 10),
    (dates?.[dates.length - 1] ?? item.endDate ?? item.startDate).slice(0, 10),
  ];
};

const dateText = (value: string) => dayjs(value).format("DD/MM/YYYY");

interface PersonalGridTableProps {
  grid: WorkGrid;
  forms: WeeklyForm[];
  /**
   * Trang Nhập báo cáo (member): KS chỉ thấy dòng của mình (người thực hiện = mình); quản lý / đội trưởng vẫn thấy hết.
   * Trang chi tiết tuần (quản lý) / toàn nhà máy: thấy hết.
   */
  ownRowsOnly?: boolean;
}

/**
 * Bảng công việc form báo cáo theo cá nhân (nhóm KHTH, 13/12/2026): cùng giao diện sheet với bảng xưởng (thanh tiêu đề,
 * tiêu đề cột 2 dòng có số cột, dòng tổ vàng / nhóm xanh, nút Thêm cuối nhóm, sửa tại chỗ), cột theo file Excel KHTH:
 * (1) TT · (2) Người thực hiện · (3) Nội dung · (4) Ngày thực hiện · (5) Ngày kết thúc · (6) KH · (7) Thực tế ·
 * (8)=(6)−(7) · (9) Kết quả · (10) Diễn giải · (11) Ghi chú.
 * Kế hoạch: 1 nhóm công việc tuần. Báo cáo: I. Công việc cố định (từ kế hoạch, chỉ nhập (7)(9)(10)(11)) + II. Công việc khác.
 * Hằng ngày: (4)(5) ghi "Hằng ngày". (6) luôn là tổng phút người nhập tự tính, hệ thống không nhân / trừ ngày vắng.
 */
export const PersonalGridTable = ({
  grid,
  forms: allForms,
  ownRowsOnly = false,
}: PersonalGridTableProps) => {
  const { modal } = App.useApp();
  const [rowForm] = Form.useForm<RowValues>();
  const currentUser = useAuthStore((state) => state.user);
  const myId = currentUser?.employeeId ?? null;
  const [editing, setEditing] = useState<Editing>();
  const collapse = useCollapsedKeys();
  const isPublic = useIsPublicWorkReport();
  const { containerRef, scrollY } = useTableScrollY();
  const savePlan = useSavePlanItem();
  const saveReport = useSaveReportItem();
  const deletePlan = useDeletePlanItem();
  const deleteReport = useDeleteReportItem();
  const isReport = grid.phase === "REPORT";
  const isSaving = savePlan.isPending || saveReport.isPending;
  const isBusy = !!editing;
  const watchedStart = Form.useWatch("start", rowForm);
  const daily = watchedStart === DAILY_VALUE;
  const watchedPlanned = Form.useWatch("planned", rowForm);
  const watchedActual = Form.useWatch("actual", rowForm);

  // Ô chọn ngày (4)(5): các ngày T2 → CN của tuần đang xem, (4) thêm "Hằng ngày" đầu danh sách
  const weekStart = dayjs(grid.week.startDate);
  const weekDays = Array.from({ length: 7 }, (_, index) => {
    const day = weekStart.add(index, "day");
    return {
      value: day.format("YYYY-MM-DD"),
      label: `${WEEKDAY_LABELS[index]} · ${day.format("DD/MM")}`,
    };
  });
  const startOptions = [
    { value: DAILY_VALUE, label: `${DAILY_TEXT} (T2–T7)` },
    ...weekDays,
  ];
  // (5): chỉ các ngày từ ngày thực hiện trở đi
  const endOptions = weekDays.filter(
    (day) => !watchedStart || daily || day.value >= watchedStart,
  );

  // Nhập báo cáo (member): KS chỉ thấy dòng mình là người thực hiện (gồm dòng trưởng nhóm tự nhập)
  const forms: WeeklyForm[] = allForms.map((form) =>
    ownRowsOnly && !MANAGER_ROLES.includes(form.role)
      ? ({
          ...form,
          items: (form.items as PersonalItem[]).filter(
            (item) => myId != null && item.engineers[0]?.employeeId === myId,
          ),
        } as WeeklyForm)
      : form,
  );

  const isMember = (form: WeeklyForm) =>
    myId != null && form.engineers.some((x) => x.employeeId === myId);
  const isManager = (form: WeeklyForm) => MANAGER_ROLES.includes(form.role);

  // ---------- Dòng của bảng ----------
  const sectionsOf = (form: WeeklyForm): SectionInfo[] => {
    const items = form.items as PersonalItem[];
    const canCreate = form.canEditNow && form.canCreate;
    return isReport
      ? [
          {
            key: "FIXED",
            letter: "I",
            title: "Công việc cố định",
            items: items.filter((x) => !(x as WorkReportItem).isUnplanned),
            // Thêm thẳng vào mục I khi không lập kế hoạch trên web (dòng isFixed, 13/12/2026)
            canAdd: canCreate,
          },
          {
            key: "OTHER",
            letter: "II",
            title: "Công việc khác (phát sinh)",
            items: items.filter((x) => (x as WorkReportItem).isUnplanned),
            canAdd: canCreate,
          },
        ]
      : [
          {
            key: "PLAN",
            letter: "I",
            title: "Công việc kế hoạch tuần",
            items,
            canAdd: canCreate,
          },
        ];
  };

  /**
   * Mỗi KS 1 đơn vị (13/12/2026): nhóm có nhiều đơn vị → mỗi người 1 dòng tiêu đề vàng (tên, trạng thái, mở khóa riêng
   * từng người). Kế hoạch chỉ 1 phần nên bỏ dòng xanh, việc nằm ngay dưới tên người; báo cáo giữ I / II dưới từng người.
   */
  const perPerson = forms.length > 1;
  const hideGroupRow = perPerson && !isReport;

  /**
   * Trang công khai (chỉ xem): như file Excel — chỉ dòng đầu mục I / II, mọi KS chung 1 đầu mục (tên ở cột (2)),
   * xếp theo thứ tự người. Trang nhập / quản lý giữ mỗi người 1 dòng tiêu đề (mở khóa riêng từng người).
   */
  const mergePersons = isPublic && forms.length > 1;

  const rows: Row[] = [];
  if (mergePersons) {
    for (const base of sectionsOf(forms[0])) {
      const groupKey = `g-${forms[0].formId}-${base.key}`;
      const parts = forms.map((form) => ({
        form,
        items: sortItems(
          form,
          sectionsOf(form).find((x) => x.key === base.key)?.items ?? [],
        ),
      }));
      rows.push({
        kind: "group",
        key: groupKey,
        form: forms[0],
        section: {
          ...base,
          items: parts.flatMap((x) => x.items),
          canAdd: false,
        },
      });
      if (collapse.collapsed.has(groupKey)) continue;
      let tt = 0;
      for (const part of parts) {
        for (const item of part.items) {
          tt += 1;
          rows.push({
            kind: "item",
            key: `i-${item.id}`,
            form: part.form,
            item,
            tt,
            section: base.key,
          });
        }
      }
    }
  }
  for (const form of mergePersons ? [] : forms) {
    const unitKey = `u-${form.formId}`;
    // Nhiều nhóm trong 1 bảng: thêm dòng tiêu đề nhóm (vàng) như bảng xưởng
    if (forms.length > 1) {
      rows.push({ kind: "unit", key: unitKey, form, count: form.items.length });
      if (collapse.collapsed.has(unitKey)) continue;
    }
    for (const section of sectionsOf(form)) {
      const groupKey = `g-${form.formId}-${section.key}`;
      if (!hideGroupRow) {
        rows.push({ kind: "group", key: groupKey, form, section });
        if (collapse.collapsed.has(groupKey)) continue;
      }
      sortItems(form, section.items).forEach((item, index) =>
        rows.push({
          kind: "item",
          key: `i-${item.id}`,
          form,
          item,
          tt: index + 1,
          section: section.key,
        }),
      );
      const isDraftHere =
        editing?.formId === form.formId &&
        editing.itemId === undefined &&
        editing.section === section.key;
      if (isDraftHere) {
        rows.push({
          kind: "draft",
          key: `d-${groupKey}`,
          form,
          section: section.key,
        });
      } else if (section.canAdd && section.items.length > 0) {
        // Nhóm đã có dòng: nút Thêm ở dòng cuối (nhóm trống: nút ở dòng tiêu đề)
        rows.push({
          kind: "add",
          key: `a-${groupKey}`,
          form,
          section: section.key,
        });
      }
    }
  }

  const isEditingRow = (row: Row) =>
    row.kind === "draft" ||
    (row.kind === "item" &&
      editing?.formId === row.form.formId &&
      editing.itemId === row.item.id);
  const editingForm = forms.find((form) => form.formId === editing?.formId);
  const editingItem =
    editing?.itemId === undefined
      ? undefined
      : (editingForm?.items as PersonalItem[] | undefined)?.find(
          (x) => x.id === editing.itemId,
        );
  /** Dòng báo cáo từ kế hoạch: chỉ nhập (7)(9)(10)(11). */
  const resultOnly =
    isReport &&
    !!editingItem &&
    !(editingItem as WorkReportItem).isUnplanned &&
    !(editingItem as WorkReportItem).isFixed;

  // ---------- Sửa / lưu / xóa ----------
  const startEdit = (
    form: WeeklyForm,
    section: SectionKey,
    item?: PersonalItem,
  ) => {
    rowForm.resetFields();
    const reportItem = isReport
      ? (item as WorkReportItem | undefined)
      : undefined;
    const isDaily = item?.dayMode === "DAILY";
    const [start, end] = item ? itemRange(item) : [undefined, undefined];
    rowForm.setFieldsValue({
      assigneeId: item
        ? isGroupRow(form, item)
          ? GROUP_ASSIGNEE
          : item.engineers[0].employeeId
        : isMember(form)
          ? (myId ?? GROUP_ASSIGNEE)
          : // Đơn vị 1 KS (mỗi người 1 đơn vị): quản lý thêm thay thì mặc định là KS đó
            form.engineers.length === 1
            ? form.engineers[0].employeeId
            : GROUP_ASSIGNEE,
      description: item?.description ?? "",
      start: isDaily ? DAILY_VALUE : (start ?? null),
      end: !isDaily && end && end !== start ? end : null,
      planned: item?.plannedMinutes ?? null,
      // Thực tế: dòng từ kế hoạch chưa nhập thì điền sẵn = KH (đã trừ ngày vắng)
      actual:
        reportItem?.actualMinutes ??
        (reportItem && !reportItem.isUnplanned && !reportItem.isFixed
          ? reportItem.plannedMinutes
          : null) ??
        null,
      resultPercent: reportItem?.resultPercent ?? (isReport ? 100 : null),
      explanation: reportItem?.explanation ?? null,
      note: item?.note ?? null,
    });
    collapse.expand(`u-${form.formId}`, `g-${form.formId}-${section}`);
    setEditing({ formId: form.formId, itemId: item?.id, section });
  };

  const cancelEdit = () => {
    setEditing(undefined);
    rowForm.resetFields();
  };

  const handleSave = async () => {
    const form = editingForm;
    if (!form || isSaving) return;
    const item = editingItem;
    let values: RowValues;
    try {
      values = await rowForm.validateFields();
    } catch {
      return;
    }
    const engineerIds =
      values.assigneeId === GROUP_ASSIGNEE
        ? item && isGroupRow(form, item) && item.engineers[0]
          ? [item.engineers[0].employeeId]
          : []
        : [values.assigneeId];

    const isDaily = values.start === DAILY_VALUE;
    const start = isDaily ? undefined : (values.start ?? undefined);
    const end = isDaily ? undefined : (values.end ?? start);
    // Dòng có ngày: lưu [bắt đầu, kết thúc]. (6) gửi nguyên tổng phút người nhập
    const rangeDates =
      start && end ? (start === end ? [start] : [start, end]) : [];
    const dayFields = isDaily
      ? {
          dayMode: "DAILY" as const,
          workDates: null,
          startDate: grid.week.startDate,
          endDate: null,
        }
      : {
          dayMode: "DATES" as const,
          workDates: rangeDates,
          startDate: start ?? null,
          endDate: end ?? null,
        };

    const base = {
      workCategoryId: item?.workCategoryId ?? 0,
      description: values.description.trim(),
      workers: [],
      isWholeUnit: false,
      engineerIds,
      note: values.note?.trim() || null,
      sortOrder: item?.sortOrder ?? null,
      minutesPerDay: null,
      plannedMinutes: values.planned ?? null,
      ...dayFields,
    };

    try {
      if (isReport) {
        const request = {
          ...base,
          actualMinutes: values.actual ?? null,
          resultPercent: values.resultPercent ?? null,
          explanation: values.explanation?.trim() || null,
          // Dòng không từ kế hoạch: thêm / sửa ở mục I = cố định, mục II = phát sinh
          isFixed: editing?.section === "FIXED",
        };
        await saveReport.mutateAsync(
          item
            ? {
                mode: "update",
                id: item.id,
                request: { ...request, rowVersion: item.rowVersion },
              }
            : { mode: "create", formId: form.formId, request },
        );
      } else {
        await savePlan.mutateAsync(
          item
            ? {
                mode: "update",
                id: item.id,
                request: { ...base, rowVersion: item.rowVersion },
              }
            : { mode: "create", formId: form.formId, request: base },
        );
      }
      notify.success(item ? "Đã lưu dòng." : "Đã thêm dòng.");
      cancelEdit();
    } catch (error) {
      if (!applyServerErrors(rowForm, error)) notify.apiError(error);
    }
  };

  const confirmDelete = (item: PersonalItem) =>
    modal.confirm({
      title: "Xóa dòng công việc?",
      content: item.description,
      okText: "Xóa",
      okButtonProps: { danger: true },
      cancelText: "Hủy",
      onOk: async () => {
        try {
          await (isReport ? deleteReport : deletePlan).mutateAsync(item.id);
          notify.success("Đã xóa dòng.");
        } catch (error) {
          notify.apiError(error);
        }
      },
    });

  const canEditRow = (form: WeeklyForm, item: PersonalItem) =>
    form.canEditNow && form.canUpdate && isRowEngineer(form.role, item, myId);
  const canDeleteRow = (form: WeeklyForm, item: PersonalItem) =>
    form.canEditNow &&
    form.canDelete &&
    isRowEngineer(form.role, item, myId) &&
    // Báo cáo: dòng từ kế hoạch không xóa (giống bảng xưởng)
    (!isReport ||
      (item as WorkReportItem).isUnplanned ||
      !!(item as WorkReportItem).isFixed);
  const canEditAny = forms.some((form) => form.canEditNow);

  // ---------- Cột ----------
  const { leaf, leafColumns } = createSheetLeafColumns<Row>(
    isHeaderRow,
    (row) =>
      row.kind === "unit"
        ? UNIT_ROW_BG
        : row.kind === "add"
          ? ""
          : GROUP_ROW_BG,
  );

  /** Ô dòng đang sửa: ô nhập (trừ phần kế hoạch của dòng chỉ nhập kết quả), còn lại giá trị đang có. */
  const cell = (
    row: Row,
    edit: ReactNode,
    view: () => ReactNode,
    planPart = false,
  ) => (isEditingRow(row) && !(planPart && resultOnly) ? edit : view());

  const itemOf = (row: Row) => (row.kind === "item" ? row.item : undefined);
  const reportItemOf = (row: Row) =>
    row.kind === "item" ? (row.item as WorkReportItem) : undefined;

  const renderHeader = (row: Row) => {
    if (row.kind === "unit") {
      const key = `u-${row.form.formId}`;
      return (
        <div className="sticky inset-s-2 inline-flex items-center gap-x-3 whitespace-nowrap">
          <CollapseToggle
            expanded={!collapse.collapsed.has(key)}
            onToggle={() => collapse.toggle(key)}
          >
            {/* Người đánh số 1, 2, 3… (đầu mục bên dưới dùng I, II) */}
            <Typography.Text strong>
              {forms.indexOf(row.form) + 1}. {row.form.unitName}
            </Typography.Text>
            <Typography.Text type="secondary">
              · {row.count} dòng
            </Typography.Text>
          </CollapseToggle>
          {row.form.status !== "OPEN" && (
            <FormStatusTag status={row.form.status} />
          )}
          <FormUnlockButton form={row.form} phase={grid.phase} />
          {/* Kế hoạch theo từng người, chưa có dòng: nút thêm ở dòng tên người */}
          {hideGroupRow &&
            row.count === 0 &&
            row.form.canEditNow &&
            row.form.canCreate && (
              <Button
                size="small"
                type="link"
                icon={<PlusOutlined />}
                disabled={isBusy}
                onClick={() => startEdit(row.form, "PLAN")}
              >
                Thêm dòng
              </Button>
            )}
        </div>
      );
    }
    if (row.kind === "group") {
      const key = `g-${row.form.formId}-${row.section.key}`;
      return (
        <div className="sticky inset-s-2 inline-flex items-center gap-2 whitespace-nowrap">
          <CollapseToggle
            expanded={!collapse.collapsed.has(key)}
            onToggle={() => collapse.toggle(key)}
          >
            <Typography.Text strong>
              {row.section.letter}. {row.section.title}
            </Typography.Text>
            <Typography.Text type="secondary">
              · {row.section.items.length} dòng
            </Typography.Text>
          </CollapseToggle>
          {/* Nhóm 1 tổ không có dòng tiêu đề tổ: trạng thái / mở khóa hiện ở nhóm đầu */}
          {forms.length === 1 && row.section.key !== "OTHER" && (
            <>
              {row.form.status !== "OPEN" && (
                <FormStatusTag status={row.form.status} />
              )}
              <FormUnlockButton form={row.form} phase={grid.phase} />
            </>
          )}
          {row.section.canAdd && row.section.items.length === 0 && (
            <Button
              size="small"
              type="link"
              icon={<PlusOutlined />}
              disabled={isBusy}
              onClick={() => startEdit(row.form, row.section.key)}
            >
              Thêm dòng
            </Button>
          )}
        </div>
      );
    }
    return null;
  };

  const editingAssigneeOptions = editingForm
    ? [
        ...(isManager(editingForm) || !isMember(editingForm)
          ? [{ value: GROUP_ASSIGNEE, label: editingForm.codePrefix }]
          : []),
        ...editingForm.engineers.map((x) => ({
          value: x.employeeId,
          label: x.fullName,
        })),
      ]
    : [];

  const columns: TableColumnsType<Row> = [
    // Ghim trái (1)–(3) khi cuộn ngang (13/12/2026); ô gộp dòng tiêu đề nằm trong 3 cột ghim (đủ chỗ tên + nút)
    // Không đặt align ở cột TT: ô gộp của dòng tiêu đề căn trái; số TT căn giữa bên trong
    leaf({
      title: headerTitle("TT", 1),
      key: "tt",
      width: 52,
      fixed: "left",
      render: (_, row) =>
        isHeaderRow(row) ? (
          renderHeader(row)
        ) : (
          <div className="text-center">
            {row.kind === "item" ? (
              row.tt
            ) : (
              <PlusOutlined className="text-primary" />
            )}
          </div>
        ),
    }),
    leaf({
      title: headerTitle("Người thực hiện", 2),
      key: "assignee",
      width: 160,
      align: "center",
      fixed: "left",
      render: (_, row) =>
        isHeaderRow(row)
          ? null
          : cell(
              row,
              <Form.Item
                name="assigneeId"
                className="mb-0"
                rules={[{ required: true, message: "Chọn người" }]}
              >
                <Select
                  className="w-full"
                  aria-label="Người thực hiện"
                  options={editingAssigneeOptions}
                  disabled={!editingForm || !isManager(editingForm)}
                  showSearch={{ optionFilterProp: "label" }}
                />
              </Form.Item>,
              () => {
                const item = itemOf(row);
                if (!item) return null;
                return isGroupRow(row.form, item) ? (
                  <Typography.Text strong>
                    {row.form.codePrefix}
                  </Typography.Text>
                ) : (
                  wrapText(item.engineers[0].fullName)
                );
              },
              true,
            ),
    }),
    leaf({
      title: headerTitle("Nội dung công việc", 3),
      key: "description",
      width: 320,
      fixed: "left",
      render: (_, row) =>
        isHeaderRow(row)
          ? null
          : cell(
              row,
              <Form.Item
                name="description"
                className="mb-0"
                rules={[
                  {
                    required: true,
                    whitespace: true,
                    message: "Nhập nội dung",
                  },
                  { max: 1000, message: "Tối đa 1000 ký tự" },
                ]}
              >
                <Input.TextArea
                  aria-label="Nội dung công việc"
                  autoSize={{ minRows: 1, maxRows: 4 }}
                />
              </Form.Item>,
              () => wrapText(itemOf(row)?.description),
              true,
            ),
    }),
    {
      title: "Thời gian thực hiện",
      children: [
        leaf({
          title: headerTitle("Ngày thực hiện", 4),
          key: "startDate",
          width: 130,
          align: "center",
          render: (_, row) =>
            isHeaderRow(row)
              ? null
              : cell(
                  row,
                  <Form.Item
                    name="start"
                    className="mb-0"
                    rules={[{ required: true, message: "Chọn ngày" }]}
                  >
                    <Select
                      aria-label="Ngày thực hiện"
                      placeholder="Chọn"
                      className="w-full"
                      options={startOptions}
                      onChange={(value: string) => {
                        // Hằng ngày / ngày kết thúc trước ngày mới chọn: bỏ ngày kết thúc
                        const end = rowForm.getFieldValue("end") as
                          | string
                          | null;
                        if (value === DAILY_VALUE || (end && end < value))
                          rowForm.setFieldValue("end", null);
                      }}
                    />
                  </Form.Item>,
                  () => {
                    const item = itemOf(row);
                    if (!item) return null;
                    return item.dayMode === "DAILY"
                      ? DAILY_TEXT
                      : dateText(itemRange(item)[0]);
                  },
                  true,
                ),
        }),
        leaf({
          title: headerTitle("Ngày kết thúc", 5),
          key: "endDate",
          width: 130,
          align: "center",
          render: (_, row) =>
            isHeaderRow(row)
              ? null
              : cell(
                  row,
                  daily ? (
                    DAILY_TEXT
                  ) : (
                    <Form.Item name="end" className="mb-0">
                      <Select
                        aria-label="Ngày kết thúc"
                        placeholder="= ngày TH"
                        allowClear
                        className="w-full"
                        disabled={!watchedStart}
                        options={endOptions}
                      />
                    </Form.Item>
                  ),
                  () => {
                    const item = itemOf(row);
                    if (!item) return null;
                    return item.dayMode === "DAILY"
                      ? DAILY_TEXT
                      : dateText(itemRange(item)[1]);
                  },
                  true,
                ),
        }),
      ],
    },
    {
      title: "Công việc (phút)",
      children: [
        leaf({
          title: headerTitle("Theo kế hoạch", 6),
          key: "planned",
          width: 110,
          align: "center",
          render: (_, row) =>
            isHeaderRow(row)
              ? null
              : cell(
                  row,
                  <Form.Item
                    name="planned"
                    className="mb-0"
                    rules={[
                      { required: true, message: "Nhập số phút" },
                      {
                        type: "number",
                        min: 1,
                        max: 10080,
                        message: "1 – 10.080 phút",
                      },
                    ]}
                  >
                    <InputNumber
                      aria-label="Kế hoạch (phút)"
                      placeholder="tổng phút"
                      min={1}
                      max={10080}
                      precision={0}
                      className="w-full"
                      onPressEnter={() => void handleSave()}
                    />
                  </Form.Item>,
                  () => {
                    const item = itemOf(row);
                    if (!item) return null;
                    return minutesView(item.plannedMinutes);
                  },
                  true,
                ),
        }),
        ...(isReport
          ? [
              leaf({
                title: headerTitle("Theo thực tế", 7),
                key: "actual",
                width: 110,
                align: "center",
                render: (_, row) =>
                  isHeaderRow(row)
                    ? null
                    : cell(
                        row,
                        <Form.Item
                          name="actual"
                          className="mb-0"
                          rules={[{ required: true, message: "Nhập phút" }]}
                        >
                          <InputNumber
                            aria-label="Thực tế (phút)"
                            min={0}
                            max={10080}
                            precision={0}
                            className="w-full"
                            onPressEnter={() => void handleSave()}
                          />
                        </Form.Item>,
                        () => minutesView(reportItemOf(row)?.actualMinutes),
                      ),
              }),
              leaf({
                title: headerTitle("Chênh lệch", 8),
                key: "diff",
                width: 90,
                align: "center",
                render: (_, row) => {
                  if (isHeaderRow(row)) return null;
                  let planned: number | null | undefined;
                  let actual: number | null | undefined;
                  if (isEditingRow(row)) {
                    planned = resultOnly
                      ? editingItem?.plannedMinutes
                      : watchedPlanned;
                    actual = watchedActual;
                  } else {
                    planned = reportItemOf(row)?.plannedMinutes;
                    actual = reportItemOf(row)?.actualMinutes;
                  }
                  if (planned == null || actual == null) return dash;
                  // (8) = KH − thực tế, giống cột chênh lệch của xưởng
                  const diff = planned - actual;
                  return (
                    <span className={diff < 0 ? "text-error" : undefined}>
                      {formatNumber(diff)}
                    </span>
                  );
                },
              }),
            ]
          : []),
      ],
    },
    ...(isReport
      ? [
          leaf({
            title: headerTitle("Kết quả thực hiện", 9),
            key: "resultPercent",
            width: 100,
            align: "center",
            render: (_, row) =>
              isHeaderRow(row)
                ? null
                : cell(
                    row,
                    <Form.Item name="resultPercent" className="mb-0">
                      <InputNumber
                        aria-label="Kết quả (%)"
                        min={0}
                        max={100}
                        precision={0}
                        className="w-full"
                        suffix="%"
                        onPressEnter={() => void handleSave()}
                      />
                    </Form.Item>,
                    () => {
                      const value = reportItemOf(row)?.resultPercent;
                      return value == null ? dash : `${formatNumber(value)}%`;
                    },
                  ),
          }),
          leaf({
            title: headerTitle(
              "Diễn giải (Phương án, biện pháp xử lý, lý do chưa hoàn thành)",
              10,
            ),
            key: "explanation",
            width: 220,
            align: "center",
            render: (_, row) =>
              isHeaderRow(row)
                ? null
                : cell(
                    row,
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
                    () => wrapText(reportItemOf(row)?.explanation),
                  ),
          }),
        ]
      : []),
    leaf({
      title: headerTitle("Ghi chú", 11),
      key: "note",
      width: 180,
      align: "center",
      render: (_, row) =>
        isHeaderRow(row)
          ? null
          : cell(
              row,
              <Form.Item
                name="note"
                className="mb-0"
                rules={[{ max: 500, message: "Tối đa 500 ký tự" }]}
              >
                <Input.TextArea
                  aria-label="Ghi chú"
                  autoSize={{ minRows: 1, maxRows: 4 }}
                />
              </Form.Item>,
              () => wrapText(itemOf(row)?.note),
            ),
    }),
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
                  <Tooltip title="Thêm dòng vào nhóm này">
                    <Button
                      size="small"
                      type="link"
                      icon={<PlusOutlined />}
                      disabled={isBusy}
                      onClick={() => startEdit(row.form, row.section)}
                    >
                      Thêm
                    </Button>
                  </Tooltip>
                );
              if (isEditingRow(row))
                return (
                  <EditingActions
                    saving={isSaving}
                    onSave={() => void handleSave()}
                    onCancel={cancelEdit}
                  />
                );
              if (row.kind !== "item") return null;
              return (
                <ItemActions
                  code={row.item.code}
                  canUpdate={canEditRow(row.form, row.item)}
                  canDelete={canDeleteRow(row.form, row.item)}
                  disabled={isBusy}
                  onEdit={() => startEdit(row.form, row.section, row.item)}
                  onDelete={() => confirmDelete(row.item)}
                />
              );
            },
          }),
        ]
      : []),
  ];

  if (forms.length === 0) {
    return (
      <Empty
        image={Empty.PRESENTED_IMAGE_SIMPLE}
        description="Không có nhóm nào đang lọc."
      />
    );
  }

  return (
    <Form<RowValues> form={rowForm} component={false}>
      <ConfigProvider theme={SHEET_TABLE_THEME}>
        <div
          ref={containerRef}
          onKeyDown={(event: KeyboardEvent<HTMLDivElement>) => {
            if (event.key === "Escape") cancelEdit();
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
            tableLayout="fixed"
            scroll={{ x: sumColumnWidths(leafColumns), y: scrollY }}
            title={() => (
              <div className="text-center text-sm font-bold uppercase">
                {grid.title}
              </div>
            )}
            className={SHEET_TABLE_CLASS}
            onRow={(row) => ({
              onDoubleClick: () => {
                if (row.kind !== "item" || isBusy) return;
                if (canEditRow(row.form, row.item))
                  startEdit(row.form, row.section, row.item);
              },
            })}
            rowClassName={(row) =>
              isEditingRow(row)
                ? EDITING_ROW_CLASS
                : row.kind === "item" && row.section === "OTHER"
                  ? UNPLANNED_ROW_CLASS
                  : ""
            }
            locale={{ emptyText: "Chưa có công việc." }}
          />
        </div>
      </ConfigProvider>
    </Form>
  );
};
