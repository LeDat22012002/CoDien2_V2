/** Kiểu dữ liệu module Báo cáo công việc tuần, khớp DTO ở Server/Modules/WorkReports/DTOs. */

export type WorkReportPhase = "PLAN" | "REPORT";

/** Kiểu xem Bảng công việc (chỉ ở FE): ALL = mọi tổ/kíp trong 1 bảng; SHEET = mỗi tổ/kíp 1 sheet. */
export type WorkGridLayout = "ALL" | "SHEET";

/** NOT_STARTED: báo cáo chưa tới tuần; OPEN: đang nhập; LOCKED: quá hạn (không ai sửa, chỉ admin mở khóa). */
export type FormPhaseStatus = "NOT_STARTED" | "OPEN" | "LOCKED";

export type LaborType = "HC" | "KIP";

export type WorkReportRole =
  | "ADMIN"
  | "WORKSHOP_MANAGER"
  | "TEAM_MANAGER"
  | "ENGINEER"
  | "VIEWER"
  | "NONE";

export type WorkerOptionScope = "UNIT" | "TEAM" | "WORKSHOP";

// ===== Phạm vi =====

/** Thêm / sửa / xóa dòng (và vật tư) của 1 giai đoạn. */
export interface WorkReportRights {
  canCreate: boolean;
  canUpdate: boolean;
  canDelete: boolean;
}

export interface WorkReportUnitAccess {
  unitId: number;
  orgUnitId: number;
  displayName: string;
  laborType: LaborType;
  sortOrder: number;
  role: WorkReportRole;
  canView: boolean;
  /** Kỹ sư phụ trách: đủ quyền; người khác: quyền admin cấp (work-reports.plan.*) trong đội/xưởng mình. */
  plan: WorkReportRights;
  report: WorkReportRights;
  /** Mở khóa kế hoạch / báo cáo đã quá hạn (chỉ admin). */
  canUnlock: boolean;
  canManageEngineers: boolean;
  canConfigure: boolean;
}

export interface WorkReportScopeWorkshop {
  workshopId: number;
  workshopName: string;
  /** Quản đốc/phó của xưởng hoặc admin. */
  isManager: boolean;
  units: WorkReportUnitAccess[];
}

export interface MyWorkReportScope {
  employeeId?: number | null;
  canConfigure: boolean;
  canViewFactory: boolean;
  /** Quyền work-reports.export: hiện nút "Xuất Excel". */
  canExport?: boolean;
  /** Quyền work-reports.import: hiện nút "Nhập Excel". */
  canImport?: boolean;
  workshops: WorkReportScopeWorkshop[];
}

// ===== Cấu hình =====

export interface WorkReportSetting {
  hcMinutesPerWeek: number;
  shiftMinutesPerWeek: number;
  deadlineDayOffset: number;
  /** "HH:mm:ss" */
  deadlineTime: string;
  warnDaysBefore: number;
  deadlineDescription: string;
  /** Xưởng hiện trên trang công khai; rỗng = mọi xưởng. */
  publicWorkshopIds: number[];
  /** Xưởng nhập 5S bằng số phút (cộng vào đầu mục 5S ở Tổng hợp, 08/12/2026); rỗng = không xưởng nào. */
  fiveSMinutesWorkshopIds: number[];
  /** Nhóm báo cáo theo cá nhân (form KHTH, 13/12/2026); rỗng = không nhóm nào. */
  personalWorkshopIds: number[];
  /** Xưởng hiện cột "% hoàn thành" ở Tổng hợp báo cáo + Excel (27/12/2026); rỗng = không xưởng nào. Chỉ ẩn / hiện. */
  completionPercentWorkshopIds: number[];
}

export type UpdateWorkReportSettingRequest = Omit<
  WorkReportSetting,
  "deadlineDescription"
>;

export interface WorkCategory {
  id: number;
  code: string;
  groupLetter: string;
  name: string;
  codeSuffix: string;
  sortOrder: number;
  showInSummary: boolean;
  isActive: boolean;
  /** Rỗng = áp dụng mọi xưởng. */
  workshopIds: number[];
}

export interface WorkCategoryRequest {
  code: string;
  groupLetter: string;
  name: string;
  codeSuffix: string;
  sortOrder?: number;
  showInSummary: boolean;
  workshopIds: number[];
}

export interface MaterialPurpose {
  id: number;
  code: string;
  name?: string | null;
  sortOrder: number;
  isActive: boolean;
}

export interface MaterialPurposeRequest {
  code: string;
  name?: string;
  sortOrder?: number;
}

// ===== Kỳ tuần =====

export interface WorkWeekDeadlineOverride {
  workshopId: number;
  workshopName?: string | null;
  planDeadlineAt?: string | null;
  reportDeadlineAt?: string | null;
}

export interface WorkWeek {
  id: number;
  isoYear: number;
  isoWeek: number;
  startDate: string;
  endDate: string;
  labelMonth: number;
  labelYear: number;
  label: string;
  planDeadlineAt: string;
  reportDeadlineAt: string;
  isDeadlineCustomized: boolean;
  effectivePlanDeadlineAt: string;
  effectiveReportDeadlineAt: string;
  overrides: WorkWeekDeadlineOverride[];
}

export interface WorkingWeeks {
  now: string;
  reportWeek: WorkWeek;
  planWeek: WorkWeek;
}

export interface UpdateWorkWeekDeadlineRequest {
  workshopId?: number;
  planDeadlineAt?: string | null;
  reportDeadlineAt?: string | null;
  resetToDefault?: boolean;
}

// ===== Đơn vị báo cáo & kỹ sư =====

export interface WorkReportUnitEngineer {
  id: number;
  employeeId: number;
  empCode: string;
  fullName: string;
  startDate: string;
  /** Ngày kết thúc phụ trách (chỉ có ở danh sách theo tuần đã khóa); null = đang phụ trách. */
  endDate?: string | null;
}

export interface WorkReportUnit {
  id: number;
  orgUnitId: number;
  orgUnitCode: string;
  orgUnitName: string;
  orgUnitTypeCode: string;
  /** Đơn vị tự đặt (không phải tổ/kíp trên sơ đồ); orgUnitId khi đó là đội / xưởng chứa nó. */
  isCustom: boolean;
  shift?: string | null;
  isOrgUnitActive: boolean;
  teamId?: number | null;
  teamName?: string | null;
  workshopId?: number | null;
  workshopName?: string | null;
  displayName: string;
  codePrefix: string;
  laborType: LaborType;
  sortOrder: number;
  isActive: boolean;
  /** Đơn vị tự đặt: các tổ trên sơ đồ được gộp (người thực hiện chỉ lấy từ các tổ này). Rỗng = cả đội/xưởng. */
  memberOrgUnits: OrgUnitOption[];
  engineers: WorkReportUnitEngineer[];
  canConfigure: boolean;
  canManageEngineers: boolean;
  /** Bản chụp của tuần đã khóa (xem theo weekId): chỉ xem, không sửa / xóa / phân công. */
  isWeekSnapshot?: boolean;
  weekId?: number | null;
}

/** Chỗ gắn đơn vị tự đặt: xưởng hoặc 1 đội trong xưởng. */
export interface WorkReportUnitParentOption {
  orgUnitId: number;
  name: string;
  isWorkshop: boolean;
  /** Tổ trên sơ đồ nằm trong xưởng / đội này: lựa chọn gộp nhân sự. */
  groups: OrgUnitOption[];
}

/** Đơn vị trên sơ đồ tổ chức. */
export interface OrgUnitOption {
  orgUnitId: number;
  name: string;
}

export interface WorkReportUnitRequestBase {
  displayName?: string | null;
  codePrefix: string;
  laborType: LaborType;
  /** Chỉ đơn vị tự đặt: Id các tổ gộp nhân sự. Rỗng = cả đội/xưởng. */
  memberOrgUnitIds?: number[];
}

/** Thêm đơn vị tự đặt (tổ/kíp trên sơ đồ Server tự tạo). */
export interface CreateWorkReportUnitRequest extends WorkReportUnitRequestBase {
  parentOrgUnitId: number;
}

export interface UpdateWorkReportUnitRequest extends WorkReportUnitRequestBase {
  isActive: boolean;
  /** Đơn vị tự đặt: chuyển sang xưởng / đội khác cùng xưởng (11/12/2026); bỏ trống = giữ nguyên. */
  parentOrgUnitId?: number;
}

export interface EngineerSuggestion {
  employeeId: number;
  empCode: string;
  fullName: string;
  orgUnitName: string;
  levelName: string;
  isAssigned: boolean;
}

// ===== Form & dòng công việc =====

export interface WorkItemWorker {
  employeeId?: number | null;
  empCode?: string | null;
  displayName: string;
  /** Chỉ dòng báo cáo: ngày vắng (tab Nhân sự tổ) trong ngày của dòng → tên đỏ, phải đổi người mới lưu được. */
  absentDates?: string[];
}

/** Phần chung của dòng kế hoạch và dòng báo cáo. */
export interface WorkItemBase {
  id: number;
  weeklyFormId: number;
  tt?: number | null;
  workCategoryId: number;
  categoryCode: string;
  groupLetter: string;
  categoryName: string;
  code: string;
  equipmentId?: number | null;
  equipmentCode?: string | null;
  equipmentName?: string | null;
  description: string;
  /** (7) Ngày bắt đầu "YYYY-MM-DD". */
  startDate: string;
  /** (7) Ngày kết thúc; bằng ngày bắt đầu = làm trong 1 ngày. */
  endDate: string;
  /** (8) Số người: số tên ở (9), (9) trống thì = manualWorkerCount. */
  workerCount: number;
  /** (8) Số người nhập tay khi chưa ghi tên ở (9) (kế hoạch chưa biết ai làm); null = đếm theo (9). */
  manualWorkerCount?: number | null;
  workers: WorkItemWorker[];
  /** Cả tổ/kíp: hiển thị "Cả tổ"; workers là danh sách nhân viên tổ/kíp chụp lúc lưu. */
  isWholeUnit: boolean;
  /** "Cả tổ" theo từng tổ (đơn vị có tổ gợi ý): các tổ đã chọn; rỗng = cả đơn vị. */
  wholeGroups: OrgUnitOption[];
  /** (10) KTV phụ trách dòng; rỗng = dòng cũ, hiện KTV của form. */
  engineers: EngineerOption[];
  note?: string | null;
  sortOrder: number;
  rowVersion: string;
  updatedAt?: string | null;
  updatedBy?: string | null;
  /** Họ tên người sửa cuối. */
  updatedByName?: string | null;
  /** Form cá nhân (13/12/2026): kiểu ngày, phút mỗi ngày, các ngày làm (DATES); null với form xưởng. */
  dayMode?: WorkDayMode | null;
  minutesPerDay?: number | null;
  workDates?: string[] | null;
}

/** Kiểu ngày làm của form cá nhân: chọn ngày (1 / nhiều ngày) hoặc hằng ngày T2–T7 (trừ ngày vắng). */
export type WorkDayMode = "DATES" | "DAILY";

/** 1 KTV (kỹ sư) để hiển thị / chọn ở cột (10). */
export interface EngineerOption {
  employeeId: number;
  fullName: string;
}

// ===== Cập nhật tức thì: ai đang sửa =====

/** 1 người đang sửa / thêm dòng (itemId null = đang thêm dòng mới ở tổ/kíp đó). */
export interface WorkReportEditor {
  connectionId: string;
  userId: number;
  fullName: string;
  formId: number;
  /** Tên tổ/kíp của form đang nhập. */
  unitName: string;
  phase: WorkReportPhase;
  itemId?: number | null;
  since: string;
}

export interface WorkPlanItem extends WorkItemBase {
  plannedMinutes?: number | null;
  /** (15) GPLV dự kiến: chép sang báo cáo làm giá trị mặc định. */
  workPermit?: string | null;
  /** (16) 5S dự kiến: chép sang báo cáo làm giá trị mặc định. */
  fiveS?: string | null;
}

export interface WorkReportItem extends WorkItemBase {
  /** Dòng kế hoạch gốc; null = việc phát sinh. */
  planItemId?: number | null;
  /** Form cá nhân: việc không từ kế hoạch người nhập xếp vào I. Công việc cố định (sửa / xóa như phát sinh). */
  isFixed?: boolean;
  /** Mã công việc của dòng kế hoạch gốc (báo cáo đánh mã riêng; để đối chiếu). */
  planCode?: string | null;
  /**
   * Việc phát sinh: sửa / xóa mọi cột. Dòng từ kế hoạch (07/12/2026): sửa / xóa như việc phát sinh, trừ mã (4) và
   * (11) giờ KH theo kế hoạch; kế hoạch giữ nguyên.
   */
  isUnplanned: boolean;
  /** Dòng từ kế hoạch đã sửa (3)–(10) ở báo cáo: không theo kế hoạch các cột này nữa (07/12/2026). */
  isPlanEdited?: boolean;
  /** (11) Giờ KH. */
  plannedMinutes?: number | null;
  /** (12) null = chưa nhập (chưa tính giờ công). */
  actualMinutes?: number | null;
  /** (12) dùng để cộng: chưa nhập = 0. */
  effectiveActualMinutes: number;
  /** (13) Chênh lệch = kế hoạch − thực tế; null khi chưa nhập thực tế. */
  diffMinutes?: number | null;
  /** Dòng từ kế hoạch (không "Cả tổ"): số người phải chọn ở (9) = số người kế hoạch; null = không giới hạn. */
  requiredWorkerCount?: number | null;
  resultPercent?: number | null;
  workPermit?: string | null;
  fiveS?: string | null;
  explanation?: string | null;
  /** Đã nhập phần thực hiện (9) (chọn lại người), (12)(14)–(17); GPLV / 5S chép từ kế hoạch mà chưa sửa không tính. */
  isResultEntered?: boolean;
}

/** Phần chung của form tuần 1 tổ/kíp ở lưới kế hoạch / báo cáo. */
export interface WeeklyFormBase {
  formId: number;
  unitId: number;
  workWeekId: number;
  workshopId: number;
  orderNo: number;
  orderLabel: string;
  unitName: string;
  codePrefix: string;
  laborType: LaborType;
  capacityMinutes: number;
  engineerNames?: string | null;
  /** Kỹ sư đang được phân công tổ/kíp: lựa chọn cột (10) khi nhập. */
  engineers: EngineerOption[];
  status: FormPhaseStatus;
  deadlineAt: string;
  planStatus: FormPhaseStatus;
  planDeadlineAt: string;
  reportStatus: FormPhaseStatus;
  reportDeadlineAt: string;
  role: WorkReportRole;
  /** Được thêm / sửa / xóa ngay lúc này (đã tính mở/khóa). */
  canCreate: boolean;
  canUpdate: boolean;
  canDelete: boolean;
  canEditNow: boolean;
  /** Admin: mở khóa / khóa lại. */
  canUnlock: boolean;
  /** Quá hạn nhưng đang được admin mở khóa (tới deadlineAt). */
  isUnlocked: boolean;
  itemCount: number;
  totalPlannedMinutes: number;
  totalActualMinutes: number;
  /** Xưởng nhập (16) 5S bằng số phút: ô 5S là số phút, Tổng hợp cộng vào đầu mục 5S (08/12/2026). */
  fiveSInMinutes?: boolean;
  /** Form báo cáo theo cá nhân (nhóm KHTH, 13/12/2026): lưới, tổng hợp riêng theo người. */
  isPersonal?: boolean;
}

export interface WeeklyPlanForm extends WeeklyFormBase {
  items: WorkPlanItem[];
}

export interface WeeklyReportForm extends WeeklyFormBase {
  /** Gồm dòng tự đồng bộ từ kế hoạch (khi báo cáo mở) và việc phát sinh. */
  items: WorkReportItem[];
  /** Có mặt so với nhân lực quy đổi cả tuần (cảnh báo ngày vượt trên dòng tổ/kíp). */
  attendance?: WorkAttendance | null;
}

interface WorkGridBase<TPhase extends WorkReportPhase, TForm> {
  workshopId: number;
  workshopName: string;
  phase: TPhase;
  title: string;
  week: WorkWeek;
  categories: WorkCategory[];
  forms: TForm[];
}

export type WorkPlanGrid = WorkGridBase<"PLAN", WeeklyPlanForm>;
export type WorkReportGrid = WorkGridBase<"REPORT", WeeklyReportForm>;
/** Lưới của giai đoạn đang xem (phân biệt bằng phase). */
export type WorkGrid = WorkPlanGrid | WorkReportGrid;
export type WeeklyForm = WeeklyPlanForm | WeeklyReportForm;

export interface WorkReportFilter {
  workshopId: number;
  weekId: number;
  /** Chọn API /plan hoặc /report (không gửi lên Server). */
  phase: WorkReportPhase;
  unitId?: number;
  /** Tab Tổng hợp: chỉ các tổ/kíp này (trống = tất cả). */
  unitIds?: number[];
  /** Tab Tổng hợp: chỉ dòng có cột (7) giao với [fromDate, toDate] (YYYY-MM-DD). */
  fromDate?: string;
  toDate?: string;
}

export interface WorkItemWorkerRequest {
  employeeId?: number | null;
  displayName?: string | null;
}

interface WorkItemRequestBase {
  workCategoryId: number;
  /**
   * (4) Mã công việc (05/12/2026). Trống = tự sinh (thêm) / giữ mã (sửa). Ghi mã đang có của tổ/kíp (cùng tuần) = dùng
   * chung mã cho việc làm tiếp ngày khác (cùng đầu mục, mỗi mã mỗi ngày 1 dòng). Dòng báo cáo lấy từ kế hoạch: bỏ qua.
   */
  code?: string | null;
  equipmentCode?: string | null;
  equipmentName?: string | null;
  description: string;
  startDate?: string | null;
  /** Trống = bằng ngày bắt đầu. */
  endDate?: string | null;
  workers: WorkItemWorkerRequest[];
  /** (8) Số người nhập tay (1–999) khi workers trống và không "Cả tổ"; có tên thì Server bỏ qua. */
  workerCount?: number | null;
  /** Cả tổ/kíp: Server tự lấy nhân viên tổ/kíp, bỏ qua workers. */
  isWholeUnit?: boolean;
  /** Cùng isWholeUnit: "Cả tổ" của các tổ gợi ý này; trống = cả đơn vị. */
  wholeGroupOrgUnitIds?: number[];
  /** (10) KTV phụ trách; trống = người nhập. */
  engineerIds?: number[];
  note?: string | null;
  sortOrder?: number | null;
  /** Form cá nhân: kiểu ngày, phút mỗi ngày, các ngày làm "YYYY-MM-DD" (DATES). Form xưởng bỏ trống. */
  dayMode?: WorkDayMode | null;
  minutesPerDay?: number | null;
  workDates?: string[] | null;
}

export interface PlanItemRequest extends WorkItemRequestBase {
  plannedMinutes?: number | null;
  workPermit?: string | null;
  fiveS?: string | null;
}

export interface UpdatePlanItemRequest extends PlanItemRequest {
  rowVersion: string;
}

export interface ReportItemRequest extends WorkItemRequestBase {
  /** Giờ KH tự điền: Server chỉ nhận với dòng thêm ở báo cáo (bắt buộc), dòng từ kế hoạch giữ giờ KH. */
  plannedMinutes?: number | null;
  actualMinutes?: number | null;
  resultPercent?: number | null;
  workPermit?: string | null;
  fiveS?: string | null;
  explanation?: string | null;
  /** Form cá nhân: true = xếp vào I. Công việc cố định (việc không từ kế hoạch). */
  isFixed?: boolean | null;
}

export interface UpdateReportItemRequest extends ReportItemRequest {
  rowVersion: string;
}

export interface WorkerOption {
  employeeId: number;
  empCode: string;
  fullName: string;
  orgUnitName: string;
  levelName: string;
  /** Đơn vị có tổ gợi ý: tổ của người này (chia nhóm theo tổ); null = không chia nhóm. */
  groupOrgUnitId?: number | null;
  groupName?: string | null;
  /** Gọi kèm startDate: vắng mọi ngày làm trong khoảng của dòng (tab Nhân sự tổ) → ẩn khỏi danh sách chọn. */
  isAbsent?: boolean;
  /** Ngày vắng (yyyy-MM-dd) trong khoảng của dòng. */
  absentDates?: string[];
}

export interface EquipmentOption {
  id: number;
  code: string;
  name?: string | null;
}
/** Gợi ý mã vật tư từ danh mục vật tư (GET /materials/options, /materials/by-code). */
export interface MaterialOption {
  id: number;
  code: string;
  /** Tên vật tư. */
  description?: string | null;
  /** Đơn vị tính. */
  uom?: string | null;
  plant?: string | null;
}

// ===== Vật tư =====

export interface WorkMaterial {
  id: number;
  weeklyFormId: number;
  unitName: string;
  workItemId: number;
  workItemCode: string;
  workItemDescription?: string | null;
  engineerNames?: string | null;
  materialCode?: string | null;
  materialName: string;
  uom?: string | null;
  plannedQuantity?: number | null;
  actualQuantity?: number | null;
  effectiveActualQuantity?: number | null;
  usageDate?: string | null;
  materialPurposeId?: number | null;
  materialPurposeCode?: string | null;
  /** Mục đích gõ tự do (không có trong danh mục). */
  materialPurposeText?: string | null;
  /** Mục đích để hiện: mã danh mục, không có thì chữ tự do. */
  materialPurposeLabel?: string | null;
  note?: string | null;
  /** Báo cáo: vật tư phát sinh (không chép từ kế hoạch). */
  isUnplanned: boolean;
  updatedAt?: string | null;
  updatedBy?: string | null;
  /** Họ tên người sửa cuối. */
  updatedByName?: string | null;
  /** Gửi lại khi sửa để phát hiện người khác đã sửa trước (409). */
  rowVersion: string;
}

export interface WorkMaterialRequest {
  /** Bắt buộc khi sửa. */
  rowVersion?: string;
  workItemId: number;
  materialCode?: string | null;
  materialName: string;
  uom?: string | null;
  plannedQuantity?: number | null;
  actualQuantity?: number | null;
  usageDate?: string | null;
  materialPurposeId?: number | null;
  /** Mục đích gõ tự do; Server khớp mã / tên danh mục thì đổi sang danh mục, không khớp thì lưu chữ. */
  materialPurposeText?: string | null;
  note?: string | null;
}

// ===== Tổng hợp =====

export interface WorkReportSummaryRow {
  formId?: number | null;
  unitId?: number | null;
  orderLabel: string;
  unitName: string;
  laborType?: LaborType | null;
  engineerNames?: string | null;
  materialCodeCount: number;
  /** Key = Id đầu mục (JSON object key dạng chuỗi). */
  minutesByCategory: Record<string, number>;
  totalMinutes: number;
  capacityMinutes: number;
  /** Công ngày (phút/người): HC 450, KIP 600 (1 ca); chỉ có khi lọc ngày. */
  dailyCapacityMinutes?: number | null;
  /** Số ngày tính giờ công trong khoảng lọc: HC = ngày làm (bỏ Chủ nhật), KIP = ngày có việc (có thể 0); null = cả tuần. */
  capacityDays?: number | null;
  manpower: number;
  /**
   * Tổ HC (06/12/2026, Server/Docs/HUONG_DAN_CHU_NHAT_HC.md): phút của dòng Chủ nhật — không nằm trong minutesByCategory /
   * totalMinutes / manpower của bảng chính (chỉ T2 → T7). Kíp = 0.
   */
  sundayMinutes?: number;
  /** Cột "Nhân lực CN" = phút Chủ nhật ÷ 450; null = "-" (kíp, hoặc tổ HC không đi làm Chủ nhật trong khoảng đang xem). */
  sundayManpower?: number | null;
  itemCount: number;
  /**
   * % hoàn thành (27/12/2026) = Σ (14) ÷ số dòng, (14) trống tính 0%; dòng tổng = Σ mọi dòng ÷ tổng số dòng.
   * null = "-" (kế hoạch, tuần trước 28/12/2026, không có dòng).
   */
  completionPercent?: number | null;
  /** Số dòng tính % hoàn thành. */
  completionItemCount?: number | null;
  /** Số dòng chưa nhập (14) (tính 0%). */
  completionMissingCount?: number | null;
  status?: FormPhaseStatus | null;
  /** Báo cáo: có mặt so với nhân lực quy đổi trong khoảng lọc (isOverloaded → tô đỏ ô Nhân lực quy đổi). */
  attendance?: WorkAttendance | null;
}

export interface WorkReportSummary {
  workshopId: number;
  workshopName: string;
  phase: WorkReportPhase;
  title: string;
  week: WorkWeek;
  columns: WorkCategory[];
  rows: WorkReportSummaryRow[];
  total: WorkReportSummaryRow;
  /**
   * Bảng phụ "Giờ công Chủ nhật": tổ HC có phút Chủ nhật trong khoảng đang xem (phút theo đầu mục của dòng Chủ nhật,
   * manpower = phút ÷ 450, dailyCapacityMinutes = 450). Rỗng = ẩn bảng phụ.
   */
  sundayRows?: WorkReportSummaryRow[];
  /** Dòng tổng của bảng phụ; null khi không có tổ nào. */
  sundayTotal?: WorkReportSummaryRow | null;
  /** Form báo cáo theo cá nhân (nhóm KHTH): hiện bảng theo người (persons) thay bảng theo tổ/đầu mục. */
  isPersonal?: boolean;
  /** Hiện cột "% hoàn thành" (xưởng được chọn ở cài đặt; số liệu luôn tính). */
  showCompletionPercent?: boolean;
  persons?: PersonalSummaryRow[];
  personTotal?: PersonalSummaryRow | null;
}

/** Tổng hợp theo người (form cá nhân, 13/12/2026). */
export interface PersonalSummaryRow {
  /** null = dòng của nhóm (trưởng nhóm / người không được phân công), tên = tiền tố đơn vị (vd "KHTH"). */
  employeeId?: number | null;
  name: string;
  plannedMinutes: number;
  /** Báo cáo: thực tế; kế hoạch: null. */
  actualMinutes?: number | null;
  diffMinutes?: number | null;
  /** Ngày vắng T2–T7 (tab Nhân sự). */
  absentDays: number;
  /** 480 × (6 − ngày vắng); null với dòng của nhóm. */
  normMinutes?: number | null;
  /** % so với định mức (báo cáo: thực tế, kế hoạch: KH). */
  normPercent?: number | null;
  itemCount: number;
}

// ===== Trang công khai: Hôm nay / Phân tích =====

/** Lưới 1 xưởng trong ngày: chỉ tổ/kíp có việc, mỗi form chỉ dòng trong ngày (số dòng, tổng phút theo ngày). */
export interface DailyWorkshop<TGrid extends WorkGrid> {
  workshopId: number;
  workshopName: string;
  itemCount: number;
  grid: TGrid;
}

/** Lưới từng xưởng công khai, chỉ dòng có khoảng ngày làm phủ ngày date. */
export interface DailyWork<TGrid extends WorkGrid> {
  date: string;
  phase: WorkReportPhase;
  week?: WorkWeek | null;
  workshops: DailyWorkshop<TGrid>[];
}

export interface DashboardCategoryMinutes {
  categoryId: number;
  /** Phút thực tế của đầu mục. */
  minutes: number;
  /** % trong tổng phút thực tế của xưởng. */
  percent: number;
}

/** 1 xưởng trong tuần: kế hoạch từ form kế hoạch, thực tế từ form báo cáo của cùng tuần. */
export interface DashboardWorkshop {
  workshopId: number;
  workshopName: string;
  plannedItemCount: number;
  /** Mọi dòng báo cáo (gồm phát sinh). */
  actualItemCount: number;
  unplannedItemCount: number;
  plannedMaterialCodeCount: number;
  /** Bỏ vật tư có số lượng thực tế = 0. */
  actualMaterialCodeCount: number;
  plannedMinutes: number;
  actualMinutes: number;
  /** Thực tế ÷ kế hoạch × 100; null khi kế hoạch = 0. */
  completionPercent?: number | null;
  categories: DashboardCategoryMinutes[];
}

/** Kế hoạch – thực hiện tuần week theo xưởng công khai. */
/** Kỳ xem của Dashboard. */
export type DashboardPeriod = "DAY" | "WEEK" | "MONTH";

/** Kỳ cần xem: tuần theo weekId (trống = tuần đang báo cáo); ngày / tháng theo date (yyyy-MM-dd). */
export interface DashboardQuery {
  period: DashboardPeriod;
  weekId?: number;
  date?: string;
}

/** Kế hoạch – thực hiện của 1 kỳ (ngày / tuần / tháng) theo xưởng công khai. */
export interface WorkReportDashboard {
  period: DashboardPeriod;
  /** Khoảng ngày của kỳ (yyyy-MM-dd). */
  from: string;
  to: string;
  /** Vd "Tuần 48 · Tháng 11/2026 (23/11 – 29/11/2026)", "Tháng 11/2026 (…)", "Ngày 26/11/2026". */
  label: string;
  /** Tuần tham chiếu: tuần đang xem / tuần chứa ngày / tuần đầu của tháng; null = kỳ chưa có kỳ tuần. */
  week?: WorkWeek | null;
  /** Số kỳ tuần được cộng (tháng: 4–5). */
  weekCount: number;
  /** Đầu mục có phút thực tế ở ít nhất 1 xưởng (thứ tự A, B…). */
  categories: WorkCategory[];
  workshops: DashboardWorkshop[];
}

// ===== Nhập Excel (xem trước / lưu) =====

/** Trạng thái 1 dòng nhập sau khi Server kiểm tra. */
export type WorkReportImportStatus =
  | "NEW"
  | "UPDATE"
  | "UNCHANGED"
  | "ERROR"
  | "CONFLICT"
  | "SKIPPED";

/** Phần chung 1 dòng nhập: vị trí trong file, ID web, lựa chọn người dùng, kết quả kiểm tra (Server điền). */
export interface WorkReportImportRowBase {
  key: string;
  formId: number;
  sheetName: string;
  sheetRow: number;
  id?: number | null;
  rowVersion?: string | null;
  skip: boolean;
  overwrite: boolean;
  /** Dòng mới tự ghép với dòng đã có trên web vì giống nội dung (nhập lại file cũ): Server điền, gửi lại nguyên. */
  autoMatched?: boolean;
  /** Dòng mới giống dòng đã có / đã xóa trên web (mặc định bỏ qua): người dùng chọn vẫn thêm. */
  forceAdd?: boolean;
  /** Server điền: dòng mới bị bỏ qua vì giống dòng đã có / đã xóa trên web → hiện ô "Vẫn thêm". */
  isDuplicate?: boolean;
  status: WorkReportImportStatus;
  errors: Record<string, string[]>;
  warnings: string[];
  changedFields: string[];
  webValues: Record<string, string | null>;
  lockedFields: string[];
  message?: string | null;
}

/** Giá trị ô dạng chữ như trong file (Server đọc / chuẩn hóa khi kiểm tra). */
export interface WorkReportImportItemRow extends WorkReportImportRowBase {
  categoryCode?: string | null;
  code?: string | null;
  equipment?: string | null;
  description?: string | null;
  dates?: string | null;
  workers?: string | null;
  engineers?: string | null;
  /** (8) Chỉ hiển thị ở màn xem trước (tính từ (9)), Server không dùng. */
  workerCount?: string | null;
  plannedMinutes?: string | null;
  actualMinutes?: string | null;
  resultPercent?: string | null;
  workPermit?: string | null;
  fiveS?: string | null;
  explanation?: string | null;
  note?: string | null;
}

export interface WorkReportImportMaterialRow extends WorkReportImportRowBase {
  workItemCode?: string | null;
  materialCode?: string | null;
  materialName?: string | null;
  uom?: string | null;
  plannedQuantity?: string | null;
  actualQuantity?: string | null;
  note?: string | null;
  usageDate?: string | null;
  purposeCode?: string | null;
  /** KTV phụ trách (chỉ xem, Server điền theo dòng công việc của mã CV). */
  engineers?: string | null;
}

export interface WorkReportImportData {
  workshopId: number;
  weekId: number;
  phase: WorkReportPhase;
  fileName?: string | null;
  /** File mẫu của tuần khác (vd "Tuần 49 (30/11 – 06/12/2026)"): mọi dòng là dòng mới, dòng ngoài tuần không lưu. */
  sourceWeekLabel?: string | null;
  items: WorkReportImportItemRow[];
  materials: WorkReportImportMaterialRow[];
}

export interface WorkReportImportForm {
  formId: number;
  unitId: number;
  unitName: string;
  sheetName: string;
  /** I, II, III… (dòng tổ/kíp như file Excel). */
  orderLabel?: string | null;
  canImport: boolean;
  message?: string | null;
  /** Lựa chọn cột (10) KTV phụ trách: kỹ sư được phân công tổ/kíp + người nhập. */
  engineers: EngineerOption[];
  /** Lựa chọn cột (9): nhân viên tổ/kíp (kèm tổ gợi ý của từng người). */
  members: WorkerOption[];
}

export interface WorkReportImportCounts {
  new: number;
  update: number;
  unchanged: number;
  error: number;
  conflict: number;
  skipped: number;
}

export interface WorkReportImportPreview extends WorkReportImportData {
  workshopName: string;
  weekLabel: string;
  /** "Tuần 49 tháng 11 năm 2026" (tiêu đề sheet như file Excel). */
  weekText?: string;
  /** Đầu mục theo thứ tự file: dòng đầu mục "A · BT-LV1 – …". */
  categories?: WorkCategory[];
  forms: WorkReportImportForm[];
  itemCounts: WorkReportImportCounts;
  materialCounts: WorkReportImportCounts;
  canCommit: boolean;
}

export interface WorkReportImportResult {
  createdItems: number;
  updatedItems: number;
  createdMaterials: number;
  updatedMaterials: number;
  notSaved: number;
}

// ===== Dán từ Excel (03/12/2026) =====

/** ITEMS = dòng công việc (sheet tổ/kíp), MATERIALS = vật tư. */
export type WorkReportPasteKind = "ITEMS" | "MATERIALS";

/** Độ tin nhận dạng cột: HIGH chắc, LOW đoán theo thứ tự, EMPTY cột trống, USER người dùng chọn. */
export type WorkReportPasteConfidence = "HIGH" | "LOW" | "EMPTY" | "USER";

export interface WorkReportPasteRequest {
  workshopId: number;
  weekId: number;
  phase: WorkReportPhase;
  formId: number;
  kind: WorkReportPasteKind;
  /** Text clipboard (Tab giữa các cột). */
  text: string;
  /** Ghép cột người dùng chọn lại: phần tử i = số cột mẫu của cột dán i; null = bỏ qua. */
  mapping?: (number | null)[];
}

/** Cột mẫu ghép được: (1)…(18); cột ẩn 101 ID, 102 phiên bản dòng. */
export interface WorkReportPasteField {
  no: number;
  key: string;
  label: string;
}

export interface WorkReportPasteColumn {
  /** Thứ tự cột dán (0 = cột đầu). */
  index: number;
  fieldNo?: number | null;
  confidence: WorkReportPasteConfidence;
  reason?: string | null;
  sample?: string | null;
  header?: string | null;
}

export interface WorkReportPastePreview {
  kind: WorkReportPasteKind;
  formId: number;
  /** Dữ liệu xem trước như nhập file (kiểm tra lại / lưu qua paste/validate, paste/commit). */
  preview: WorkReportImportPreview;
  columns: WorkReportPasteColumn[];
  fields: WorkReportPasteField[];
  /** Có cột đoán chưa chắc → hiện dải "Cột dán → Cột mẫu". */
  needsColumnReview: boolean;
  warnings: string[];
}

// ===== Nhân sự tổ (vắng, có mặt so với nhân lực quy đổi) =====

/** 1 ngày: có mặt = quân số − vắng; quy đổi = phút ÷ công ngày (HC 450, KIP ≈ 352,49). */
export interface WorkAttendanceDay {
  /** yyyy-MM-dd */
  date: string;
  /** Ngày làm: KIP mọi ngày, HC thứ 2 → thứ 7. */
  isWorkday: boolean;
  absent: number;
  /** null khi chưa có quân số. */
  present?: number | null;
  minutes: number;
  manpower: number;
  isOverloaded: boolean;
}

/** Có mặt so với nhân lực quy đổi của 1 tổ/kíp (hoặc cả xưởng) trong 1 khoảng ngày. */
export interface WorkAttendance {
  /** Quân số; null = chưa có (tuần cũ) → không cảnh báo. */
  memberCount?: number | null;
  /** Lượt vắng trong các ngày làm. */
  absenceCount: number;
  workdayCount: number;
  averageAbsent: number;
  averagePresent?: number | null;
  /** Nhân lực quy đổi của khoảng. */
  manpower: number;
  /** Quy đổi > có mặt bình quân hoặc có ngày quy đổi > có mặt. */
  isOverloaded: boolean;
  days: WorkAttendanceDay[];
}

export interface WorkAttendanceMember {
  employeeId: number;
  empCode: string;
  fullName: string;
  levelName?: string | null;
  orgUnitName?: string | null;
  /** false = đã rời tổ/kíp nhưng có ngày vắng trong tuần. */
  isCurrentMember: boolean;
  /** yyyy-MM-dd */
  absentDates: string[];
}

export interface WorkAttendanceUnit {
  formId: number;
  unitId: number;
  orderLabel: string;
  unitName: string;
  laborType: LaborType;
  /** Tick / bỏ tick vắng được (quyền sửa báo cáo + báo cáo đang mở). */
  canEdit: boolean;
  status: FormPhaseStatus;
  members: WorkAttendanceMember[];
  /** Cả tuần. */
  attendance: WorkAttendance;
}

export interface WorkReportAttendanceSheet {
  workshopId: number;
  workshopName: string;
  title: string;
  week: WorkWeek;
  /** 7 ngày thứ 2 → Chủ nhật (yyyy-MM-dd). */
  dates: string[];
  units: WorkAttendanceUnit[];
  /** Cả xưởng (các tổ/kíp đang hiện). */
  total: WorkAttendance;
  /** Nhóm báo cáo theo cá nhân (KHTH): mỗi đơn vị 1 KS; ẩn dòng Vắng / Có mặt / Quy đổi, 1 người thì ẩn tên đơn vị. */
  isPersonal?: boolean;
}

export interface WorkAttendanceFilter {
  workshopId: number;
  weekId: number;
  /** Trống = mọi tổ/kíp xem được. */
  unitIds?: number[];
}

export interface SetWorkAbsenceRequest {
  employeeId: number;
  /** yyyy-MM-dd */
  date: string;
  isAbsent: boolean;
}
