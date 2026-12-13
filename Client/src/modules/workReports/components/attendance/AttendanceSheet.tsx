import {
  Badge,
  Checkbox,
  Empty,
  Skeleton,
  Table,
  Tabs,
  Tag,
  Tooltip,
  Typography,
  theme,
  type TableColumnsType,
} from "antd";
import { useState } from "react";
import { ErrorState } from "@/shared/components/ErrorState";
import { useTableScrollY } from "@/shared/hooks/useTableScrollY";
import { formatNumber } from "@/shared/utils/format";
import { notify } from "@/shared/utils/notify";
import { FormStatusTag } from "@/modules/workReports/components/FormStatusTag";
import { useIsPublicWorkReport } from "@/modules/workReports/hooks/workReportViewContext";
import {
  useSetWorkAbsence,
  useWorkReportAttendance,
} from "@/modules/workReports/hooks/useWorkReportQueries";
import type {
  WorkAttendance,
  WorkAttendanceDay,
  WorkAttendanceFilter,
  WorkAttendanceMember,
  WorkAttendanceUnit,
  WorkReportAttendanceSheet,
} from "@/modules/workReports/types/workReports";
import {
  attendanceDayLabel,
  attendanceWeekday,
  describeAttendance,
  describeAttendanceDay,
} from "@/modules/workReports/utils/attendanceText";

/** Độ rộng cột (px). */
const WIDTH = { index: 44, name: 230, day: 76, count: 80 } as const;

/** Dòng tổng của bảng (chỉ số ngày): Vắng / Có mặt / Quy đổi theo công việc. */
type SummaryKind = "absent" | "present" | "manpower";

const SUMMARY_LABELS: Record<SummaryKind, string> = {
  absent: "Vắng",
  present: "Có mặt",
  manpower: "Quy đổi theo công việc",
};

interface AttendanceSheetProps {
  filter: WorkAttendanceFilter;
}

/**
 * Tab "Nhân sự tổ" (chỉ báo cáo): mỗi tổ/kíp 1 bảng — nhân sự theo sơ đồ tổ chức, tick vắng cả ngày T2 → CN
 * (tổ HC không tick Chủ nhật), số ngày vắng từng người; dưới bảng theo từng ngày: vắng, có mặt (quân số − vắng),
 * nhân lực quy đổi theo công việc (phút ÷ công ngày) — ô đỏ khi quy đổi vượt số người có mặt.
 * Người vắng bị ẩn khỏi ô chọn người thực hiện của dòng cùng ngày; "Cả tổ" không tính người vắng.
 * Tick được khi có quyền sửa báo cáo của tổ/kíp và báo cáo đang mở.
 * Chỉ thân bảng cuộn (hàng tiêu đề cố định), bảng cao hết phần còn lại của tab; nhiều tổ/kíp thì chọn tổ ở thanh
 * tổ/kíp phía trên bảng (xem từng tổ).
 * Trang công khai (Chi tiết tuần của xưởng): chỉ bảng tổng hợp lượt vắng từng ngày của mỗi tổ/kíp.
 */
export const AttendanceSheet = ({ filter }: AttendanceSheetProps) => {
  const sheetQuery = useWorkReportAttendance(filter);
  const sheet = sheetQuery.data;
  const isPublic = useIsPublicWorkReport();
  /** Tổ/kíp đang xem (nhiều tổ/kíp); không có / không còn trong danh sách thì tổ đầu. */
  const [activeFormId, setActiveFormId] = useState<number>();

  if (sheetQuery.isLoading) return <Skeleton active paragraph={{ rows: 8 }} />;
  if (sheetQuery.isError && !sheet)
    return (
      <ErrorState
        error={sheetQuery.error}
        onRetry={() => sheetQuery.refetch()}
      />
    );
  if (!sheet) return null;
  if (isPublic) return <AttendanceOverview sheet={sheet} />;

  const activeUnit =
    sheet.units.find((unit) => unit.formId === activeFormId) ?? sheet.units[0];

  // Nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): mỗi KS 1 đơn vị → gộp mọi người vào 1 bảng (không chia theo đơn vị);
  // tick vắng gửi về đơn vị của từng người. Xưởng giữ nguyên mỗi tổ/kíp 1 bảng.
  if (sheet.isPersonal && activeUnit) {
    const unitOfMember = new Map<number, WorkAttendanceUnit>();
    sheet.units.forEach((unit) =>
      unit.members.forEach((member) => {
        if (!unitOfMember.has(member.employeeId))
          unitOfMember.set(member.employeeId, unit);
      }),
    );
    const merged: WorkAttendanceUnit = {
      ...activeUnit,
      status: "OPEN",
      members: sheet.units
        .flatMap((unit) => unit.members)
        .filter(
          (member, index, all) =>
            all.findIndex((x) => x.employeeId === member.employeeId) === index,
        ),
    };
    return (
      <div className="flex min-h-0 flex-1 flex-col gap-2">
        <div className="flex flex-wrap items-center justify-center gap-x-3 gap-y-1">
          <Typography.Text strong>{sheet.title}</Typography.Text>
        </div>
        <UnitAttendanceTable
          unit={merged}
          dates={sheet.dates}
          hideSummary
          unitOf={(member) => unitOfMember.get(member.employeeId) ?? activeUnit}
        />
      </div>
    );
  }

  return (
    <div className="flex min-h-0 flex-1 flex-col gap-2">
      <div className="flex flex-wrap items-center justify-center gap-x-3 gap-y-1">
        <Typography.Text strong>{sheet.title}</Typography.Text>
        {/* <AttendanceStats label="Cả xưởng" attendance={sheet.total} /> */}
      </div>
      {!activeUnit ? (
        <Empty
          image={Empty.PRESENTED_IMAGE_SIMPLE}
          description="Chưa có tổ/kíp nào trong tuần này"
        />
      ) : (
        <>
          {sheet.units.length > 1 ? (
            // Nhiều tổ/kíp: xem từng tổ (chấm đỏ = quy đổi vượt số người có mặt)
            <Tabs
              size="small"
              activeKey={String(activeUnit.formId)}
              onChange={(key) => setActiveFormId(Number(key))}
              className="[&>.ant-tabs-nav]:mb-0"
              items={sheet.units.map((unit) => ({
                key: String(unit.formId),
                label: (
                  <Badge dot={unit.attendance.isOverloaded} offset={[4, 0]}>
                    {unit.orderLabel}. {unit.unitName}
                  </Badge>
                ),
              }))}
            />
          ) : (
            <Typography.Text strong>
              {activeUnit.orderLabel}. {activeUnit.unitName}
            </Typography.Text>
          )}
          <UnitAttendanceTable
            key={activeUnit.formId}
            unit={activeUnit}
            dates={sheet.dates}
          />
        </>
      )}
    </div>
  );
};

/** Quân số · vắng (lượt) · có mặt bình quân · quy đổi; vượt thì đỏ + chú thích. */
// const AttendanceStats = ({
//   label,
//   attendance,
// }: {
//   label?: string;
//   attendance: WorkAttendance;
// }) => {
//   if (attendance.memberCount == null)
//     return (
//       <Typography.Text type="secondary">
//         {label ? `${label}: ` : ""}chưa có quân số
//       </Typography.Text>
//     );
//   const content = (
//     <Typography.Text type={attendance.isOverloaded ? "danger" : "secondary"}>
//       {attendance.isOverloaded && <WarningFilled className="me-1" />}
//       {label ? `${label}: ` : ""}quân số {attendance.memberCount} · vắng{" "}
//       {attendance.absenceCount} lượt · có mặt bình quân{" "}
//       {formatNumber(attendance.averagePresent ?? 0, 2)} · quy đổi{" "}
//       {formatNumber(attendance.manpower, 2)}
//     </Typography.Text>
//   );
//   return (
//     <Tooltip
//       title={
//         <div className="whitespace-pre-line">
//           {describeAttendance(attendance).join("\n")}
//         </div>
//       }
//     >
//       <span className="cursor-help">{content}</span>
//     </Tooltip>
//   );
// };

const UnitAttendanceTable = ({
  unit,
  dates,
  hideSummary = false,
  unitOf,
}: {
  unit: WorkAttendanceUnit;
  dates: string[];
  /** Nhóm cá nhân (KHTH): bỏ dòng Vắng / Có mặt / Quy đổi (tính theo tổ, không dùng cho từng KS). */
  hideSummary?: boolean;
  /** Bảng gộp nhiều đơn vị (nhóm cá nhân): đơn vị của từng người (tick gửi về form đó, quyền tick theo đơn vị đó). */
  unitOf?: (member: WorkAttendanceMember) => WorkAttendanceUnit;
}) => {
  const { token } = theme.useToken();
  // Bảng cao hết phần còn lại của tab: chỉ thân bảng cuộn, hàng tiêu đề cố định
  const { containerRef, scrollY } = useTableScrollY();
  const absenceMutation = useSetWorkAbsence();
  /** Ô đang lưu: `${employeeId}|${date}`. */
  const [pending, setPending] = useState<Set<string>>(new Set());
  const isShift = unit.laborType === "KIP";
  const dayOf = (date: string) =>
    unit.attendance.days.find((day) => day.date === date);

  const toggle = async (
    member: WorkAttendanceMember,
    date: string,
    isAbsent: boolean,
  ) => {
    const key = `${member.employeeId}|${date}`;
    setPending((previous) => new Set(previous).add(key));
    try {
      await absenceMutation.mutateAsync({
        formId: (unitOf?.(member) ?? unit).formId,
        request: { employeeId: member.employeeId, date, isAbsent },
      });
    } catch (error) {
      notify.apiError(error);
    } finally {
      setPending((previous) => {
        const next = new Set(previous);
        next.delete(key);
        return next;
      });
    }
  };

  /** Ô ngày đỏ khi quy đổi theo công việc vượt có mặt. */
  const overloadStyle = (day?: WorkAttendanceDay) =>
    day?.isOverloaded ? { background: token.colorErrorBg } : undefined;

  const columns: TableColumnsType<WorkAttendanceMember> = [
    {
      title: "TT",
      key: "index",
      width: WIDTH.index,
      align: "center",
      fixed: "left",
      render: (_, __, index) => index + 1,
    },
    {
      title: "Họ tên",
      key: "fullName",
      width: WIDTH.name,
      fixed: "left",
      render: (_, member) => (
        <div className="flex flex-col leading-tight">
          <span>
            {member.fullName}
            {!member.isCurrentMember && (
              <Tag className="ms-1" bordered={false}>
                Đã rời tổ
              </Tag>
            )}
          </span>
          <Typography.Text type="secondary" className="text-xs">
            {[member.empCode, member.levelName].filter(Boolean).join(" · ")}
          </Typography.Text>
        </div>
      ),
    },
    ...dates.map((date) => {
      // Tổ HC không làm Chủ nhật: không tick
      const isWorkday = isShift || attendanceWeekday(date) !== "CN";
      return {
        title: (
          <div className="flex flex-col leading-tight">
            <span>{attendanceWeekday(date)}</span>
            <Typography.Text type="secondary" className="text-xs font-normal">
              {attendanceDayLabel(date).slice(3)}
            </Typography.Text>
          </div>
        ),
        key: date,
        width: WIDTH.day,
        align: "center" as const,
        render: (_: unknown, member: WorkAttendanceMember) => {
          const isAbsent = member.absentDates.includes(date);
          const key = `${member.employeeId}|${date}`;
          return (
            <Tooltip>
              <Checkbox
                aria-label={`${member.fullName} vắng ${attendanceDayLabel(date)}`}
                checked={isAbsent}
                disabled={
                  !(unitOf?.(member) ?? unit).canEdit ||
                  !isWorkday ||
                  pending.has(key) ||
                  (!member.isCurrentMember && !isAbsent)
                }
                onChange={(event) => toggle(member, date, event.target.checked)}
              />
            </Tooltip>
          );
        },
      };
    }),
    {
      title: "Ngày vắng",
      key: "absentCount",
      width: WIDTH.count,
      align: "center",
      render: (_, member) => {
        const count = member.absentDates.filter((date) =>
          dates.includes(date),
        ).length;
        return count > 0 ? (
          <Typography.Text type="danger">{count}</Typography.Text>
        ) : (
          <Typography.Text type="secondary">0</Typography.Text>
        );
      },
    },
  ];

  const scrollX = columns.reduce(
    (total, column) =>
      total + (typeof column.width === "number" ? column.width : 0),
    0,
  );

  const summaryCell = (kind: SummaryKind, date: string, index: number) => {
    const day = dayOf(date);
    if (!day)
      return <Table.Summary.Cell key={date} index={index} align="center" />;
    if (kind === "absent")
      return (
        <Table.Summary.Cell key={date} index={index} align="center">
          {day.absent > 0 ? (
            <Typography.Text type="danger">{day.absent}</Typography.Text>
          ) : (
            <Typography.Text type="secondary">0</Typography.Text>
          )}
        </Table.Summary.Cell>
      );
    if (kind === "present")
      return (
        <Table.Summary.Cell key={date} index={index} align="center">
          {day.present ?? "—"}
        </Table.Summary.Cell>
      );
    return (
      <Table.Summary.Cell key={date} index={index} align="center">
        <Tooltip
          title={
            day.minutes > 0
              ? describeAttendanceDay(day, unit.attendance.memberCount)
              : undefined
          }
        >
          <span
            className={`rounded px-1.5 py-0.5 ${day.minutes > 0 ? "cursor-help" : ""}`}
            style={overloadStyle(day)}
          >
            {day.minutes > 0 ? formatNumber(day.manpower, 2) : "—"}
          </span>
        </Tooltip>
      </Table.Summary.Cell>
    );
  };

  return (
    <section className="flex min-h-0 flex-1 flex-col gap-1">
      {unit.status !== "OPEN" && (
        <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
          <FormStatusTag status={unit.status} />
          {/* <AttendanceStats attendance={unit.attendance} /> */}
        </div>
      )}
      <div ref={containerRef} className="min-h-0 flex-1 overflow-hidden">
        <Table<WorkAttendanceMember>
          rowKey="employeeId"
          size="small"
          bordered
          columns={columns}
          dataSource={unit.members}
          pagination={false}
          tableLayout="fixed"
          // Dòng Vắng / Có mặt / Quy đổi nằm cuối thân bảng (cuộn cùng thân bảng)
          scroll={{ x: scrollX, y: scrollY }}
          locale={{
            emptyText: (
              <Empty
                image={Empty.PRESENTED_IMAGE_SIMPLE}
                description="Tổ/kíp chưa có nhân viên trên sơ đồ tổ chức"
              />
            ),
          }}
          summary={
            hideSummary
              ? undefined
              : () => (
                  <Table.Summary>
                    {(["absent", "present", "manpower"] as SummaryKind[]).map(
                      (kind) => (
                        <Table.Summary.Row key={kind} className="bg-bg-layout">
                          <Table.Summary.Cell index={0} colSpan={2}>
                            <Typography.Text strong={kind === "manpower"}>
                              {SUMMARY_LABELS[kind]}
                            </Typography.Text>
                          </Table.Summary.Cell>
                          {dates.map((date, index) =>
                            summaryCell(kind, date, 2 + index),
                          )}
                          <Table.Summary.Cell
                            index={2 + dates.length}
                            align="center"
                          >
                            {kind === "absent"
                              ? unit.attendance.absenceCount
                              : kind === "present"
                                ? unit.attendance.averagePresent != null
                                  ? formatNumber(
                                      unit.attendance.averagePresent,
                                      2,
                                    )
                                  : "—"
                                : formatNumber(unit.attendance.manpower, 2)}
                          </Table.Summary.Cell>
                        </Table.Summary.Row>
                      ),
                    )}
                  </Table.Summary>
                )
          }
        />
      </div>
    </section>
  );
};

/**
 * Trang công khai (Chi tiết tuần của xưởng): mỗi tổ/kíp 1 dòng — quân số, lượt vắng từng ngày T2 → CN, tổng lượt vắng
 * cả tuần (không hiện danh sách nhân sự). Dòng cuối: cả xưởng. Hàng tiêu đề, dòng tổng đứng yên khi cuộn.
 */
const AttendanceOverview = ({
  sheet,
}: {
  sheet: WorkReportAttendanceSheet;
}) => {
  // Bảng cao hết phần còn lại của tab: chỉ thân bảng cuộn, hàng tiêu đề cố định
  const { containerRef, scrollY } = useTableScrollY();
  const absentOf = (attendance: WorkAttendance, date: string) =>
    attendance.days.find((day) => day.date === date);
  /**
   * Nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): mỗi đơn vị = 1 KS → cột "Người", TT số, không có Quân số;
   * bỏ đơn vị không phân công KS (vd đơn vị nhóm "KHTH"); dòng cuối "Cả nhóm".
   */
  const isPersonal = !!sheet.isPersonal;
  const units = isPersonal
    ? sheet.units.filter((unit) => unit.members.length > 0)
    : sheet.units;

  const absentCell = (day: WorkAttendanceDay | undefined, isShift: boolean) => {
    if (!day || (!isShift && !day.isWorkday)) return "—";
    return day.absent > 0 ? (
      <Typography.Text type="danger">{day.absent}</Typography.Text>
    ) : (
      <Typography.Text type="secondary">0</Typography.Text>
    );
  };

  const columns: TableColumnsType<WorkAttendanceUnit> = [
    {
      title: "TT",
      dataIndex: "orderLabel",
      key: "orderLabel",
      width: WIDTH.index,
      align: "center",
      fixed: "left",
      render: (value: string, _, index) => (isPersonal ? index + 1 : value),
    },
    {
      title: isPersonal ? "Người" : "Tổ/kíp",
      dataIndex: "unitName",
      key: "unitName",
      width: WIDTH.name,
      fixed: "left",
      render: (value: string) => (
        <Typography.Text ellipsis={{ tooltip: value }}>{value}</Typography.Text>
      ),
    },
    ...(isPersonal
      ? []
      : ([
          {
            title: "Quân số",
            key: "memberCount",
            width: WIDTH.count,
            align: "center",
            render: (_, unit) => unit.attendance.memberCount ?? "—",
          },
        ] as TableColumnsType<WorkAttendanceUnit>)),
    ...sheet.dates.map((date) => ({
      title: (
        <div className="flex flex-col leading-tight">
          <span>{attendanceWeekday(date)}</span>
          <Typography.Text type="secondary" className="text-xs font-normal">
            {attendanceDayLabel(date).slice(3)}
          </Typography.Text>
        </div>
      ),
      key: date,
      width: WIDTH.day,
      align: "center" as const,
      render: (_: unknown, unit: WorkAttendanceUnit) =>
        absentCell(absentOf(unit.attendance, date), unit.laborType === "KIP"),
    })),
    {
      title: "Lượt vắng tuần",
      key: "absenceCount",
      width: WIDTH.count + 16,
      align: "center",
      // Rê chuột: quân số, có mặt bình quân, nhân lực quy đổi (nhóm cá nhân: chỉ số ngày vắng)
      render: (_, unit) =>
        isPersonal ? (
          <span className="font-semibold">{unit.attendance.absenceCount}</span>
        ) : (
          <Tooltip
            title={
              <div className="whitespace-pre-line">
                {describeAttendance(unit.attendance).join("\n")}
              </div>
            }
          >
            <span className="cursor-help font-semibold">
              {unit.attendance.absenceCount}
            </span>
          </Tooltip>
        ),
    },
  ];
  /** Cột đầu của các ô ngày trong dòng tổng (sau TT + tên [+ quân số]). */
  const firstDayIndex = isPersonal ? 2 : 3;

  const scrollX = columns.reduce(
    (total, column) =>
      total + (typeof column.width === "number" ? column.width : 0),
    0,
  );

  return (
    <div className="flex min-h-0 flex-1 flex-col gap-2">
      <Typography.Text strong className="text-center">
        {sheet.title.replace(/^NHÂN SỰ( TỔ)?/, "LƯỢT VẮNG")}
      </Typography.Text>
      <div ref={containerRef} className="min-h-0 flex-1 overflow-hidden">
        <Table<WorkAttendanceUnit>
          rowKey="formId"
          size="small"
          bordered
          columns={columns}
          dataSource={units}
          pagination={false}
          tableLayout="fixed"
          scroll={{ x: scrollX, y: scrollY }}
          locale={{
            emptyText: (
              <Empty
                image={Empty.PRESENTED_IMAGE_SIMPLE}
                description="Chưa có tổ/kíp nào trong tuần này"
              />
            ),
          }}
          summary={() =>
            units.length > 0 ? (
              <Table.Summary>
                <Table.Summary.Row className="bg-bg-layout font-semibold">
                  <Table.Summary.Cell index={0} colSpan={2}>
                    {isPersonal ? "Cả nhóm" : "Cả xưởng"}
                  </Table.Summary.Cell>
                  {!isPersonal && (
                    <Table.Summary.Cell index={2} align="center">
                      {sheet.total.memberCount ?? "—"}
                    </Table.Summary.Cell>
                  )}
                  {sheet.dates.map((date, index) => {
                    const day = absentOf(sheet.total, date);
                    return (
                      <Table.Summary.Cell
                        key={date}
                        index={firstDayIndex + index}
                        align="center"
                      >
                        {day && day.absent > 0 ? (
                          <Typography.Text type="danger">
                            {day.absent}
                          </Typography.Text>
                        ) : (
                          <Typography.Text type="secondary">0</Typography.Text>
                        )}
                      </Table.Summary.Cell>
                    );
                  })}
                  <Table.Summary.Cell
                    index={firstDayIndex + sheet.dates.length}
                    align="center"
                  >
                    {sheet.total.absenceCount}
                  </Table.Summary.Cell>
                </Table.Summary.Row>
              </Table.Summary>
            ) : null
          }
        />
      </div>
    </div>
  );
};
