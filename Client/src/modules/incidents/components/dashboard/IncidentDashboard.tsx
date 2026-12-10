import {
  ArrowLeftOutlined,
  ExclamationCircleFilled,
  FileTextOutlined,
  InfoCircleOutlined,
  ReloadOutlined,
  SyncOutlined,
  ThunderboltOutlined,
} from "@ant-design/icons";
import { Button, Card, DatePicker, Select, Spin, Tooltip } from "antd";
import { useMemo } from "react";
import { useSearchParams } from "react-router";
import { ErrorState } from "@/shared/components/ErrorState";
import { RibbonTitle } from "@/shared/components/RibbonTitle";
import dayjs from "@/shared/utils/dayjs";
import {
  CATEGORICAL_COLORS,
  INCIDENT_TYPE_CHART_COLOR,
  OTHER_COLOR,
  SHIFT_CHART_COLOR,
  SINGLE_SERIES_COLOR,
  STATUS_CHART_COLOR,
} from "@/modules/incidents/constants/incidentDashboard";
import {
  ANALYSIS_DUE_DAYS,
  INCIDENT_REPORT_DUE_DAYS,
  SUPPLEMENT_DUE_DAYS,
} from "@/modules/incidents/constants/incidentOptions";
import {
  useIncidentDashboard,
  useRepeatedEquipment,
} from "@/modules/incidents/hooks/useIncidentQueries";
import type {
  DurationStatistic,
  IncidentDashboard as Dashboard,
  IncidentWorkshop,
} from "@/modules/incidents/types/incidents";
import {
  ColumnChartCard,
  PieChartCard,
  StatTile,
  type ChartRow,
} from "@/modules/incidents/components/dashboard/DashboardCharts";
import { RepeatedEquipmentTable } from "@/modules/incidents/components/dashboard/RepeatedEquipmentTable";

/**
 * Mỗi hàng 3 biểu đồ: điện thoại 1 cột; laptop 2 cột, biểu đồ thứ 3 trải hết hàng
 * (không để ô trống); màn lớn 3 cột.
 */
const CHART_ROW_CLASS = "grid grid-cols-1 gap-3 lg:grid-cols-2 2xl:grid-cols-3";
const LAST_CHART_CLASS = "lg:col-span-2 2xl:col-span-1";
const DURATION_EMPTY_TEXT = "Chưa có báo cáo đủ thời gian sửa chữa";

/** Tham số dashboard trên URL (F5 không mất bộ lọc). */
const PARAMS = { year: "year", workshopId: "dw" } as const;

interface IncidentDashboardProps {
  workshops: IncidentWorkshop[];
  isWorkshopsLoading: boolean;
  onBack: () => void;
}

/** Nhãn trục X ngắn: "Xưởng Cơ điện Luyện gang 1" → "Luyện gang 1". */
const getShortWorkshopName = (name: string) =>
  name.replace(/^Xưởng\s+Cơ\s+điện\s+/i, "");

const getPercent = (part: number, total: number) =>
  total ? Math.round((part * 10000) / total) / 100 : 0;

/** Số liệu lỗi quá hạn (của cả dashboard hoặc 1 xưởng). */
interface OverdueBreakdown {
  analysisOverdueCount: number;
  supplementOverdueCount: number;
  incidentReportOverdueCount: number;
  multiOverdueCount: number;
}

/**
 * Chi tiết theo loại lỗi. 1 báo cáo có thể dính nhiều lỗi nên các dòng cộng lại có thể lớn hơn
 * số báo cáo quá hạn; ghi rõ số báo cáo dính nhiều lỗi để người xem không hiểu nhầm.
 */
const getOverdueDetails = (item: OverdueBreakdown) => {
  const details = [
    `– Chưa đủ phân tích (> ${ANALYSIS_DUE_DAYS} ngày): ${item.analysisOverdueCount}`,
    `– Thiếu order / biên bản (> ${SUPPLEMENT_DUE_DAYS} ngày): ${item.supplementOverdueCount}`,
  ];
  if (item.incidentReportOverdueCount > 0) {
    details.push(
      `– Thiếu link báo cáo sự cố (> ${INCIDENT_REPORT_DUE_DAYS} ngày): ${item.incidentReportOverdueCount}`,
    );
  }
  if (item.multiOverdueCount > 0) {
    details.push(
      `(${item.multiOverdueCount} báo cáo dính nhiều lỗi, chỉ đếm 1 lần)`,
    );
  }
  return details;
};

/** Toàn nhà máy: số sự cố theo xưởng + phần quá hạn của từng xưởng (màu xưởng giống nhau ở 2 biểu đồ). */
const buildWorkshopRows = (
  dashboard: Dashboard,
  getWorkshopColor: (id?: number | null) => string,
) => {
  const byWorkshop: ChartRow[] = dashboard.byWorkshop.map((item) => {
    const name = item.workshopName ?? "(Chưa gán xưởng)";
    return {
      key: String(item.workshopId ?? "none"),
      name,
      shortName: getShortWorkshopName(name),
      count: item.count,
      percent: item.percent,
      color: getWorkshopColor(item.workshopId),
    };
  });

  const overdueByWorkshop: ChartRow[] = dashboard.byWorkshop
    .filter((item) => item.overdueCount > 0)
    .sort((a, b) => b.overdueCount - a.overdueCount)
    .map((item) => ({
      key: String(item.workshopId ?? "none"),
      name: item.workshopName ?? "(Chưa gán xưởng)",
      count: item.overdueCount,
      percent: item.overdueShareOfTotal,
      color: getWorkshopColor(item.workshopId),
      details: [
        `Quá hạn ${item.overdueCount} / ${item.count} báo cáo của xưởng (${item.overduePercent}%)`,
        ...getOverdueDetails(item),
      ],
    }));

  return { byWorkshop, overdueByWorkshop };
};

/** Cột thời gian sự cố: giá trị là tổng giờ, tooltip ghi số báo cáo được tính. */
const toDurationRow = (
  item: DurationStatistic,
  color: string,
  shortName?: string,
): ChartRow => ({
  key: String(item.workshopId ?? item.name),
  name: item.name,
  shortName,
  count: item.totalHours,
  percent: item.percent,
  color,
  details: [`${item.count} báo cáo`],
});

/** 1 xưởng: báo cáo quá hạn cập nhật và đúng hạn (cộng lại = tổng báo cáo của xưởng). */
const buildOverdueStatusRows = (dashboard: Dashboard): ChartRow[] => {
  const onTimeCount = Math.max(
    dashboard.totalCount - dashboard.overdueCount,
    0,
  );
  return [
    {
      key: "overdue",
      name: "Quá hạn cập nhật",
      count: dashboard.overdueCount,
      percent: dashboard.overduePercent,
      color: STATUS_CHART_COLOR.critical,
      details: getOverdueDetails(dashboard),
    },
    {
      key: "on-time",
      name: "Đúng hạn",
      count: onTimeCount,
      percent: getPercent(onTimeCount, dashboard.totalCount),
      color: STATUS_CHART_COLOR.good,
    },
  ];
};

/**
 * Dashboard báo cáo sự cố (Baocaosucodashboard hệ thống cũ), mở từ nút "Dashboard" ở trang danh sách.
 * Thống kê 1 năm theo thời điểm nhập: toàn nhà máy (kèm theo xưởng) hoặc 1 xưởng; bảng thiết bị sự cố lặp lại.
 */
const IncidentDashboard = ({
  workshops,
  isWorkshopsLoading,
  onBack,
}: IncidentDashboardProps) => {
  const [searchParams, setSearchParams] = useSearchParams();
  const year = Number(searchParams.get(PARAMS.year)) || dayjs().year();
  const workshopId = Number(searchParams.get(PARAMS.workshopId)) || undefined;
  const filter = { year, workshopId };

  const dashboardQuery = useIncidentDashboard(filter);
  const repeatedQuery = useRepeatedEquipment(filter);
  const dashboard = dashboardQuery.data;

  const updateParam = (key: keyof typeof PARAMS, value?: number) =>
    setSearchParams(
      (previous) => {
        const next = new URLSearchParams(previous);
        if (value === undefined) next.delete(PARAMS[key]);
        else next.set(PARAMS[key], String(value));
        return next;
      },
      { replace: true },
    );

  // Màu theo thứ tự cố định của danh mục xưởng, không theo thứ hạng số sự cố
  const getWorkshopColor = useMemo(() => {
    const colorById = new Map(
      workshops.map((workshop, index) => [
        workshop.id,
        CATEGORICAL_COLORS[index] ?? OTHER_COLOR,
      ]),
    );
    return (id?: number | null) =>
      id ? (colorById.get(id) ?? OTHER_COLOR) : OTHER_COLOR;
  }, [workshops]);

  const typeRows: ChartRow[] = (dashboard?.byIncidentType ?? []).map(
    (item) => ({
      key: item.name,
      name: item.name,
      count: item.count,
      percent: item.percent,
      color: INCIDENT_TYPE_CHART_COLOR[item.name] ?? OTHER_COLOR,
    }),
  );
  const stopLevelRows: ChartRow[] = (dashboard?.byStopLevel ?? []).map(
    (item) => ({
      key: item.name,
      name: item.name,
      count: item.count,
      percent: item.percent,
      color: SINGLE_SERIES_COLOR,
    }),
  );
  const shiftRows: ChartRow[] = (dashboard?.byShift ?? []).map((item) => ({
    key: item.name,
    name: item.name,
    count: item.count,
    percent: item.percent,
    color: SHIFT_CHART_COLOR[item.name] ?? OTHER_COLOR,
  }));
  const workshopRows =
    dashboard && !workshopId
      ? buildWorkshopRows(dashboard, getWorkshopColor)
      : undefined;

  // Thời gian sự cố = Sửa chữa xong − Bắt đầu sửa chữa (tổng giờ)
  const durationByWorkshopRows = (
    dashboard?.repairDurationByWorkshop ?? []
  ).map((item) =>
    toDurationRow(
      item,
      getWorkshopColor(item.workshopId),
      getShortWorkshopName(item.name),
    ),
  );
  const durationByTypeRows = (
    dashboard?.repairDurationByIncidentType ?? []
  ).map((item) =>
    toDurationRow(item, INCIDENT_TYPE_CHART_COLOR[item.name] ?? OTHER_COLOR),
  );
  const durationByShiftRows = (dashboard?.repairDurationByShift ?? []).map(
    (item) => toDurationRow(item, SHIFT_CHART_COLOR[item.name] ?? OTHER_COLOR),
  );
  const missingCount = dashboard?.repairDurationMissingCount ?? 0;
  const durationNote =
    missingCount > 0 ? (
      <Tooltip
        title={`${missingCount} báo cáo thiếu thời điểm bắt đầu sửa chữa hoặc sửa chữa xong nên không được tính`}
      >
        <span className="inline-flex items-center gap-1 text-sm text-text-secondary">
          <InfoCircleOutlined aria-hidden />
          Không tính {missingCount} báo cáo
        </span>
      </Tooltip>
    ) : undefined;

  const workshopName = workshopId
    ? (dashboard?.workshopName ??
      workshops.find((workshop) => workshop.id === workshopId)?.name)
    : undefined;
  const handleReload = () => {
    void dashboardQuery.refetch();
    void repeatedQuery.refetch();
  };

  return (
    <div className="flex w-full flex-col px-4 py-4 md:px-6 xl:px-10">
      <RibbonTitle title="DASHBOARD SỰ CỐ" />

      {/* Bộ lọc */}
      <div className="flex flex-wrap items-end gap-3 border border-solid border-gray-300 bg-bg-container p-4">
        <div className="flex flex-col gap-1.5">
          <label htmlFor="dashboard-year" className="text-sm font-semibold">
            Năm
          </label>
          <DatePicker
            id="dashboard-year"
            picker="year"
            allowClear={false}
            value={dayjs().year(year)}
            onChange={(value) =>
              updateParam("year", value ? value.year() : undefined)
            }
            disabledDate={(value) => value.year() > dayjs().year()}
            className="w-32"
          />
        </div>
        <div className="flex min-w-56 flex-1 flex-col gap-1.5 sm:flex-none">
          <label htmlFor="dashboard-workshop" className="text-sm font-semibold">
            Xưởng
          </label>
          <Select
            id="dashboard-workshop"
            allowClear
            showSearch={{ optionFilterProp: "label" }}
            placeholder="-- Toàn nhà máy --"
            value={workshopId}
            onChange={(value?: number) => updateParam("workshopId", value)}
            options={workshops.map((workshop) => ({
              label: workshop.name,
              value: workshop.id,
            }))}
            loading={isWorkshopsLoading}
            className="w-full sm:w-72"
          />
        </div>
        <Tooltip title="Tải lại">
          <Button
            aria-label="Tải lại dashboard"
            icon={<ReloadOutlined />}
            onClick={handleReload}
            loading={dashboardQuery.isFetching || repeatedQuery.isFetching}
          />
        </Tooltip>
        <Button
          icon={<ArrowLeftOutlined />}
          onClick={onBack}
          className="ml-auto"
        >
          Danh sách báo cáo
        </Button>
      </div>
      <div className="mt-3"></div>

      {dashboardQuery.isError && !dashboard ? (
        <ErrorState
          error={dashboardQuery.error}
          onRetry={() => dashboardQuery.refetch()}
        />
      ) : (
        <Spin spinning={dashboardQuery.isFetching}>
          <div className="flex flex-col gap-3">
            {/* Chỉ số */}
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-4">
              <StatTile
                title={`Tổng báo cáo năm ${year}`}
                value={dashboard?.totalCount ?? 0}
                icon={<FileTextOutlined aria-hidden />}
              />
              <StatTile
                title="Báo cáo quá hạn cập nhật"
                value={dashboard?.overdueCount ?? 0}
                percent={dashboard?.overduePercent ?? 0}
                icon={
                  <ExclamationCircleFilled
                    aria-hidden
                    style={{ color: STATUS_CHART_COLOR.critical }}
                  />
                }
              />
              <StatTile
                title="Sự cố ảnh hưởng sản xuất"
                value={dashboard?.productionImpact.affectedCount ?? 0}
                percent={dashboard?.productionImpact.affectedPercent ?? 0}
                icon={
                  <ThunderboltOutlined
                    aria-hidden
                    style={{ color: STATUS_CHART_COLOR.serious }}
                  />
                }
              />
              <StatTile
                title={`Thiết bị sự cố lặp lại (> ${dashboard?.repeatThreshold ?? 3} lần)`}
                value={dashboard?.repeatedEquipmentCount ?? 0}
                icon={
                  <SyncOutlined
                    aria-hidden
                    style={{ color: STATUS_CHART_COLOR.critical }}
                  />
                }
              />
            </div>

            {/* Biểu đồ */}
            {/* Hàng 1: số sự cố. 1 xưởng: "theo xưởng" thay bằng cấp dừng */}
            <div className={CHART_ROW_CLASS}>
              <PieChartCard title="Sự cố theo loại" rows={typeRows} />
              {workshopRows ? (
                <ColumnChartCard
                  title="Sự cố theo xưởng"
                  rows={workshopRows.byWorkshop}
                />
              ) : (
                <ColumnChartCard
                  title="Sự cố theo cấp dừng"
                  rows={stopLevelRows}
                />
              )}
              <div className={LAST_CHART_CLASS}>
                <PieChartCard
                  title={
                    workshopRows
                      ? "Báo cáo quá hạn cập nhật theo xưởng"
                      : "Báo cáo quá hạn cập nhật"
                  }
                  rows={
                    workshopRows
                      ? workshopRows.overdueByWorkshop
                      : dashboard
                        ? buildOverdueStatusRows(dashboard)
                        : []
                  }
                  emptyText={
                    workshopRows ? "Không có báo cáo quá hạn" : undefined
                  }
                />
              </div>
            </div>

            {/* Hàng 2: thời gian loại sự cố -> thời gian xưởng/kíp -> sự cố theo kíp */}
            <div className={CHART_ROW_CLASS}>
              <PieChartCard
                title="Thời gian sự cố theo loại sự cố"
                rows={durationByTypeRows}
                unit="hour"
                extra={durationNote}
                emptyText={DURATION_EMPTY_TEXT}
              />
              <ColumnChartCard
                title={
                  workshopRows
                    ? "Thời gian sự cố theo xưởng"
                    : "Thời gian sự cố theo kíp"
                }
                rows={
                  workshopRows ? durationByWorkshopRows : durationByShiftRows
                }
                unit="hour"
                extra={durationNote}
                emptyText={DURATION_EMPTY_TEXT}
              />
              <div className={LAST_CHART_CLASS}>
                <PieChartCard title="Sự cố theo kíp" rows={shiftRows} />
              </div>
            </div>
          </div>
        </Spin>
      )}

      {/* Thiết bị lặp lại */}
      <Card
        size="small"
        title={`Thiết bị xảy ra sự cố trên ${dashboard?.repeatThreshold ?? 3} lần trong năm ${year}${
          workshopName ? ` – ${workshopName}` : ""
        }`}
      >
        {repeatedQuery.isError && !repeatedQuery.data ? (
          <ErrorState
            error={repeatedQuery.error}
            onRetry={() => repeatedQuery.refetch()}
          />
        ) : (
          <RepeatedEquipmentTable
            items={repeatedQuery.data ?? []}
            isLoading={repeatedQuery.isFetching}
          />
        )}
      </Card>
    </div>
  );
};

export default IncidentDashboard;
