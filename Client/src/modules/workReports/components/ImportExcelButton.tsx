import { DownloadOutlined, ImportOutlined } from "@ant-design/icons";
import { Alert, App, Button, Modal, Steps, Tooltip, Typography } from "antd";
import { useState } from "react";
import {
  downloadWorkReportImportTemplate,
  type WorkReportExportParams,
} from "@/modules/workReports/api/workReportExport";

interface ImportExcelButtonProps extends WorkReportExportParams {
  weekLabel?: string;
}

/**
 * Nút "Nhập Excel": mở hộp thoại các bước nhập.
 * Bước 1 (đã có): tải file mẫu gồm dữ liệu web hiện tại + dòng trống để điền.
 * Bước 2–4 (tải file lên, xem trước 👁 & sửa, lưu) làm ở giai đoạn sau.
 * Chỉ hiện khi có quyền work-reports.import (cờ canImport của my-scope); Server kiểm tra lại.
 */
export const ImportExcelButton = ({
  weekLabel,
  ...params
}: ImportExcelButtonProps) => {
  const { message } = App.useApp();
  const [open, setOpen] = useState(false);
  const [loading, setLoading] = useState(false);
  const phaseText = params.phase === "PLAN" ? "kế hoạch" : "báo cáo";

  const handleDownload = async () => {
    setLoading(true);
    try {
      await downloadWorkReportImportTemplate(params);
      message.success("Đã tải file mẫu.");
    } catch (error) {
      message.error(
        error instanceof Error
          ? error.message
          : "Tải file mẫu không thành công.",
      );
    } finally {
      setLoading(false);
    }
  };

  return (
    <>
      <Tooltip title={`Nhập ${phaseText} tuần này từ file Excel`}>
        <Button icon={<ImportOutlined />} onClick={() => setOpen(true)}>
          Nhập Excel
        </Button>
      </Tooltip>
      <Modal
        open={open}
        title={`Nhập Excel ${phaseText}${weekLabel ? ` – ${weekLabel}` : ""}`}
        onCancel={() => setOpen(false)}
        footer={<Button onClick={() => setOpen(false)}>Đóng</Button>}
        width={640}
        destroyOnHidden
      >
        <Steps
          orientation="vertical"
          size="small"
          current={0}
          items={[
            {
              title: "Tải file mẫu",
              description: (
                <div
                  style={{
                    display: "flex",
                    flexDirection: "column",
                    gap: 8,
                    marginBottom: 8,
                  }}
                >
                  <Typography.Text type="secondary">
                    File gồm các tổ/kíp bạn được nhập, đã có sẵn dữ liệu đang có
                    trên web và dòng trống để điền thêm. Xem sheet “HD NHẬP
                    LIỆU” trong file để biết cách điền.
                  </Typography.Text>
                  <div>
                    <Button
                      type="primary"
                      icon={<DownloadOutlined />}
                      loading={loading}
                      onClick={handleDownload}
                    >
                      Tải file mẫu
                    </Button>
                  </div>
                </div>
              ),
            },
            {
              title: "Tải file đã điền lên",
              description:
                "Sắp có – nhận cả file mẫu này và file Excel cũ của xưởng.",
            },
            {
              title: "Xem trước & sửa",
              description:
                "Sắp có – mở 👁 xem toàn bộ bảng như trên web, ô lỗi được tô màu, sửa trực tiếp.",
            },
            {
              title: "Lưu",
              description:
                "Sắp có – không xoá dòng nào trên web; ô để trống giữ nguyên dữ liệu web.",
            },
          ]}
        />
        <Alert
          type="info"
          showIcon
          title="Nên tải file mẫu mới mỗi lần nhập: dòng nào bị sửa trên web sau khi tải file sẽ giữ bản web."
        />
      </Modal>
    </>
  );
};
