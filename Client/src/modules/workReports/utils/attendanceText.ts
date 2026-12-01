import dayjs from "@/shared/utils/dayjs";
import { formatNumber } from "@/shared/utils/format";
import type {
  WorkAttendance,
  WorkAttendanceDay,
} from "@/modules/workReports/types/workReports";

/** Nhãn thứ theo dayjs().day(): 0 = Chủ nhật. */
const WEEKDAY_LABELS = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];

/** "2026-11-30" → "T2 30/11". */
export const attendanceDayLabel = (date: string) => {
  const day = dayjs(date);
  return `${WEEKDAY_LABELS[day.day()]} ${day.format("DD/MM")}`;
};

/** Thứ (không kèm ngày) để làm tiêu đề cột: "T2". */
export const attendanceWeekday = (date: string) =>
  WEEKDAY_LABELS[dayjs(date).day()];

const people = (value: number) => formatNumber(value, 2);

/** 1 ngày: "T2 30/11: quy đổi 10,00 người (4.500 phút) > có mặt 7 (quân số 9 − vắng 2). Vượt 3,00 người." */
export const describeAttendanceDay = (
  day: WorkAttendanceDay,
  memberCount?: number | null,
) => {
  const head = `${attendanceDayLabel(day.date)}: quy đổi ${people(day.manpower)} người (${formatNumber(day.minutes)} phút)`;
  if (day.present == null) return `${head}.`;
  const compare = day.isOverloaded ? ">" : "≤";
  const base = `${head} ${compare} có mặt ${day.present}`;
  const detail =
    memberCount != null ? ` (quân số ${memberCount} − vắng ${day.absent})` : "";
  return day.isOverloaded
    ? `${base}${detail}. Vượt ${people(day.manpower - day.present)} người.`
    : `${base}${detail}.`;
};

/**
 * Chú thích ô Nhân lực quy đổi / cảnh báo: 1 ngày → so ngày đó; nhiều ngày → so bình quân + liệt kê ngày vượt.
 * Mỗi phần tử 1 dòng.
 */
export const describeAttendance = (attendance: WorkAttendance): string[] => {
  if (attendance.memberCount == null) {
    return [
      "Chưa có quân số của tổ/kíp (tuần cũ): không so với số người có mặt.",
    ];
  }

  const workdays = attendance.days.filter(
    (day) => day.isWorkday || day.minutes > 0,
  );
  if (attendance.days.length === 1 && workdays.length === 1) {
    return [describeAttendanceDay(workdays[0], attendance.memberCount)];
  }

  const lines = [
    `Quy đổi ${people(attendance.manpower)} ${
      attendance.averagePresent != null &&
      attendance.manpower > attendance.averagePresent
        ? ">"
        : "≤"
    } có mặt bình quân ${people(attendance.averagePresent ?? 0)} người ` +
      `(quân số ${attendance.memberCount} − ${attendance.absenceCount} lượt vắng ÷ ${attendance.workdayCount} ngày).`,
  ];
  const overDays = attendance.days.filter((day) => day.isOverloaded);
  if (overDays.length > 0) {
    lines.push(
      `Ngày vượt: ${overDays
        .map(
          (day) =>
            `${attendanceDayLabel(day.date)} (${people(day.manpower)} > ${day.present})`,
        )
        .join(" · ")}`,
    );
  }
  return lines;
};
