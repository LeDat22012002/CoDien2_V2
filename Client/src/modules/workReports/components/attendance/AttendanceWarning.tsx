import { WarningFilled } from "@ant-design/icons";
import { Tag, Tooltip } from "antd";
import type { WorkAttendance } from "@/modules/workReports/types/workReports";
import { describeAttendance } from "@/modules/workReports/utils/attendanceText";

/**
 * Cảnh báo trên dòng tổ/kíp của lưới báo cáo: nhân lực quy đổi vượt số người có mặt (quân số − vắng, tab Nhân sự tổ).
 * Không vượt thì không hiện gì. Rê chuột xem chi tiết từng ngày.
 */
export const AttendanceWarning = ({
  attendance,
}: {
  attendance?: WorkAttendance | null;
}) => {
  if (!attendance?.isOverloaded) return null;
  const lines = describeAttendance(attendance);
  return (
    <Tooltip
      title={<div className="whitespace-pre-line">{lines.join("\n")}</div>}
    >
      <Tag color="error" icon={<WarningFilled />}>
        Quy đổi vượt số người có mặt
      </Tag>
    </Tooltip>
  );
};
