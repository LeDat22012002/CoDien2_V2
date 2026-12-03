import {
  getAccessToken,
  httpDelete,
  httpGet,
  httpPost,
  httpPut,
} from "@/shared/api/axiosClient";
import type { PagedResult } from "@/shared/types/api";
import type {
  CreateIncidentRequest,
  EquipmentOption,
  Incident,
  IncidentDashboard,
  IncidentDashboardFilter,
  IncidentExportFilter,
  IncidentFilter,
  IncidentScope,
  IncidentWorkshop,
  RepeatedEquipment,
  UpdateIncidentAnalysisRequest,
  UpdateIncidentProgressRequest,
  UpdateIncidentRequest,
  UpdateIncidentSupplementRequest,
} from "@/modules/incidents/types/incidents";

// ===== Báo cáo sự cố =====

/** Danh sách báo cáo (công khai), mới nhận thông tin lên đầu. */
export const getIncidents = (filter: IncidentFilter) =>
  httpGet<PagedResult<Incident>>("/incidents", filter);

/** Người nhập lấy theo tài khoản đăng nhập. */
export const createIncident = (request: CreateIncidentRequest) =>
  httpPost<Incident>("/incidents", request);

/** Sửa đầy đủ (incidents.manage). */
export const updateIncident = (id: number, request: UpdateIncidentRequest) =>
  httpPut<Incident>(`/incidents/${id}`, request);

/** Mốc thời gian, mô tả, phương án (người nhập hoặc quản lý). */
export const updateIncidentProgress = (
  id: number,
  request: UpdateIncidentProgressRequest,
) => httpPut<Incident>(`/incidents/${id}/progress`, request);

/** Số order, link biên bản (người nhập, người phân tích của xưởng hoặc quản lý). */
export const updateIncidentSupplement = (
  id: number,
  request: UpdateIncidentSupplementRequest,
) => httpPut<Incident>(`/incidents/${id}/supplement`, request);

/** Nguyên nhân, nguyên nhân gốc, hành động (phân tích của xưởng hoặc quản lý). */
export const updateIncidentAnalysis = (
  id: number,
  request: UpdateIncidentAnalysisRequest,
) => httpPut<Incident>(`/incidents/${id}/analysis`, request);

export const deleteIncident = (id: number) =>
  httpDelete<null>(`/incidents/${id}`);

/** Quyền quản lý / phân tích và xưởng của người đang đăng nhập. */
export const getMyIncidentScope = () =>
  httpGet<IncidentScope>("/incidents/my-scope");

// ===== Dashboard (công khai) =====

/** Toàn nhà máy (kèm thống kê theo xưởng) hoặc 1 xưởng. */
export const getIncidentDashboard = (filter: IncidentDashboardFilter) =>
  httpGet<IncidentDashboard>("/incidents/dashboard", filter);

/** Thiết bị có số sự cố trong năm vượt ngưỡng lặp lại. */
export const getRepeatedEquipment = (filter: IncidentDashboardFilter) =>
  httpGet<RepeatedEquipment[]>("/incidents/repeated-equipment", filter);

// ===== Danh mục =====

/** Xưởng đang hoạt động (công khai). */
export const getIncidentWorkshops = () =>
  httpGet<IncidentWorkshop[]>("/incidents/workshops");

/** Tìm thiết bị theo mã / tên, tối đa 50 dòng (cần đăng nhập). */
export const getEquipmentOptions = (keyword: string) =>
  httpGet<EquipmentOption[]>("/equipments/options", {
    keyword: keyword || undefined,
  });

// ===== Xuất Excel =====

const API_BASE = (import.meta.env.VITE_API_BASE_URL || "/api").replace(
  /\/$/,
  "",
);

/** Tên file từ Content-Disposition (ưu tiên filename*=UTF-8''…). */
const fileNameOf = (disposition: string | null, fallback: string) => {
  if (!disposition) return fallback;
  const utf8 = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
  if (utf8) return decodeURIComponent(utf8[1].trim().replace(/^"|"$/g, ""));
  const plain = /filename="?([^";]+)"?/i.exec(disposition);
  return plain ? plain[1].trim() : fallback;
};

/** Thông báo lỗi từ Server (ApiResponse JSON) hoặc theo mã HTTP. */
const errorMessageOf = async (response: Response) => {
  try {
    const body = (await response.json()) as { message?: string };
    if (body?.message) return body.message;
  } catch {
    // không phải JSON
  }
  if (response.status === 401)
    return "Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại rồi thử lại.";
  if (response.status === 403) return "Bạn không có quyền xuất Excel.";
  return "Xuất Excel không thành công. Hãy thử lại.";
};

/**
 * Xuất Excel báo cáo sự cố theo năm (GET /incidents/export, cần đăng nhập) rồi tải file về.
 * Cùng 19 cột với mẫu import, tất cả xưởng chung 1 sheet. Dùng fetch thay httpGet vì nhận file nhị phân.
 */
export const downloadIncidentsExcel = async ({
  year,
  workshopId,
}: IncidentExportFilter) => {
  const query = new URLSearchParams({ year: String(year) });
  if (workshopId) query.set("workshopId", String(workshopId));

  const token = getAccessToken();
  const response = await fetch(`${API_BASE}/incidents/export?${query}`, {
    headers: token ? { Authorization: `Bearer ${token}` } : undefined,
  });
  if (!response.ok) throw new Error(await errorMessageOf(response));

  const blob = await response.blob();
  const fileName = fileNameOf(
    response.headers.get("Content-Disposition"),
    `BaoCaoSuCo_${year}${workshopId ? `_xuong${workshopId}` : ""}.xlsx`,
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
