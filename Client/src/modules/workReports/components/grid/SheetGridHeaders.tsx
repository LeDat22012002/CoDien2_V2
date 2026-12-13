import { PlusOutlined } from "@ant-design/icons";
import { Button, Tooltip, Typography } from "antd";
import type { ReactNode } from "react";
import { CollapseToggle } from "@/modules/workReports/components/collapsible/CollapseToggle";
import { FormStatusTag } from "@/modules/workReports/components/FormStatusTag";
import { FormUnlockButton } from "@/modules/workReports/components/grid/FormUnlockButton";
import { EditingByBadge } from "@/modules/workReports/components/grid/GridRowActions";
import type { SheetSection } from "@/modules/workReports/components/grid/sheetGridShared";
import type {
  WeeklyFormBase,
  WorkCategory,
  WorkReportPhase,
} from "@/modules/workReports/types/workReports";

/**
 * Dòng tiêu đề tổ/kíp: thứ tự La Mã, tên, trạng thái, mở khóa, nút riêng của bảng (extra),
 * người khác đang thêm dòng mới ở tổ/kíp này (cập nhật tức thì).
 */
export const SheetUnitHeader = ({
  form,
  phase,
  expanded,
  onToggle,
  collapsedLabel,
  extra,
  editorNames = [],
}: {
  form: WeeklyFormBase;
  phase: WorkReportPhase;
  expanded: boolean;
  onToggle: () => void;
  collapsedLabel: string;
  extra?: ReactNode;
  editorNames?: string[];
}) => (
  // sticky: nội dung luôn thấy khi cuộn ngang bảng
  <div className="sticky inset-s-2 inline-flex items-center gap-x-3 whitespace-nowrap">
    <CollapseToggle expanded={expanded} onToggle={onToggle}>
      <Typography.Text strong>
        {form.orderLabel}. {form.unitName}
      </Typography.Text>
      {!expanded && (
        <Typography.Text type="secondary">· {collapsedLabel}</Typography.Text>
      )}
    </CollapseToggle>
    {/* Đang nhập (mở) là bình thường: chỉ hiện Đã khóa / Chưa mở */}
    {form.status !== "OPEN" && <FormStatusTag status={form.status} />}
    <FormUnlockButton form={form} phase={phase} />
    {extra}
    {editorNames.length > 0 && <EditingByBadge names={editorNames} />}
  </div>
);

/** Dòng tiêu đề nhóm cấp trên tổ/kíp (vd xưởng): tên, số dòng, phần thêm (vd đang nhập). */
export const SheetSectionHeader = ({
  section,
  expanded,
  onToggle,
}: {
  section: SheetSection;
  expanded: boolean;
  onToggle: () => void;
}) => (
  <div className="sticky inset-s-2 inline-flex items-center gap-x-3 whitespace-nowrap py-0.5">
    <CollapseToggle expanded={expanded} onToggle={onToggle}>
      <Typography.Text strong className="text-sm">
        {section.title}
      </Typography.Text>
      <Typography.Text type="secondary">
        · {section.itemCount} việc
      </Typography.Text>
    </CollapseToggle>
    {section.extra}
  </div>
);

/**
 * Nút "Thêm" ở cột Thao tác của dòng cuối mỗi đầu mục (12/12/2026): đầu mục nhiều việc không phải cuộn lên tiêu đề
 * mới thêm được. Đầu mục chưa có dòng nào: nút vẫn ở dòng tiêu đề.
 */
export const SheetAddRowButton = ({
  category,
  disabled,
  onAdd,
}: {
  category: WorkCategory;
  disabled?: boolean;
  onAdd: () => void;
}) => (
  <Tooltip title={`Thêm dòng`}>
    <Button
      size="small"
      type="link"
      icon={<PlusOutlined />}
      disabled={disabled}
      onClick={onAdd}
      aria-label={`Thêm dòng vào ${category.name}`}
    >
      Thêm
    </Button>
  </Tooltip>
);

/** Dòng tiêu đề đầu mục: chữ nhóm, tên, số dòng, nút thêm dòng (khi được thêm). */
export const SheetGroupHeader = ({
  category,
  count,
  suggestionCount = 0,
  expanded,
  onToggle,
  canAdd,
  onAdd,
}: {
  category: WorkCategory;
  count: number;
  suggestionCount?: number;
  expanded: boolean;
  onToggle: () => void;
  canAdd: boolean;
  onAdd: () => void;
}) => (
  <div className="sticky inset-s-2 inline-flex items-center gap-2 whitespace-nowrap">
    <CollapseToggle expanded={expanded} onToggle={onToggle}>
      <Typography.Text strong>
        {category.groupLetter}. {category.name}
      </Typography.Text>
      <Typography.Text type="secondary">
        ({category.code}) · {count} dòng
        {suggestionCount > 0 ? ` · ${suggestionCount} gợi ý từ kế hoạch` : ""}
      </Typography.Text>
    </CollapseToggle>
    {canAdd && (
      <Button size="small" type="link" icon={<PlusOutlined />} onClick={onAdd}>
        Thêm dòng
      </Button>
    )}
  </div>
);
