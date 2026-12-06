import {
  DownloadOutlined,
  ImportOutlined,
  InboxOutlined,
} from "@ant-design/icons";
import { Alert, Button, Modal, Steps, Tooltip, Typography, Upload } from "antd";
import { useEffect, useState } from "react";
import { LoadingOverlay } from "@/shared/components/LoadingOverlay";
import { notify } from "@/shared/utils/notify";
import {
  downloadWorkReportImportTemplate,
  type WorkReportExportParams,
} from "@/modules/workReports/api/workReportExport";
import { ImportPreviewModal } from "@/modules/workReports/components/import/ImportPreviewModal";
import { useWorkReportGuide } from "@/modules/workReports/components/guide/WorkReportGuide";
import { GUIDE_TARGET } from "@/modules/workReports/constants/workReportGuides";
import { usePreviewWorkReportImport } from "@/modules/workReports/hooks/useWorkReportQueries";
import type { WorkReportImportPreview } from "@/modules/workReports/types/workReports";

/** Dung lượng file tối đa (khớp Server). */
const MAX_FILE_MB = 10;

interface ImportExcelButtonProps extends WorkReportExportParams {
  weekLabel?: string;
}

/**
 * Nút "Nhập Excel": bước 1 tải file mẫu (dữ liệu web + dòng trống), bước 2 chọn file đã điền → Server đọc, kiểm tra
 * (không ghi DB) → màn xem trước (bước 3, sửa trực tiếp) → Lưu (bước 4). Chỉ nhận file mẫu của đúng xưởng / tuần /
 * giai đoạn đang chọn. Chỉ hiện khi có quyền work-reports.import (cờ canImport của my-scope); Server kiểm tra lại.
 */
export const ImportExcelButton = ({
  weekLabel,
  ...params
}: ImportExcelButtonProps) => {
  const [open, setOpen] = useState(false);
  const [downloading, setDownloading] = useState(false);
  const [preview, setPreview] = useState<WorkReportImportPreview>();
  /** Đổi mỗi lần tải file lên: dựng lại màn xem trước với dữ liệu mới. */
  const [previewKey, setPreviewKey] = useState(0);
  const previewMutation = usePreviewWorkReportImport();
  const phaseText = params.phase === "PLAN" ? "kế hoạch" : "báo cáo";

  // Hướng dẫn "Nhập Excel": tour mở / đóng hộp thoại ở các bước chỉ vào bên trong
  const importModalOpen = useWorkReportGuide().modalOpenFor("import-excel");
  useEffect(() => {
    if (importModalOpen !== null) setOpen(importModalOpen);
  }, [importModalOpen]);

  const handleDownload = async () => {
    setDownloading(true);
    try {
      await downloadWorkReportImportTemplate(params);
      notify.success("Đã tải file mẫu.");
    } catch (error) {
      notify.error(
        error instanceof Error
          ? error.message
          : "Tải file mẫu không thành công.",
      );
    } finally {
      setDownloading(false);
    }
  };

  const handleUpload = async (file: File) => {
    if (!file.name.toLowerCase().endsWith(".xlsx")) {
      notify.warning("Chỉ nhận file .xlsx (file mẫu tải ở bước 1).");
      return;
    }
    if (file.size > MAX_FILE_MB * 1024 * 1024) {
      notify.warning(`File quá lớn (tối đa ${MAX_FILE_MB} MB).`);
      return;
    }
    try {
      const result = await previewMutation.mutateAsync({ file, ...params });
      setPreview(result);
      setPreviewKey((key) => key + 1);
      setOpen(false);
    } catch (error) {
      notify.apiError(error);
    }
  };

  return (
    <>
      <Tooltip title={`Nhập ${phaseText} tuần này từ file Excel`}>
        <Button
          icon={<ImportOutlined />}
          onClick={() => setOpen(true)}
          data-tour={GUIDE_TARGET.importButton}
        >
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
          current={1}
          items={[
            {
              title: "Tải file mẫu",
              description: (
                <div className="mb-2 flex flex-col gap-2">
                  <Typography.Text type="secondary">
                    Gồm các tổ/kíp bạn được nhập, dữ liệu đang có trên web và
                    dòng trống để điền thêm. Xem sheet “HD NHẬP LIỆU” trong
                    file.
                  </Typography.Text>
                  <div>
                    <Button
                      icon={<DownloadOutlined />}
                      loading={downloading}
                      onClick={() => void handleDownload()}
                      data-tour={GUIDE_TARGET.importTemplate}
                    >
                      Tải file mẫu
                    </Button>
                  </div>
                </div>
              ),
            },
            {
              title: "Tải file đã điền lên",
              description: (
                <div className="mb-2" data-tour={GUIDE_TARGET.importUpload}>
                  <Upload.Dragger
                    accept=".xlsx"
                    multiple={false}
                    showUploadList={false}
                    disabled={previewMutation.isPending}
                    beforeUpload={(file) => {
                      void handleUpload(file);
                      return false;
                    }}
                  >
                    <p className="ant-upload-drag-icon">
                      <InboxOutlined />
                    </p>
                    <p>
                      {previewMutation.isPending
                        ? "Đang đọc và kiểm tra file…"
                        : "Bấm hoặc kéo file .xlsx vào đây"}
                    </p>
                    <Typography.Text type="secondary">
                      Chỉ nhận file mẫu của đúng xưởng / tuần / giai đoạn đang
                      chọn, tối đa {MAX_FILE_MB} MB.
                    </Typography.Text>
                  </Upload.Dragger>
                </div>
              ),
            },
            {
              title: "Xem trước & sửa",
              description:
                "Từng tổ/kíp: dòng mới, dòng sửa (ô khác web tô xanh), lỗi, xung đột; sửa trực tiếp rồi Kiểm tra lại.",
            },
            {
              title: "Lưu",
              description:
                "Chỉ lưu dòng mới / sửa hợp lệ; không xóa dòng nào trên web; ô để trống giữ nguyên dữ liệu web.",
            },
          ]}
        />
        <Alert
          type="info"
          showIcon
          title="Nên tải file mẫu mới mỗi lần nhập: dòng bị sửa trên web sau khi tải file được giữ bản web (trừ khi chọn ghi đè)."
        />
      </Modal>
      {/* Đọc + kiểm tra file trên Server (có thể vài giây): loading dùng chung như trang đăng nhập */}
      <LoadingOverlay
        show={previewMutation.isPending}
        message="Đang đọc và kiểm tra file..."
      />
      {preview && (
        <ImportPreviewModal
          key={previewKey}
          preview={preview}
          onClose={() => setPreview(undefined)}
        />
      )}
    </>
  );
};
