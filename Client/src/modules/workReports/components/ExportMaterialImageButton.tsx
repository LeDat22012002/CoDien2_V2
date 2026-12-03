import { FileImageOutlined } from "@ant-design/icons";
import { App, Button } from "antd";
import { useState } from "react";
import type {
  WorkGrid,
  WorkMaterial,
} from "@/modules/workReports/types/workReports";
import {
  materialImageFileName,
  renderMaterialImage,
} from "../utils/materialImage";

/**
 * Nút "Xuất ảnh" ở tab Vật tư: bảng vật tư ra PNG theo đúng lọc tổ/kíp và ngày sử dụng đang chọn, không có cột Thao
 * tác. Vẽ bằng canvas từ dữ liệu đã tải (lưới + vật tư, cùng cache với tab), không gọi thêm API.
 */
export const ExportMaterialImageButton = ({
  grid,
  materials,
  unitIds,
  dateRange,
}: {
  grid?: WorkGrid;
  materials?: WorkMaterial[];
  unitIds: number[];
  dateRange?: [string, string];
}) => {
  const { message } = App.useApp();
  const [loading, setLoading] = useState(false);

  const handleExport = async () => {
    if (!grid || !materials) return;
    setLoading(true);
    try {
      // Nhường 1 khung hình để nút hiện trạng thái đang xử lý trước khi vẽ
      await new Promise((resolve) => setTimeout(resolve, 0));
      const options = { unitIds, dateRange };
      const canvas = renderMaterialImage(grid, materials, options);
      const blob = await new Promise<Blob | null>((resolve) =>
        canvas.toBlob(resolve, "image/png"),
      );
      if (!blob) throw new Error("Ảnh quá lớn, hãy lọc bớt tổ/kíp hoặc ngày.");
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = materialImageFileName(grid, options);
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
    <Button
      icon={<FileImageOutlined />}
      loading={loading}
      disabled={!grid || !materials}
      onClick={handleExport}
    >
      <span className="max-sm:hidden">Xuất ảnh</span>
    </Button>
  );
};
