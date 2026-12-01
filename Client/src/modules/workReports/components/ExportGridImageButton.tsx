import { FileImageOutlined } from "@ant-design/icons";
import { App, Button } from "antd";
import { useState } from "react";
import type { WorkGrid } from "@/modules/workReports/types/workReports";
import {
  renderWorkGridImage,
  workGridImageFileName,
} from "@/modules/workReports/utils/workGridImage";

/**
 * Nút "Xuất ảnh": bảng công việc đang xem ra PNG, theo đúng lọc tổ/kíp và khoảng ngày hiện tại.
 * Ảnh đủ các cột như bảng web, không có cột Thao tác. Vẽ bằng canvas từ dữ liệu bảng (không gọi thêm API).
 */
export const ExportGridImageButton = ({
  grid,
  unitIds,
  dateRange,
}: {
  grid?: WorkGrid;
  unitIds: number[];
  dateRange?: [string, string];
}) => {
  const { message } = App.useApp();
  const [loading, setLoading] = useState(false);

  const handleExport = async () => {
    if (!grid) return;
    setLoading(true);
    try {
      // Nhường 1 khung hình để nút hiện trạng thái đang xử lý trước khi vẽ
      await new Promise((resolve) => setTimeout(resolve, 0));
      const options = { unitIds, dateRange };
      const canvas = renderWorkGridImage(grid, options);
      const blob = await new Promise<Blob | null>((resolve) =>
        canvas.toBlob(resolve, "image/png"),
      );
      if (!blob) throw new Error("Ảnh quá lớn, hãy lọc bớt tổ/kíp hoặc ngày.");
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = workGridImageFileName(grid, options);
      document.body.appendChild(link);
      link.click();
      link.remove();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) {
      message.error(
        error instanceof Error ? error.message : "Xuất ảnh không thành công.",
      );
    } finally {
      setLoading(false);
    }
  };

  return (
    // <Tooltip title="Xuất ảnh PNG bảng công việc theo tổ/kíp và ngày đang lọc">
    <Button
      icon={<FileImageOutlined />}
      loading={loading}
      disabled={!grid}
      onClick={handleExport}
    >
      <span className="max-sm:hidden">Xuất ảnh</span>
    </Button>
    // </Tooltip>
  );
};
