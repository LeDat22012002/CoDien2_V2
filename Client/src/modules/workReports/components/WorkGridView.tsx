import { Empty } from "antd";
import { useState } from "react";
import { UnitSheetSlider } from "@/modules/workReports/components/UnitSheetSlider";
import { PersonalGridTable } from "@/modules/workReports/components/grid/PersonalGridTable";
import { PlanGridTable } from "@/modules/workReports/components/grid/PlanGridTable";
import { ReportGridTable } from "@/modules/workReports/components/grid/ReportGridTable";
import type {
  WeeklyForm,
  WorkGrid,
  WorkGridLayout,
} from "@/modules/workReports/types/workReports";

interface WorkGridViewProps {
  /** Lưới kế hoạch hoặc báo cáo (theo grid.phase). */
  grid: WorkGrid;
  /** Tổ/kíp đang lọc (ô lọc cạnh thanh tab); trống = tất cả. */
  unitFilter: number[];
  /**
   * Lọc cột (7) Thời gian thực hiện: [từ ngày, đến ngày] dạng YYYY-MM-DD. Giữ dòng có khoảng ngày (bắt đầu → kết thúc)
   * giao với khoảng lọc; đầu mục không còn dòng thì ẩn. Không có = không lọc.
   */
  dateRange?: [string, string];
  /** ALL: mọi tổ/kíp trong 1 bảng; SHEET: mỗi tổ/kíp 1 "sheet", chọn ở dãy slider phía trên bảng. */
  layout: WorkGridLayout;
  /** Form cá nhân (KHTH) ở trang Nhập báo cáo: KS chỉ thấy dòng của mình. */
  ownRowsOnly?: boolean;
}

const filterForms = <T extends WeeklyForm>(forms: T[], unitFilter: number[]) =>
  unitFilter.length === 0
    ? forms
    : forms.filter((form) => unitFilter.includes(form.unitId));

/** Dòng có khoảng ngày [startDate, endDate] giao với [from, to] (chuỗi YYYY-MM-DD so được theo thứ tự chữ). */
const overlaps = (
  item: { startDate: string; endDate?: string | null },
  [from, to]: [string, string],
) => {
  const start = item.startDate.slice(0, 10);
  const end = (item.endDate ?? item.startDate).slice(0, 10);
  return start <= to && end >= from;
};

/** Giữ lại dòng trong khoảng ngày lọc của từng tổ/kíp (tổ/kíp vẫn hiện dù không còn dòng). */
const filterItemsByDate = <
  TForm extends { items: { startDate: string; endDate?: string | null }[] },
>(
  forms: TForm[],
  dateRange?: [string, string],
): TForm[] =>
  dateRange
    ? forms.map((form) => ({
        ...form,
        items: form.items.filter((item) => overlaps(item, dateRange)),
      }))
    : forms;

/**
 * Bảng công việc của xưởng (giống sheet Excel), cao hết tab, bảng tự cuộn: kế hoạch → PlanGridTable,
 * báo cáo → ReportGridTable (2 bảng, 2 API riêng). Vật tư của từng tổ/kíp nhập ở tab Vật tư xưởng.
 */
export const WorkGridView = ({
  grid,
  unitFilter,
  dateRange,
  layout,
  ownRowsOnly,
}: WorkGridViewProps) => {
  const [activeFormId, setActiveFormId] = useState<number>();

  if (grid.forms.length === 0) {
    return (
      <Empty
        image={Empty.PRESENTED_IMAGE_SIMPLE}
        description="Xưởng chưa có tổ/kíp nào bạn được xem trong tuần này."
      />
    );
  }

  const forms = filterForms<WeeklyForm>(grid.forms, unitFilter);
  // Kiểu xem theo sheet: sheet đang chọn không còn trong danh sách (đổi lọc / tuần) → về sheet đầu
  const activeForm =
    forms.find((form) => form.formId === activeFormId) ?? forms[0];
  const shownIds = new Set(
    layout === "ALL"
      ? forms.map((form) => form.formId)
      : activeForm
        ? [activeForm.formId]
        : [],
  );

  // Nhóm báo cáo theo cá nhân (KHTH, 13/12/2026): bảng riêng theo người, không theo đầu mục / sheet tổ
  if (grid.forms.some((form) => form.isPersonal)) {
    return (
      <PersonalGridTable
        grid={grid}
        forms={filterItemsByDate<WeeklyForm>(forms, dateRange)}
        ownRowsOnly={ownRowsOnly}
      />
    );
  }

  const table =
    grid.phase === "PLAN" ? (
      <PlanGridTable
        key={layout === "SHEET" ? activeForm?.formId : "all"}
        grid={grid}
        forms={filterItemsByDate(
          grid.forms.filter((form) => shownIds.has(form.formId)),
          dateRange,
        )}
        // Đang lọc ngày: ẩn đầu mục không còn dòng
        hideEmptyGroups={!!dateRange}
      />
    ) : (
      // key: đổi sheet thì bỏ dòng đang sửa dở của sheet trước
      <ReportGridTable
        key={layout === "SHEET" ? activeForm?.formId : "all"}
        grid={grid}
        forms={filterItemsByDate(
          grid.forms.filter((form) => shownIds.has(form.formId)),
          dateRange,
        )}
        hideEmptyGroups={!!dateRange}
      />
    );

  if (layout === "ALL") return table;

  return (
    <div className="flex min-h-0 flex-1 flex-col gap-2">
      <UnitSheetSlider
        forms={forms}
        activeFormId={activeForm?.formId}
        onChange={setActiveFormId}
      />
      {table}
    </div>
  );
};
