# BÀN GIAO – TIẾP TỤC MODULE BÁO CÁO CÔNG VIỆC TUẦN (WorkReports)

> **Claude ở phiên mới: đọc file này ĐẦU TIÊN**, rồi:
>
> 1. `Docs/TONG_KET_BAO_CAO_TUAN.md` — chức năng, file, luồng, công thức, quyền, API **hiện tại** (nguồn sự thật).
> 2. `server/CLAUDE.md`, `client/CLAUDE.md` — quy ước code.
> 3. `Docs/HUONG_DAN_BAO_CAO_TUAN.md` — chỉ khi cần biết **vì sao** một quy tắc như vậy (lịch sử quyết định, nhật ký).
>
> File này ghi: cách người dùng muốn làm việc, bài học đã gặp, việc tiếp theo. Cập nhật mục 2 và 5 khi xong một phần.

---

## 1. Dự án trong 1 phút

- Phần mềm nội bộ Nhà máy Cơ điện 2. Server **.NET 8 + EF Core + SQL Server** (modular monolith), Client **React +
  TypeScript + AntD 6 + Tailwind + React Query**. Chạy trên **IIS máy Windows 11 Pro** (giới hạn 10 request đồng thời).
- Module **WorkReports** thay 2 file Excel hằng tuần của mỗi xưởng (kế hoạch tuần tới, báo cáo tuần đã làm) bằng bảng
  nhập trên web; mỗi tổ/kíp 1 form; kỹ sư phụ trách nhập; quản đốc / đội trưởng xem, cấu hình; BGĐ xem trang công khai.

## 2. Trạng thái (06/12/2026)

- **Mọi chức năng trong TONG_KET mục 2 đã chạy trên web thật**, người dùng xác nhận "đã xong hết, web chạy ổn".
- Chưa làm: GĐ 3 (lịch sử thay đổi từng ô, ghi thời điểm khóa, cảnh báo trước hạn trên web).
- Realtime (SignalR) **đang tắt** ở Client vì giới hạn IIS (TONG_KET 10.1).

## 3. Cách người dùng muốn làm việc (BẮT BUỘC theo)

- **Trả lời bằng tiếng Việt**, ngắn gọn, có bảng khi nhiều mục.
- **Phân tích → đề xuất → người dùng chốt → mới code.**
  - "phân tích", "chưa code", "ko code phân tích trước", "đưa phương án" → **chỉ phân tích**, không viết code, không gửi file.
  - "chỉ chỗ sửa" / "tôi tự sửa" → chỉ đưa vị trí + đoạn cũ → đoạn mới; người dùng tự sửa (thường là câu chữ).
  - "bắt đầu", "code cho tôi", "sửa", "gửi file hoàn thiện", "làm cách N" → mới code.
  - Người dùng có thể ngắt giữa chừng để đổi ý: dừng ngay, làm theo yêu cầu mới.
- Nghiệp vụ chưa rõ → **hỏi** (đưa 2–3 phương án, ví dụ số liệu cụ thể, phương án đề xuất). Điểm kỹ thuật nhỏ tự quyết.
- **"Không đổi giao diện"** khi người dùng nói vậy: chỉ sửa logic / hiệu năng.
- Code xong luôn: build Server (hoặc build bản sao), kiểm tra kiểu FE nếu có thể, thử công thức bằng ví dụ số cụ thể.
- **Gửi file**: từng file (không zip), **toàn bộ nội dung file**, giữ nguyên xuống dòng **CRLF** và BOM như file gốc; nói rõ
  đường dẫn đặt file. Sửa trên **bản mới nhất người dùng gửi** (người dùng hay tự sửa code giữa các lượt — khi nghi ngờ thì
  xin file hiện tại, đừng sửa đè bản cũ).
- Khi người dùng chỉ hỏi "lỗi gì", "là sao": giải thích nguyên nhân + cách xử lý, chưa sửa code.
- Sau mỗi thay đổi nghiệp vụ: cập nhật `TONG_KET_BAO_CAO_TUAN.md` + 1 dòng nhật ký `HUONG_DAN_BAO_CAO_TUAN.md`.
- Không commit / push khi chưa được bảo.

## 4. Bài học đã gặp (tránh lặp lại)

| Lỗi đã gặp                                                                                         | Cách tránh                                                                                                      |
| -------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------- |
| Tạo lớp trùng tên lớp có sẵn (`UnitMemberDto`)                                                     | Grep tên lớp trên toàn project trước khi tạo                                                                    |
| Gửi quá nhiều file / sửa nửa vời file có sẵn                                                       | Gửi nhóm nhỏ, luôn gửi trọn file                                                                                |
| Server đang chạy khóa `bin/Debug` → build / EF lỗi MSB3021                                         | `dotnet build -p:OutDir=<tạm>/`; EF thêm `--configuration Release`                                              |
| `deadlineTime` gửi `"11:00"` lỗi parse                                                             | Gửi `"HH:mm:ss"`                                                                                                |
| **SignalR trên IIS Windows 11** → treo mọi hệ thống trên máy (10 request đồng thời, mỗi tab giữ 1) | Không dùng kết nối giữ lâu (SignalR, SSE, long polling) khi BE còn chạy IIS Windows 10/11; dùng tải lại định kỳ |
| "Rendered fewer hooks than expected" khi đang dev                                                  | Do Vite HMR, F5 là hết; không phải lỗi code                                                                     |
| SQL "post-login timeout"                                                                           | Lỗi môi trường (SQL Server / mạng), không phải code module                                                      |
| ClosedXML: định dạng số có điều kiện trùng Id `numFmt` → Excel báo sửa file                        | Hậu xử lý bằng OpenXml đánh lại Id (từ 300) — `FixConditionalNumberFormatIds`                                   |
| KIP lọc ngày ÷ 7 (352,49) → cảnh báo vượt sai ~1,7 lần                                             | KIP theo ngày = 600 phút/ca × ngày có việc                                                                      |
| Phút Chủ nhật tổ HC cộng tử số mà không cộng mẫu số → báo vượt sai                                 | Chủ nhật tổ HC tách riêng (TONG_KET 5.4)                                                                        |
| AntD 6 đổi tên class con: `.ant-select-selector`, `.ant-select-selection-overflow` không còn       | Kiểm tra class thật của AntD 6 (`.ant-select-content`, `.ant-select-content-item`) trước khi ghi đè CSS         |
| `useTableScrollY` trả `containerRef` dạng **callback ref**                                         | Hook khác cần phần tử thì tự tạo ref riêng (vd bọc `<div className="contents">`)                                |
| Bảng `table-layout: fixed` có ô `colSpan` lớn (1000) → tạo cột ảo, lệch cột thân / tiêu đề         | colSpan đúng số cột; dòng đo độ rộng (measure row) của AntD phải đứng đầu `tbody`                               |
| Bảng ~1.000 dòng chậm khi đổi tab / cuộn                                                           | Không vẽ hết DOM: `windowedRows`; `memo` các bảng nặng; props ổn định (useMemo)                                 |
| Prettier đổi CRLF → LF, đổi định dạng đoạn không liên quan                                         | Chỉ format phần sửa; trả lại CRLF; kiểm tra diff trước khi gửi                                                  |
| Tooltip AntD `title={[]}` vẫn mở ô đen rỗng                                                        | `title` rỗng thì truyền `undefined`                                                                             |

Quy ước thời gian: `CreatedAt/UpdatedAt` là UTC; mốc nghiệp vụ (hạn, ngày làm việc, giờ mở báo cáo) dùng `DateTime.Now` giờ VN.

Test tích hợp không để lại dữ liệu: console app tham chiếu `Server.csproj` (hoặc DLL đã build), dựng DI bằng `AddData` +
`AddModules`, thay `ICurrentUserService` / `IWorkReportScopeService` bản giả, chạy trong transaction rồi rollback. Hàm tính
thuần (`WorkAttendanceCalculator`, `SummaryCapacity`) gọi thẳng được, không cần DB.

## 5. Việc tiếp theo (chưa ai yêu cầu — hỏi trước khi làm)

1. GĐ 3: lịch sử thay đổi từng ô (`WorkItemHistory`), ghi thời điểm khóa, cảnh báo trước hạn trên web (`WarnDaysBefore` đã
   có trong cấu hình nhưng chưa dùng).
2. File mẫu nhập: sheet Tổng hợp (công thức) chưa tách Chủ nhật tổ HC như file xuất.
3. Nếu người dùng vẫn gặp nhân đôi khi nhập lại file đã sửa hạng mục / ngày: "khóa dòng ẩn" (ImportKey, cần migration).
4. Muốn bật lại realtime: chạy BE bằng Kestrel / Windows Server rồi mới bật lại hub; khi chắc không bật lại thì gỡ gói npm
   `@microsoft/signalr`, `Hubs/*`, `WorkReportNotifier`.
5. IIS: pool BE `Idle Time-out = 0`, `Start Mode = AlwaysRunning`.
