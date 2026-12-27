import { SaveOutlined } from "@ant-design/icons";
import {
  Alert,
  Button,
  Col,
  Form,
  InputNumber,
  Row,
  Select,
  Skeleton,
  TimePicker,
} from "antd";
import type { Dayjs } from "dayjs";
import { ErrorState } from "@/shared/components/ErrorState";
import dayjs from "@/shared/utils/dayjs";
import { applyServerErrors } from "@/shared/utils/formErrors";
import { notify } from "@/shared/utils/notify";
import {
  useMyWorkReportScope,
  useUpdateWorkReportSetting,
  useWorkReportSetting,
} from "@/modules/workReports/hooks/useWorkReportQueries";

interface SettingFormValues {
  hcMinutesPerWeek: number;
  shiftMinutesPerWeek: number;
  deadlineDayOffset: number;
  deadlineTime: Dayjs;
  warnDaysBefore: number;
  publicWorkshopIds: number[];
  fiveSMinutesWorkshopIds: number[];
  personalWorkshopIds: number[];
  completionPercentWorkshopIds: number[];
}

/** So 2 danh sách Id không phân biệt thứ tự. */
const sameIds = (a: number[] = [], b: number[] = []) =>
  [...a].sort((x, y) => x - y).join(",") ===
  [...b].sort((x, y) => x - y).join(",");

const DAY_NAMES = [
  "Thứ 2",
  "Thứ 3",
  "Thứ 4",
  "Thứ 5",
  "Thứ 6",
  "Thứ 7",
  "Chủ nhật",
];

/** 0 = thứ 2 cùng tuần … 13 = Chủ nhật tuần sau. */
const DEADLINE_DAY_OPTIONS = Array.from({ length: 14 }, (_, offset) => ({
  value: offset,
  label: `${DAY_NAMES[offset % 7]} ${offset >= 7 ? "tuần sau" : "cùng tuần"}`,
}));

/** "HH:mm:ss" (TimeOnly của Server) → Dayjs hôm nay giờ đó. */
const toTime = (value: string) => {
  const [hour = 0, minute = 0] = value.split(":").map(Number);
  return dayjs().hour(hour).minute(minute).second(0);
};

/** "HH:mm:ss" → "HH:mm" để so sánh với giá trị TimePicker. */
const toHourMinute = (value: string) => toTime(value).format("HH:mm");

/** Ô chọn nhiều xưởng (4 ô danh sách xưởng dùng chung 1 cách hiển thị). */
type WorkshopSelectField =
  | "publicWorkshopIds"
  | "fiveSMinutesWorkshopIds"
  | "personalWorkshopIds"
  | "completionPercentWorkshopIds";

/**
 * Cấu hình chung: giờ công hiệu dụng/tuần (HC, KIP) để quy đổi nhân lực, hạn nộp mặc định, số ngày cảnh báo, các danh
 * sách xưởng. Bố cục rộng hết vùng nội dung (27/12/2026): nút Lưu cạnh dòng mô tả hạn nộp, 5 ô số / thời gian 1 hàng,
 * 4 ô danh sách xưởng 2 ô / hàng (màn hẹp tự xuống hàng).
 * Đổi hạn mặc định chỉ tính lại hạn chưa tới của tuần chưa chỉnh tay; giờ công mới áp dụng cho form chưa khóa.
 * Nút Lưu chỉ bật khi giá trị trên form khác cấu hình hiện tại của Server.
 */
export const GeneralSettingForm = () => {
  const [form] = Form.useForm<SettingFormValues>();
  const settingQuery = useWorkReportSetting();
  const updateMutation = useUpdateWorkReportSetting();
  // Người cấu hình (configure) thấy mọi xưởng
  const scopeQuery = useMyWorkReportScope();
  // Theo dõi toàn bộ giá trị form (hook phải gọi trước các lệnh return sớm)
  const values = Form.useWatch([], form) as
    | Partial<SettingFormValues>
    | undefined;

  if (settingQuery.isLoading) return <Skeleton active />;
  if (settingQuery.isError || !settingQuery.data) {
    return (
      <ErrorState
        error={settingQuery.error}
        onRetry={() => settingQuery.refetch()}
      />
    );
  }

  const setting = settingQuery.data;

  // So với dữ liệu Server (không dùng isFieldsTouched: sửa rồi trả về giá trị cũ vẫn bị coi là "đã chạm").
  // Sau khi lưu, query tải lại → setting mới bằng giá trị trên form → nút tự tắt.
  const isDirty =
    !!values &&
    (values.hcMinutesPerWeek !== setting.hcMinutesPerWeek ||
      values.shiftMinutesPerWeek !== setting.shiftMinutesPerWeek ||
      values.deadlineDayOffset !== setting.deadlineDayOffset ||
      values.warnDaysBefore !== setting.warnDaysBefore ||
      !sameIds(values.publicWorkshopIds, setting.publicWorkshopIds) ||
      !sameIds(
        values.fiveSMinutesWorkshopIds,
        setting.fiveSMinutesWorkshopIds,
      ) ||
      !sameIds(values.personalWorkshopIds, setting.personalWorkshopIds) ||
      !sameIds(
        values.completionPercentWorkshopIds,
        setting.completionPercentWorkshopIds,
      ) ||
      values.deadlineTime?.format("HH:mm") !==
        toHourMinute(setting.deadlineTime));

  const handleSubmit = async (formValues: SettingFormValues) => {
    if (!isDirty) return;
    try {
      await updateMutation.mutateAsync({
        hcMinutesPerWeek: formValues.hcMinutesPerWeek,
        shiftMinutesPerWeek: formValues.shiftMinutesPerWeek,
        deadlineDayOffset: formValues.deadlineDayOffset,
        deadlineTime: formValues.deadlineTime.format("HH:mm:00"),
        warnDaysBefore: formValues.warnDaysBefore,
        publicWorkshopIds: formValues.publicWorkshopIds ?? [],
        fiveSMinutesWorkshopIds: formValues.fiveSMinutesWorkshopIds ?? [],
        personalWorkshopIds: formValues.personalWorkshopIds ?? [],
        completionPercentWorkshopIds:
          formValues.completionPercentWorkshopIds ?? [],
      });
      notify.success("Đã lưu cấu hình.");
    } catch (error) {
      if (!applyServerErrors(form, error)) notify.apiError(error);
    }
  };

  const workshopOptions = (scopeQuery.data?.workshops ?? []).map(
    (workshop) => ({
      value: workshop.workshopId,
      label: workshop.workshopName,
    }),
  );

  /** 4 ô danh sách xưởng: 2 ô / hàng (màn rộng), ghi chú ngắn dưới ô. */
  const workshopFields: {
    name: WorkshopSelectField;
    label: string;
    placeholder: string;
    extra: string;
  }[] = [
    {
      name: "publicWorkshopIds",
      label: "Xưởng hiện trên trang công khai",
      placeholder: "Mọi xưởng",
      extra:
        "Trang /work-reports (Hôm nay, Phân tích, Chi tiết tuần) chỉ hiện các xưởng đã chọn. Để trống = mọi xưởng.",
    },
    {
      name: "fiveSMinutesWorkshopIds",
      label: "Xưởng nhập 5S bằng số phút",
      placeholder: "Không xưởng nào",
      extra:
        "Ô 5S chỉ nhập số phút; Tổng hợp cộng phút 5S vào đầu mục 5S. Xưởng khác: 5S là chữ, không tính giờ công.",
    },
    {
      name: "personalWorkshopIds",
      label: "Nhóm báo cáo theo cá nhân",
      placeholder: "Không nhóm nào",
      extra:
        "Như Kế hoạch tổng hợp: KS tự nhập việc của mình, tổng hợp theo người so với định mức 480 phút × ngày có mặt. Không hiện ở Hôm nay, Kế hoạch ngày mai, Dashboard.",
    },
    {
      name: "completionPercentWorkshopIds",
      label: "Xưởng hiện cột % hoàn thành",
      placeholder: "Không xưởng nào",
      extra:
        "Tổng hợp báo cáo + Excel có cột % hoàn thành = tổng (14) ÷ số dòng (dòng chưa nhập tính 0%). Chỉ ẩn / hiện; (14) luôn bắt buộc khi đã nhập giờ thực tế.",
    },
  ];

  return (
    <Form<SettingFormValues>
      form={form}
      layout="vertical"
      onFinish={handleSubmit}
      className="w-full"
      initialValues={{
        hcMinutesPerWeek: setting.hcMinutesPerWeek,
        shiftMinutesPerWeek: setting.shiftMinutesPerWeek,
        deadlineDayOffset: setting.deadlineDayOffset,
        deadlineTime: toTime(setting.deadlineTime),
        warnDaysBefore: setting.warnDaysBefore,
        publicWorkshopIds: setting.publicWorkshopIds,
        fiveSMinutesWorkshopIds: setting.fiveSMinutesWorkshopIds ?? [],
        personalWorkshopIds: setting.personalWorkshopIds ?? [],
        completionPercentWorkshopIds:
          setting.completionPercentWorkshopIds ?? [],
      }}
    >
      {/* Hàng đầu: mô tả hạn nộp + nút Lưu (luôn thấy, không phải cuộn xuống) */}
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <Alert
          type="info"
          showIcon
          className="min-w-0 flex-1"
          title={setting.deadlineDescription}
        />
        <Button
          type="primary"
          htmlType="submit"
          icon={<SaveOutlined />}
          loading={updateMutation.isPending}
          disabled={!isDirty}
        >
          Lưu cấu hình
        </Button>
      </div>
      {/* Giờ công + hạn nộp: 5 ô trên 1 hàng (màn rộng) */}
      <Row gutter={16}>
        <Col xs={24} sm={12} xl={5}>
          <Form.Item
            name="hcMinutesPerWeek"
            label="Giờ công hiệu dụng HC (phút/tuần)"
            extra="Mặc định 7,5 × 60 × 6 = 2.700"
            rules={[{ required: true, message: "Nhập giờ công" }]}
          >
            <InputNumber
              min={1}
              max={10080}
              className="w-full"
              decimalSeparator=","
            />
          </Form.Item>
        </Col>
        <Col xs={24} sm={12} xl={6}>
          <Form.Item
            name="shiftMinutesPerWeek"
            label="Giờ công hiệu dụng KIP (phút/tuần)"
            extra="Mặc định ((2×10×7/3 × 4,33) − 24) / 4,33 × 60 ≈ 2.467,44"
            rules={[{ required: true, message: "Nhập giờ công" }]}
          >
            <InputNumber
              min={1}
              max={10080}
              className="w-full"
              decimalSeparator=","
            />
          </Form.Item>
        </Col>
        <Col xs={24} sm={8} xl={5}>
          <Form.Item
            name="deadlineDayOffset"
            label="Ngày hạn báo cáo tuần N"
            extra="Kế hoạch tuần N+1 khóa cùng lúc"
            rules={[{ required: true, message: "Chọn ngày hạn" }]}
          >
            <Select options={DEADLINE_DAY_OPTIONS} />
          </Form.Item>
        </Col>
        <Col xs={12} sm={8} xl={4}>
          <Form.Item
            name="deadlineTime"
            label="Giờ khóa"
            rules={[{ required: true, message: "Chọn giờ" }]}
          >
            <TimePicker
              format="HH:mm"
              minuteStep={5}
              className="w-full"
              allowClear={false}
            />
          </Form.Item>
        </Col>
        <Col xs={12} sm={8} xl={4}>
          <Form.Item
            name="warnDaysBefore"
            label="Cảnh báo trước (ngày)"
            rules={[{ required: true, message: "Nhập số ngày" }]}
          >
            <InputNumber min={0} max={6} className="w-full" />
          </Form.Item>
        </Col>
      </Row>
      {/* Danh sách xưởng: 2 ô / hàng */}
      <Row gutter={16}>
        {workshopFields.map((field) => (
          <Col key={field.name} xs={24} lg={12}>
            <Form.Item
              name={field.name}
              label={field.label}
              extra={field.extra}
            >
              <Select
                mode="multiple"
                allowClear
                placeholder={field.placeholder}
                loading={scopeQuery.isLoading}
                showSearch={{ optionFilterProp: "label" }}
                options={workshopOptions}
              />
            </Form.Item>
          </Col>
        ))}
      </Row>
    </Form>
  );
};
