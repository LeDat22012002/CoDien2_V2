# CLAUDE.md — Phần mềm nội bộ Nhà máy Cơ điện 2

Quy ước riêng: `server/CLAUDE.md`, `client/CLAUDE.md`. Làm việc ở thư mục nào thì đọc thêm file của thư mục đó.

## Công nghệ

- **Server:** .NET 8 Web API, EF Core, SQL Server, JWT, ClosedXML (Excel)
- **Client:** React (TypeScript, Vite), TailwindCSS, Ant Design 6, Axios, React Router, Zustand, TanStack Query (React Query)
- **Triển khai:** IIS trên máy **Windows 11 Pro** (dùng chung nhiều hệ thống). IIS trên Windows 10/11 chỉ xử lý **tối đa
  10 request đồng thời cho cả máy** → không dùng kết nối giữ lâu (SignalR / SSE / long polling) cho tới khi chuyển BE sang
  Kestrel (Windows Service) hoặc Windows Server.

## Cấu trúc

```
/
├── server/          # Gateway + API, chia theo module
│   └── Docs/        # Tài liệu từng module (vd TONG_KET_BAO_CAO_TUAN.md của WorkReports)
├── client/          # React, chia theo module
└── docs/            # Tài liệu chung (nghiệp vụ, CSDL, API)
```

- **Mỗi chức năng là 1 module.** Tên module ở Server và Client phải trùng nhau (Server PascalCase, Client camelCase).
- Code dùng chung đặt trong `Shared` (server) / `shared` (client), không đặt trong module.
- Module lớn có tài liệu riêng trong `server/Docs/`: 1 file **TONG_KET** (trạng thái hiện tại: chức năng, file, luồng,
  công thức) + file bàn giao **TIEP_TUC** (cách làm việc, bài học, việc tiếp theo) + file lịch sử quyết định nếu cần.

## Quy ước chung

- **Tên file, thư mục, hàm, biến, class, bảng, cột, endpoint: tiếng Anh.** Không dùng tiếng Việt hay viết tắt tiếng Việt.
- **Text hiển thị cho người dùng:** tiếng Việt có dấu.
- Hàm: động từ đứng đầu (`get`, `create`, `update`, `delete`); hàm trả về bool bắt đầu bằng `is` / `has` / `can`.
- Endpoint: `/api/<module>`, kebab-case, danh từ số nhiều.
- JSON camelCase. Response chung: `{ success, message, data, errors }`; danh sách phân trang: `data: { items, totalCount, pageIndex, pageSize }`.
- Ngày giờ truyền dạng ISO 8601.
- File mã nguồn và tài liệu: UTF-8, xuống dòng **CRLF** (giữ đúng như file gốc khi sửa).

## Từ điển thuật ngữ

Dùng thống nhất trong toàn dự án, bổ sung khi phát sinh:

Nhà máy = Factory · Phân xưởng = Workshop · Phòng ban = Department · Nhân viên = Employee · Thiết bị = Equipment · Vật tư = Material · Kho = Warehouse · Phiếu nhập = GoodsReceipt · Phiếu xuất = GoodsIssue · Bảo trì = Maintenance · Sửa chữa = Repair · Sự cố = Incident · Lệnh sản xuất = ProductionOrder · Kế hoạch = Plan · Báo cáo = Report · Ca làm việc = Shift · Kíp = Shift crew · Tổ = Group · Đội = Team · Chấm công = Attendance · Vắng = Absence · Đơn vị tính = Unit · Nhà cung cấp = Supplier · Phê duyệt = Approval · Người dùng / Vai trò / Quyền = User / Role / Permission

## Git & bảo mật

- Nhánh: `main`, `develop`, `feature/*`, `fix/*`. Commit: `feat|fix|refactor|docs|chore: mô tả`.
- Không commit secret, `.env`, `appsettings.*.json` có mật khẩu, `node_modules`, `bin/`, `obj/`.
- Mọi API mặc định phải xác thực và kiểm tra quyền. Ngoại lệ: đăng nhập và các API công khai (dữ liệu cho trang Home…) — gắn `[AllowAnonymous]` trên từng action, chỉ cho thao tác đọc (GET); thêm/sửa/xóa luôn bắt buộc đăng nhập.

## Cách Claude làm việc

- Trả lời bằng tiếng Việt, ngắn gọn; nhiều mục thì dùng bảng.
- Đọc code hiện có và theo pattern sẵn có. Không tự thêm thư viện mới khi chưa hỏi.
- Thay đổi CSDL chỉ qua EF Core Migration.
- Thêm chức năng mới theo thứ tự: Server module → Client module.
- Nghiệp vụ chưa rõ thì hỏi lại (đưa phương án + đề xuất), không tự đoán.
- Người dùng nói "phân tích", "chưa code", "đưa phương án" → chỉ phân tích, chưa viết code. "Chỉ chỗ sửa" → chỉ đưa vị trí
  và đoạn cũ → đoạn mới, người dùng tự sửa.
- Gửi code qua chat: từng file (không zip), trọn nội dung file, ghi rõ đường dẫn đặt file; sửa trên bản mới nhất người
  dùng gửi.
- Xong một thay đổi nghiệp vụ: cập nhật tài liệu module trong `server/Docs/` (TONG_KET + nhật ký).
- Không commit / push khi chưa được bảo.
