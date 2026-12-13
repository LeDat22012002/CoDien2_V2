import {
  AimOutlined,
  AppstoreOutlined,
  LeftOutlined,
  ReloadOutlined,
  RightOutlined,
  TableOutlined,
} from "@ant-design/icons";
import {
  Button,
  DatePicker,
  Empty,
  Segmented,
  Select,
  Skeleton,
  Tabs,
  Tooltip,
  Typography,
} from "antd";
import type { Dayjs } from "dayjs";
import { memo, useMemo, useState } from "react";
import dayjs from "@/shared/utils/dayjs";
import { useSearchParams } from "react-router";
import { ErrorState } from "@/shared/components/ErrorState";
import { ExportExcelButton } from "@/modules/workReports/components/ExportExcelButton";
import { ImportExcelButton } from "@/modules/workReports/components/ImportExcelButton";
import { KipShiftReminder } from "./KipShiftReminder";
import {
  WorkReportGuideButton,
  WorkReportGuideProvider,
} from "@/modules/workReports/components/guide/WorkReportGuide";
import { GUIDE_TARGET } from "@/modules/workReports/constants/workReportGuides";
import { ExportGridImageButton } from "@/modules/workReports/components/ExportGridImageButton";
import { ExportMaterialImageButton } from "@/modules/workReports/components/ExportMaterialImageButton";

import { PageHeader } from "@/shared/components/PageHeader";
import { formatDateTime } from "@/shared/utils/format";
import { AttendanceSheet } from "@/modules/workReports/components/attendance/AttendanceSheet";
import { UnitManagementPanel } from "@/modules/workReports/components/UnitManagementPanel";
import { WorkGridView } from "@/modules/workReports/components/WorkGridView";
import { WorkshopMaterialTable } from "@/modules/workReports/components/WorkshopMaterialTable";
import { WorkSummaryTable } from "@/modules/workReports/components/WorkSummaryTable";
import { PHASE_OPTIONS } from "@/modules/workReports/constants/workReportOptions";
import { useWorkReportAutoRefresh } from "@/modules/workReports/hooks/useWorkReportLiveUpdates";
import {
  WORK_REPORT_QUERY_KEYS,
  useMyWorkReportScope,
  useWorkGrid,
  useWorkingWeeks,
  useWorkshopMaterials,
  useWorkWeeks,
} from "@/modules/workReports/hooks/useWorkReportQueries";
import type {
  WorkGridLayout,
  WorkReportFilter,
  WorkReportPhase,
} from "@/modules/workReports/types/workReports";
import { PasteExcelButton } from "./import/PasteExcelButton";
import { PersonalPasteButton } from "./import/PersonalPasteButton";

type TabKey = "grid" | "summary" | "materials" | "attendance" | "units";

/**
 * Chống giật khi đổi tab (06/12/2026): tab đã mở vẫn gắn trên trang (không destroyOnHidden), nên mỗi lần trang vẽ lại
 * (đổi tab, trạng thái đang tải…) các bảng ẩn cũng vẽ lại — xưởng ~1.000 dòng thì rất chậm. Bọc memo + truyền props ổn
 * định (filter, lọc tổ, lọc ngày ghi nhớ bằng useMemo; data React Query giữ nguyên tham chiếu khi không đổi) → bảng chỉ
 * vẽ lại khi dữ liệu / bộ lọc của nó thật sự đổi. Không đổi giao diện.
 */
const MemoWorkGridView = memo(WorkGridView);
const MemoWorkSummaryTable = memo(WorkSummaryTable);
const MemoWorkshopMaterialTable = memo(WorkshopMaterialTable);
const MemoAttendanceSheet = memo(AttendanceSheet);

/** Không lọc tổ/kíp: mảng rỗng dùng chung (tham chiếu ổn định cho memo). */
const NO_UNIT_IDS: number[] = [];

/**
 * Dữ liệu tự tải lại (thay realtime) theo tab đang xem: tab ẩn không tải. Tiền tố key (không kèm filter) để khớp
 * mọi query đang dùng của tab. Đơn vị & kỹ sư không tự tải (ít đổi, có nút ↻).
 */
const dataKey = (name: string) => [...WORK_REPORT_QUERY_KEYS.data, name];
const AUTO_REFRESH_KEYS: Record<TabKey, (readonly unknown[])[]> = {
  grid: [dataKey("grid")],
  summary: [dataKey("summary")],
  materials: [dataKey("grid"), dataKey("materials"), dataKey("formMaterials")],
  attendance: [dataKey("attendance")],
  units: [],
};

/** Tham số trên URL để F5 / gửi link giữ đúng xưởng, tuần, giai đoạn, tab. */
const PARAMS = {
  workshop: "ws",
  week: "week",
  year: "year",
  phase: "phase",
  tab: "tab",
  view: "view",
} as const;
type ParamKey = keyof typeof PARAMS;

const TAB_KEYS: TabKey[] = [
  "grid",
  "summary",
  "materials",
  "attendance",
  "units",
];

/** Nhãn thứ của tuần (thứ 2 → Chủ nhật) cho nút chọn nhanh 1 ngày ở ô lọc ngày thực hiện. */
const WEEKDAY_LABELS = ["T2", "T3", "T4", "T5", "T6", "T7", "CN"];

/**
 * - submit: trang kỹ sư /member/work-reports (quyền work-reports.submit), nhập tổ/kíp được phân công.
 * - manage: trang quản trị /admin/work-reports (work-reports.manage) cho đội trưởng, quản đốc: xem đội/xưởng mình,
 *   tab Đơn vị & kỹ sư; thêm/sửa/xóa dòng chỉ khi admin cấp quyền work-reports.plan.* / report.*.
 * - factory: trang công khai /work-reports cho Ban Giám đốc (ai cũng xem được, không cần đăng nhập), chỉ xem mọi xưởng;
 *   bọc trong WorkReportPublicContext để gọi API /work-reports/public/*. Không tự mở xưởng: chưa chọn (?ws=) thì chỉ hiện
 *   ô chọn xưởng.
 */
export type WorkReportWorkspaceMode = "submit" | "manage" | "factory";

const MODE_TEXT: Record<
  WorkReportWorkspaceMode,
  { title: string; description: string; empty: string }
> = {
  submit: {
    title: "Báo cáo công việc tuần",
    description:
      "Lập kế hoạch và báo cáo công việc tuần của tổ/kíp bạn phụ trách.",
    empty:
      "Bạn chưa được phân công phụ trách tổ/kíp nào. Liên hệ đội trưởng hoặc quản đốc để được phân công.",
  },
  manage: {
    title: "Quản lý báo cáo tuần",
    description:
      "Kế hoạch, báo cáo công việc tuần của đội/xưởng; cấu hình tổ/kíp, phân công kỹ sư phụ trách.",
    empty:
      "Bạn chưa là trưởng/phó đội hoặc xưởng nào trên sơ đồ tổ chức. Liên hệ quản trị để cập nhật chức vụ trên sơ đồ.",
  },
  factory: {
    title: "Báo cáo công việc tuần",
    description: "Kế hoạch và báo cáo công việc tuần của các xưởng.",
    empty: "Chưa có xưởng nào có đơn vị báo cáo tuần.",
  },
};

/**
 * Chiều cao màn hình = phần dưới header của layout (trừ lề trên + dưới), để trang không cuộn,
 * chỉ thân bảng cuộn và bảng dùng hết chỗ còn lại (giống trang Nhật ký hệ thống).
 * - submit / manage (PrivateLayout): header 56px + lề p-4 / md:p-6.
 * - factory (PublicLayout + FactoryWorkReportPage): header 64px + lề py-4 / md:py-6 + thanh chọn phần
 *   (Phân tích / Hôm nay / Chi tiết tuần) 32px + mb-2 / md:mb-3.
 */
const MODE_HEIGHT_CLASS: Record<WorkReportWorkspaceMode, string> = {
  submit: "h-[calc(100dvh-88px)] md:h-[calc(100dvh-104px)]",
  manage: "h-[calc(100dvh-88px)] md:h-[calc(100dvh-104px)]",
  factory: "h-[calc(100dvh-136px)] md:h-[calc(100dvh-156px)]",
};

/**
 * Tab cao hết phần còn lại của khung (để bảng bên trong tự đo chiều cao bằng useTableScrollY);
 * thanh tab sát nội dung (mb-2 thay 16px mặc định). Chỉ áp cho Tabs này (selector `>`), không ảnh hưởng Tabs lồng bên trong.
 * Cấu trúc Tabs của AntD 6: .ant-tabs > .ant-tabs-body-holder > .ant-tabs-body > .ant-tabs-content (1 nội dung tab; chỉ áp cho tab đang mở .ant-tabs-content-active để không đè display:none của tab ẩn).
 * Dùng flex cả chuỗi (không dùng %), nội dung tab cuộn bên trong khi dài hơn khung.
 */
const TABS_FILL_CLASS = [
  "flex min-h-0 flex-1 flex-col",
  "[&>.ant-tabs-nav]:mb-2",
  "[&>.ant-tabs-body-holder]:flex [&>.ant-tabs-body-holder]:min-h-0 [&>.ant-tabs-body-holder]:flex-col",
  "[&>.ant-tabs-body-holder>.ant-tabs-body]:flex [&>.ant-tabs-body-holder>.ant-tabs-body]:min-h-0 [&>.ant-tabs-body-holder>.ant-tabs-body]:flex-1 [&>.ant-tabs-body-holder>.ant-tabs-body]:flex-col",
  "[&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:flex [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:min-h-0 [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:flex-1 [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:flex-col [&>.ant-tabs-body-holder>.ant-tabs-body>.ant-tabs-content-active]:overflow-auto",
].join(" ");

interface WorkReportWorkspaceProps {
  mode: WorkReportWorkspaceMode;
}

/**
 * Màn hình báo cáo công việc tuần dùng chung cho 3 trang (xem WorkReportWorkspaceMode); dữ liệu Server lọc theo
 * quyền + phạm vi trên sơ đồ tổ chức. Chọn xưởng, giai đoạn (Báo cáo tuần / Kế hoạch tuần), tuần; tab Bảng công việc,
 * Tổng hợp, Vật tư xưởng (+ Đơn vị & kỹ sư ở trang quản lý). Mặc định mở tuần đang làm việc của giai đoạn.
 * Bố cục gọn để dành tối đa chỗ cho bảng: tiêu đề + bộ chọn chung 1 khung, lọc tổ/kíp nằm cạnh thanh tab,
 * trang cao vừa màn hình và bảng tự cuộn bên trong.
 */
export const WorkReportWorkspace = ({ mode }: WorkReportWorkspaceProps) => {
  const text = MODE_TEXT[mode];
  const [searchParams, setSearchParams] = useSearchParams();
  const scopeQuery = useMyWorkReportScope();
  const workshops = scopeQuery.data?.workshops ?? [];

  const workshopParam = Number(searchParams.get(PARAMS.workshop)) || undefined;
  // Trang công khai: không tự mở xưởng, người xem chọn xưởng trước; trang kỹ sư / quản lý mở xưởng đầu
  const workshop =
    workshops.find((item) => item.workshopId === workshopParam) ??
    (mode === "factory" ? undefined : workshops[0]);
  const workshopId = workshop?.workshopId;
  const phase: WorkReportPhase =
    searchParams.get(PARAMS.phase) === "PLAN" ? "PLAN" : "REPORT";
  const tabParam = searchParams.get(PARAMS.tab) as TabKey | null;
  // Kiểu xem theo sheet chỉ ở trang quản lý và trang xem; lưu trên URL (?view=sheet) để F5 / gửi link giữ nguyên
  const canSwitchLayout = mode === "manage" || mode === "factory";
  const gridLayout: WorkGridLayout =
    canSwitchLayout && searchParams.get(PARAMS.view) === "sheet"
      ? "SHEET"
      : "ALL";

  // Lọc tổ/kíp dùng chung cho tab Bảng công việc và Vật tư xưởng; đổi xưởng thì bỏ lọc
  const [unitFilterState, setUnitFilterState] = useState<{
    workshopId?: number;
    unitIds: number[];
  }>({ unitIds: [] });
  const unitFilter =
    unitFilterState.workshopId === workshopId
      ? unitFilterState.unitIds
      : NO_UNIT_IDS;

  // Lọc theo cột (7) Thời gian thực hiện (tab Bảng công việc): giữ dòng có khoảng ngày giao với khoảng lọc.
  // Gắn với tuần đang xem: đổi tuần thì bỏ lọc.
  const [dateFilterState, setDateFilterState] = useState<{
    weekId?: number;
    range: [Dayjs, Dayjs] | null;
  }>({ range: null });

  const workingWeeksQuery = useWorkingWeeks(workshopId);
  const workingWeek =
    phase === "REPORT"
      ? workingWeeksQuery.data?.reportWeek
      : workingWeeksQuery.data?.planWeek;
  const year = Number(searchParams.get(PARAMS.year)) || workingWeek?.isoYear;
  const weeksQuery = useWorkWeeks(year, workshopId);
  const weeks = useMemo(() => weeksQuery.data ?? [], [weeksQuery.data]);

  // Tuần: theo URL; không có thì tuần đang làm việc (hoặc tuần đầu năm khi đã đổi năm)
  const weekParam = Number(searchParams.get(PARAMS.week)) || undefined;
  const weekId =
    weekParam ??
    (workingWeek &&
    (!searchParams.get(PARAMS.year) ||
      weeks.some((week) => week.id === workingWeek.id))
      ? workingWeek.id
      : weeks[0]?.id);
  const weekIndex = weeks.findIndex((week) => week.id === weekId);
  const selectedWeek =
    weeks[weekIndex] ?? (workingWeek?.id === weekId ? workingWeek : undefined);
  const dateRange =
    dateFilterState.weekId === weekId ? dateFilterState.range : null;
  // Chuỗi YYYY-MM-DD của khoảng lọc, ghi nhớ để các bảng (memo) không vẽ lại khi trang vẽ lại
  const dateRangeText = useMemo<[string, string] | undefined>(
    () =>
      dateRange
        ? [dateRange[0].format("YYYY-MM-DD"), dateRange[1].format("YYYY-MM-DD")]
        : undefined,
    [dateRange],
  );

  const canManageUnits =
    mode === "manage" &&
    (Boolean(workshop?.isManager) ||
      Boolean(workshop?.units.some((unit) => unit.canManageEngineers)));
  // Nhân sự tổ chỉ có ở Báo cáo tuần (đổi sang Kế hoạch thì về Bảng công việc)
  const tab: TabKey =
    tabParam &&
    TAB_KEYS.includes(tabParam) &&
    (tabParam !== "units" || canManageUnits) &&
    (tabParam !== "attendance" || phase === "REPORT")
      ? tabParam
      : "grid";

  // Thay realtime: tự tải lại dữ liệu của tab đang xem mỗi 1 giờ (khi tab trình duyệt đang hiện) + khi quay lại tab
  const refreshData = useWorkReportAutoRefresh(AUTO_REFRESH_KEYS[tab]);

  const filter = useMemo<WorkReportFilter | undefined>(
    () => (workshopId && weekId ? { workshopId, weekId, phase } : undefined),
    [workshopId, weekId, phase],
  );
  // Bộ lọc của tab Tổng hợp / Nhân sự: ghi nhớ (memo) như trên
  const summaryFilter = useMemo<WorkReportFilter | undefined>(
    () =>
      filter && {
        ...filter,
        unitIds: unitFilter.length ? unitFilter : undefined,
        fromDate: dateRangeText?.[0],
        toDate: dateRangeText?.[1],
      },
    [filter, unitFilter, dateRangeText],
  );
  const attendanceFilter = useMemo(
    () =>
      filter && {
        workshopId: filter.workshopId,
        weekId: filter.weekId,
        unitIds: unitFilter.length ? unitFilter : undefined,
      },
    [filter, unitFilter],
  );
  // Lưới cũng dùng ở tab Vật tư (tổ/kíp cho nút Dán từ Excel, ảnh vật tư). Luôn bật (không tắt theo tab) để
  // quay lại Bảng công việc không phải chờ tải; tab đã mở được giữ nguyên (không destroyOnHidden) nên không vẽ lại.
  const gridQuery = useWorkGrid(filter);
  /**
   * Nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): không dùng Vật tư; Nhập / Dán / Xuất Excel, Xuất ảnh chưa có layout
   * KHTH (GĐ2) nên ẩn. Mở link ?tab=materials của nhóm này thì về Bảng công việc.
   */
  const isPersonalGrid = !!gridQuery.data?.forms.some(
    (form) => form.isPersonal,
  );
  // Trang công khai (Chi tiết tuần) của nhóm cá nhân: không có tab Nhân sự
  const hideAttendance = isPersonalGrid && mode === "factory";
  const activeTab: TabKey =
    (isPersonalGrid && tab === "materials") ||
    (hideAttendance && tab === "attendance")
      ? "grid"
      : tab;
  const materialsQuery = useWorkshopMaterials(
    tab === "materials" && !isPersonalGrid ? filter : undefined,
  );

  const updateParams = (
    patch: Partial<Record<ParamKey, string | number | undefined>>,
  ) =>
    setSearchParams(
      (previous) => {
        const next = new URLSearchParams(previous);
        Object.entries(patch).forEach(([key, value]) => {
          const param = PARAMS[key as ParamKey];
          if (value === undefined || value === "") next.delete(param);
          else next.set(param, String(value));
        });
        return next;
      },
      { replace: true },
    );

  if (scopeQuery.isLoading) return <Skeleton active paragraph={{ rows: 8 }} />;
  if (scopeQuery.isError)
    return (
      <ErrorState
        error={scopeQuery.error}
        onRetry={() => scopeQuery.refetch()}
      />
    );
  if (!workshop && mode === "factory" && workshops.length > 0) {
    // Trang công khai chưa chọn xưởng: chỉ hiện ô chọn xưởng
    return (
      <div className="flex flex-col gap-2 md:gap-3">
        <div className="flex flex-wrap items-center gap-x-3 gap-y-2 rounded-md bg-bg-container px-3 py-2 md:px-4">
          <Typography.Title level={4} className="mb-0 basis-full sm:basis-auto">
            {text.title}
          </Typography.Title>
          <Select
            aria-label="Chọn xưởng"
            placeholder="Chọn xưởng"
            onChange={(value: number) =>
              updateParams({
                workshop: value,
                week: undefined,
                year: undefined,
              })
            }
            options={workshops.map((item) => ({
              value: item.workshopId,
              label: item.workshopName,
            }))}
            showSearch
            optionFilterProp="label"
            className="w-full sm:w-72"
          />
        </div>
        <div className="rounded-md bg-bg-container py-10">
          <Empty description="Chọn xưởng để xem kế hoạch, báo cáo công việc tuần." />
        </div>
      </div>
    );
  }
  if (!workshop) {
    return (
      <div>
        <PageHeader title={text.title} />
        <Empty description={text.empty} />
      </div>
    );
  }

  const weekOptions = weeks.map((week) => ({
    value: week.id,
    label: week.label,
  }));
  const yearOptions = workingWeek
    ? [
        workingWeek.isoYear - 1,
        workingWeek.isoYear,
        workingWeek.isoYear + 1,
      ].map((value) => ({ value, label: `Năm ${value}` }))
    : [];
  // Nhóm cá nhân, tab Tổng hợp: bỏ đơn vị nhóm (vd "KHTH", không phân công KS) khỏi ô lọc người
  const groupUnitIds = new Set(
    isPersonalGrid && tab === "summary"
      ? (gridQuery.data?.forms ?? [])
          .filter((form) => form.engineers.length === 0)
          .map((form) => form.unitId)
      : [],
  );
  const unitOptions = workshop.units
    .filter((unit) => unit.canView && !groupUnitIds.has(unit.unitId))
    .sort((a, b) => a.sortOrder - b.sortOrder)
    .map((unit) => ({ value: unit.unitId, label: unit.displayName }));

  // Nút Dán từ Excel đang hiện (tab Bảng công việc / Vật tư, có tổ/kíp thêm / sửa được): bật bài hướng dẫn Dán
  const canPaste =
    mode !== "factory" &&
    !isPersonalGrid &&
    (tab === "grid" || tab === "materials") &&
    !!gridQuery.data?.forms.some((form) => form.canCreate || form.canUpdate);

  // Tiêu đề + bộ chọn trong 1 khung, tự xuống dòng khi hẹp; hạn nộp nối cuối hàng
  const toolbar = (
    <div
      className="flex shrink-0 flex-wrap items-center gap-x-3 gap-y-2 rounded-md bg-bg-container px-3 py-2 md:px-4"
      data-tour={GUIDE_TARGET.toolbar}
    >
      <Typography.Title level={4} className="mb-0 basis-full sm:basis-auto">
        {text.title}
      </Typography.Title>
      {(workshops.length > 1 || mode === "factory") && (
        <Select
          aria-label="Chọn xưởng"
          value={workshopId}
          onChange={(value: number) =>
            updateParams({ workshop: value, week: undefined, year: undefined })
          }
          options={workshops.map((item) => ({
            value: item.workshopId,
            label: item.workshopName,
          }))}
          showSearch
          optionFilterProp="label"
          className="w-full sm:w-64"
        />
      )}
      <Segmented<WorkReportPhase>
        aria-label="Giai đoạn"
        options={PHASE_OPTIONS}
        value={phase}
        // Đổi giai đoạn → về tuần đang làm việc của giai đoạn đó
        onChange={(value) =>
          updateParams({
            phase: value === "REPORT" ? undefined : value,
            week: undefined,
            year: undefined,
          })
        }
      />
      <div className="flex w-full min-w-0 items-center gap-1 sm:w-auto">
        <Tooltip title="Tuần trước">
          <Button
            aria-label="Tuần trước"
            icon={<LeftOutlined />}
            disabled={weekIndex <= 0}
            onClick={() => updateParams({ week: weeks[weekIndex - 1]?.id })}
          />
        </Tooltip>
        <Select
          aria-label="Chọn tuần"
          value={weekId}
          onChange={(value: number) => updateParams({ week: value })}
          options={weekOptions}
          loading={weeksQuery.isFetching}
          showSearch
          optionFilterProp="label"
          className="min-w-0 flex-1 sm:w-72 sm:flex-none"
        />
        <Tooltip title="Tuần sau">
          <Button
            aria-label="Tuần sau"
            icon={<RightOutlined />}
            disabled={weekIndex < 0 || weekIndex >= weeks.length - 1}
            onClick={() => updateParams({ week: weeks[weekIndex + 1]?.id })}
          />
        </Tooltip>
      </div>
      <Select
        aria-label="Chọn năm"
        value={year}
        onChange={(value: number) =>
          updateParams({ year: value, week: undefined })
        }
        options={yearOptions}
        className="w-32"
      />
      <Tooltip
        title={
          phase === "REPORT"
            ? "Tuần đang nhập báo cáo"
            : "Tuần đang lập kế hoạch"
        }
      >
        <Button
          icon={<AimOutlined />}
          disabled={!workingWeek || weekId === workingWeek.id}
          onClick={() => updateParams({ week: undefined, year: undefined })}
        >
          Tuần hiện tại
        </Button>
      </Tooltip>
      <Tooltip title="Tải lại">
        <Button
          aria-label="Tải lại"
          icon={<ReloadOutlined />}
          loading={gridQuery.isFetching}
          onClick={() => {
            scopeQuery.refetch();
            gridQuery.refetch();
            refreshData();
          }}
        />
      </Tooltip>
      {/* Xuất Excel xưởng / tuần / giai đoạn đang xem: cần quyền work-reports.export (trang công khai không có) */}
      {/* Nhóm cá nhân (KHTH): Server xuất theo mẫu KHTH (báo cáo tuần + kế hoạch tuần tiếp theo + tổng hợp) */}
      {mode !== "factory" &&
        scopeQuery.data?.canExport &&
        workshopId &&
        weekId && (
          <ExportExcelButton
            workshopId={workshopId}
            weekId={weekId}
            phase={phase}
          />
        )}
      {/* Nhập Excel: cần quyền work-reports.import */}
      {mode !== "factory" &&
        !isPersonalGrid &&
        scopeQuery.data?.canImport &&
        workshopId &&
        weekId && (
          <ImportExcelButton
            workshopId={workshopId}
            weekId={weekId}
            phase={phase}
            weekLabel={
              selectedWeek
                ? `Tuần ${String(selectedWeek.isoWeek).padStart(2, "0")}`
                : undefined
            }
          />
        )}
      {/* Hướng dẫn từng bước (06/12/2026): hiện bài theo quyền (Nhập Excel: cần work-reports.import) */}
      {mode !== "factory" && (
        <WorkReportGuideButton
          available={{
            "import-excel": !!(
              !isPersonalGrid &&
              scopeQuery.data?.canImport &&
              workshopId &&
              weekId
            ),
            "paste-excel": canPaste,
          }}
        />
      )}
      {selectedWeek && (
        <Typography.Text type="secondary">
          Hạn {phase === "REPORT" ? "báo cáo" : "kế hoạch"} tuần{" "}
          {String(selectedWeek.isoWeek).padStart(2, "0")}:{" "}
          <Typography.Text strong>
            {formatDateTime(
              phase === "REPORT"
                ? selectedWeek.effectiveReportDeadlineAt
                : selectedWeek.effectivePlanDeadlineAt,
            )}
          </Typography.Text>
        </Typography.Text>
      )}
    </div>
  );

  // Lọc tổ/kíp cạnh thanh tab (Bảng công việc, Tổng hợp, Vật tư xưởng), không chiếm thêm 1 hàng
  const unitFilterSelect =
    (tab === "grid" ||
      tab === "summary" ||
      tab === "materials" ||
      tab === "attendance") &&
    unitOptions.length > 1 ? (
      <Select
        mode="multiple"
        allowClear
        aria-label="Lọc tổ/kíp"
        placeholder={isPersonalGrid ? "Tất cả người" : "Tất cả tổ/kíp"}
        value={unitFilter}
        onChange={(unitIds: number[]) =>
          setUnitFilterState({ workshopId, unitIds })
        }
        options={unitOptions}
        optionFilterProp="label"
        maxTagCount="responsive"
        className="w-40 sm:w-64 lg:w-96"
      />
    ) : undefined;

  // Lọc theo ngày thực hiện (7): chỉ chọn được ngày trong tuần đang xem
  const weekStart = selectedWeek ? dayjs(selectedWeek.startDate) : undefined;
  const weekEnd = selectedWeek ? dayjs(selectedWeek.endDate) : undefined;
  // Dùng chung cho Bảng công việc, Tổng hợp và Vật tư (lọc theo Ngày sử dụng); đổi tab vẫn giữ khoảng đang lọc
  const dateFilterPicker =
    (tab === "grid" || tab === "summary" || tab === "materials") &&
    selectedWeek ? (
      <DatePicker.RangePicker
        aria-label="Lọc theo ngày thực hiện"
        placeholder={["Từ ngày", "Đến ngày"]}
        format="DD/MM/YYYY"
        allowClear
        value={dateRange}
        onChange={(values) =>
          setDateFilterState({
            weekId,
            range:
              values?.[0] && values[1]
                ? [values[0].startOf("day"), values[1].startOf("day")]
                : null,
          })
        }
        defaultPickerValue={weekStart ? [weekStart, weekStart] : undefined}
        disabledDate={(current) =>
          !!weekStart &&
          !!weekEnd &&
          (current.isBefore(weekStart, "day") ||
            current.isAfter(weekEnd, "day"))
        }
        presets={
          weekStart
            ? Array.from({ length: 7 }, (_, index) => {
                const day = weekStart.add(index, "day");
                return {
                  label: `${WEEKDAY_LABELS[index]} ${day.format("DD/MM")}`,
                  value: [day, day] as [Dayjs, Dayjs],
                };
              })
            : undefined
        }
        className="w-56 sm:w-64"
      />
    ) : undefined;

  // Đổi kiểu xem Bảng công việc (trang quản lý và trang xem): 1 bảng chung ↔ mỗi tổ/kíp 1 sheet
  const isSheetLayout = gridLayout === "SHEET";
  const layoutToggle =
    tab === "grid" && canSwitchLayout ? (
      <Tooltip
        title={
          isSheetLayout
            ? "Xem mọi tổ/kíp trong 1 bảng"
            : "Xem từng tổ/kíp theo sheet"
        }
      >
        <Button
          icon={isSheetLayout ? <TableOutlined /> : <AppstoreOutlined />}
          onClick={() =>
            updateParams({ view: isSheetLayout ? undefined : "sheet" })
          }
        >
          <span className="max-sm:hidden">
            {isSheetLayout ? "Bảng chung" : "Theo sheet"}
          </span>
        </Button>
      </Tooltip>
    ) : undefined;

  const renderGrid = () => {
    if (!filter) return <Skeleton active />;
    if (gridQuery.isError && !gridQuery.data) {
      return (
        <ErrorState
          error={gridQuery.error}
          onRetry={() => gridQuery.refetch()}
        />
      );
    }
    if (!gridQuery.data) return <Skeleton active paragraph={{ rows: 10 }} />;
    return (
      <MemoWorkGridView
        grid={gridQuery.data}
        unitFilter={unitFilter}
        dateRange={dateRangeText}
        layout={gridLayout}
        ownRowsOnly={mode === "submit"}
      />
    );
  };

  // Xuất ảnh PNG bảng công việc / vật tư: theo đúng lọc tổ/kíp và ngày đang chọn, không có cột Thao tác
  // Nhóm báo cáo theo cá nhân (KHTH): chưa có ảnh theo layout KHTH nên không có nút
  const exportImageButton = isPersonalGrid ? undefined : tab === "grid" &&
    gridQuery.data ? (
    <ExportGridImageButton
      grid={gridQuery.data}
      unitIds={unitFilter}
      dateRange={dateRangeText}
    />
  ) : tab === "materials" && gridQuery.data ? (
    <ExportMaterialImageButton
      grid={gridQuery.data}
      materials={materialsQuery.data}
      unitIds={unitFilter}
      dateRange={dateRangeText}
    />
  ) : undefined;

  // Dán từ Excel (1 tổ/kíp): công việc ở Bảng công việc, vật tư ở tab Vật tư; trang công khai chỉ xem nên không có.
  // Nút tự ẩn khi không có tổ/kíp nào đang thêm / sửa được
  // Nhóm cá nhân (KHTH): dán theo cột file mẫu KHTH ở Bảng công việc (xử lý ở web, lưu bằng API thêm / sửa dòng)
  const personalPasteButton =
    mode !== "factory" &&
    isPersonalGrid &&
    activeTab === "grid" &&
    gridQuery.data ? (
      <PersonalPasteButton grid={gridQuery.data} />
    ) : undefined;
  const pasteButton =
    personalPasteButton ??
    (mode !== "factory" &&
    !isPersonalGrid &&
    (tab === "grid" || tab === "materials") &&
    filter &&
    gridQuery.data ? (
      <PasteExcelButton
        workshopId={filter.workshopId}
        weekId={filter.weekId}
        phase={filter.phase}
        kind={tab === "materials" ? "MATERIALS" : "ITEMS"}
        forms={gridQuery.data.forms}
        defaultFormId={
          unitFilter.length === 1
            ? gridQuery.data.forms.find((form) => form.unitId === unitFilter[0])
                ?.formId
            : undefined
        }
      />
    ) : undefined);

  const tabBarExtra =
    dateFilterPicker ||
    unitFilterSelect ||
    layoutToggle ||
    pasteButton ||
    exportImageButton ? (
      <div className="flex items-center gap-2">
        {dateFilterPicker}
        {unitFilterSelect}
        {layoutToggle}
        {pasteButton}
        {exportImageButton}
      </div>
    ) : undefined;

  return (
    <WorkReportGuideProvider>
      <div
        className={`flex flex-col gap-2 md:gap-3 ${MODE_HEIGHT_CLASS[mode]}`}
      >
        {toolbar}
        <div className="flex min-h-0 flex-1 flex-col rounded-md bg-bg-container px-3 pb-2 md:px-4 md:pb-3">
          <Tabs
            activeKey={activeTab}
            onChange={(key) =>
              updateParams({ tab: key === "grid" ? undefined : key })
            }
            tabBarExtraContent={tabBarExtra}
            className={TABS_FILL_CLASS}
            items={[
              { key: "grid", label: "Bảng công việc", children: renderGrid() },
              {
                key: "summary",
                label: "Tổng hợp",
                children: summaryFilter ? (
                  <MemoWorkSummaryTable filter={summaryFilter} />
                ) : (
                  <Skeleton active />
                ),
              },
              // Nhóm báo cáo theo cá nhân (KHTH): không có Vật tư
              ...(isPersonalGrid
                ? []
                : [
                    {
                      key: "materials",
                      label: "Vật tư ",
                      children: filter ? (
                        <MemoWorkshopMaterialTable
                          filter={filter}
                          unitFilter={unitFilter}
                          dateRange={dateRangeText}
                        />
                      ) : (
                        <Skeleton active />
                      ),
                    },
                  ]),
              // Nhân sự tổ: tick vắng, có mặt so với nhân lực quy đổi (chỉ Báo cáo tuần; trang công khai chỉ xem)
              ...(phase === "REPORT" && !hideAttendance
                ? [
                    {
                      key: "attendance",
                      label: "Nhân sự",
                      children: attendanceFilter ? (
                        <MemoAttendanceSheet filter={attendanceFilter} />
                      ) : (
                        <Skeleton active />
                      ),
                    },
                  ]
                : []),
              ...(canManageUnits
                ? [
                    {
                      key: "units",
                      label: "Đơn vị & kỹ sư",
                      children: (
                        <UnitManagementPanel
                          workshopId={workshop.workshopId}
                          isManager={workshop.isManager}
                          weekId={filter?.weekId}
                        />
                      ),
                    },
                  ]
                : []),
            ]}
          />
        </div>
      </div>
      {mode !== "factory" && (
        <KipShiftReminder
          workshopId={gridQuery.data?.workshopId}
          phase={gridQuery.data?.phase}
          forms={gridQuery.data?.forms}
        />
      )}
    </WorkReportGuideProvider>
  );
};
