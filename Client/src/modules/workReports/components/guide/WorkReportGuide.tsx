import { QuestionCircleOutlined } from "@ant-design/icons";
import { Button, Dropdown, Tour, type TourProps } from "antd";
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import {
  IMPORT_GUIDE_INTRO,
  IMPORT_GUIDE_INTRO_FINISH,
  IMPORT_GUIDE_MODAL_FROM,
  IMPORT_GUIDE_PREVIEW,
  PASTE_GUIDE_INTRO,
  PASTE_GUIDE_INTRO_FINISH,
  PASTE_GUIDE_MODAL_FROM,
  PASTE_GUIDE_PREVIEW,
  type GuideStep,
  type GuideTarget,
} from "@/modules/workReports/constants/workReportGuides";

/**
 * Hướng dẫn từng bước (AntD Tour) của Báo cáo tuần (06/12/2026). Mỗi bài gồm 2 phần:
 * 1. Trên trang + hộp thoại của chức năng (tour tự mở hộp thoại từ bước `modalFrom`); hết phần 1 người dùng tự thao tác
 *    (tải file lên / bấm Xem trước).
 * 2. Màn xem trước (ImportPreviewModal tự chạy khi `previewPendingFor(bài)`).
 * Phần tử được chỉ vào gắn thuộc tính `data-tour` (GUIDE_TARGET); không tìm thấy thì bước hiện giữa màn hình.
 */

/** Bài hướng dẫn đang có. */
export type WorkReportGuideKey = "import-excel" | "paste-excel";

interface GuideDefinition {
  label: string;
  intro: GuideStep[];
  /** Từ bước này (index) của phần 1 cần mở hộp thoại của chức năng. */
  modalFrom: number;
  introFinish: string;
  preview: GuideStep[];
}

export const WORK_REPORT_GUIDES: Record<WorkReportGuideKey, GuideDefinition> = {
  "import-excel": {
    label: "Nhập Excel",
    intro: IMPORT_GUIDE_INTRO,
    modalFrom: IMPORT_GUIDE_MODAL_FROM,
    introFinish: IMPORT_GUIDE_INTRO_FINISH,
    preview: IMPORT_GUIDE_PREVIEW,
  },
  "paste-excel": {
    label: "Dán từ Excel",
    intro: PASTE_GUIDE_INTRO,
    modalFrom: PASTE_GUIDE_MODAL_FROM,
    introFinish: PASTE_GUIDE_INTRO_FINISH,
    preview: PASTE_GUIDE_PREVIEW,
  },
};

/** none | intro (phần 1 đang chạy) | preview (chờ / đang chạy phần 2 ở màn xem trước). */
type GuideStage = "none" | "intro" | "preview";

interface WorkReportGuideValue {
  /** Bắt đầu 1 bài hướng dẫn. */
  start: (key: WorkReportGuideKey) => void;
  /** Tour yêu cầu hộp thoại của chức năng mở (true) / đóng (false); null = không điều khiển. */
  modalOpenFor: (key: WorkReportGuideKey) => boolean | null;
  /** Bài đang chờ / đang chạy phần màn xem trước. */
  previewPendingFor: (key: WorkReportGuideKey) => boolean;
  /** Màn xem trước báo đã chạy xong (hoặc người dùng đóng) phần 2. */
  finishPreview: () => void;
}

const NOOP_GUIDE: WorkReportGuideValue = {
  start: () => undefined,
  modalOpenFor: () => null,
  previewPendingFor: () => false,
  finishPreview: () => undefined,
};

const WorkReportGuideContext = createContext<WorkReportGuideValue>(NOOP_GUIDE);

/** Dùng ở các thành phần có bước hướng dẫn; ngoài Provider (vd trang công khai) thì không làm gì. */
export const useWorkReportGuide = () => useContext(WorkReportGuideContext);

/** Thời gian chờ hộp thoại mở / bảng vẽ xong trước khi chỉ vào phần tử bên trong (ms). */
const WAIT_RENDER_MS = 350;

/** Phần tử có `data-tour` đang hiện trên trang (bỏ qua bản ẩn, vd bảng ở tab đang đóng). */
export const findGuideTarget = (target: GuideTarget): HTMLElement | null => {
  const elements = document.querySelectorAll<HTMLElement>(
    `[data-tour="${target}"]`,
  );
  for (const element of elements) {
    if (element.offsetParent !== null) return element;
  }
  return null;
};

/** Ảnh minh họa của bước; ảnh chưa có (chưa chép vào public/guides) thì ẩn đi. */
const GuideImage = ({ src }: { src: string }) => (
  <img
    src={src}
    alt=""
    className="max-h-72 w-full rounded object-contain"
    onError={(event) => {
      event.currentTarget.style.display = "none";
    }}
  />
);

/**
 * Đổi bước nội dung → bước của AntD Tour. Bước `optional` mà không tìm thấy phần tử lúc gọi thì bỏ (gọi ngay trước khi
 * mở tour).
 */
export const toTourSteps = (
  steps: GuideStep[],
  lastButtonText?: string,
): TourProps["steps"] => {
  const shown = steps.filter(
    (step) => !step.optional || !step.target || findGuideTarget(step.target),
  );
  return shown.map((step, index) => ({
    title: step.title,
    description: step.description,
    cover: step.image ? <GuideImage src={step.image} /> : undefined,
    placement: step.placement,
    // Không tìm thấy phần tử (vd chưa có quyền / chưa hiện) → bước hiện giữa màn hình
    target: step.target
      ? () => findGuideTarget(step.target!) as HTMLElement
      : null,
    nextButtonProps:
      index === shown.length - 1 && lastButtonText
        ? { children: lastButtonText }
        : undefined,
  }));
};

export const WorkReportGuideProvider = ({
  children,
}: {
  children: ReactNode;
}) => {
  const [guideKey, setGuideKey] = useState<WorkReportGuideKey | null>(null);
  const [stage, setStage] = useState<GuideStage>("none");
  const [current, setCurrent] = useState(0);
  const [modalOpen, setModalOpen] = useState<boolean | null>(null);
  const timerRef = useRef<number>(undefined);

  useEffect(() => () => window.clearTimeout(timerRef.current), []);

  const guide = guideKey ? WORK_REPORT_GUIDES[guideKey] : undefined;

  const start = useCallback((key: WorkReportGuideKey) => {
    window.clearTimeout(timerRef.current);
    setGuideKey(key);
    setModalOpen(false);
    setCurrent(0);
    setStage("intro");
  }, []);

  /** Đổi bước phần 1: bước trong hộp thoại thì mở hộp thoại trước, chờ vẽ xong rồi mới chỉ vào. */
  const goTo = useCallback(
    (next: number) => {
      if (!guide) return;
      window.clearTimeout(timerRef.current);
      const needsModal = next >= guide.modalFrom;
      const modalShown = modalOpen === true;
      setModalOpen(needsModal);
      if (needsModal && !modalShown) {
        timerRef.current = window.setTimeout(
          () => setCurrent(next),
          WAIT_RENDER_MS,
        );
      } else {
        setCurrent(next);
      }
    },
    [guide, modalOpen],
  );

  const closeIntro = useCallback(() => {
    window.clearTimeout(timerRef.current);
    setStage("none");
    setModalOpen(null);
  }, []);

  // Hết phần 1: giữ hộp thoại mở để người dùng thao tác; màn xem trước mở thì chạy phần 2
  const finishIntro = useCallback(() => {
    setStage("preview");
    setModalOpen(null);
  }, []);

  const finishPreview = useCallback(() => setStage("none"), []);

  const steps = useMemo(
    () => (guide ? toTourSteps(guide.intro, guide.introFinish) : []),
    [guide],
  );

  const value = useMemo<WorkReportGuideValue>(
    () => ({
      start,
      modalOpenFor: (key) => (key === guideKey ? modalOpen : null),
      previewPendingFor: (key) => key === guideKey && stage === "preview",
      finishPreview,
    }),
    [start, guideKey, modalOpen, stage, finishPreview],
  );

  return (
    <WorkReportGuideContext.Provider value={value}>
      {children}
      <Tour
        open={stage === "intro" && !!guide}
        current={current}
        onChange={goTo}
        onClose={closeIntro}
        onFinish={finishIntro}
        steps={steps}
      />
    </WorkReportGuideContext.Provider>
  );
};

/** Nút "Hướng dẫn" đầu trang: chọn bài hướng dẫn (chỉ bài dùng được ở màn đang xem). Không có bài nào thì ẩn. */
export const WorkReportGuideButton = ({
  available,
}: {
  available: Partial<Record<WorkReportGuideKey, boolean>>;
}) => {
  const { start } = useWorkReportGuide();
  const items = (Object.keys(WORK_REPORT_GUIDES) as WorkReportGuideKey[])
    .filter((key) => available[key])
    .map((key) => ({ key, label: WORK_REPORT_GUIDES[key].label }));

  if (items.length === 0) return null;

  return (
    <Dropdown
      trigger={["click"]}
      menu={{
        items,
        onClick: ({ key }) => start(key as WorkReportGuideKey),
      }}
    >
      <Button icon={<QuestionCircleOutlined />}>Hướng dẫn</Button>
    </Dropdown>
  );
};
