import { getAccessToken } from "@/shared/api/axiosClient";
import type { WorkReportPhase } from "@/modules/workReports/types/workReports";

const API_BASE = (import.meta.env.VITE_API_BASE_URL || "/api").replace(
  /\/$/,
  "",
);

export interface WorkReportExportParams {
  workshopId: number;
  weekId: number;
  phase: WorkReportPhase;
}

/** Tên file từ Content-Disposition (ưu tiên filename*=UTF-8'' của ASP.NET để giữ tiếng Việt). */
const fileNameOf = (disposition: string | null, fallback: string) => {
  if (!disposition) return fallback;
  const utf8 = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
  if (utf8) return decodeURIComponent(utf8[1].trim().replace(/^"|"$/g, ""));
  const plain = /filename="?([^";]+)"?/i.exec(disposition);
  return plain ? plain[1].trim() : fallback;
};

/** Thông báo lỗi từ Server (ApiResponse JSON) hoặc theo mã HTTP. */
const errorMessageOf = async (response: Response, action: string) => {
  try {
    const body = (await response.json()) as { message?: string };
    if (body?.message) return body.message;
  } catch {
    // không phải JSON
  }
  if (response.status === 401)
    return "Phiên đăng nhập đã hết hạn. Hãy tải lại trang rồi thử lại.";
  if (response.status === 403)
    return `Bạn không có quyền ${action.toLowerCase()}.`;
  return `${action} không thành công. Hãy thử lại.`;
};

/**
 * GET file Excel theo xưởng / tuần / giai đoạn rồi tải về máy.
 * Dùng fetch thay cho httpGet vì nhận file nhị phân, không phải JSON.
 */
const downloadExcel = async (
  path: string,
  { workshopId, weekId, phase }: WorkReportExportParams,
  fallbackName: string,
  action: string,
) => {
  const query = new URLSearchParams({
    workshopId: String(workshopId),
    weekId: String(weekId),
    phase,
  });
  const token = getAccessToken();
  const response = await fetch(`${API_BASE}${path}?${query}`, {
    headers: token ? { Authorization: `Bearer ${token}` } : undefined,
  });
  if (!response.ok) throw new Error(await errorMessageOf(response, action));

  const blob = await response.blob();
  const fileName = fileNameOf(
    response.headers.get("Content-Disposition"),
    fallbackName,
  );
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
};

/** Xuất Excel kế hoạch / báo cáo tuần của xưởng (GET /work-reports/export, quyền work-reports.export). */
export const downloadWorkReportExcel = (params: WorkReportExportParams) =>
  downloadExcel(
    "/work-reports/export",
    params,
    params.phase === "PLAN"
      ? "Ke-hoach-cong-viec.xlsx"
      : "Bao-cao-cong-viec.xlsx",
    "Xuất Excel",
  );

/**
 * Tải file mẫu nhập Excel (GET /work-reports/import/template, quyền work-reports.import):
 * dữ liệu hiện có trên web + dòng trống để điền, chỉ gồm các tổ/kíp người dùng được nhập.
 */
export const downloadWorkReportImportTemplate = (
  params: WorkReportExportParams,
) =>
  downloadExcel(
    "/work-reports/import/template",
    params,
    params.phase === "PLAN"
      ? "Mau-nhap-ke-hoach.xlsx"
      : "Mau-nhap-bao-cao.xlsx",
    "Tải file mẫu",
  );
