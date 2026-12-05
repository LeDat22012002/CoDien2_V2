import { ReloadOutlined } from "@ant-design/icons";
import {
  Button,
  DatePicker,
  Empty,
  Segmented,
  Select,
  Skeleton,
  Tooltip,
} from "antd";
import type { Dayjs } from "dayjs";
import { useState } from "react";
import { ErrorState } from "@/shared/components/ErrorState";
import dayjs from "@/shared/utils/dayjs";
import { PlanGridTable } from "@/modules/workReports/components/grid/PlanGridTable";
import { ReportGridTable } from "@/modules/workReports/components/grid/ReportGridTable";
import type { SheetSection } from "@/modules/workReports/components/grid/sheetGridShared";
import { useWorkReportAutoRefresh } from "@/modules/workReports/hooks/useWorkReportLiveUpdates";
import {
  usePublicDailyWork,
  WORK_REPORT_QUERY_KEYS,
} from "@/modules/workReports/hooks/useWorkReportQueries";
import type {
  DailyWorkshop,
  WeeklyPlanForm,
  WeeklyReportForm,
  WorkCategory,
  WorkGrid,
  WorkReportPhase,
} from "@/modules/workReports/types/workReports";

const PHASE_TITLE: Record<WorkReportPhase, string> = {
  REPORT: "BÁO CÁO CÔNG VIỆC NGÀY",
  PLAN: "KẾ HOẠCH CÔNG VIỆC NGÀY",
};

/**
 * Gộp lưới trong ngày của các xưởng thành 1 lưới: form nối theo thứ tự xưởng, đầu mục = hợp đầu mục các xưởng
 * (theo thứ tự nhóm; đầu mục không có dòng bị ẩn).
 */
const mergeGrids = (
  workshops: DailyWorkshop<WorkGrid>[],
  phase: WorkReportPhase,
  title: string,
): WorkGrid | undefined => {
  const first = workshops[0]?.grid;
  if (!first) return undefined;
  const categories = new Map<number, WorkCategory>();
  workshops.forEach((workshop) =>
    workshop.grid.categories.forEach((category) =>
      categories.set(category.id, category),
    ),
  );
  const base = {
    workshopId: 0,
    workshopName: "",
    title,
    week: first.week,
    categories: [...categories.values()].sort(
      (a, b) => a.sortOrder - b.sortOrder || a.id - b.id,
    ),
  };
  const forms = workshops.flatMap((workshop) => workshop.grid.forms);
  return phase === "REPORT"
    ? { ...base, phase, forms: forms as WeeklyReportForm[] }
    : { ...base, phase, forms: forms as WeeklyPlanForm[] };
};

/**
 * Trang công khai, tab "Hôm nay": báo cáo của ngày đang chọn (mặc định hôm nay) và kế hoạch ngày kế tiếp
 * (mặc định ngày mai) của các xưởng công khai trong 1 bảng giống Chi tiết tuần (cột (1)–(18)), nhóm 3 cấp đều
 * thu gọn được: xưởng (xanh dương) → tổ/kíp (vàng) → đầu mục (xanh lá). Chỉ dòng có khoảng ngày làm phủ ngày đó;
 * số việc, tổng phút tính theo ngày; xưởng không có việc chỉ còn dòng tiêu đề. Bảng cao vừa màn hình, tự cuộn bên trong.
 * Tự tải lại bảng đang xem mỗi 1 phút khi tab trình duyệt đang hiện + khi quay lại tab (thay realtime SignalR đã tắt
 * 05/12/2026 vì IIS Windows 11 giới hạn 10 request cùng lúc).
 */
export const PublicDailyView = () => {
  const [date, setDate] = useState<Dayjs>(() => dayjs());
  const [phase, setPhase] = useState<WorkReportPhase>("REPORT");
  const [workshopId, setWorkshopId] = useState<number>();
  /** Lọc tổ/kíp (UnitId); rỗng = mọi tổ/kíp. Đổi xưởng thì bỏ lọc. */
  const [unitIds, setUnitIds] = useState<number[]>([]);

  // Báo cáo: ngày đang chọn; kế hoạch: ngày kế tiếp
  const reportDate = date.format("YYYY-MM-DD");
  const planDate = date.add(1, "day").format("YYYY-MM-DD");
  const reportQuery = usePublicDailyWork("REPORT", reportDate);
  const planQuery = usePublicDailyWork("PLAN", planDate);
  const query = phase === "REPORT" ? reportQuery : planQuery;
  const isToday = date.isSame(dayjs(), "day");

  const countOf = (data?: { workshops: { itemCount: number }[] }) =>
    data?.workshops.reduce((sum, workshop) => sum + workshop.itemCount, 0);
  const reportCount = countOf(reportQuery.data);
  const planCount = countOf(planQuery.data);

  const reportLabel = `${isToday ? "Báo cáo hôm nay" : "Báo cáo"} ${date.format("DD/MM")}`;
  const planLabel = `${isToday ? "Kế hoạch ngày mai" : "Kế hoạch"} ${date.add(1, "day").format("DD/MM")}`;

  const workshops = query.data?.workshops ?? [];
  const workshopsOfFilter = workshopId
    ? workshops.filter((workshop) => workshop.workshopId === workshopId)
    : workshops;
  // Tổ/kíp chọn được: của các xưởng đang xem, nhóm theo xưởng (theo thứ tự trên bảng)
  const unitOptions = workshopsOfFilter
    .map((workshop) => ({
      label: workshop.workshopName,
      title: workshop.workshopName,
      options: workshop.grid.forms.map((form) => ({
        value: form.unitId,
        label: form.unitName,
      })),
    }))
    .filter((group) => group.options.length > 0);
  // Lọc tổ/kíp: chỉ còn form của tổ/kíp đã chọn, số việc tính lại; xưởng không còn tổ/kíp nào thì ẩn
  const visibleWorkshops =
    unitIds.length === 0
      ? workshopsOfFilter
      : workshopsOfFilter.flatMap((workshop) => {
          const forms = workshop.grid.forms.filter((form) =>
            unitIds.includes(form.unitId),
          );
          if (forms.length === 0) return [];
          const itemCount = forms.reduce(
            (sum, form) => sum + form.items.length,
            0,
          );
          return [
            {
              ...workshop,
              itemCount,
              grid: { ...workshop.grid, forms },
            } as typeof workshop,
          ];
        });

  // Tự tải lại bảng đang xem (báo cáo hoặc kế hoạch) thay cho realtime
  useWorkReportAutoRefresh([
    phase === "REPORT"
      ? WORK_REPORT_QUERY_KEYS.daily("REPORT", reportDate)
      : WORK_REPORT_QUERY_KEYS.daily("PLAN", planDate),
  ]);

  // Mỗi xưởng 1 nhóm cấp trên tổ/kíp (xưởng không có việc vẫn hiện dòng tiêu đề)
  const sections: SheetSection[] = visibleWorkshops.map((workshop) => ({
    key: String(workshop.workshopId),
    title: workshop.workshopName,
    itemCount: workshop.itemCount,
    formIds: workshop.grid.forms.map((form) => form.formId),
  }));
  const shownDate = phase === "REPORT" ? date : date.add(1, "day");
  const grid = mergeGrids(
    visibleWorkshops,
    phase,
    `${PHASE_TITLE[phase]} ${shownDate.format("DD/MM/YYYY")}`,
  );

  const renderContent = () => {
    if (query.isError && !query.data)
      return <ErrorState error={query.error} onRetry={() => query.refetch()} />;
    if (!query.data) return <Skeleton active paragraph={{ rows: 8 }} />;
    if (!query.data.week)
      return (
        <Empty description="Chưa có kỳ tuần cho ngày này." className="py-10" />
      );
    if (!grid)
      return (
        <Empty
          description="Chưa có xưởng nào hiện trên trang công khai."
          className="py-10"
        />
      );
    return grid.phase === "PLAN" ? (
      <PlanGridTable
        grid={grid}
        forms={grid.forms}
        sections={sections}
        hideEmptyGroups
      />
    ) : (
      <ReportGridTable
        grid={grid}
        forms={grid.forms}
        sections={sections}
        hideEmptyGroups
      />
    );
  };

  return (
    // Cao vừa phần dưới thanh chọn phần (như Chi tiết tuần): chỉ thân bảng cuộn
    <div className="flex h-[calc(100dvh-136px)] flex-col gap-2 md:h-[calc(100dvh-156px)] md:gap-3">
      <div className="flex shrink-0 flex-wrap items-center gap-x-3 gap-y-2 rounded-md bg-bg-container px-3 py-2 md:px-4">
        <Segmented<WorkReportPhase>
          aria-label="Báo cáo hoặc kế hoạch"
          value={phase}
          onChange={setPhase}
          options={[
            {
              value: "REPORT",
              label: `${reportLabel}${reportCount !== undefined ? ` (${reportCount})` : ""}`,
            },
            {
              value: "PLAN",
              label: `${planLabel}${planCount !== undefined ? ` (${planCount})` : ""}`,
            },
          ]}
        />
        <DatePicker
          aria-label="Ngày báo cáo"
          value={date}
          onChange={(value) => setDate(value ?? dayjs())}
          format="DD/MM/YYYY"
          allowClear={false}
        />
        <Button disabled={isToday} onClick={() => setDate(dayjs())}>
          Hôm nay
        </Button>
        <Select
          aria-label="Lọc xưởng"
          allowClear
          placeholder="Tất cả xưởng"
          value={workshopId}
          onChange={(value?: number) => {
            setWorkshopId(value);
            setUnitIds([]);
          }}
          options={workshops.map((workshop) => ({
            value: workshop.workshopId,
            label: workshop.workshopName,
          }))}
          className="w-full sm:w-72"
        />
        <Select
          mode="multiple"
          allowClear
          aria-label="Lọc tổ/kíp"
          placeholder="Tất cả tổ/kíp"
          value={unitIds}
          onChange={setUnitIds}
          options={unitOptions}
          optionFilterProp="label"
          maxTagCount="responsive"
          className="w-full sm:w-80"
        />
        <Tooltip title="Tải lại">
          <Button
            aria-label="Tải lại"
            icon={<ReloadOutlined />}
            loading={query.isFetching}
            onClick={() => {
              reportQuery.refetch();
              planQuery.refetch();
            }}
          />
        </Tooltip>
      </div>
      <div className="flex min-h-0 flex-1 flex-col rounded-md bg-bg-container px-3 py-2 md:px-4 md:py-3">
        {renderContent()}
      </div>
    </div>
  );
};
