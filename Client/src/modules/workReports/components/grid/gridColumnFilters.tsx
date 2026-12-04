import { FilterFilled, SearchOutlined } from "@ant-design/icons";
import { Button, Checkbox, Empty, Input } from "antd";
import type { ColumnType } from "antd/es/table";
import { useMemo, useState } from "react";
import type {
  EditingState,
  SheetForm,
  SheetSection,
} from "@/modules/workReports/components/grid/sheetGridShared";
import type {
  WorkCategory,
  WorkItemBase,
} from "@/modules/workReports/types/workReports";

/**
 * Lọc theo cột giống bộ lọc Excel: (3) Công việc thực hiện, (5) Equipment, (10) KS phụ trách.
 * Bấm biểu tượng phễu ở tiêu đề cột → ô tìm (gõ để lọc danh sách) + danh sách tick chọn (kèm số dòng).
 * Lọc ngay khi tick; nhiều cột cùng lọc = thỏa mọi cột. Chỉ lọc dòng hiển thị trên bảng (không đổi dữ liệu),
 * đầu mục / tổ/kíp không còn dòng nào thì ẩn; dòng đang sửa luôn giữ.
 */
export type GridFilterKey =
  | "category"
  | "equipment"
  | "engineers"
  // 04/12/2026: (14) Kết quả (báo cáo), (15) GPLV, (16) 5S (kế hoạch + báo cáo)
  | "resultPercent"
  | "workPermit"
  | "fiveS";

/** Trường riêng của dòng kế hoạch / báo cáo dùng để lọc (WorkItemBase không có). */
type ResultFields = {
  resultPercent?: number | null;
  workPermit?: string | null;
  fiveS?: string | null;
};

type GridFilters = Partial<Record<GridFilterKey, string[]>>;

/** Giá trị "(Trống)" của ô không có dữ liệu. */
const EMPTY_VALUE = "__empty__";
const EMPTY_LABEL = "(Trống)";

interface FilterOption {
  value: string;
  label: string;
  count: number;
}

/** Giá trị của 1 dòng theo cột lọc (1 dòng có thể nhiều KS). */
const valuesOf = <TItem extends WorkItemBase>(
  key: GridFilterKey,
  item: TItem,
  form: SheetForm<TItem>,
): string[] => {
  switch (key) {
    case "category":
      return [String(item.workCategoryId)];
    case "equipment":
      return [item.equipmentCode?.trim() || EMPTY_VALUE];
    case "engineers": {
      // Như cột (10): KTV của dòng, dòng cũ chưa lưu KTV thì KTV của tổ/kíp
      const names =
        item.engineers.length > 0
          ? item.engineers.map((engineer) => engineer.fullName)
          : (form.engineerNames ?? "")
              .split(",")
              .map((name) => name.trim())
              .filter(Boolean);
      return names.length > 0 ? names : [EMPTY_VALUE];
    }
    case "resultPercent": {
      const percent = (item as ResultFields).resultPercent;
      return [percent == null ? EMPTY_VALUE : `${percent}%`];
    }
    case "workPermit":
      return [(item as ResultFields).workPermit?.trim() || EMPTY_VALUE];
    case "fiveS":
      return [(item as ResultFields).fiveS?.trim() || EMPTY_VALUE];
  }
};

const FILTER_KEYS: GridFilterKey[] = [
  "category",
  "equipment",
  "engineers",
  "resultPercent",
  "workPermit",
  "fiveS",
];

/** Nội dung ô lọc: tìm + tick chọn, lọc ngay khi tick. */
const FilterPanel = ({
  options,
  value,
  onChange,
  onClose,
  placeholder,
}: {
  options: FilterOption[];
  value: string[];
  onChange: (value: string[]) => void;
  onClose: () => void;
  placeholder: string;
}) => {
  const [keyword, setKeyword] = useState("");
  const normalized = keyword.trim().toLocaleLowerCase("vi");
  const shown = normalized
    ? options.filter((option) =>
        option.label.toLocaleLowerCase("vi").includes(normalized),
      )
    : options;
  const shownValues = shown.map((option) => option.value);
  const allShownChecked =
    shown.length > 0 && shownValues.every((item) => value.includes(item));
  const someShownChecked = shownValues.some((item) => value.includes(item));

  return (
    // Chặn phím (Enter, mũi tên) lan ra bảng đang sửa tại chỗ
    <div
      className="flex w-72 flex-col gap-2 p-2"
      onKeyDown={(event) => event.stopPropagation()}
    >
      <Input
        allowClear
        autoFocus
        prefix={<SearchOutlined className="text-text-secondary" />}
        placeholder={placeholder}
        value={keyword}
        onChange={(event) => setKeyword(event.target.value)}
      />
      {shown.length === 0 ? (
        <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Không có" />
      ) : (
        <>
          <Checkbox
            checked={allShownChecked}
            indeterminate={!allShownChecked && someShownChecked}
            onChange={(event) =>
              onChange(
                event.target.checked
                  ? [...new Set([...value, ...shownValues])]
                  : value.filter((item) => !shownValues.includes(item)),
              )
            }
          >
            {normalized ? "Chọn tất cả kết quả tìm" : "Chọn tất cả"}
          </Checkbox>
          <div className="max-h-64 overflow-y-auto border-t border-border-secondary pt-1">
            <Checkbox.Group
              className="flex flex-col gap-1"
              value={value}
              onChange={(next) => onChange(next as string[])}
            >
              {shown.map((option) => (
                <Checkbox key={option.value} value={option.value}>
                  <span
                    className={
                      option.value === EMPTY_VALUE
                        ? "text-text-secondary"
                        : undefined
                    }
                  >
                    {option.label}
                  </span>
                  <span className="ms-1 text-xs text-text-secondary">
                    ({option.count})
                  </span>
                </Checkbox>
              ))}
            </Checkbox.Group>
          </div>
        </>
      )}
      <div className="flex justify-between border-t border-border-secondary pt-2">
        <Button
          size="small"
          type="link"
          disabled={value.length === 0}
          onClick={() => onChange([])}
        >
          Xóa lọc
        </Button>
        <Button size="small" type="primary" onClick={onClose}>
          Đóng
        </Button>
      </div>
    </div>
  );
};

const PLACEHOLDER: Record<GridFilterKey, string> = {
  category: "Tìm công việc",
  equipment: "Gõ mã thiết bị",
  engineers: "Gõ tên kỹ sư",
  resultPercent: "Tìm kết quả (%)",
  workPermit: "Tìm GPLV",
  fiveS: "Tìm 5S",
};

/**
 * Bộ lọc cột của 1 bảng: trả forms / sections đã lọc (đưa vào useSheetRows) và props lọc cho cột (spread vào leaf()).
 */
export const useGridColumnFilters = <
  TItem extends WorkItemBase,
  TForm extends SheetForm<TItem>,
>({
  forms,
  categories,
  sections,
  editing,
}: {
  forms: TForm[];
  categories: WorkCategory[];
  sections?: SheetSection[];
  editing?: EditingState;
}) => {
  const [filters, setFilters] = useState<GridFilters>({});
  const isActive = FILTER_KEYS.some((key) => (filters[key]?.length ?? 0) > 0);

  // Danh sách chọn lấy từ mọi dòng (chưa lọc), kèm số dòng; (3) theo thứ tự đầu mục, còn lại theo chữ cái
  const options = useMemo(() => {
    const result = {} as Record<GridFilterKey, FilterOption[]>;
    FILTER_KEYS.forEach((key) => {
      const counts = new Map<string, number>();
      forms.forEach((form) =>
        form.items.forEach((item) =>
          new Set(valuesOf(key, item, form)).forEach((value) =>
            counts.set(value, (counts.get(value) ?? 0) + 1),
          ),
        ),
      );
      const list = [...counts.entries()].map(([value, count]) => ({
        value,
        count,
        label:
          value === EMPTY_VALUE
            ? EMPTY_LABEL
            : key === "category"
              ? (() => {
                  const category = categories.find(
                    (item) => String(item.id) === value,
                  );
                  return category
                    ? `${category.groupLetter}. ${category.code}`
                    : value;
                })()
              : value,
      }));
      const order = (option: FilterOption) =>
        categories.findIndex((item) => String(item.id) === option.value);
      result[key] =
        key === "category"
          ? list.sort((a, b) => order(a) - order(b))
          : list.sort((a, b) =>
              a.value === EMPTY_VALUE
                ? 1
                : b.value === EMPTY_VALUE
                  ? -1
                  : // numeric: "50%" trước "100%"
                    a.label.localeCompare(b.label, "vi", { numeric: true }),
            );
    });
    return result;
  }, [forms, categories]);

  const filteredForms = useMemo(() => {
    if (!isActive) return forms;
    const matches = (item: TItem, form: TForm) =>
      item.id === editing?.itemId ||
      FILTER_KEYS.every((key) => {
        const selected = filters[key];
        return (
          !selected?.length ||
          valuesOf(key, item, form).some((value) => selected.includes(value))
        );
      });
    return forms
      .map((form) => ({
        ...form,
        items: form.items.filter((item) => matches(item, form)),
      }))
      .filter(
        (form) => form.items.length > 0 || form.formId === editing?.formId,
      );
  }, [forms, filters, isActive, editing]);

  // Số việc của nhóm cấp trên (xưởng) theo dòng còn lại sau lọc
  const filteredSections = useMemo(() => {
    if (!isActive || !sections) return sections;
    const countByForm = new Map(
      filteredForms.map((form) => [form.formId, form.items.length]),
    );
    return sections.map((section) => ({
      ...section,
      itemCount: section.formIds.reduce(
        (sum, formId) => sum + (countByForm.get(formId) ?? 0),
        0,
      ),
    }));
  }, [sections, filteredForms, isActive]);

  /** Props lọc của cột (spread vào leaf). */
  const columnFilter = <TRow,>(key: GridFilterKey): ColumnType<TRow> => ({
    filtered: (filters[key]?.length ?? 0) > 0,
    filterIcon: (filtered: boolean) => (
      <FilterFilled className={filtered ? "text-primary" : undefined} />
    ),
    filterDropdown: ({ close }) => (
      <FilterPanel
        options={options[key]}
        value={filters[key] ?? []}
        onChange={(value) =>
          setFilters((previous) => ({ ...previous, [key]: value }))
        }
        onClose={close}
        placeholder={PLACEHOLDER[key]}
      />
    ),
  });

  return {
    forms: filteredForms,
    sections: filteredSections,
    /** Đang lọc ít nhất 1 cột: ẩn đầu mục trống. */
    isActive,
    columnFilter,
    clearFilters: () => setFilters({}),
  };
};
