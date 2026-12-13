import type { IncidentWorkshop } from "@/modules/incidents/types/incidents";

/** So sánh mã bỏ khoảng trắng, không phân biệt hoa thường (giống IncidentEquipmentCodeRules ở Server). */
const normalizeCode = (value: string) =>
  value.replace(/\s+/g, "").toUpperCase();

/** Đầu mã hợp lệ của xưởng đang chọn; rỗng = không giới hạn. */
export const getEquipmentCodePrefixes = (
  workshops: IncidentWorkshop[],
  workshopId?: number | null,
) =>
  workshops.find((workshop) => workshop.id === workshopId)
    ?.equipmentCodePrefixes ?? [];

/** Mã có đúng đầu mã của xưởng không (xưởng không giới hạn hoặc mã trống thì coi là đúng). */
export const matchesEquipmentCodePrefix = (
  prefixes: string[],
  code?: string | null,
) =>
  prefixes.length === 0 ||
  !code?.trim() ||
  prefixes.some((prefix) =>
    normalizeCode(code).startsWith(normalizeCode(prefix)),
  );

/** Thông báo lỗi dưới ô Mã thiết bị (cùng nội dung với Server). */
export const getEquipmentCodePrefixMessage = () =>
  `Sai mã equipment theo xưởng.`;
