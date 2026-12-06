import { useQueryClient } from "@tanstack/react-query";
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useRef,
} from "react";
import type {
  WorkReportEditor,
  WorkReportPhase,
} from "@/modules/workReports/types/workReports";

/**
 * TẮT cập nhật tức thì (SignalR) từ 05/12/2026: máy chủ IIS chạy Windows 11 Pro chỉ xử lý tối đa 10 request
 * cùng lúc cho cả máy, mỗi tab giữ 1 kết nối realtime → hết chỗ → mọi web trên máy treo
 * (xem Docs / claude/GHI_CHU_IIS_REALTIME.md). Thay bằng tự tải lại định kỳ (useWorkReportAutoRefresh).
 * Chống ghi đè vẫn do Server kiểm tra rowVersion (409 + hộp thoại xung đột), không phụ thuộc realtime.
 */

/**
 * Chu kỳ tự tải lại dữ liệu của tab đang xem: 1 giờ (06/12/2026, trước là 1 phút). Xưởng gần 1.000 dòng/tuần: tải
 * mỗi phút làm Server đọc lại cả tuần và bảng vẽ lại liên tục. Muốn xem ngay thay đổi của người khác: nút ↻ / F5.
 */
export const AUTO_REFRESH_MS = 60 * 60_000;

/** Quay lại tab trình duyệt sau ít nhất ngần này thì tải lại ngay (không chờ hết chu kỳ). */
const REFRESH_ON_VISIBLE_AFTER_MS = 60 * 60_000;

/** Ai đang sửa dòng nào (khóa mềm). Đã tắt realtime nên luôn rỗng; giữ kiểu để các bảng không phải sửa. */
export interface WorkReportPresence {
  /** Người KHÁC đang sửa / thêm dòng (luôn rỗng khi không có realtime). */
  editors: WorkReportEditor[];
  startEditing: (
    formId: number,
    phase: WorkReportPhase,
    itemId?: number,
  ) => void;
  stopEditing: () => void;
}

const NO_EDITORS: WorkReportEditor[] = [];

const NO_PRESENCE: WorkReportPresence = {
  editors: NO_EDITORS,
  startEditing: () => undefined,
  stopEditing: () => undefined,
};

/** Bảng đọc qua context; không bọc Provider thì dùng giá trị rỗng. */
export const WorkReportPresenceContext =
  createContext<WorkReportPresence>(NO_PRESENCE);

export const useWorkReportPresence = () =>
  useContext(WorkReportPresenceContext);

/** Trang chỉ xem: danh sách người đang sửa (giữ cho tương thích). */
export const readOnlyPresence = (
  editors: WorkReportEditor[],
): WorkReportPresence => ({
  ...NO_PRESENCE,
  editors,
});

/** @deprecated Realtime đã tắt: luôn trả "không ai đang sửa". Giữ để code cũ còn gọi vẫn chạy. */
export const useWorkReportLiveUpdates = (
  _workshopId?: number,
  _weekId?: number,
): WorkReportPresence => NO_PRESENCE;

/** @deprecated Realtime đã tắt: editorsOf luôn rỗng. Giữ để code cũ còn gọi vẫn chạy. */
export const useWorkReportLiveGroups = (
  _targets: { workshopId: number; weekId: number }[],
) => ({
  editorsOf: (_workshopId?: number, _weekId?: number) => NO_EDITORS,
  startEditing: NO_PRESENCE.startEditing,
  stopEditing: NO_PRESENCE.stopEditing,
});

/**
 * Tự tải lại dữ liệu đang xem, thay cho realtime:
 * - Mỗi AUTO_REFRESH_MS tải lại các query (đang dùng) có key bắt đầu bằng 1 trong `queryKeys`, chỉ khi tab trình duyệt
 *   đang hiện (thu nhỏ / sang tab khác thì dừng → tab bỏ quên không tốn request).
 * - Quay lại tab trình duyệt sau ≥ 30 giây: tải lại ngay.
 * - Đổi `queryKeys` (vd chuyển tab Bảng công việc → Tổng hợp): tải lại dữ liệu cũ (quá staleTime) của tab mới, vì
 *   tab đã mở được giữ nguyên (không mount lại) nên React Query không tự tải.
 * Chỉ tải query đang có component dùng (type "active"); dòng đang sửa trên lưới không mất khi dữ liệu làm mới.
 *
 * @param queryKeys Tiền tố key cần tải lại, vd [WORK_REPORT_QUERY_KEYS.grid()]. Rỗng = không tự tải.
 * @returns refresh(): tải lại ngay (nút ↻).
 */
export const useWorkReportAutoRefresh = (
  queryKeys: readonly (readonly unknown[])[],
) => {
  const queryClient = useQueryClient();
  const keysRef = useRef(queryKeys);
  const lastRefreshRef = useRef(0);
  // Luôn dùng key mới nhất (khai báo trước các effect bên dưới để chạy trước)
  useEffect(() => {
    keysRef.current = queryKeys;
  });

  const refetch = useCallback(
    (onlyStale: boolean) => {
      lastRefreshRef.current = Date.now();
      return Promise.all(
        keysRef.current.map((queryKey) =>
          queryClient.refetchQueries(
            {
              queryKey,
              type: "active",
              stale: onlyStale ? true : undefined,
            },
            // Query đang tải (vd vừa mở tab) thì dùng luôn lượt tải đó, không hủy để tải lại
            { cancelRefetch: false },
          ),
        ),
      );
    },
    [queryClient],
  );

  // Định kỳ + quay lại tab trình duyệt
  useEffect(() => {
    lastRefreshRef.current = Date.now();
    const isVisible = () => document.visibilityState === "visible";
    const timer = setInterval(() => {
      if (isVisible()) refetch(false).catch(() => undefined);
    }, AUTO_REFRESH_MS);
    const onVisibilityChange = () => {
      if (
        isVisible() &&
        Date.now() - lastRefreshRef.current >= REFRESH_ON_VISIBLE_AFTER_MS
      ) {
        refetch(false).catch(() => undefined);
      }
    };
    document.addEventListener("visibilitychange", onVisibilityChange);
    return () => {
      clearInterval(timer);
      document.removeEventListener("visibilitychange", onVisibilityChange);
    };
  }, [refetch]);

  // Đổi tab trong trang: chỉ tải lại phần đã cũ
  const keysSignature = JSON.stringify(queryKeys);
  useEffect(() => {
    refetch(true).catch(() => undefined);
  }, [keysSignature, refetch]);

  return useCallback(() => refetch(false), [refetch]);
};
