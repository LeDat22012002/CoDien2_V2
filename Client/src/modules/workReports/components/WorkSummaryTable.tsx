import {
  Empty,
  Table,
  Tooltip,
  Typography,
  theme,
  type TableColumnsType,
} from "antd";
import { ErrorState } from "@/shared/components/ErrorState";
import { useTableScrollY } from "@/shared/hooks/useTableScrollY";
import { EMPTY_TEXT, formatNumber } from "@/shared/utils/format";
import {
  CATEGORICAL_COLORS,
  OTHER_COLOR,
} from "@/modules/incidents/constants/incidentDashboard";
// import { FormStatusTag } from "@/modules/workReports/components/FormStatusTag";
import {
  SharePieChartCard,
  type ShareSlice,
} from "@/modules/workReports/components/public/DashboardCharts";
import { useWorkReportSummary } from "@/modules/workReports/hooks/useWorkReportQueries";
import { PersonalSummaryTable } from "@/modules/workReports/components/PersonalSummaryTable";
import type {
  WorkReportFilter,
  WorkReportSummary,
  WorkReportSummaryRow,
} from "@/modules/workReports/types/workReports";
// import { attendanceDayLabel } from "@/modules/workReports/utils/attendanceText";

/** "2026-12-02" → "02/12/2026". */
const formatIsoDate = (value: string) => {
  const [year, month, day] = value.slice(0, 10).split("-");
  return `${day}/${month}/${year}`;
};

/**
 * Giờ công của kíp khi lọc ngày (04/12/2026, Server/Docs/HUONG_DAN_GIO_CONG_KIP.md): 600 phút/ca × số ngày có việc.
 * Không lọc ngày (cả tuần) và tổ HC: không ghi.
 */
// const shiftCapacityText = (row: WorkReportSummaryRow) => {
//   if (
//     row.laborType !== "KIP" ||
//     row.dailyCapacityMinutes == null ||
//     row.capacityDays == null
//   )
//     return undefined;
//   return row.capacityDays === 0
//     ? "Không có ngày có việc trong khoảng lọc (kíp nghỉ ca / chưa nhập): quy đổi 0."
//     : `Giờ công: ${formatNumber(row.dailyCapacityMinutes)} phút/ca × ${row.capacityDays} ngày có việc = ${formatNumber(row.capacityMinutes)} phút.`;
// };

/**
 * Chỉ khi vượt: nhân lực quy đổi theo giờ công > nhân lực theo số nhân sự thực tế (quân số − vắng).
 * So đúng khoảng đang lọc (03/12/2026): 1 ngày → ngày đó; nhiều ngày / cả tuần → quy đổi khoảng > có mặt bình quân.
 * Không nêu ngày lẻ vượt bên trong khoảng (muốn xem thì chọn lọc đúng ngày đó).
 */
const overloadText = (row: WorkReportSummaryRow): string[] => {
  const attendance = row.attendance;
  if (!attendance?.isOverloaded || attendance.averagePresent == null) return [];
  const days = attendance.days;
  if (days.length === 1) {
    const present = days[0].present ?? attendance.averagePresent;
    return [
      `Nhân lực quy đổi theo giờ công (${formatNumber(attendance.manpower, 2)}) lớn hơn nhân lực theo số nhân sự thực tế (${formatNumber(present, 2)}).`,
    ];
  }
  return [
    `Nhân lực quy đổi theo giờ công (${formatNumber(attendance.manpower, 2)}) lớn hơn nhân lực có mặt bình quân (${formatNumber(attendance.averagePresent, 2)}).`,
  ];
};

const manpowerTooltip = (row: WorkReportSummaryRow) => {
  const lines = [/* shiftCapacityText(row), */ ...overloadText(row)].filter(
    (line): line is string => Boolean(line),
  );
  return lines.length ? (
    <div className="whitespace-pre-line">{lines.join("\n")}</div>
  ) : undefined;
};

/** Ô Nhân lực CN: không có (kíp / tổ HC không đi làm Chủ nhật) = "-". */
const SUNDAY_EMPTY = "-";

/** Chú thích tiêu đề cột Nhân lực CN (06/12/2026, Server/Docs/HUONG_DAN_CHU_NHAT_HC.md). */
const SUNDAY_HINT =
  "Tổ hành chính: bảng này chỉ tính thứ 2 → thứ 7. Chủ nhật tính riêng: nhân lực CN = giờ công Chủ nhật ÷ 450 phút " +
  "(xem bảng Giờ công Chủ nhật bên dưới). Kíp: Chủ nhật là ca bình thường, đã nằm trong bảng.";

const formatSunday = (value?: number | null) =>
  value == null ? SUNDAY_EMPTY : formatNumber(value, 2);

/** Chú thích tiêu đề cột % hoàn thành (27/12/2026, Server/Docs/HUONG_DAN_PHAN_TRAM_HOAN_THANH.md). */
const COMPLETION_HINT =
  "% hoàn thành = tổng cột (14) Kết quả thực hiện ÷ số dòng công việc (dòng chưa nhập tính 0%). " +
  "Dòng Tổng cộng = tổng (14) mọi dòng ÷ tổng số dòng của xưởng.";

/** Ô % hoàn thành: "83,33%" (rê chuột: số dòng, dòng chưa nhập); không có = "-". */
const renderCompletion = (row: WorkReportSummaryRow) => {
  if (row.completionPercent == null) return SUNDAY_EMPTY;
  const missing = row.completionMissingCount ?? 0;
  const tooltip = `Bình quân ${formatNumber(row.completionItemCount ?? 0)} dòng${
    missing > 0 ? ` · ${formatNumber(missing)} dòng chưa nhập (tính 0%)` : ""
  }`;
  return (
    <Tooltip title={tooltip}>
      <span>{formatNumber(row.completionPercent, 2)}%</span>
    </Tooltip>
  );
};

/** Cao vùng vẽ biểu đồ tròn khi đứng cạnh bảng. */
const PIE_HEIGHT = 340;

/**
 * Lát biểu đồ tròn: phút của từng đầu mục ở dòng Tổng cộng (cả xưởng). Màu theo thứ tự cột đầu mục (A, B…) cố định,
 * quá 8 đầu mục thì phần sau dùng màu "khác".
 */
const categorySlices = (summary: WorkReportSummary): ShareSlice[] =>
  summary.columns.map((category, index) => ({
    key: String(category.id),
    label: category.code,
    fullName: `${category.groupLetter}. ${category.name}`,
    value: summary.total.minutesByCategory[String(category.id)] ?? 0,
    color:
      index < CATEGORICAL_COLORS.length
        ? CATEGORICAL_COLORS[index]
        : OTHER_COLOR,
  }));

/**
 * Độ rộng cột (px), thu gọn để thấy được nhiều đầu mục: tiêu đề dài (Số đầu mã VT, Nhân lực quy đổi) xuống 2 dòng.
 */
const WIDTH = {
  tt: 44,
  unit: 150,
  engineers: 150,
  materialCount: 64,
  category: 72,
  total: 80,
  manpower: 76,
  sunday: 64,
  completion: 76,
  sundayDaily: 76,
} as const;

/** Cao dòng Tổng cộng (bảng size small): khi scroll.y, Table.Summary fixed nằm ngoài thân bảng nên trừ ra. */
const SUMMARY_ROW_HEIGHT = 40;

interface WorkSummaryTableProps {
  filter: WorkReportFilter;
}

/**
 * Bảng phụ "Giờ công Chủ nhật" (06/12/2026): tổ HC có đi làm Chủ nhật trong khoảng đang xem — phút theo đầu mục của dòng
 * Chủ nhật, nhân lực 1 ngày CN (= phút ÷ 450), dòng tổng. Cùng bộ cột đầu mục với bảng chính; cao theo nội dung.
 */
const SundaySummaryTable = ({ summary }: { summary: WorkReportSummary }) => {
  const rows = summary.sundayRows ?? [];
  const total = summary.sundayTotal;
  const columns: TableColumnsType<WorkReportSummaryRow> = [
    {
      title: "TT",
      key: "tt",
      width: WIDTH.tt,
      align: "center",
      fixed: "left",
      render: (_: unknown, __: WorkReportSummaryRow, index: number) =>
        index + 1,
    },
    {
      title: "Tổ thực hiện",
      dataIndex: "unitName",
      key: "unitName",
      width: WIDTH.unit,
      fixed: "left",
      render: (value: string) => (
        <Typography.Text ellipsis={{ tooltip: value }}>{value}</Typography.Text>
      ),
    },
    {
      title: "KS phụ trách",
      dataIndex: "engineerNames",
      key: "engineerNames",
      fixed: "left",
      width: WIDTH.engineers,
      responsive: ["md"],
      render: (value?: string | null) =>
        value ? (
          <Typography.Text ellipsis={{ tooltip: value }}>
            {value}
          </Typography.Text>
        ) : (
          EMPTY_TEXT
        ),
    },
    {
      title: "Số đầu mã VT",
      dataIndex: "materialCodeCount",
      key: "materialCodeCount",
      width: WIDTH.materialCount,
      align: "center",
      render: (value: number) => formatNumber(value),
    },
    ...summary.columns.map((category) => ({
      title: (
        <span title={category.name} className="font-medium">
          {category.code}
        </span>
      ),
      key: `category-${category.id}`,
      width: WIDTH.category,
      align: "center" as const,
      render: (_: unknown, row: WorkReportSummaryRow) =>
        formatNumber(row.minutesByCategory[String(category.id)] ?? 0),
    })),
    {
      title: "Tổng (phút)",
      dataIndex: "totalMinutes",
      key: "totalMinutes",
      width: WIDTH.total,
      align: "center",
      render: (value: number) => (
        <span className="font-semibold">{formatNumber(value)}</span>
      ),
    },
    {
      title: "Nhân lực 1 ngày CN",
      dataIndex: "manpower",
      key: "manpower",
      width: WIDTH.manpower,
      align: "center",
      render: (value: number) => formatNumber(value, 2),
    },
    {
      title: "Hành chính (phút) CN",
      dataIndex: "dailyCapacityMinutes",
      key: "dailyCapacityMinutes",
      width: WIDTH.sundayDaily,
      align: "center",
      render: (value?: number | null) =>
        value == null ? EMPTY_TEXT : formatNumber(value),
    },
  ];
  const scrollX = columns.reduce(
    (sum, column) =>
      sum + (typeof column.width === "number" ? column.width : 0),
    0,
  );

  return (
    <div className="flex min-w-0 shrink-0 flex-col gap-1">
      <Typography.Text strong className="text-center">
        Giờ công Chủ nhật (tổ hành chính)
      </Typography.Text>
      <Table<WorkReportSummaryRow>
        rowKey={(row) => row.formId ?? row.unitName}
        size="small"
        bordered
        columns={columns}
        dataSource={rows}
        pagination={false}
        tableLayout="fixed"
        scroll={{ x: scrollX }}
        className="[&_td.ant-table-cell]:whitespace-nowrap [&_th.ant-table-cell]:leading-tight [&_.ant-table-cell]:px-1.5!"
        summary={() =>
          total ? (
            <Table.Summary>
              <Table.Summary.Row className="bg-bg-layout font-semibold">
                <Table.Summary.Cell index={0} colSpan={2}>
                  {total.unitName}
                </Table.Summary.Cell>
                <Table.Summary.Cell index={2} className="max-md:hidden" />
                <Table.Summary.Cell index={3} align="center">
                  {formatNumber(total.materialCodeCount)}
                </Table.Summary.Cell>
                {summary.columns.map((category, index) => (
                  <Table.Summary.Cell
                    key={category.id}
                    index={4 + index}
                    align="center"
                  >
                    {formatNumber(
                      total.minutesByCategory[String(category.id)] ?? 0,
                    )}
                  </Table.Summary.Cell>
                ))}
                <Table.Summary.Cell
                  index={4 + summary.columns.length}
                  align="center"
                >
                  {formatNumber(total.totalMinutes)}
                </Table.Summary.Cell>
                <Table.Summary.Cell
                  index={5 + summary.columns.length}
                  align="center"
                >
                  {formatNumber(total.manpower, 2)}
                </Table.Summary.Cell>
                <Table.Summary.Cell index={6 + summary.columns.length} />
              </Table.Summary.Row>
            </Table.Summary>
          ) : null
        }
      />
    </div>
  );
};

/**
 * Sheet Tổng hợp: mỗi tổ/kíp 1 dòng — phút công theo đầu mục, tổng, nhân lực quy đổi
 * (= tổng phút ÷ giờ công hiệu dụng/tuần), số đầu mã vật tư. Kế hoạch cộng giờ KH, báo cáo cộng giờ thực tế.
 * Tổ HC (06/12/2026): bảng chính chỉ T2 → T7; cột Nhân lực CN + bảng phụ Giờ công Chủ nhật dưới bảng chính.
 * Thân bảng cuộn bên trong khung (scroll.y): hàng tiêu đề cột đứng yên ở trên, dòng Tổng cộng ghim ở dưới.
 * Biểu đồ tròn giờ công theo đầu mục (phút + %), giống biểu đồ ở sheet TỔNG HỢP DỮ LIỆU của file Excel:
 * - Cả xưởng (nhiều tổ/kíp): cạnh bảng (dưới bảng khi màn hình hẹp), bảng cao hết phần còn lại của tab.
 * - 1 tổ/kíp (lọc 1 tổ hoặc chỉ thấy 1 tổ, vd kỹ sư): bảng cao theo nội dung, biểu đồ ngay dưới bảng.
 */
export const WorkSummaryTable = ({ filter }: WorkSummaryTableProps) => {
  const summaryQuery = useWorkReportSummary(filter);
  const { token } = theme.useToken();
  const summary = summaryQuery.data;
  // Thân bảng cao hết phần còn lại của tab (div bọc Table flex-1 trong nội dung tab)
  const { containerRef, scrollY } = useTableScrollY();
  const hasTotalRow = !!summary && summary.rows.length > 0;
  const hasSunday = !!summary && (summary.sundayRows?.length ?? 0) > 0;
  /** Cột % hoàn thành: chỉ xưởng được chọn ở cài đặt (27/12/2026). */
  const showCompletion = !!summary?.showCompletionPercent;
  /** Xem 1 tổ/kíp: biểu đồ nằm dưới bảng. */
  const isUnitView =
    filter.unitId !== undefined ||
    filter.unitIds?.length === 1 ||
    summary?.rows.length === 1;

  if (summaryQuery.isError && !summary) {
    return (
      <ErrorState
        error={summaryQuery.error}
        onRetry={() => summaryQuery.refetch()}
      />
    );
  }

  // Nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): tổng hợp theo người (KH, thực tế, định mức)
  if (summary?.isPersonal) return <PersonalSummaryTable summary={summary} />;

  const columns: TableColumnsType<WorkReportSummaryRow> = [
    {
      title: "TT",
      dataIndex: "orderLabel",
      key: "orderLabel",
      width: WIDTH.tt,
      align: "center",
      fixed: "left",
    },
    {
      title: "Tổ/kíp",
      dataIndex: "unitName",
      key: "unitName",
      width: WIDTH.unit,
      fixed: "left",
      render: (value: string) => (
        <Typography.Text ellipsis={{ tooltip: value }}>{value}</Typography.Text>
      ),
    },
    {
      title: "KS phụ trách",
      dataIndex: "engineerNames",
      key: "engineerNames",
      fixed: "left",
      width: WIDTH.engineers,
      responsive: ["md"],
      render: (value?: string | null) =>
        value ? (
          <Typography.Text ellipsis={{ tooltip: value }}>
            {value}
          </Typography.Text>
        ) : (
          EMPTY_TEXT
        ),
    },
    {
      title: "Số đầu mã VT",
      dataIndex: "materialCodeCount",
      key: "materialCodeCount",
      width: WIDTH.materialCount,
      align: "center",
      render: (value: number) => formatNumber(value),
    },
    ...(summary?.columns ?? []).map((category) => ({
      // Mã đầu mục dài (vd "BT Phản ứng") xuống dòng thay vì cắt "…"; rê chuột xem tên đầy đủ
      title: (
        <span title={category.name} className="font-medium">
          {category.code}
        </span>
      ),
      key: `category-${category.id}`,
      width: WIDTH.category,
      align: "center" as const,
      render: (_: unknown, row: WorkReportSummaryRow) =>
        formatNumber(row.minutesByCategory[String(category.id)] ?? 0),
    })),
    {
      title: "Tổng (phút)",
      dataIndex: "totalMinutes",
      key: "totalMinutes",
      width: WIDTH.total,
      align: "center",
      render: (value: number) => (
        <span className="font-semibold">{formatNumber(value)}</span>
      ),
    },
    {
      title: "Nhân lực quy đổi",
      dataIndex: "manpower",
      key: "manpower",
      width: WIDTH.manpower,
      align: "center",
      // Báo cáo: quy đổi vượt số người có mặt (quân số − vắng, tab Nhân sự tổ) → nền đỏ
      onCell: (row) => ({
        style: row.attendance?.isOverloaded
          ? { background: token.colorErrorBg }
          : undefined,
      }),
      render: (value: number, row) => (
        <Tooltip title={manpowerTooltip(row)}>
          <Typography.Text
            type={row.attendance?.isOverloaded ? "danger" : undefined}
            strong={row.attendance?.isOverloaded}
          >
            {formatNumber(value, 2)}
          </Typography.Text>
        </Tooltip>
      ),
    },
    {
      // Tổ HC: Chủ nhật tách riêng (phút CN ÷ 450); kíp / tổ không đi CN: "-"
      title: (
        <Tooltip title={SUNDAY_HINT}>
          <span className=" text-error">Nhân lực CN</span>
        </Tooltip>
      ),
      dataIndex: "sundayManpower",
      key: "sundayManpower",
      width: WIDTH.sunday,
      align: "center",
      render: (value?: number | null) => formatSunday(value),
    },
    ...(showCompletion
      ? [
          {
            title: (
              <Tooltip title={COMPLETION_HINT}>
                <span>% hoàn thành</span>
              </Tooltip>
            ),
            key: "completionPercent",
            width: WIDTH.completion,
            align: "center" as const,
            render: (_: unknown, row: WorkReportSummaryRow) =>
              renderCompletion(row),
          },
        ]
      : []),
    // {
    //   title: "Trạng thái",
    //   dataIndex: "status",
    //   key: "status",
    //   width: 110,
    //   align: "center",
    //   render: (value?: WorkReportSummaryRow["status"]) =>
    //     value ? <FormStatusTag status={value} /> : null,
    // },
  ];

  // scroll.y cần scroll.x là số cụ thể để cột tiêu đề và cột thân bảng khớp nhau
  const scrollX = columns.reduce(
    (total, column) =>
      total + (typeof column.width === "number" ? column.width : 0),
    0,
  );
  const bodyHeight =
    isUnitView || scrollY === undefined
      ? undefined
      : Math.max(scrollY - (hasTotalRow ? SUMMARY_ROW_HEIGHT : 0), 120);

  return (
    <div className="flex min-h-0 flex-1 flex-col gap-2">
      {summary && (
        <Typography.Text strong className="text-center">
          {summary.title}
          {/* Đang lọc ngày thực hiện: số liệu chỉ gồm các dòng trong khoảng này */}
          {filter.fromDate && filter.toDate && (
            <Typography.Text type="secondary" className="font-normal">
              {" "}
              · Ngày thực hiện {formatIsoDate(filter.fromDate)}
              {filter.toDate !== filter.fromDate
                ? ` – ${formatIsoDate(filter.toDate)}`
                : ""}
            </Typography.Text>
          )}
        </Typography.Text>
      )}
      <div
        className={
          isUnitView
            ? "flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto"
            : "flex min-h-0 flex-1 flex-col gap-3 xl:flex-row"
        }
      >
        {/* Cột trái: bảng chính (cao hết phần còn lại) + bảng phụ Chủ nhật (cao theo nội dung) */}
        <div
          className={
            isUnitView
              ? "flex min-w-0 shrink-0 flex-col gap-3"
              : "flex min-h-0 min-w-0 flex-1 flex-col gap-3"
          }
        >
          <div
            ref={isUnitView ? undefined : containerRef}
            className={
              isUnitView
                ? "min-w-0 shrink-0"
                : "min-h-72 min-w-0 flex-1 overflow-hidden"
            }
          >
            <Table<WorkReportSummaryRow>
              rowKey={(row) => row.formId ?? "total"}
              size="small"
              bordered
              loading={summaryQuery.isFetching}
              columns={columns}
              dataSource={summary?.rows ?? []}
              pagination={false}
              tableLayout="fixed"
              scroll={{ x: scrollX, y: bodyHeight }}
              // Ô dữ liệu 1 dòng; tiêu đề cột được xuống dòng (cột hẹp); đệm ô gọn hơn
              className="[&_td.ant-table-cell]:whitespace-nowrap [&_th.ant-table-cell]:leading-tight [&_.ant-table-cell]:px-1.5!"
              locale={{
                emptyText: (
                  <Empty
                    image={Empty.PRESENTED_IMAGE_SIMPLE}
                    description="Chưa có tổ/kíp nào trong tuần này"
                  />
                ),
              }}
              summary={() =>
                summary && hasTotalRow ? (
                  <Table.Summary fixed="bottom">
                    <Table.Summary.Row className="bg-bg-layout font-semibold">
                      <Table.Summary.Cell index={0} colSpan={2}>
                        {summary.total.unitName}
                      </Table.Summary.Cell>
                      <Table.Summary.Cell index={2} className="max-md:hidden" />
                      <Table.Summary.Cell index={3} align="center">
                        {formatNumber(summary.total.materialCodeCount)}
                      </Table.Summary.Cell>
                      {summary.columns.map((category, index) => (
                        <Table.Summary.Cell
                          key={category.id}
                          index={4 + index}
                          align="center"
                        >
                          {formatNumber(
                            summary.total.minutesByCategory[
                              String(category.id)
                            ] ?? 0,
                          )}
                        </Table.Summary.Cell>
                      ))}
                      <Table.Summary.Cell
                        index={4 + summary.columns.length}
                        align="center"
                      >
                        {formatNumber(summary.total.totalMinutes)}
                      </Table.Summary.Cell>
                      <Table.Summary.Cell
                        index={5 + summary.columns.length}
                        align="center"
                        className={
                          summary.total.attendance?.isOverloaded
                            ? "text-error"
                            : undefined
                        }
                      >
                        <Tooltip title={manpowerTooltip(summary.total)}>
                          <span
                            className=" rounded px-1.5 py-0.5"
                            style={
                              summary.total.attendance?.isOverloaded
                                ? { background: token.colorErrorBg }
                                : undefined
                            }
                          >
                            {formatNumber(summary.total.manpower, 2)}
                          </span>
                        </Tooltip>
                      </Table.Summary.Cell>
                      <Table.Summary.Cell
                        index={6 + summary.columns.length}
                        align="center"
                      >
                        {formatSunday(summary.total.sundayManpower)}
                      </Table.Summary.Cell>
                      {showCompletion && (
                        <Table.Summary.Cell
                          index={7 + summary.columns.length}
                          align="center"
                        >
                          {renderCompletion(summary.total)}
                        </Table.Summary.Cell>
                      )}
                    </Table.Summary.Row>
                  </Table.Summary>
                ) : null
              }
            />
          </div>
          {summary && hasSunday && <SundaySummaryTable summary={summary} />}
        </div>
        {summary && hasTotalRow && (
          <div className={isUnitView ? "w-full shrink-0" : "shrink-0 xl:w-96"}>
            <SharePieChartCard
              title="Giờ công theo đầu mục (phút)"
              slices={categorySlices(summary)}
              unit="phút"
              height={PIE_HEIGHT}
              shareLabel={isUnitView ? "cả tổ" : "cả xưởng"}
              emptyText="Chưa có giờ công"
            />
          </div>
        )}
      </div>
    </div>
  );
};
