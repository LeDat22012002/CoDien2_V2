import {
  Children,
  createContext,
  isValidElement,
  startTransition,
  useCallback,
  useContext,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type HTMLAttributes,
} from "react";
import { CollapsibleCell } from "@/modules/workReports/components/collapsible/CollapsibleCell";

/**
 * Bảng công việc nhiều dòng (06/12/2026): chỉ vẽ các dòng đang nằm trong vùng nhìn thấy của thân bảng (± một khoảng
 * đệm), phần trên / dưới thay bằng 1 dòng trống cao đúng bằng các dòng không vẽ → thanh cuộn vẫn đủ dài, kéo tới đâu
 * vẽ tới đó. Vẫn là bảng &lt;table&gt; như cũ (ô ghim trái/phải, gộp ô dòng tiêu đề, hiệu ứng thu/mở, màu dòng giữ nguyên),
 * khác chế độ virtual của AntD (đổi sang &lt;div&gt;).
 * - Xưởng ít dòng (≤ WINDOW_MIN_ROWS): vẽ hết như trước.
 * - Chiều cao dòng: đo dòng đã vẽ (lưu theo key); dòng chưa vẽ ước lượng = trung bình dòng đã đo (dòng đang thu gọn ≈ 0).
 * - Ctrl+F của trình duyệt chỉ tìm trong dòng đang vẽ (lọc cột (3), (5), (10) vẫn lọc đủ).
 */

/** Từ số dòng này trở lên mới chỉ vẽ phần nhìn thấy. */
export const WINDOW_MIN_ROWS = 150;
/** Vẽ thêm phía trên / dưới vùng nhìn thấy (px) để cuộn nhanh không thấy trống. */
const OVERSCAN_PX = 1200;
/** Cuộn quá ngần này (px) so với lần tính trước mới tính lại dòng cần vẽ (đỡ vẽ lại mỗi lần cuộn 1 chút). */
const RECALC_STEP_PX = 400;
/** Dòng thu gọn đo được không quá ngần này (px) coi như đã co xong. */
const COLLAPSED_HEIGHT_PX = 2;
/** Cao ước lượng khi chưa đo được dòng nào (dòng 1 hàng chữ, bảng size small). */
const DEFAULT_ROW_HEIGHT = 40;

interface WindowPadding {
  top: number;
  bottom: number;
}

const WindowPaddingContext = createContext<WindowPadding>({
  top: 0,
  bottom: 0,
});

/** Dòng trống giữ chỗ cho các dòng không vẽ (không viền, không bấm được, trình đọc màn hình bỏ qua). */
const SpacerRow = ({
  height,
  columnCount,
}: {
  height: number;
  columnCount: number;
}) =>
  height > 0 ? (
    <tr aria-hidden className="pointer-events-none">
      <td
        colSpan={columnCount}
        style={{ height, padding: 0, border: 0, background: "transparent" }}
      />
    </tr>
  ) : null;

/** &lt;tbody&gt; của bảng: dòng giữ chỗ trên + các dòng đang vẽ + dòng giữ chỗ dưới. */
const WindowedBodyWrapper = ({
  children,
  ...rest
}: HTMLAttributes<HTMLTableSectionElement>) => {
  const padding = useContext(WindowPaddingContext);
  // Dòng đo độ rộng cột của AntD (measure row) phải đứng đầu: dòng giữ chỗ đứng trước sẽ làm lệch cột thân / tiêu đề
  const [first, ...others] = Children.toArray(children);
  const hasMeasureRow =
    isValidElement<{ onColumnResize?: unknown; columnsKey?: unknown[] }>(
      first,
    ) && "onColumnResize" in first.props;
  // colSpan đúng số cột (không dùng số lớn: bảng table-layout fixed sẽ tạo cột ảo ăn mất phần giãn rộng của cột thật)
  const columnCount = hasMeasureRow ? (first.props.columnsKey?.length ?? 1) : 1;
  return (
    <tbody {...rest}>
      {hasMeasureRow && first}
      <SpacerRow height={padding.top} columnCount={columnCount} />
      {hasMeasureRow ? others : children}
      <SpacerRow height={padding.bottom} columnCount={columnCount} />
    </tbody>
  );
};

/**
 * components của Table bảng công việc: ô có hiệu ứng thu/mở (như COLLAPSIBLE_TABLE_COMPONENTS) + thân bảng có dòng
 * giữ chỗ. Hằng số ngoài component để Table không dựng lại.
 */
export const WINDOWED_TABLE_COMPONENTS = {
  body: { cell: CollapsibleCell, wrapper: WindowedBodyWrapper },
};

/** Bọc quanh &lt;Table&gt; để thân bảng biết cao dòng giữ chỗ. */
export const WindowPaddingProvider = WindowPaddingContext.Provider;

interface Viewport {
  scrollTop: number;
  clientHeight: number;
}

/**
 * Chọn các dòng cần vẽ theo vị trí cuộn của thân bảng (.ant-table-body bên trong phần tử gắn ref trả về). Bọc Table
 * bằng <div ref={windowed.ref} className="contents"> (display: contents nên không đổi bố cục).
 * scrollY: chiều cao thân bảng đang truyền cho Table (đổi thì tìm lại phần tử cuộn).
 */
export const useWindowedRows = <
  TRow extends { key: string; collapsed: boolean },
>(
  rows: TRow[],
  scrollY: number | undefined,
  /**
   * Giá trị ngoài dòng mà ô bảng dùng khi vẽ (vd đang lưu, dòng đang sửa). Lần vẽ mà rows và cellDeps không đổi (chỉ
   * vì cuộn / đo cao dòng / mở hộp thoại…): ô của dòng đã vẽ giữ nguyên, chỉ vẽ dòng mới vào vùng nhìn → cuộn mượt.
   */
  cellDeps: readonly unknown[],
) => {
  const containerRef = useRef<HTMLDivElement>(null);
  const active = rows.length > WINDOW_MIN_ROWS;

  // Lần vẽ này có phải chỉ do cuộn (dữ liệu dòng + cellDeps như lần trước)?
  const lastInputRef = useRef<{ rows: TRow[]; deps: readonly unknown[] }>(
    undefined,
  );
  const sameInputRef = useRef(false);
  const last = lastInputRef.current;
  sameInputRef.current =
    active &&
    last !== undefined &&
    last.rows === rows &&
    last.deps.length === cellDeps.length &&
    last.deps.every((value, index) => Object.is(value, cellDeps[index]));
  useEffect(() => {
    lastInputRef.current = { rows, deps: cellDeps };
  });
  /** Gắn vào mọi cột lá (withCellMemo): ô chỉ vẽ lại khi dòng đổi hoặc lần vẽ không phải chỉ do cuộn. */
  const shouldCellUpdate = useCallback(
    (record: TRow, previous: TRow) =>
      !sameInputRef.current || record !== previous,
    [],
  );
  const heightsRef = useRef(new Map<string, number>());
  /** Key các dòng đang có trên trang (lần đo gần nhất). */
  const renderedRef = useRef(new Set<string>());
  const [measureVersion, setMeasureVersion] = useState(0);
  const [viewport, setViewport] = useState<Viewport>({
    scrollTop: 0,
    clientHeight: 0,
  });
  /** Vị trí cuộn của lần vẽ đã lên màn hình (vùng dòng đang có quanh vị trí này ± OVERSCAN_PX). */
  const shownViewportRef = useRef<Viewport>(viewport);
  /** Vị trí cuộn của lần yêu cầu vẽ gần nhất (có thể đang chờ vẽ). */
  const requestedViewportRef = useRef<Viewport>(viewport);
  useEffect(() => {
    shownViewportRef.current = viewport;
  }, [viewport]);

  const bodyOf = useCallback(
    () =>
      containerRef.current?.querySelector<HTMLElement>(".ant-table-body") ??
      null,
    [containerRef],
  );

  /** Đo cao các dòng đang vẽ; có dòng đổi cao thì tính lại. Bảng đang ẩn (tab khác) thì không đo. */
  const measure = useCallback(() => {
    const body = bodyOf();
    if (!body || body.clientHeight === 0) return;
    let changed = false;
    const rendered = new Set<string>();
    body
      .querySelectorAll<HTMLTableRowElement>("tbody > tr[data-row-key]")
      .forEach((tr) => {
        const key = tr.dataset.rowKey;
        if (!key) return;
        rendered.add(key);
        const height = tr.offsetHeight;
        if (heightsRef.current.get(key) !== height) {
          heightsRef.current.set(key, height);
          changed = true;
        }
      });
    renderedRef.current = rendered;
    // Không chặn cuộn: React vẽ lại khi rảnh (vùng đệm đủ lớn nên không thấy trống)
    if (changed)
      startTransition(() => setMeasureVersion((version) => version + 1));
  }, [bodyOf]);

  // Theo dõi cuộn + đổi kích thước thân bảng
  useEffect(() => {
    if (!active) return;
    const body = bodyOf();
    if (!body) return;
    let frame = 0;
    const update = () => {
      frame = 0;
      if (body.clientHeight === 0) return;
      const next = {
        scrollTop: body.scrollTop,
        clientHeight: body.clientHeight,
      };
      // So với lần đã yêu cầu vẽ (kể cả đang chờ vẽ): chưa cuộn đủ xa thì thôi, không yêu cầu dồn dập
      const requested = requestedViewportRef.current;
      if (
        Math.abs(requested.scrollTop - next.scrollTop) < RECALC_STEP_PX &&
        requested.clientHeight === next.clientHeight
      )
        return;
      requestedViewportRef.current = next;
      // Cuộn bình thường: vẽ dòng mới khi rảnh (không chặn cuộn). Cuộn quá nhanh, phần đã vẽ sắp hết (so với lần vẽ đã
      // lên màn hình): vẽ ngay để không lộ khoảng trống.
      const shown = shownViewportRef.current;
      if (Math.abs(shown.scrollTop - next.scrollTop) > OVERSCAN_PX * 0.75)
        setViewport(next);
      else startTransition(() => setViewport(next));
    };
    const schedule = () => {
      if (!frame) frame = requestAnimationFrame(update);
    };
    update();
    body.addEventListener("scroll", schedule, { passive: true });
    // Cao dòng đổi không qua React (hiệu ứng thu/mở chạy xong, chữ xuống dòng khi đổi cỡ cột…): đo lại
    const tbody = body.querySelector("tbody");
    const observer = new ResizeObserver(() => {
      schedule();
      measure();
    });
    observer.observe(body);
    if (tbody) observer.observe(tbody);
    return () => {
      body.removeEventListener("scroll", schedule);
      observer.disconnect();
      if (frame) cancelAnimationFrame(frame);
    };
  }, [active, bodyOf, measure, scrollY]);

  // Sau mỗi lần vẽ: đo các dòng vừa vẽ
  useLayoutEffect(() => {
    if (active) measure();
  });

  return useMemo(() => {
    if (!active) {
      return {
        rows,
        padding: { top: 0, bottom: 0 },
        ref: containerRef,
        shouldCellUpdate: undefined,
      };
    }
    const heights = heightsRef.current;
    let measuredSum = 0;
    let measuredCount = 0;
    heights.forEach((height) => {
      if (height > COLLAPSED_HEIGHT_PX) {
        measuredSum += height;
        measuredCount += 1;
      }
    });
    const average = measuredCount
      ? measuredSum / measuredCount
      : DEFAULT_ROW_HEIGHT;
    // Dòng thu gọn: chỉ còn vẽ khi đang có trên trang và chưa co xong (đang chạy hiệu ứng); còn lại bỏ hẳn, cao 0
    // (thu gọn cả tổ không phải vẽ lại cả trăm dòng).
    const isShrinking = (row: TRow) =>
      renderedRef.current.has(row.key) &&
      (heights.get(row.key) ?? 0) > COLLAPSED_HEIGHT_PX;
    const visibleRows = rows.filter(
      (row) => !row.collapsed || isShrinking(row),
    );
    const heightOf = (row: TRow) => {
      if (row.collapsed) return isShrinking(row) ? heights.get(row.key)! : 0;
      const height = heights.get(row.key);
      // Dòng mở lại (lần đo trước đang thu gọn ≈ 0) hoặc chưa đo: ước lượng
      return height !== undefined && height > COLLAPSED_HEIGHT_PX
        ? height
        : average;
    };

    const from = Math.max(viewport.scrollTop - OVERSCAN_PX, 0);
    const to =
      viewport.scrollTop +
      Math.max(viewport.clientHeight, DEFAULT_ROW_HEIGHT * 10) +
      OVERSCAN_PX;
    let offset = 0;
    let start = -1;
    let end = visibleRows.length - 1;
    let top = 0;
    for (let index = 0; index < visibleRows.length; index += 1) {
      const height = heightOf(visibleRows[index]);
      if (start < 0 && offset + height >= from) {
        start = index;
        top = offset;
      }
      if (start >= 0 && offset > to) {
        end = index - 1;
        break;
      }
      offset += height;
    }
    if (start < 0) {
      // Cuộn quá cuối (danh sách vừa ngắn lại): vẽ phần cuối
      start = Math.max(visibleRows.length - 1, 0);
      top = visibleRows.length
        ? Math.max(offset - heightOf(visibleRows[start]), 0)
        : 0;
    }
    let bottom = 0;
    for (let index = end + 1; index < visibleRows.length; index += 1) {
      bottom += heightOf(visibleRows[index]);
    }
    return {
      rows: visibleRows.slice(start, end + 1),
      padding: { top: Math.round(top), bottom: Math.round(bottom) },
      ref: containerRef,
      shouldCellUpdate,
    };
    // measureVersion: cao dòng (ref) vừa đo lại
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [active, rows, viewport, measureVersion, shouldCellUpdate]);
};

/**
 * Gắn shouldCellUpdate vào mọi cột lá (kể cả cột con trong nhóm cột). Không có shouldCellUpdate (bảng ít dòng): giữ
 * nguyên cột.
 */
export const withCellMemo = <TRow, TColumn extends object>(
  columns: TColumn[],
  shouldCellUpdate: ((record: TRow, previous: TRow) => boolean) | undefined,
): TColumn[] =>
  shouldCellUpdate
    ? columns.map((column) =>
        "children" in column && Array.isArray(column.children)
          ? {
              ...column,
              children: withCellMemo(column.children, shouldCellUpdate),
            }
          : { ...column, shouldCellUpdate },
      )
    : columns;
