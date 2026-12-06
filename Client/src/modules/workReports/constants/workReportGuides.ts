/**
 * Nội dung các bài hướng dẫn từng bước (AntD Tour) của Báo cáo tuần. Sửa câu chữ / ảnh ở đây, không cần đụng component.
 * - `target`: giá trị thuộc tính `data-tour` của phần tử được chỉ vào (GUIDE_TARGET); bỏ trống = hiện giữa màn hình.
 * - `image`: ảnh minh họa trong thư mục `public/` của Client (vd `public/guides/…` → `/guides/…`).
 */

/** Giá trị `data-tour` gắn trên các phần tử được hướng dẫn chỉ vào. */
export const GUIDE_TARGET = {
  /** Khung chọn xưởng / giai đoạn / tuần đầu trang. */
  toolbar: "wr-toolbar",
  /** Nút "Nhập Excel". */
  importButton: "wr-import",
  /** Nút "Tải file mẫu" trong hộp thoại nhập. */
  importTemplate: "wr-import-template",
  /** Ô tải file lên trong hộp thoại nhập. */
  importUpload: "wr-import-upload",
  /** Tiêu đề cột Trạng thái ở màn xem trước. */
  importStatus: "wr-import-status",
  /** Chú thích màu ô (tự tính / khác web / lỗi) ở màn xem trước. */
  importLegend: "wr-import-legend",
  /** Nút "Lưu" ở màn xem trước. */
  importSave: "wr-import-save",
  /** Nút "Dán từ Excel". */
  pasteButton: "wr-paste",
  /** Ô chọn tổ/kíp trong hộp thoại dán. */
  pasteForm: "wr-paste-form",
  /** Ô nội dung dán. */
  pasteText: "wr-paste-text",
  /** Nút "Xem trước" trong hộp thoại dán. */
  pastePreview: "wr-paste-preview",
  /** Dải chọn cột (Cột dán → Cột mẫu) ở màn xem trước của dán. */
  pasteColumns: "wr-paste-columns",
} as const;

export type GuideTarget = (typeof GUIDE_TARGET)[keyof typeof GUIDE_TARGET];

export interface GuideStep {
  title: string;
  description: string;
  target?: GuideTarget;
  placement?: "top" | "bottom" | "left" | "right";
  image?: string;
  /** Không tìm thấy phần tử lúc mở hướng dẫn thì bỏ bước (vd dải chọn cột chỉ hiện khi cần). */
  optional?: boolean;
}

/** Ảnh minh họa bài Nhập Excel (đặt file vào `client/public/guides/`). */
export const IMPORT_GUIDE_IMAGES = {
  /** Ảnh 1: sheet tổ/kíp có dòng mới. */
  sheet: "/guides/import-excel-sheet.png",
  //có dữ liệu mẫu: sheet1, tempCode, materials
  sheet1: "/guides/import-excel-sheet1.png",
  /** Ảnh 2: dòng ghi mã tạm (việc nhiều ngày). */
  tempCode: "/guides/import-excel-temp-code.png",
  /** Ảnh 3: sheet Vật tư. */
  materials: "/guides/import-excel-materials.png",
} as const;

/** Ảnh minh họa bài Dán từ Excel (đặt file vào `client/public/guides/`). */
export const PASTE_GUIDE_IMAGES = {
  /** Ảnh đang chọn + copy dòng trong file Excel. */
  copy: "/guides/paste-excel-copy.png",
} as const;
/**
 * Nhập Excel – phần 1: chuẩn bị + điền file (trên trang Báo cáo tuần và hộp thoại Nhập Excel).
 * Bước có index ≥ IMPORT_GUIDE_MODAL_FROM cần hộp thoại Nhập Excel đang mở (tour tự mở).
 */
export const IMPORT_GUIDE_INTRO: GuideStep[] = [
  {
    title: "Nhập Excel",
    description: "Nhập nhiều dòng và vật tư cùng lúc bằng file Excel.",
  },
  {
    title: "Chọn đúng nơi nhập",
    description: "File chỉ nhận đúng xưởng, tuần, giai đoạn đang chọn.",
    target: GUIDE_TARGET.toolbar,
    placement: "bottom",
  },
  {
    title: "Bắt đầu",
    description: "Bấm để mở chức năng nhập.",
    target: GUIDE_TARGET.importButton,
    placement: "bottom",
  },
  {
    title: "Tải file mẫu mới",
    description: "Luôn tải file mới ngay trước khi nhập.",
    target: GUIDE_TARGET.importTemplate,
    placement: "right",
  },
  {
    title: "Mỗi tổ/kíp một sheet",
    description: "Không đổi tên, xóa sheet hay xóa cột ẩn.",
    image: IMPORT_GUIDE_IMAGES.sheet,
  },
  {
    title: "Thêm dòng",
    description: "Ghi 1 ngày ở cột (7). Mã (4) để trống: tự sinh.",
    image: IMPORT_GUIDE_IMAGES.sheet1,
  },

  {
    title: "Vật tư",
    description: "Ghi mã CV của dòng cần gắn.",
    image: IMPORT_GUIDE_IMAGES.materials,
  },
  {
    title: "Tải file lên",
    description: "Điền xong, tải file lên đây để xem tiếp hướng dẫn.",
    target: GUIDE_TARGET.importUpload,
    placement: "right",
  },
];

/** Từ bước này (index) của phần 1 cần mở hộp thoại Nhập Excel. */
export const IMPORT_GUIDE_MODAL_FROM = 3;

/** Nhãn nút ở bước cuối phần 1 (sau đó người dùng tự tải file lên, tour chạy tiếp ở màn xem trước). */
export const IMPORT_GUIDE_INTRO_FINISH = "Tải file lên";

/** Nhập Excel – phần 2: màn xem trước (chạy khi màn xem trước mở sau phần 1). */
export const IMPORT_GUIDE_PREVIEW: GuideStep[] = [
  {
    title: "Trạng thái",
    description:
      "✔ hợp lệ · ✖ lỗi · ! xung đột · – bỏ qua. Rê chuột xem lý do.",
    target: GUIDE_TARGET.importStatus,
    placement: "left",
  },
  {
    title: "Sửa tại chỗ",
    description: "Đỏ: lỗi, sửa ngay. Xanh: khác web. Tự kiểm tra lại.",
    target: GUIDE_TARGET.importLegend,
    placement: "bottom",
  },
  {
    title: "Lưu",
    description: "Lưu tất cả hoặc không lưu gì. Nhập lại không bị trùng.",
    target: GUIDE_TARGET.importSave,
    placement: "top",
  },
];

/** Dán từ Excel – phần 1: nút + hộp thoại dán. Bước có index ≥ PASTE_GUIDE_MODAL_FROM cần hộp thoại dán đang mở. */
export const PASTE_GUIDE_INTRO: GuideStep[] = [
  {
    title: "Dán từ Excel",
    description: "Copy dòng từ file mẫu, dán thẳng vào 1 tổ/kíp.",
    image: PASTE_GUIDE_IMAGES.copy,
  },
  {
    title: "Bắt đầu",
    description: "Bấm để mở ô dán (Bảng công việc hoặc Vật tư).",
    target: GUIDE_TARGET.pasteButton,
    placement: "bottom",
  },
  {
    title: "Chọn tổ/kíp",
    description: "Mỗi lần dán vào 1 tổ/kíp.",
    target: GUIDE_TARGET.pasteForm,
    placement: "bottom",
  },
  {
    title: "Dán nội dung",
    description:
      "Copy ở file mẫu (Ctrl+C), dán vào đây (Ctrl+V). Kèm tiêu đề cột càng tốt.",
    target: GUIDE_TARGET.pasteText,
    placement: "right",
  },
  {
    title: "Xem trước",
    description: "Bấm Xem trước. Hướng dẫn tiếp ở màn xem trước.",
    target: GUIDE_TARGET.pastePreview,
    placement: "top",
  },
];

/** Từ bước này (index) của phần 1 cần mở hộp thoại dán. */
export const PASTE_GUIDE_MODAL_FROM = 2;

/** Nhãn nút ở bước cuối phần 1 dán. */
export const PASTE_GUIDE_INTRO_FINISH = "Đã hiểu";

/** Dán từ Excel – phần 2: màn xem trước của dán. */
export const PASTE_GUIDE_PREVIEW: GuideStep[] = [
  {
    title: "Kiểm tra cột",
    description: "Web tự nhận cột. Cột sai thì chọn lại ở đây.",
    target: GUIDE_TARGET.pasteColumns,
    placement: "bottom",
    optional: true,
  },
  {
    title: "Trạng thái",
    description:
      "✔ hợp lệ · ✖ lỗi · ! xung đột · – bỏ qua. Rê chuột xem lý do.",
    target: GUIDE_TARGET.importStatus,
    placement: "left",
  },
  {
    title: "Sửa tại chỗ",
    description: "Đỏ: lỗi, sửa ngay. Xanh: khác web. Tự kiểm tra lại.",
    target: GUIDE_TARGET.importLegend,
    placement: "bottom",
  },
  {
    title: "Lưu",
    description: "Trùng mã công việc: sửa dòng có sẵn, còn lại thêm mới.",
    target: GUIDE_TARGET.importSave,
    placement: "top",
  },
];
