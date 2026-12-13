import { Card, Table, Tag, Typography, type TableColumnsType } from "antd";
import {
  Bar,
  BarChart,
  CartesianGrid,
  LabelList,
  Legend,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { EMPTY_TEXT, formatNumber } from "@/shared/utils/format";
import { toShortName } from "@/modules/workReports/utils/workReportUtils";
import type {
  PersonalSummaryRow,
  WorkReportSummary,
} from "@/modules/workReports/types/workReports";

interface PersonalSummaryTableProps {
  summary: WorkReportSummary;
}

/** Màu như biểu đồ "Báo cáo giờ công / tuần" của file Excel KHTH: KH xanh dương, thực tế cam. */
const PLANNED_COLOR = "#0070C0";
const ACTUAL_COLOR = "#ED7D31";
/** Biểu đồ cao theo số người. */
const CHART_ROW_HEIGHT = 44;
const CHART_CHROME_HEIGHT = 80;
const CHART_TEXT = "var(--app-color-text-secondary)";

/** Trục số có khoảng trống sau thanh dài nhất (~20%) để còn chỗ cho số trên đầu thanh, làm tròn bước đẹp. */
const niceAxisMax = (max: number) => {
  if (max <= 0) return 60;
  const target = max * 1.2;
  const step = 10 ** Math.floor(Math.log10(target));
  const nice =
    [1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10].find((x) => x * step >= target) ??
    10;
  return nice * step;
};

/**
 * Biểu đồ như file Excel KHTH: thanh ngang theo người, KH cạnh thực tế, số phút ở đầu thanh (kế hoạch tuần: chỉ KH).
 * Không kéo hết bề ngang, trục số chừa khoảng trống sau thanh dài nhất.
 */
const PersonalHoursChart = ({
  rows,
  isReport,
}: {
  rows: PersonalSummaryRow[];
  isReport: boolean;
}) => {
  const data = rows.map((row) => ({
    name: row.employeeId == null ? row.name : toShortName(row.name),
    fullName: row.name,
    planned: row.plannedMinutes,
    actual: row.actualMinutes ?? 0,
  }));
  const max = Math.max(
    0,
    ...data.map((x) => (isReport ? Math.max(x.planned, x.actual) : x.planned)),
  );
  const labelProps = {
    position: "right" as const,
    fontSize: 11,
    fill: CHART_TEXT,
    formatter: (value: unknown) =>
      typeof value === "number" && value > 0 ? formatNumber(value) : "",
  };
  return (
    // Thẻ và vùng vẽ rộng hết bề ngang; trục số chừa ~20% sau thanh dài nhất nên thanh không chạm mép phải
    <Card size="small" title="Báo cáo giờ công / tuần">
      <div
        role="img"
        aria-label="Báo cáo giờ công / tuần"
        // Bấm vào biểu đồ: không hiện khung viền đen (focus của trình duyệt / recharts)
        className="[&_*:focus]:outline-none [&_.recharts-surface]:outline-none"
        style={{ height: data.length * CHART_ROW_HEIGHT + CHART_CHROME_HEIGHT }}
      >
        <ResponsiveContainer width="100%" height="100%">
          <BarChart
            data={data}
            layout="vertical"
            accessibilityLayer={false}
            margin={{ top: 8, right: 24, left: 8, bottom: 4 }}
            barCategoryGap="28%"
            barGap={2}
          >
            <CartesianGrid strokeDasharray="3 3" horizontal={false} />
            <XAxis
              type="number"
              domain={[0, niceAxisMax(max)]}
              allowDecimals={false}
              tick={{ fontSize: 11, fill: CHART_TEXT }}
              tickFormatter={(value: number) => formatNumber(value)}
              axisLine={false}
              tickLine={false}
            />
            <YAxis
              type="category"
              dataKey="name"
              width={96}
              interval={0}
              tick={{ fontSize: 12, fill: CHART_TEXT }}
              tickLine={false}
            />
            <Tooltip
              cursor={{ fill: "rgba(0,0,0,0.04)" }}
              labelFormatter={(_, payload) =>
                (payload?.[0]?.payload as { fullName?: string } | undefined)
                  ?.fullName ?? ""
              }
              formatter={(value) =>
                typeof value === "number"
                  ? `${formatNumber(value)} phút`
                  : String(value)
              }
            />
            {isReport && (
              <Legend
                verticalAlign="bottom"
                iconType="square"
                iconSize={10}
                wrapperStyle={{ fontSize: 12 }}
              />
            )}
            <Bar
              dataKey="planned"
              name="Kế hoạch (phút)"
              fill={PLANNED_COLOR}
              maxBarSize={14}
              isAnimationActive={false}
            >
              <LabelList dataKey="planned" {...labelProps} />
            </Bar>
            {isReport && (
              <Bar
                dataKey="actual"
                name="Thực tế (phút)"
                fill={ACTUAL_COLOR}
                maxBarSize={14}
                isAnimationActive={false}
              >
                <LabelList dataKey="actual" {...labelProps} />
              </Bar>
            )}
          </BarChart>
        </ResponsiveContainer>
      </div>
    </Card>
  );
};

const minutesText = (value?: number | null) =>
  value == null ? EMPTY_TEXT : formatNumber(value);

/** % định mức: chữ thường, vượt 100% (quá tải) chữ đỏ. */
const percentText = (value?: number | null) => {
  if (value == null) return EMPTY_TEXT;
  const text = `${formatNumber(value, 1)}%`;
  return value > 100 ? (
    <Typography.Text type="danger">{text}</Typography.Text>
  ) : (
    text
  );
};

/** Chênh lệch = KH − thực tế (giống xưởng), tính ở web từ 2 cột nên luôn đúng chiều; âm (vượt KH) chữ đỏ. */
const diffText = (row?: PersonalSummaryRow | null) => {
  if (!row || row.actualMinutes == null) return EMPTY_TEXT;
  const diff = row.plannedMinutes - row.actualMinutes;
  return diff < 0 ? (
    <Typography.Text type="danger">{formatNumber(diff)}</Typography.Text>
  ) : (
    formatNumber(diff)
  );
};

/**
 * Tổng hợp form báo cáo theo cá nhân (nhóm KHTH, 13/12/2026): mỗi KS 1 dòng — KH, thực tế, chênh lệch,
 * ngày vắng (tab Nhân sự), định mức 480 phút × (6 − ngày vắng), % so với định mức. Dòng nhóm (tiền tố đơn vị) không có định mức.
 */
export const PersonalSummaryTable = ({
  summary,
}: PersonalSummaryTableProps) => {
  const rows = summary.persons ?? [];
  // 1 người (KS xem của mình / lọc 1 người): không cần dòng Tổng cộng
  const total = rows.length > 1 ? summary.personTotal : null;
  // Báo cáo: Server luôn trả thực tế (kế hoạch: null)
  const isReport =
    summary.personTotal?.actualMinutes != null ||
    rows.some((row) => row.actualMinutes != null);

  const columns: TableColumnsType<PersonalSummaryRow> = [
    {
      title: "TT",
      key: "tt",
      width: 48,
      align: "center",
      render: (_value, _row, index) => index + 1,
    },
    {
      title: "Người thực hiện",
      dataIndex: "name",
      key: "name",
      width: 200,
      render: (value: string, row) =>
        row.employeeId == null ? <Tag color="blue">{value}</Tag> : value,
    },
    {
      title: "Số việc",
      dataIndex: "itemCount",
      key: "itemCount",
      width: 76,
      align: "center",
      render: minutesText,
    },
    {
      title: "KH (phút)",
      dataIndex: "plannedMinutes",
      key: "plannedMinutes",
      width: 96,
      align: "center",
      render: minutesText,
    },
    ...(isReport
      ? ([
          {
            title: "Thực tế (phút)",
            dataIndex: "actualMinutes",
            key: "actualMinutes",
            width: 104,
            align: "center",
            render: minutesText,
          },
          {
            title: "Chênh lệch (KH − TT)",
            key: "diffMinutes",
            width: 96,
            align: "center",
            render: (_: unknown, row: PersonalSummaryRow) => diffText(row),
          },
        ] as TableColumnsType<PersonalSummaryRow>)
      : []),
    // Ngày vắng chỉ có ở báo cáo (tab Nhân sự chỉ ở Báo cáo tuần)
    ...(isReport
      ? ([
          {
            title: "Ngày vắng",
            dataIndex: "absentDays",
            key: "absentDays",
            width: 84,
            align: "center",
            render: (value: number, row) =>
              row.employeeId == null ? EMPTY_TEXT : formatNumber(value),
          },
        ] as TableColumnsType<PersonalSummaryRow>)
      : []),
    {
      title: "Định mức (phút)",
      dataIndex: "normMinutes",
      key: "normMinutes",
      width: 110,
      align: "center",
      render: minutesText,
    },
    {
      title: isReport ? "% định mức (thực tế)" : "% định mức (KH)",
      dataIndex: "normPercent",
      key: "normPercent",
      width: 130,
      align: "center",
      render: percentText,
    },
  ];

  return (
    <div className="min-h-0 flex-1 overflow-auto">
      <Table<PersonalSummaryRow>
        rowKey={(row) => row.employeeId ?? `group-${row.name}`}
        size="small"
        bordered
        pagination={false}
        dataSource={rows}
        columns={columns}
        scroll={{ x: "max-content" }}
        locale={{ emptyText: "Chưa có công việc." }}
        summary={() =>
          total ? (
            <Table.Summary fixed>
              <Table.Summary.Row className="bg-bg-layout font-semibold">
                <Table.Summary.Cell index={0} colSpan={2}>
                  {total.name}
                </Table.Summary.Cell>
                <Table.Summary.Cell index={2} align="center">
                  {formatNumber(total.itemCount)}
                </Table.Summary.Cell>
                <Table.Summary.Cell index={3} align="center">
                  {minutesText(total.plannedMinutes)}
                </Table.Summary.Cell>
                {isReport && (
                  <>
                    <Table.Summary.Cell index={4} align="center">
                      {minutesText(total.actualMinutes)}
                    </Table.Summary.Cell>
                    <Table.Summary.Cell index={5} align="center">
                      {diffText(total)}
                    </Table.Summary.Cell>
                  </>
                )}
                {isReport && (
                  <Table.Summary.Cell index={6} align="center">
                    {formatNumber(total.absentDays)}
                  </Table.Summary.Cell>
                )}
                <Table.Summary.Cell index={isReport ? 7 : 4} align="center">
                  {minutesText(total.normMinutes)}
                </Table.Summary.Cell>
                <Table.Summary.Cell index={isReport ? 8 : 5} align="center">
                  {percentText(total.normPercent)}
                </Table.Summary.Cell>
              </Table.Summary.Row>
            </Table.Summary>
          ) : null
        }
      />
      <Typography.Text type="secondary" className="mt-2 block text-xs">
        Định mức = 480 phút × (6 ngày T2–T7 − ngày vắng). Ngày vắng tick ở tab
        Nhân sự. Dòng nhóm là việc trưởng nhóm nhập, không tính định mức.
      </Typography.Text>
      {/* Chưa có giờ (mọi người KH và thực tế = 0): ẩn biểu đồ */}
      {rows.some(
        (row) => row.plannedMinutes > 0 || (row.actualMinutes ?? 0) > 0,
      ) && (
        <div className="mt-3">
          <PersonalHoursChart rows={rows} isReport={isReport} />
        </div>
      )}
    </div>
  );
};
