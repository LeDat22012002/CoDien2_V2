import {
  Alert,
  DatePicker,
  Form,
  Input,
  InputNumber,
  Modal,
  Segmented,
  Select,
  Typography,
} from "antd";
import type { Dayjs } from "dayjs";
import dayjs from "@/shared/utils/dayjs";
import { applyServerErrors } from "@/shared/utils/formErrors";
import { formatNumber } from "@/shared/utils/format";
import { notify } from "@/shared/utils/notify";
import {
  useSavePlanItem,
  useSaveReportItem,
} from "@/modules/workReports/hooks/useWorkReportQueries";
import type {
  WeeklyFormBase,
  WorkDayMode,
  WorkPlanItem,
  WorkReportItem,
  WorkReportPhase,
  WorkWeek,
} from "@/modules/workReports/types/workReports";

/** Giá trị ô người thực hiện của dòng nhóm (trưởng nhóm nhập): gửi engineerIds rỗng = người nhập. */
export const GROUP_ASSIGNEE = 0;

interface PersonalFormValues {
  assigneeId: number;
  description: string;
  dayMode: WorkDayMode;
  workDates?: Dayjs[];
  minutesPerDay?: number | null;
  actualMinutes?: number | null;
  resultPercent?: number | null;
  explanation?: string | null;
  note?: string | null;
}

/** Ngày T2–T7 của tuần (Hằng ngày). */
const WORKDAY_COUNT = 6;

const DAY_MODE_OPTIONS: { value: WorkDayMode; label: string }[] = [
  { value: "DATES", label: "Chọn ngày" },
  { value: "DAILY", label: "Hằng ngày (T2–T7)" },
];

/** Ngày làm hiển thị: "Hằng ngày (T2–T7)" hoặc "14/12, 16/12". */
export const formatWorkDays = (
  item: Pick<WorkPlanItem, "dayMode" | "workDates" | "startDate" | "endDate">,
) => {
  if (item.dayMode === "DAILY") return "Hằng ngày (T2–T7)";
  const dates = item.workDates?.length
    ? item.workDates
    : [item.startDate, item.endDate].filter(
        (value, index, all) => all.indexOf(value) === index,
      );
  return dates.map((date) => dayjs(date).format("DD/MM")).join(", ");
};

interface PersonalItemModalProps {
  open: boolean;
  phase: WorkReportPhase;
  form: WeeklyFormBase;
  week: WorkWeek;
  /** Có = sửa dòng; không = thêm. */
  item?: WorkPlanItem | WorkReportItem;
  /** Người thực hiện mặc định khi thêm (KS = chính mình; GROUP_ASSIGNEE = dòng nhóm). */
  defaultAssigneeId?: number;
  /** Quản lý / trưởng nhóm: chọn được người khác và dòng nhóm. */
  canAssignOthers: boolean;
  onClose: () => void;
}

/**
 * Thêm / sửa 1 dòng form báo cáo theo cá nhân (nhóm KHTH, 13/12/2026).
 * Kế hoạch & việc phát sinh: người thực hiện, nội dung, ngày làm (chọn ngày / Hằng ngày), phút mỗi ngày → KH tự tính
 * (Server tính lại, Hằng ngày trừ ngày vắng). Báo cáo thêm (7) thực tế (điền sẵn = KH), (9) %, (10) diễn giải.
 * Dòng báo cáo lấy từ kế hoạch: phần kế hoạch chỉ xem, chỉ nhập kết quả.
 */
export const PersonalItemModal = ({
  open,
  phase,
  form,
  week,
  item,
  defaultAssigneeId,
  canAssignOthers,
  onClose,
}: PersonalItemModalProps) => {
  const [formInstance] = Form.useForm<PersonalFormValues>();
  const savePlan = useSavePlanItem();
  const saveReport = useSaveReportItem();
  const isReport = phase === "REPORT";
  const reportItem = isReport
    ? (item as WorkReportItem | undefined)
    : undefined;
  /** Dòng báo cáo lấy từ kế hoạch: chỉ nhập kết quả. */
  const isPlanRow = !!reportItem && !reportItem.isUnplanned;

  const dayMode = Form.useWatch("dayMode", formInstance);
  const workDates = Form.useWatch("workDates", formInstance);
  const minutesPerDay = Form.useWatch("minutesPerDay", formInstance);
  const dayCount =
    dayMode === "DAILY" ? WORKDAY_COUNT : (workDates?.length ?? 0);
  const plannedPreview =
    minutesPerDay != null ? minutesPerDay * dayCount : undefined;

  const weekStart = dayjs(week.startDate);
  const weekEnd = dayjs(week.endDate);

  const initialAssignee = (() => {
    const engineerId = item?.engineers[0]?.employeeId;
    if (engineerId === undefined) return defaultAssigneeId ?? GROUP_ASSIGNEE;
    return form.engineers.some((x) => x.employeeId === engineerId)
      ? engineerId
      : GROUP_ASSIGNEE;
  })();

  // Dòng nhóm (tên = tiền tố đơn vị): quản lý chọn được; trưởng nhóm (không được phân công) mặc định là dòng nhóm
  const assigneeOptions = [
    ...(canAssignOthers || initialAssignee === GROUP_ASSIGNEE
      ? [{ value: GROUP_ASSIGNEE, label: `${form.codePrefix} (nhóm)` }]
      : []),
    ...form.engineers.map((engineer) => ({
      value: engineer.employeeId,
      label: engineer.fullName,
    })),
  ];

  const handleSubmit = async () => {
    let values: PersonalFormValues;
    try {
      values = await formInstance.validateFields();
    } catch {
      return;
    }

    const engineerIds =
      values.assigneeId === GROUP_ASSIGNEE
        ? // Dòng nhóm: giữ người đang có (trưởng nhóm) khi sửa, thêm mới = người nhập
          item?.engineers.length &&
          !form.engineers.some(
            (x) => x.employeeId === item.engineers[0].employeeId,
          )
          ? [item.engineers[0].employeeId]
          : []
        : [values.assigneeId];
    const dates =
      values.dayMode === "DATES"
        ? (values.workDates ?? [])
            .map((date) => date.format("YYYY-MM-DD"))
            .sort()
        : null;
    const base = {
      workCategoryId: item?.workCategoryId ?? 0,
      description: values.description.trim(),
      startDate: dates?.[0] ?? week.startDate,
      endDate: dates?.[dates.length - 1] ?? null,
      workers: [],
      isWholeUnit: false,
      engineerIds,
      note: values.note?.trim() || null,
      dayMode: values.dayMode,
      minutesPerDay: values.minutesPerDay ?? null,
      workDates: dates,
      sortOrder: item?.sortOrder ?? null,
    };

    try {
      if (isReport) {
        const request = {
          ...base,
          plannedMinutes: plannedPreview ?? null,
          actualMinutes: values.actualMinutes ?? null,
          resultPercent: values.resultPercent ?? null,
          explanation: values.explanation?.trim() || null,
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
        const request = { ...base, plannedMinutes: plannedPreview ?? null };
        await savePlan.mutateAsync(
          item
            ? {
                mode: "update",
                id: item.id,
                request: { ...request, rowVersion: item.rowVersion },
              }
            : { mode: "create", formId: form.formId, request },
        );
      }
      notify.success(item ? "Đã lưu công việc." : "Đã thêm công việc.");
      onClose();
    } catch (error) {
      if (!applyServerErrors(formInstance, error)) notify.apiError(error);
    }
  };

  return (
    <Modal
      open={open}
      title={
        item
          ? isPlanRow
            ? "Báo cáo công việc theo kế hoạch"
            : "Sửa công việc"
          : isReport
            ? "Thêm công việc khác (phát sinh)"
            : "Thêm công việc kế hoạch"
      }
      okText={item ? "Lưu" : "Thêm"}
      cancelText="Hủy"
      onOk={() => void handleSubmit()}
      onCancel={onClose}
      confirmLoading={savePlan.isPending || saveReport.isPending}
      mask={{ closable: false }}
      width={{ xs: "94%", md: 640 }}
      centered
      destroyOnHidden
    >
      <Form<PersonalFormValues>
        form={formInstance}
        layout="vertical"
        preserve={false}
        className="pt-1"
        initialValues={{
          assigneeId: initialAssignee,
          description: item?.description ?? "",
          dayMode: item?.dayMode ?? "DATES",
          workDates: item?.workDates?.map((date) => dayjs(date)) ?? [],
          minutesPerDay: item?.minutesPerDay ?? null,
          // Thực tế: điền sẵn = KH (đã trừ ngày vắng), sửa khi khác
          actualMinutes:
            reportItem?.actualMinutes ?? reportItem?.plannedMinutes ?? null,
          resultPercent: reportItem?.resultPercent ?? (reportItem ? 100 : null),
          explanation: reportItem?.explanation ?? null,
          note: item?.note ?? null,
        }}
      >
        {isPlanRow && (
          <Alert
            type="info"
            showIcon
            className="mb-4"
            title="Việc theo kế hoạch: chỉ nhập kết quả. Muốn đổi nội dung / ngày / phút thì sửa ở kế hoạch (nhờ mở khóa)."
          />
        )}
        <Form.Item
          name="assigneeId"
          label="Người thực hiện"
          rules={[{ required: true, message: "Chọn người thực hiện" }]}
        >
          <Select
            options={assigneeOptions}
            disabled={!canAssignOthers || isPlanRow}
            showSearch={{ optionFilterProp: "label" }}
          />
        </Form.Item>
        <Form.Item
          name="description"
          label="Nội dung công việc"
          rules={[
            {
              required: true,
              whitespace: true,
              message: "Nhập nội dung công việc",
            },
            { max: 1000, message: "Tối đa 1000 ký tự" },
          ]}
        >
          <Input.TextArea
            autoSize={{ minRows: 2, maxRows: 5 }}
            disabled={isPlanRow}
          />
        </Form.Item>
        <div className="flex flex-wrap gap-x-4">
          <Form.Item name="dayMode" label="Ngày làm" className="min-w-56">
            <Segmented options={DAY_MODE_OPTIONS} disabled={isPlanRow} />
          </Form.Item>
          {dayMode !== "DAILY" && (
            <Form.Item
              name="workDates"
              label="Chọn 1 hoặc nhiều ngày"
              className="min-w-56 flex-1"
              rules={[
                {
                  required: true,
                  type: "array",
                  min: 1,
                  message: "Chọn ít nhất 1 ngày",
                },
              ]}
            >
              <DatePicker
                multiple
                format="DD/MM"
                className="w-full"
                disabled={isPlanRow}
                defaultPickerValue={weekStart}
                disabledDate={(date) =>
                  date.isBefore(weekStart, "day") ||
                  date.isAfter(weekEnd, "day")
                }
              />
            </Form.Item>
          )}
        </div>
        <div className="flex flex-wrap gap-x-4">
          <Form.Item
            name="minutesPerDay"
            label="Phút mỗi ngày"
            rules={[{ required: true, message: "Nhập số phút mỗi ngày" }]}
          >
            <InputNumber
              min={1}
              max={1440}
              precision={0}
              className="w-40"
              suffix="phút"
              disabled={isPlanRow}
            />
          </Form.Item>
          <Form.Item label="KH (6)">
            <Typography.Text strong>
              {isPlanRow
                ? `${formatNumber(reportItem?.plannedMinutes ?? 0)} phút`
                : plannedPreview !== undefined
                  ? `${formatNumber(plannedPreview)} phút`
                  : "—"}
            </Typography.Text>
            {dayMode === "DAILY" && !isPlanRow && (
              <Typography.Text type="secondary" className="block text-xs">
                Hằng ngày: tự trừ ngày vắng (tab Nhân sự).
              </Typography.Text>
            )}
          </Form.Item>
        </div>
        {isReport && (
          <div className="flex flex-wrap gap-x-4">
            <Form.Item
              name="actualMinutes"
              label="Thực tế cả tuần (7)"
              rules={[{ required: true, message: "Nhập phút thực tế" }]}
            >
              <InputNumber
                min={0}
                max={10080}
                precision={0}
                className="w-44"
                suffix="phút"
              />
            </Form.Item>
            <Form.Item name="resultPercent" label="Kết quả (9)">
              <InputNumber
                min={0}
                max={100}
                precision={0}
                className="w-32"
                suffix="%"
              />
            </Form.Item>
          </div>
        )}
        {isReport && (
          <Form.Item
            name="explanation"
            label="Diễn giải (10)"
            rules={[{ max: 1000, message: "Tối đa 1000 ký tự" }]}
          >
            <Input.TextArea autoSize={{ minRows: 1, maxRows: 4 }} />
          </Form.Item>
        )}
        <Form.Item
          name="note"
          label="Ghi chú (11)"
          className="mb-0"
          rules={[{ max: 500, message: "Tối đa 500 ký tự" }]}
        >
          <Input.TextArea autoSize={{ minRows: 1, maxRows: 3 }} />
        </Form.Item>
      </Form>
    </Modal>
  );
};
