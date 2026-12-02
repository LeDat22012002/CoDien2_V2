import { StatusTag } from "@/shared/components/StatusTag";
import { FORM_STATUS_META } from "@/modules/workReports/constants/workReportOptions";
import { useIsPublicWorkReport } from "@/modules/workReports/hooks/workReportViewContext";
import type { FormPhaseStatus } from "@/modules/workReports/types/workReports";

interface FormStatusTagProps {
  status: FormPhaseStatus;
}

/**
 * Trạng thái giai đoạn của form: Đang nhập / Đã khóa / Chưa mở (icon + chữ).
 * Chỉ hiện ở trang quản lý và trang kỹ sư; trang công khai (Hôm nay, Chi tiết tuần) chỉ xem nên không hiện.
 */
export const FormStatusTag = ({ status }: FormStatusTagProps) => {
  const isPublic = useIsPublicWorkReport();
  if (isPublic) return null;
  const meta = FORM_STATUS_META[status];
  return <StatusTag status={meta.status} label={meta.label} />;
};
