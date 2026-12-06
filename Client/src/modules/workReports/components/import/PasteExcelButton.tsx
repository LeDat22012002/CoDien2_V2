import { SnippetsOutlined } from "@ant-design/icons";
import { Alert, Button, Input, Modal, Select, Tooltip, Typography } from "antd";
import { useEffect, useState } from "react";
import { LoadingOverlay } from "@/shared/components/LoadingOverlay";
import { notify } from "@/shared/utils/notify";
import { ImportPreviewModal } from "@/modules/workReports/components/import/ImportPreviewModal";
import { useWorkReportGuide } from "@/modules/workReports/components/guide/WorkReportGuide";
import { GUIDE_TARGET } from "@/modules/workReports/constants/workReportGuides";
import { usePreviewWorkReportPaste } from "@/modules/workReports/hooks/useWorkReportQueries";
import type {
  WeeklyForm,
  WorkReportPasteKind,
  WorkReportPastePreview,
  WorkReportPhase,
} from "@/modules/workReports/types/workReports";

interface PasteExcelButtonProps {
  workshopId: number;
  weekId: number;
  phase: WorkReportPhase;
  /** ITEMS ở tab Bảng công việc, MATERIALS ở tab Vật tư. */
  kind: WorkReportPasteKind;
  /** Tổ/kíp của xưởng trong tuần (lấy từ lưới); chỉ tổ/kíp đang thêm / sửa được mới chọn được. */
  forms: WeeklyForm[];
  /** Tổ/kíp chọn sẵn (vd đang lọc đúng 1 tổ/kíp). */
  defaultFormId?: number;
}

/** Lần dán đang xem trước: nội dung dán giữ lại để đọc lại khi người dùng chọn lại cột. */
interface PasteSession {
  formId: number;
  text: string;
  result: WorkReportPastePreview;
  /** Đổi mỗi lần đọc (dán mới / chọn lại cột): dựng lại màn xem trước với dữ liệu mới. */
  key: number;
}

/**
 * Nút "Dán từ Excel" (03/12/2026): chọn 1 tổ/kíp → dán (Ctrl+V) các dòng copy từ file mẫu (có / không kèm tiêu đề, dòng
 * tổ/kíp, dòng đầu mục) → Server nhận dạng dòng + cột → màn xem trước như nhập file (sửa ô, kiểm tra lại, Bỏ qua) →
 * Lưu 1 transaction. Trùng mã công việc (vật tư: mã CV + mã VT) = sửa dòng có sẵn, còn lại thêm mới.
 * Hiện khi có tổ/kíp đang thêm / sửa được; Server kiểm tra lại quyền từng tổ/kíp.
 */
export const PasteExcelButton = ({
  workshopId,
  weekId,
  phase,
  kind,
  forms,
  defaultFormId,
}: PasteExcelButtonProps) => {
  const editableForms = forms.filter(
    (form) => form.canCreate || form.canUpdate,
  );
  const [open, setOpen] = useState(false);
  const [formId, setFormId] = useState<number>();
  const [text, setText] = useState("");
  const [session, setSession] = useState<PasteSession>();
  const previewMutation = usePreviewWorkReportPaste();
  const kindText = kind === "MATERIALS" ? "vật tư" : "công việc";

  // Hướng dẫn "Dán từ Excel": tour mở / đóng hộp thoại dán ở các bước chỉ vào bên trong
  const guideModalOpen = useWorkReportGuide().modalOpenFor("paste-excel");
  useEffect(() => {
    if (guideModalOpen === true) openInput();
    if (guideModalOpen === false) setOpen(false);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [guideModalOpen]);

  if (editableForms.length === 0) return null;

  function openInput() {
    // Chọn sẵn: tổ/kíp đang lọc, hoặc tổ/kíp duy nhất sửa được
    setFormId(
      editableForms.find((form) => form.formId === defaultFormId)?.formId ??
        (editableForms.length === 1 ? editableForms[0].formId : formId),
    );
    setText("");
    setOpen(true);
  }

  const read = async (
    target: { formId: number; text: string },
    mapping?: (number | null)[],
  ) => {
    try {
      const result = await previewMutation.mutateAsync({
        workshopId,
        weekId,
        phase,
        kind,
        formId: target.formId,
        text: target.text,
        mapping,
      });
      setSession((current) => ({
        ...target,
        result,
        key: (current?.key ?? 0) + 1,
      }));
      setOpen(false);
    } catch (error) {
      notify.apiError(error);
    }
  };

  return (
    <>
      <Tooltip title={`Dán các dòng ${kindText} copy từ file Excel mẫu`}>
        <Button
          icon={<SnippetsOutlined />}
          onClick={openInput}
          data-tour={GUIDE_TARGET.pasteButton}
        >
          <span className="max-sm:hidden">Dán từ Excel</span>
        </Button>
      </Tooltip>

      <Modal
        open={open}
        title={`Dán ${kindText} từ Excel – ${phase === "PLAN" ? "kế hoạch" : "báo cáo"}`}
        width={760}
        onCancel={() => setOpen(false)}
        destroyOnHidden
        footer={
          <div className="flex justify-end gap-2">
            <Button onClick={() => setOpen(false)}>Đóng</Button>
            <Button
              type="primary"
              data-tour={GUIDE_TARGET.pastePreview}
              disabled={!formId || !text.trim()}
              loading={previewMutation.isPending}
              onClick={() => formId && void read({ formId, text })}
            >
              Xem trước
            </Button>
          </div>
        }
      >
        <div className="flex flex-col gap-3">
          <div
            className="flex flex-col gap-1"
            data-tour={GUIDE_TARGET.pasteForm}
          >
            <Typography.Text strong>Tổ/kíp</Typography.Text>
            <Select<number>
              aria-label="Tổ/kíp dán vào"
              placeholder="Chọn tổ/kíp"
              value={formId}
              onChange={setFormId}
              options={editableForms.map((form) => ({
                value: form.formId,
                label: `${form.orderLabel}. ${form.unitName}`,
              }))}
              showSearch
              optionFilterProp="label"
            />
          </div>
          <div
            className="flex flex-col gap-1"
            data-tour={GUIDE_TARGET.pasteText}
          >
            <Typography.Text strong>Nội dung dán</Typography.Text>
            <Input.TextArea
              aria-label="Nội dung dán từ Excel"
              autoFocus
              rows={10}
              value={text}
              onChange={(event) => setText(event.target.value)}
              // placeholder="Bôi đen các dòng trong file Excel → Ctrl+C → bấm vào đây → Ctrl+V"
              className="font-mono text-xs!"
              // Không xuống dòng tự động: giữ cột Tab dễ nhìn
              wrap="off"
            />
            {text.trim() && (
              <Typography.Text type="secondary" className="text-xs">
                {text.trim().split(/\r?\n/).length} dòng ·{" "}
                {Math.max(
                  ...text
                    .trim()
                    .split(/\r?\n/)
                    .map((line) => line.split("\t").length),
                )}{" "}
                cột
              </Typography.Text>
            )}
          </div>
          <Alert
            type="info"
            showIcon
            title={
              <ul className="m-0 list-disc ps-4 text-sm">
                <li>
                  Copy từ <b>file mẫu</b> của đúng tuần + xưởng + tab (Bảng công
                  việc / Vật tư) → Ctrl+C → Ctrl+V vào ô trên.
                </li>
              </ul>
            }
          />
        </div>
      </Modal>

      <LoadingOverlay
        show={previewMutation.isPending}
        message="Đang đọc dữ liệu dán..."
      />

      {session && (
        <ImportPreviewModal
          key={session.key}
          preview={session.result.preview}
          onClose={() => setSession(undefined)}
          paste={{
            kind: session.result.kind,
            columns: session.result.columns,
            fields: session.result.fields,
            needsColumnReview: session.result.needsColumnReview,
            warnings: session.result.warnings,
            remapping: previewMutation.isPending,
            // Chọn lại cột: đọc lại nội dung dán theo cách ghép mới (các ô đã sửa ở màn xem trước bị thay)
            onRemap: (mapping) =>
              void read(
                { formId: session.formId, text: session.text },
                mapping,
              ),
          }}
        />
      )}
    </>
  );
};
