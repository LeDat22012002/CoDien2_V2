import { Button, Checkbox, Modal } from "antd";
import { useEffect, useRef, useState } from "react";
import dayjs from "@/shared/utils/dayjs";
import { useAuthStore } from "@/stores/authStore";
import type {
  WeeklyFormBase,
  WorkReportPhase,
} from "@/modules/workReports/types/workReports";

/**
 * Ngày chọn "Không nhắc lại hôm nay" (YYYY-MM-DD), lưu theo từng tài khoản: 3 kíp dùng chung 1 máy nhưng mỗi
 * người đăng nhập tài khoản riêng, người này tắt thì người khác vào vẫn được nhắc.
 */
const hideKey = (userKey: string) =>
  `workReports.kipShiftReminder.hiddenDate.${userKey}`;

const readHiddenDate = (userKey: string) => {
  try {
    return localStorage.getItem(hideKey(userKey));
  } catch {
    return null;
  }
};

const saveHiddenDate = (userKey: string, date: string) => {
  try {
    localStorage.setItem(hideKey(userKey), date);
  } catch {
    // Trình duyệt chặn lưu: lần sau vẫn nhắc
  }
};

interface KipShiftReminderProps {
  workshopId?: number;
  /** Giai đoạn của dữ liệu lưới đang hiện (không phải giai đoạn vừa chọn, tránh nhắc khi lưới cũ chưa tải lại). */
  phase?: WorkReportPhase;
  forms?: WeeklyFormBase[];
}

/**
 * Nhắc quy ước nhập ca kíp (07/12/2026): KS được phân công kíp (KIP) vào Báo cáo tuần, kíp đang thêm / sửa được thì hiện 1 lần
 * mỗi xưởng mỗi lần mở trang / mỗi tài khoản. "Không nhắc lại hôm nay" chỉ tắt cho tài khoản đang đăng nhập tới hết ngày.
 * Quy ước: ca nào nhập ngày hết ca — ca đêm 20h → 8h hôm sau nhập ngày hôm sau (20h CN → 8h T2 nhập T2, tuần mới).
 */
export const KipShiftReminder = ({
  workshopId,
  phase,
  forms,
}: KipShiftReminderProps) => {
  const currentUser = useAuthStore((state) => state.user);
  const employeeId = currentUser?.employeeId;
  const userKey = employeeId ? String(employeeId) : "";
  const [open, setOpen] = useState(false);
  const [hideToday, setHideToday] = useState(false);
  const [kipNames, setKipNames] = useState<string[]>([]);
  // Xưởng + tài khoản đã nhắc trong lần mở trang này (đổi tuần / tab không nhắc lại; đổi tài khoản thì nhắc)
  const shownRef = useRef(new Set<string>());

  useEffect(() => {
    if (phase !== "REPORT" || !workshopId || !forms || !userKey) return;
    const shownKey = `${userKey}:${workshopId}`;
    if (shownRef.current.has(shownKey)) return;

    // Chỉ kíp mà người đăng nhập là kỹ sư được phân công (KS phụ trách kíp); quản lý xưởng / admin không nhắc
    const kips = forms.filter(
      (form) =>
        form.laborType === "KIP" &&
        (form.canCreate || form.canUpdate) &&
        form.engineers.some((engineer) => engineer.employeeId === employeeId),
    );
    if (kips.length === 0) return;

    shownRef.current.add(shownKey);
    if (readHiddenDate(userKey) === dayjs().format("YYYY-MM-DD")) return;

    setKipNames(kips.map((form) => form.unitName));
    setHideToday(false);
    setOpen(true);
  }, [phase, workshopId, forms, userKey]);

  const close = () => {
    if (hideToday) saveHiddenDate(userKey, dayjs().format("YYYY-MM-DD"));
    setOpen(false);
  };

  return (
    <Modal
      open={open}
      title="Nhắc nhập báo cáo ca kíp"
      onCancel={close}
      centered
      width={{ xs: "94%", sm: 480 }}
      footer={
        <div className="flex flex-wrap items-center justify-between gap-2">
          <Checkbox
            checked={hideToday}
            onChange={(event) => setHideToday(event.target.checked)}
          >
            Không nhắc lại hôm nay
          </Checkbox>
          <Button type="primary" onClick={close}>
            Đã hiểu
          </Button>
        </div>
      }
    >
      <div className="flex flex-col gap-2">
        {/* <div>
          Ca nào nhập <b>ngày hết ca</b> (ngày đang ngồi nhập):
        </div> */}
        <ul className="m-0 list-disc pl-5">
          <li>
            Ca ngày <b>8h → 20h</b>: nhập cột Thời gian thực hiện (7){" "}
            <b>ngày hiện tại</b>.
          </li>
          <li>
            Ca đêm <b>20h → 8h hôm sau</b>: nhập cột Thời gian thực hiện (7){" "}
            <b>ngày hôm sau</b>.
          </li>
        </ul>
        <div className="rounded-md border border-warning px-3 py-2">
          Ca đêm <b>20h Chủ nhật → 8h thứ 2</b>: nhập cột Thời gian thực hiện
          (7) <b>ngày thứ 2</b>, vào <b>báo cáo tuần mới</b>.
        </div>
        {kipNames.length > 0 && (
          <div className="text-text-secondary">Kíp: {kipNames.join(", ")}</div>
        )}
      </div>
    </Modal>
  );
};
