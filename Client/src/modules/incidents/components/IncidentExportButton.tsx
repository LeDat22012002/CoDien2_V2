import { FileExcelOutlined } from "@ant-design/icons";
import { App, Button, DatePicker, Popover, Select } from "antd";
import { useState } from "react";
import { useLocation, useNavigate } from "react-router";
import { showLoginRequiredAlert } from "@/shared/utils/alert";
import dayjs from "@/shared/utils/dayjs";
import { buildLoginPath } from "@/shared/utils/redirect";
import { useAuthStore } from "@/stores/authStore";
import { downloadIncidentsExcel } from "@/modules/incidents/api/incidentsApi";
import type { IncidentWorkshop } from "@/modules/incidents/types/incidents";

interface IncidentExportButtonProps {
  workshops: IncidentWorkshop[];
  /** Xưởng đang lọc ở bảng: chọn sẵn khi mở. */
  workshopId?: number;
  /** Khóa ô Xưởng (người phân tích chỉ xem xưởng của mình). */
  isWorkshopLocked?: boolean;
}

/**
 * Nút "Xuất Excel": chọn năm (theo thời điểm nhận thông tin) + xưởng rồi tải file
 * cùng 19 cột với mẫu import, tất cả xưởng chung 1 sheet. Cần đăng nhập: chưa đăng nhập thì mời đăng nhập.
 */
export const IncidentExportButton = ({
  workshops,
  workshopId,
  isWorkshopLocked = false,
}: IncidentExportButtonProps) => {
  const { message } = App.useApp();
  const navigate = useNavigate();
  const location = useLocation();
  const authStatus = useAuthStore((state) => state.status);
  const [open, setOpen] = useState(false);
  const [loading, setLoading] = useState(false);
  const [year, setYear] = useState(() => dayjs().year());
  const [selectedWorkshopId, setSelectedWorkshopId] = useState<
    number | undefined
  >(workshopId);

  const handleOpenChange = (nextOpen: boolean) => {
    if (nextOpen && authStatus === "anonymous") {
      void showLoginRequiredAlert().then(() =>
        navigate(buildLoginPath(`${location.pathname}${location.search}`)),
      );
      return;
    }
    // Mỗi lần mở lấy lại xưởng đang lọc ở bảng
    if (nextOpen) setSelectedWorkshopId(workshopId);
    setOpen(nextOpen);
  };

  const handleExport = async () => {
    setLoading(true);
    try {
      await downloadIncidentsExcel({ year, workshopId: selectedWorkshopId });
      setOpen(false);
    } catch (error) {
      message.error(
        error instanceof Error ? error.message : "Xuất Excel không thành công.",
      );
    } finally {
      setLoading(false);
    }
  };

  const content = (
    <div className="flex w-64 flex-col gap-3">
      <div className="flex flex-col gap-1.5">
        <label htmlFor="incident-export-year" className="text-sm font-semibold">
          Năm
        </label>
        <DatePicker
          id="incident-export-year"
          picker="year"
          allowClear={false}
          value={dayjs().year(year)}
          onChange={(value) => value && setYear(value.year())}
          disabledDate={(value) =>
            value.year() > dayjs().year() || value.year() < 2000
          }
          className="w-full"
        />
      </div>
      <div className="flex flex-col gap-1.5">
        <label
          htmlFor="incident-export-workshop"
          className="text-sm font-semibold"
        >
          Xưởng
        </label>
        <Select
          id="incident-export-workshop"
          allowClear={!isWorkshopLocked}
          disabled={isWorkshopLocked}
          showSearch={{ optionFilterProp: "label" }}
          placeholder="-- Tất cả xưởng --"
          value={selectedWorkshopId}
          onChange={(value?: number) => setSelectedWorkshopId(value)}
          options={workshops.map((workshop) => ({
            label: workshop.name,
            value: workshop.id,
          }))}
          className="w-full"
        />
      </div>
      <p className="m-0 text-xs text-text-secondary">
        Lọc theo thời điểm nhận thông tin. Tất cả xưởng chung 1 sheet, cùng cột
        với file mẫu nhập.
      </p>
      <Button
        type="primary"
        icon={<FileExcelOutlined />}
        loading={loading}
        onClick={handleExport}
        block
      >
        Tải file Excel
      </Button>
    </div>
  );

  return (
    <Popover
      trigger="click"
      placement="bottomRight"
      title="Xuất Excel báo cáo sự cố"
      content={content}
      open={open}
      onOpenChange={handleOpenChange}
    >
      <Button icon={<FileExcelOutlined />} className="text-green-700">
        <span className="max-sm:hidden">Xuất Excel</span>
      </Button>
    </Popover>
  );
};
