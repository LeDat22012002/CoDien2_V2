import { Form, Input, Modal, Typography } from "antd";
import type { WorkReportItem } from "@/modules/workReports/types/workReports";

const REASON_MAX_LENGTH = 500;

interface CancelReportItemModalProps {
  /** Dòng đang hủy; undefined = đóng. */
  item?: WorkReportItem;
  saving: boolean;
  onSubmit: (reason: string) => void;
  onClose: () => void;
}

/** Hủy việc kế hoạch không thực hiện: bắt buộc ghi lý do. Dòng đã hủy không tính giờ công báo cáo. */
export const CancelReportItemModal = ({
  item,
  saving,
  onSubmit,
  onClose,
}: CancelReportItemModalProps) => {
  const [form] = Form.useForm<{ reason: string }>();

  const handleOk = async () => {
    try {
      const { reason } = await form.validateFields();
      onSubmit(reason.trim());
    } catch {
      // Lỗi hiện dưới ô
    }
  };

  return (
    <Modal
      open={item !== undefined}
      title={`Hủy công việc ${item?.code ?? ""}`}
      okText="Hủy công việc"
      okButtonProps={{ danger: true, loading: saving }}
      cancelText="Đóng"
      onOk={() => void handleOk()}
      onCancel={onClose}
      afterClose={() => form.resetFields()}
      destroyOnHidden
    >
      <Typography.Paragraph type="secondary">
        {item?.description}
      </Typography.Paragraph>
      <Typography.Paragraph>
        Việc trong kế hoạch nhưng không thực hiện. Dòng vẫn hiện trên báo cáo
        nhưng không tính giờ công; bỏ hủy được khi báo cáo còn mở.
      </Typography.Paragraph>
      <Form form={form} layout="vertical" requiredMark>
        <Form.Item
          name="reason"
          label="Lý do hủy"
          rules={[
            { required: true, whitespace: true, message: "Nhập lý do hủy" },
            {
              max: REASON_MAX_LENGTH,
              message: `Tối đa ${REASON_MAX_LENGTH} ký tự`,
            },
          ]}
        >
          <Input.TextArea
            autoFocus
            autoSize={{ minRows: 2, maxRows: 6 }}
            maxLength={REASON_MAX_LENGTH}
            showCount
            placeholder="VD: Thiết bị chưa dừng, chuyển sang tuần sau"
          />
        </Form.Item>
      </Form>
    </Modal>
  );
};
