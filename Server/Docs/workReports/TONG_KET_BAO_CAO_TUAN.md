# TỔNG KẾT MODULE BÁO CÁO CÔNG VIỆC TUẦN (`WorkReports`)

> **Nguồn sự thật về trạng thái hiện tại** của module (cập nhật 06/12/2026). Mô tả chức năng, file nào thuộc nhóm nào
> và làm gì, luồng thực hiện, công thức tính, quyền, API, vận hành.
> Lịch sử quyết định theo từng đợt (vì sao làm như vậy): `HUONG_DAN_BAO_CAO_TUAN.md`. Cách làm việc với người dùng,
> bài học, việc tiếp theo: `TIEP_TUC_CONG_VIEC.md`.
> Đổi nghiệp vụ / thêm chức năng thì **sửa file này** (đúng mục) và thêm 1 dòng nhật ký ở `HUONG_DAN_BAO_CAO_TUAN.md`.

---

## Mục lục

1. Tổng quan & thuật ngữ
2. Danh sách chức năng
3. Trang & phân quyền
4. Luồng thực hiện
5. Công thức tính
6. Dữ liệu (bảng)
7. API
8. Bản đồ file — Server
9. Bản đồ file — Client
10. Vận hành, hiệu năng, giới hạn đã biết

---

## 1. Tổng quan & thuật ngữ

Thay 2 file Excel hằng tuần của mỗi xưởng (**Kế hoạch tuần tới**, **Báo cáo tuần đã làm**) bằng bảng nhập kiểu Excel
trên web. Mỗi tổ/kíp một form; kỹ sư phụ trách nhập; quản đốc / đội trưởng xem, cấu hình; Ban Giám đốc xem trang
công khai (không cần đăng nhập).

| Thuật ngữ                         | Nghĩa                                                                                                                                                |
| --------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------- |
| Xưởng                             | Đơn vị cấp 1 trên sơ đồ tổ chức (không lưu cứng, tính từ cây `OrgUnit`)                                                                              |
| Đơn vị báo cáo (`WorkReportUnit`) | 1 tổ (`GROUP`) trên sơ đồ, hoặc đơn vị tự đặt (`IsCustom`) gắn đội / xưởng. ≈ 1 sheet tổ trong Excel                                                 |
| HC / KIP                          | Loại giờ công. KIP = tổ nằm dưới nhóm "Kỹ sư … - Theo ca" (`SHIFT`), tức tổ Kíp A/B/C; còn lại HC                                                    |
| Form tuần (`WeeklyForm`)          | 1 đơn vị × 1 tuần, gồm 2 giai đoạn **Kế hoạch** (PLAN) và **Báo cáo** (REPORT); chụp tên, xưởng, tiền tố, loại giờ công, giờ công tuần, KTV, quân số |
| Dòng kế hoạch / dòng báo cáo      | 2 bảng riêng (`WorkPlanItem`, `WorkReportItem`). Mỗi dòng **1 ngày**                                                                                 |
| Dòng từ kế hoạch                  | Dòng báo cáo tự sinh từ 1 dòng kế hoạch (`PlanItemId`)                                                                                               |
| Việc phát sinh                    | Dòng thêm thẳng ở báo cáo (`PlanItemId = null`), nền cam nhạt                                                                                        |
| Đầu mục (`WorkCategory`)          | Nhóm A–I: BT-LV1…LV4, BT Phản ứng, PHNB, CTCT, 5S, Khác (admin thêm được, áp dụng theo xưởng)                                                        |
| KTV phụ trách (cột 10)            | Kỹ sư phụ trách **từng dòng** (mặc định người nhập)                                                                                                  |
| Tuần                              | Thứ 2 → Chủ nhật, số tuần ISO; tháng = tháng của ngày thứ 2                                                                                          |

### Cột của bảng (theo file Excel cũ)

| Cột  | Tên                           | Kế hoạch                           | Báo cáo — dòng từ kế hoạch       | Báo cáo — việc phát sinh |
| ---- | ----------------------------- | ---------------------------------- | -------------------------------- | ------------------------ |
| (1)  | TT                            | tự đánh trong đầu mục              | tự                               | tự                       |
| (2)  | Tổ thực hiện                  | tự                                 | tự                               | tự                       |
| (3)  | Công việc thực hiện (đầu mục) | chọn                               | chỉ xem                          | chọn                     |
| (4)  | Mã công việc                  | trống = tự sinh / dán mã đang có   | chỉ xem                          | trống = tự sinh / dán mã |
| (5)  | Equipment                     | chọn danh mục hoặc gõ              | chỉ xem                          | nhập                     |
| (6)  | Hạng mục công việc            | **bắt buộc**                       | chỉ xem                          | **bắt buộc**             |
| (7)  | Ngày thực hiện                | **bắt buộc, 1 ngày**               | chỉ xem                          | **bắt buộc, 1 ngày**     |
| (8)  | Số người                      | đếm theo (9); (9) trống thì gõ tay | = số người kế hoạch              | đếm theo (9)             |
| (9)  | Tên người thực hiện           | "Cả tổ" / chọn / gõ tên tự do      | **đổi được, đúng số người KH**   | nhập                     |
| (10) | KTV phụ trách                 | mặc định người nhập                | chỉ xem                          | nhập                     |
| (11) | Giờ công KH (phút)            | **bắt buộc**                       | chỉ xem                          | **bắt buộc**             |
| (12) | Giờ công thực tế (phút)       | –                                  | nhập (trống = chưa tính)         | nhập                     |
| (13) | Chênh lệch                    | –                                  | tự tính                          | tự tính                  |
| (14) | Kết quả %                     | –                                  | nhập                             | nhập                     |
| (15) | GPLV                          | chọn                               | mặc định theo KH, sửa được       | chọn                     |
| (16) | 5S                            | nhập                               | mặc định theo KH, sửa được       | nhập                     |
| (17) | Diễn giải                     | –                                  | nhập (việc không làm: ghi lý do) | nhập                     |
| (18) | Ghi chú                       | nhập                               | nhập                             | nhập                     |

---

## 2. Danh sách chức năng

| #   | Chức năng                 | Ghi chú ngắn                                                                                                                                   |
| --- | ------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------- |
| 1   | Cấu hình chung            | Đầu mục (+ xưởng áp dụng), mục đích vật tư, giờ công HC/KIP, hạn nộp mặc định, số ngày cảnh báo (chưa dùng), xưởng hiện trang công khai        |
| 2   | Kỳ tuần & hạn nộp         | Tự tạo tuần; hạn chung theo tuần hoặc riêng từng xưởng                                                                                         |
| 3   | Đơn vị báo cáo            | Tự tạo theo sơ đồ; sửa tên / tiền tố / thứ tự; ngừng / xóa / khôi phục; đơn vị tự đặt + tổ gợi ý người thực hiện                               |
| 4   | Phân công kỹ sư phụ trách | Gợi ý từ sơ đồ, người có quyền xác nhận; kíp chỉ quản đốc/phó                                                                                  |
| 5   | Bảng công việc kế hoạch   | Thêm / sửa / xóa tại chỗ, mã tự sinh hoặc dùng lại, GPLV / 5S dự kiến, vật tư dự kiến                                                          |
| 6   | Bảng công việc báo cáo    | Kế hoạch tự đồng bộ sang; nhập thực tế; đổi người thực hiện; việc phát sinh                                                                    |
| 7   | Vật tư                    | Gắn mã công việc + ngày; tab Vật tư xưởng; gợi ý mã từ danh mục vật tư (module Materials)                                                      |
| 8   | Tổng hợp                  | Phút theo đầu mục, tổng, nhân lực quy đổi, số đầu mã vật tư, biểu đồ tròn; lọc tổ/kíp + ngày; **Nhân lực CN + bảng Giờ công Chủ nhật** (tổ HC) |
| 9   | Nhân sự tổ                | Tick vắng theo ngày; cảnh báo nhân lực quy đổi vượt số người có mặt                                                                            |
| 10  | Mở khóa                   | Mở form quá hạn tới 1 thời điểm (≤ 30 ngày), khóa lại                                                                                          |
| 11  | Nhập Excel                | Tải file mẫu → điền → xem trước (sửa, kiểm tra lại) → lưu 1 transaction; tự nhận dòng đã có (nhập lại file không nhân đôi)                     |
| 12  | Dán từ Excel              | Dán (Ctrl+V) vào 1 tổ/kíp, tự nhận dạng cột, xem trước như nhập file                                                                           |
| 13  | Xuất Excel                | Mỗi tổ/kíp 1 sheet + Tổng hợp (+ biểu đồ, cột / bảng Chủ nhật) + Vật tư                                                                        |
| 14  | Xuất ảnh PNG              | Bảng công việc, bảng vật tư; theo lọc đang chọn                                                                                                |
| 15  | Lọc                       | Tổ/kíp, khoảng ngày; lọc cột kiểu Excel (3), (5), (10); xem "Bảng chung" hoặc "Theo sheet"                                                     |
| 16  | Trang công khai           | Dashboard (phân tích), Công việc hôm nay / Kế hoạch ngày mai, Chi tiết tuần                                                                    |
| 17  | Chống ghi đè              | rowVersion → 409 + hộp thoại so sánh (dòng + vật tư); người sửa cuối                                                                           |
| 18  | Tự tải lại                | Thay realtime: tải lại tab đang xem mỗi 1 giờ + nút ↻                                                                                          |

Đã bỏ (đừng làm lại khi chưa hỏi): nút Hủy công việc (01/12), gợi ý + "Đưa vào báo cáo" (29/11), yêu cầu chỉnh sửa,
khoảng nhiều ngày ở (7) (01/12), realtime SignalR + "ai đang sửa" (05/12, xem mục 10).

---

## 3. Trang & phân quyền

### 3.1 Trang (Client)

| Route                         | Area   | Quyền trang              | Nội dung                                                                                                       |
| ----------------------------- | ------ | ------------------------ | -------------------------------------------------------------------------------------------------------------- |
| `/member/work-reports`        | MEMBER | `work-reports.submit`    | Kỹ sư: chọn xưởng, Báo cáo tuần / Kế hoạch tuần, tuần. Tab Bảng công việc, Tổng hợp, Vật tư, Nhân sự (báo cáo) |
| `/admin/work-reports`         | ADMIN  | `work-reports.manage`    | Như trên + tab Đơn vị & kỹ sư; nút Mở khóa (khi có `unlock`)                                                   |
| `/admin/work-report-settings` | ADMIN  | `work-reports.configure` | Cấu hình chung, Đầu mục, Mục đích vật tư, Hạn nộp theo tuần                                                    |
| `/work-reports`               | PUBLIC | không cần đăng nhập      | `?page=` Dashboard / Công việc hôm nay (mặc định) / Chi tiết tuần — chỉ xem, chỉ xưởng được bật công khai      |

Cả 3 trang nhập / quản lý dùng chung `WorkReportWorkspace` (`mode` = submit / manage / factory).

### 3.2 Mã quyền

**Mã quyền (gán theo role) quyết định vai trò; sơ đồ tổ chức quyết định phạm vi.** Không có quyền thì đứng trên sơ đồ
cũng không có vai trò.

| Mã quyền                                   | Cho phép                                                                                    | Phạm vi                                                                                                |
| ------------------------------------------ | ------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| `work-reports.submit`                      | Kỹ sư phụ trách: thêm / sửa / xóa kế hoạch, báo cáo, vật tư, tick vắng                      | Tổ/kíp được phân công; **chỉ sửa / xóa dòng có tên mình ở (10)**                                       |
| `work-reports.manage`                      | Xem đội / xưởng, cấu hình tổ/kíp (quản đốc/phó)                                             | Đội trưởng/phó → tổ trong đội; quản đốc/phó → cả xưởng                                                 |
| `work-reports.workshop-scope`              | Xem / quản lý **cả xưởng** dù không phải quản đốc trên sơ đồ (vd role QUAN_LY_BAO_CAO_TUAN) | Xưởng mình thuộc                                                                                       |
| `work-reports.assign-engineers`            | Phân công kỹ sư                                                                             | Quản đốc/phó → xưởng; đội trưởng/phó → tổ trong đội (kíp: chỉ quản đốc/phó); + `configure` → mọi xưởng |
| `work-reports.unlock`                      | Mở / khóa lại form quá hạn                                                                  | Như trên                                                                                               |
| `work-reports.plan.create/update/delete`   | Thêm / sửa / xóa kế hoạch (người không phải kỹ sư phụ trách)                                | Trưởng/phó đội → tổ trong đội; xưởng → mọi tổ/kíp; + `configure` → mọi xưởng                           |
| `work-reports.report.create/update/delete` | Như trên cho báo cáo                                                                        | Như trên                                                                                               |
| `work-reports.import`                      | Nhập Excel (+ quyền thêm / sửa của từng tổ/kíp)                                             | Như quyền thêm / sửa                                                                                   |
| `work-reports.export`                      | Xuất Excel                                                                                  | Như quyền xem                                                                                          |
| `work-reports.configure`                   | Cấu hình chung, đơn vị mọi xưởng                                                            | Toàn bộ (không tự có `unlock` / `assign-engineers`)                                                    |

- Quá hạn thì **không ai sửa được** cho tới khi người có `unlock` mở khóa.
- Mọi kiểm tra quyền / khóa / dữ liệu chạy lại ở Server; Client chỉ ẩn / hiện nút.
- Quyền trên form tính theo **xưởng đã chụp trong form**; kỹ sư phụ trách tính theo phân công hôm nay.

---

## 4. Luồng thực hiện

### 4.1 Dòng thời gian của tuần N

```
           Tuần N−1                       Tuần N                          Tuần N+1
 ─────────────────────────────┬───────────────────────────────┬──────────────────────────
 Lập KẾ HOẠCH tuần N           │ T2 11:00: khóa kế hoạch N       │ T2 11:00: khóa báo cáo N
                               │   = đúng lúc mở BÁO CÁO N       │   (cùng lúc khóa kế hoạch N+1)
                               │ kế hoạch tự đồng bộ sang báo cáo│
```

- Hạn báo cáo tuần N = T2(N) + `DeadlineDayOffset` (mặc định 7) lúc `DeadlineTime` (11:00); hạn kế hoạch tuần N = hạn
  báo cáo tuần N−1. Hạn riêng xưởng (`WorkWeekDeadlineOverride`) đè hạn chung.
- Báo cáo tuần N **mở đúng lúc kế hoạch tuần N đến hạn** (`WeeklyFormRules.ReportOpensAt`); trước đó "Chưa mở".
- Mở / khóa **tính khi đọc / ghi** (không phụ thuộc tác vụ nền): mở nếu `now ≤ hạn` hoặc `now ≤ *UnlockedUntil`.

### 4.2 Chuẩn bị (1 lần)

1. Admin cấu hình (trang Cấu hình). Seeder đã tạo sẵn 9 đầu mục, mục đích vật tư, cấu hình mặc định.
2. Tác vụ nền `WorkWeekGeneratorService` (15 giây sau khởi động, rồi 6 giờ/lần): tạo kỳ tuần; `WorkReportUnitSyncService`
   tạo đơn vị cho tổ mới trên sơ đồ; `WeeklyFormService.SyncFormsAsync` tạo form tuần trước / tuần này / tuần sau và cập
   nhật thông tin chụp của form chưa khóa. Mở lưới / danh sách đơn vị cũng gọi đồng bộ.
3. Quản đốc chỉnh đơn vị, phân công kỹ sư (gợi ý từ sơ đồ phải được xác nhận).

### 4.3 Lập kế hoạch (tuần N−1)

1. KTV mở Kế hoạch tuần → "+ Thêm dòng" trong đầu mục → điền (3)(5)(6)(7)(9)(10)(11), (15)(16)(18).
2. Lưu → `WorkPlanService.CreateAsync` trong transaction: kiểm tra (validator + quyền + khóa) → **mã công việc**
   (`WorkItemSupport.ResolveCodeAsync`, mục 4.6) → người thực hiện ("Cả tổ" chụp danh sách nhân viên tổ) → KTV → lưu →
   `WorkReportPlanSync` (nếu báo cáo đang mở).
3. Thêm vật tư dự kiến (gắn mã công việc).
4. Hoặc nhập Excel / dán Excel (mục 4.8, 4.9).

### 4.4 Báo cáo (tuần N)

1. Báo cáo mở → `WorkReportPlanSync.SyncAsync` (chạy khi mở lưới / tổng hợp báo cáo và sau mỗi lần ghi kế hoạch):
   - mỗi dòng kế hoạch có 1 dòng báo cáo (`PlanItemId`), chép (3)–(11), người, KTV, GPLV / 5S mặc định, vật tư kế hoạch;
   - các dòng kế hoạch dùng chung 1 mã → các dòng báo cáo cũng dùng chung 1 mã báo cáo (`GroupReportCodes`);
   - sửa kế hoạch (khi được mở khóa) → (3)–(11) đổi theo; GPLV / 5S đổi theo nếu báo cáo chưa sửa; đổi người / số người
     ở kế hoạch (`PlanWorkersKey` khác) → (9) của báo cáo lấy lại theo kế hoạch;
   - xóa kế hoạch: báo cáo chưa có số liệu → xóa theo; đã có số liệu → **chặn xóa**.
   - Báo cáo đã khóa thì không đồng bộ.
2. KTV nhập dòng từ kế hoạch: (9) đúng số người KH (người **vắng đúng ngày** → chữ đỏ, không lưu được), (12), (14)–(18).
   Dòng chưa nhập hiện ô "Nhập" viền đứt; bấm → vào chế độ sửa đúng ô đó.
3. Việc không làm: để trống (12) (= 0 giờ), ghi lý do ở (17). Không có nút Hủy.
4. Việc phát sinh: "+ Thêm dòng", bắt buộc (11); sửa / xóa mọi cột.
5. Vật tư kế hoạch: nhập số lượng thực tế (không dùng thì 0, không xóa); thêm vật tư phát sinh.
6. Tab Nhân sự: tick người vắng theo ngày → ô chọn người ẩn người vắng, "Cả tổ" trừ người vắng, cảnh báo vượt.

### 4.5 Sửa dòng & chống ghi đè

- Sửa gửi kèm `rowVersion` lúc bắt đầu sửa. Lệch → **409** kèm bản mới nhất → Client hiện `ConflictResolveModal`
  (Bản của bạn / Bản mới nhất): Tiếp tục sửa / Dùng bản mới nhất / Ghi đè bằng bản của tôi. Vật tư cũng vậy.
- Mọi lần sửa ghi dòng cha nên rowVersion tăng cả khi chỉ đổi người.
- Kỹ sư chỉ sửa / xóa dòng có tên mình ở (10) (`EnsureRowEngineerAsync`); dòng `Engineers` rỗng (dữ liệu cũ) và quản
  lý / admin không giới hạn.

### 4.6 Mã công việc (4)

- Dạng `{Tiền tố đơn vị}-{Hậu tố đầu mục}-{STT 2 số}`, vd `CKLC1-LV1-07`.
- **Để trống → tự sinh**: STT = bộ đếm `WorkItemCodeCounter` theo (form, giai đoạn, đầu mục) + 1; số đã cấp không dùng lại.
- **Việc làm nhiều ngày** = mỗi ngày 1 dòng; ngày sau **dán mã đang có** vào (4) → dùng chung mã. Điều kiện: mã có trong
  cùng tổ/kíp, tuần, giai đoạn; cùng đầu mục; mỗi mã mỗi ngày 1 dòng. Không phân biệt hoa thường.
- Sửa: trống / đúng mã cũ = giữ; đổi đầu mục = cấp mã mới; ghi mã khác đang có = chuyển sang dùng chung.
- Khóa cấp mã: `sp_getapplock` theo (form, giai đoạn) trong transaction (`IWeeklyFormRepository.LockCodesAsync`, chờ 15 giây).
- Báo cáo có bộ mã riêng (dòng từ kế hoạch theo nhóm mã kế hoạch, `GroupReportCodes`).

### 4.7 Mở khóa

- Người có `unlock` bấm Mở khóa trên dòng tổ/kíp → chọn thời điểm (≤ 30 ngày) → `POST …/forms/{id}/unlock { until }`;
  `until = null` = khóa lại ngay.

### 4.8 Nhập Excel

1. Nút Nhập Excel → **Tải file mẫu** (`GET /import/template`, đúng xưởng + tuần + giai đoạn; phiên bản 4). File có sheet
   `_META` (loại, phiên bản, xưởng / tuần / giai đoạn, tên sheet tổ/kíp), cột ẩn ID + rowVersion, sheet HD NHẬP LIỆU,
   Tổng hợp (công thức), Vật tư. Ô ngày là ô chữ (tránh Excel đảo ngày/tháng).
2. Người dùng điền. Quy tắc: **ô trống = giữ web**; không xóa dòng web qua Excel; dòng mới để trống (4) hoặc mã tạm
   (`M1`) để gắn vật tư.
3. Tải lên → `POST /import/preview` (đọc + kiểm tra, **không ghi DB**) → màn xem trước: mỗi tổ/kíp 1 tab + Vật tư.

   | Trạng thái                   | Ý nghĩa                                                               | Ô tích                            |
   | ---------------------------- | --------------------------------------------------------------------- | --------------------------------- |
   | Mới                          | Thêm dòng                                                             | thùng rác (bỏ khỏi lần nhập)      |
   | Sửa                          | Dòng có ID, khác web                                                  | **Bỏ qua**                        |
   | Không đổi / "Đã có trên web" | Giống web                                                             | –                                 |
   | Lỗi                          | Phải sửa ô ngay trên màn xem trước                                    | –                                 |
   | Xung đột                     | Dòng bị sửa trên web sau khi tải file (hoặc dòng tự ghép mà khác web) | **Ghi đè**                        |
   | Bỏ qua                       | KTV khác, trùng, chỉ xem…                                             | **Thêm lại** (khi trùng / đã xóa) |

   Sửa ô → tự kiểm tra lại (`/import/validate`) sau 0,6 giây.

4. **Nhập lại file cũ không nhân đôi** (`ContentMatcher`): dòng mới so với dòng web cùng tổ/kíp theo
   **đầu mục + hạng mục + thiết bị + ngày** (không dấu, không phân biệt hoa thường). Giống đúng 1 dòng → tự ghép
   (Không đổi / Xung đột); giống nhiều dòng, dòng web đã ghép với dòng khác trong file, hoặc giống dòng đã xóa → Bỏ qua
   - ô Thêm lại. Vật tư so theo mã CV + mã VT (hoặc tên) + ngày sử dụng.
5. Lưu → `POST /import/commit`: kiểm tra lại từ đầu rồi ghi **trong 1 transaction qua chính service của lưới**
   (cùng quyền, khóa, cấp mã, đồng bộ). Lỗi giữa chừng → không lưu dòng nào.
6. Mã tạm: các dòng mới cùng mã tạm (cùng tổ/kíp) nhận chung 1 mã chính thức; vật tư gắn theo (mã, Ngày sử dụng) —
   mã có nhiều ngày thì bắt buộc Ngày sử dụng.

### 4.9 Dán từ Excel

- Nút "Dán từ Excel" (tab Bảng công việc hoặc Vật tư) → chọn 1 tổ/kíp → Ctrl+V các dòng copy từ file mẫu (có / không kèm
  tiêu đề, dòng tổ, dòng đầu mục).
- Server (`WorkReportPasteParser`) nhận dạng dòng + cột theo 3 lớp: tiêu đề / hàng số cột → chấm điểm nội dung từng cột →
  ghép giữ thứ tự cột. Dải "Cột dán → Cột mẫu" cho người dùng sửa cách ghép.
- Ghép dòng có sẵn: theo ID; không có thì theo **mã + ngày**, rồi theo nội dung như nhập file. Phần xem trước / kiểm tra /
  lưu dùng chung `WorkReportImportService`.

### 4.10 Xuất

- Excel (`GET /export`): mỗi tổ/kíp 1 sheet (đủ cột như web) + Tổng hợp (bảng chính, cột "Tổng nhân lực Chủ nhật",
  bảng "Giờ công Chủ nhật", ghi chú công thức, biểu đồ tròn) + Vật tư. Số nguyên không có phần lẻ thừa (định dạng số
  thông minh), số âm đỏ.
- Ảnh PNG: vẽ canvas ở Client từ dữ liệu đã tải, theo lọc tổ/kíp + ngày; bảng công việc và bảng vật tư.

### 4.11 Trang công khai

- `UsePublicViewAsync` → phạm vi = xem mọi xưởng được bật công khai (`PublicWorkshopIds`, rỗng = mọi xưởng), không sửa.
- Công việc hôm nay = dòng báo cáo phủ ngày chọn; Kế hoạch ngày mai = dòng kế hoạch phủ ngày kế tiếp.
- Dashboard tuần: theo xưởng (số việc, phát sinh, giờ KH / TT, % thực hiện, vật tư), cơ cấu phút theo đầu mục.
- Chi tiết tuần: như trang nhập nhưng chỉ xem (Nhân sự chỉ bảng tổng hợp, không danh sách người).

---

## 5. Công thức tính

### 5.1 Trên từng dòng

| Cột             | Công thức / quy tắc                                                                                                                                                                                                          |
| --------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| (8) Số người    | Số tên ở (9). "Cả tổ" = số nhân viên tổ trên sơ đồ lúc lưu (trừ người vắng mọi ngày làm của dòng). (9) trống = số gõ tay (`ManualWorkerCount`, 1–999). Báo cáo, dòng từ kế hoạch = số người kế hoạch (`RequiredWorkerCount`) |
| Ô phút gõ `8h`  | `số người × 8 × 60`; `30p` = 30; số trần = phút; ô giờ công có máy tính `+ − × ÷`                                                                                                                                            |
| (12) hiệu lực   | Có nhập = (12); **chưa nhập = 0** (chưa tính) — `WorkItemMapper.EffectiveActualMinutes`                                                                                                                                      |
| (13) Chênh lệch | `(12) − (11)`; trống khi chưa nhập (12)                                                                                                                                                                                      |
| (14) Kết quả    | 0–100; Excel ghi `0,9` hiểu 90%                                                                                                                                                                                              |
| Giới hạn        | Phút 0–504.000 (50 người × 7 ngày × 24 giờ); ≤ 50 người thực hiện; ≤ 20 KTV                                                                                                                                                  |

### 5.2 Giờ công hiệu dụng

| Hằng số           | Giá trị                                                        | Ở đâu                                                                        |
| ----------------- | -------------------------------------------------------------- | ---------------------------------------------------------------------------- |
| Giờ công tuần HC  | `7,5 × 60 × 6` = **2.700 phút**                                | `WorkReportSetting.HcMinutesPerWeek` (chụp vào `WeeklyForm.CapacityMinutes`) |
| Giờ công tuần KIP | `((2 × 10 × 7/3 × 4,33) − 24) ÷ 4,33 × 60` ≈ **2.467,44 phút** | `ShiftMinutesPerWeek`                                                        |
| Công ngày HC      | 2.700 ÷ 6 = **450 phút**                                       | `WorkAttendanceCalculator.DailyCapacity`                                     |
| Công 1 ca KIP     | **600 phút** (ca 12 giờ, 10 giờ hiệu dụng)                     | `WorkReportDefaults.ShiftMinutesPerShift` (hằng số code)                     |

### 5.3 Nhân lực quy đổi (tab Tổng hợp)

```
Tổng phút (bảng chính) = Σ phút các dòng được tính
                         Kế hoạch: Σ (11)      Báo cáo: Σ (12) hiệu lực
                         Tổ HC: KHÔNG gồm dòng Chủ nhật (mục 5.4)
Nhân lực quy đổi       = Tổng phút ÷ Giờ công hiệu dụng   (làm tròn 2 số)
```

| Đang xem                     | Giờ công hiệu dụng — HC                                     | Giờ công hiệu dụng — KIP                                                                   |
| ---------------------------- | ----------------------------------------------------------- | ------------------------------------------------------------------------------------------ |
| Cả tuần (không lọc ngày)     | 2.700                                                       | 2.467,44                                                                                   |
| Lọc ngày (1 hoặc nhiều ngày) | 450 × số ngày **T2–T7** trong khoảng (khoảng chỉ có CN = 0) | 600 × số **ngày có việc** trong khoảng (ngày có dòng phút > 0); 0 ngày → 0, không cảnh báo |

- Dòng Tổng cộng = cộng các dòng (phút, giờ công, nhân lực).
- Số đầu mã vật tư = số **mã** vật tư khác nhau (không cộng số lượng; vật tư không mã đếm theo tên).
- Lọc ngày KIP không ra lại 2.467,44 khi chọn đủ 7 ngày: không lọc = "cần bao nhiêu người theo định mức tuần", có lọc =
  "bình quân mỗi ca cần bao nhiêu người".

Ví dụ: tổ HC báo cáo 5.400 phút → 5.400 ÷ 2.700 = **2,00**. Kíp B lọc 04/12, 15.885 phút → 15.885 ÷ 600 = **26,48**.

### 5.4 Chủ nhật của tổ HC (tách riêng, 06/12/2026)

- Tổ HC làm T2–T7; Chủ nhật là làm thêm. **Dòng Chủ nhật** (dòng 1 ngày rơi vào CN, `IsSundayOnly`) **không vào bảng chính**.
- Cột **Nhân lực CN** = phút Chủ nhật ÷ 450 (2 số lẻ); không có → "-". Kíp luôn "-" (Chủ nhật là ca bình thường, đã
  nằm trong bảng chính).
- **Bảng phụ "Giờ công Chủ nhật"**: tổ HC có phút CN > 0 trong khoảng đang xem — số đầu mã VT (vật tư của dòng CN),
  phút theo đầu mục, tổng, Nhân lực 1 ngày CN, 450; dòng Tổng. Không có tổ nào → ẩn (web + Excel).
- Ví dụ: tổ 10 người, T2–T7 mỗi ngày 4.500 phút, CN 1.800 phút → bảng chính 27.000 ÷ 2.700 = **10,00**; Nhân lực CN
  1.800 ÷ 450 = **4,00**. Lọc T7 → CN: 4.500 ÷ 450 = 10,00 (CN nằm ở cột riêng).

### 5.5 Nhân sự & cảnh báo vượt (`WorkAttendanceCalculator`, chỉ báo cáo)

```
Quân số            = số nhân viên tổ/kíp trên sơ đồ (chụp vào WeeklyForm.MemberCount)
Có mặt (ngày)      = Quân số − số người vắng ngày đó
Phút của ngày      = Σ (12) hiệu lực của dòng phủ ngày đó (dòng nhiều ngày cũ: chia đều cho các ngày làm)
Quy đổi (ngày)     = Phút của ngày ÷ công ngày (HC 450; KIP 600)
Vượt (ngày)        = Quy đổi (làm tròn 2 số) > Có mặt
```

| Xem                                | Quy đổi                                                              | So với                                                      | Vượt khi                                                                                     |
| ---------------------------------- | -------------------------------------------------------------------- | ----------------------------------------------------------- | -------------------------------------------------------------------------------------------- |
| Từng ngày                          | phút ngày ÷ công ngày                                                | có mặt ngày đó                                              | quy đổi > có mặt. **Ô Chủ nhật tổ HC không cảnh báo**; ngày KIP không có việc không cảnh báo |
| Khoảng nhiều ngày (lọc ở Tổng hợp) | nhân lực quy đổi của bảng chính                                      | có mặt bình quân trên ngày làm (HC T2–T7; KIP ngày có việc) | lớn hơn **hoặc** có ≥ 1 ngày vượt                                                            |
| Cả tuần                            | tổng phút (HC bỏ CN) ÷ giờ công tuần                                 | có mặt bình quân                                            | như trên                                                                                     |
| Cả xưởng (ngày)                    | cộng quy đổi các tổ/kíp có quân số và **ngày đó là ngày làm của tổ** | cộng có mặt các tổ đó                                       | như trên                                                                                     |

- Ngày làm: HC T2–T7 (không đánh vắng Chủ nhật); KIP mọi ngày.
- Ô Nhân lực quy đổi đỏ ở Tổng hợp khi vượt (tooltip 1 câu); lưới báo cáo hiện thẻ "Quy đổi vượt số người có mặt".

### 5.6 Dashboard / trang công khai

```
% thực hiện = Giờ thực tế ÷ Giờ kế hoạch × 100
```

Giờ kế hoạch lấy theo kế hoạch (gồm việc không làm) nên % phản ánh việc không làm. Cơ cấu đầu mục = phút đầu mục ÷ tổng
phút thực tế.

### 5.7 Ngày / tuần

- Tuần ISO, T2 → CN; nhãn `Tuần 49 · Tháng 11/2026 · 30/11–06/12` (tháng theo ngày T2; tuần 01 có thể thuộc tháng 12 năm trước).
- Ca đêm vắt ngày tính vào ngày bắt đầu ca.
- Nhập Excel: ngày ngoài tuần mà đảo ngày ↔ tháng thì rơi vào tuần → tự sửa, cảnh báo vàng (`FixSwappedDayMonth`).
- Mốc nghiệp vụ dùng giờ Việt Nam (`DateTime.Now`); `CreatedAt/UpdatedAt` là UTC.

---

## 6. Dữ liệu (bảng, schema `dbo`)

| Nhóm     | Bảng                                                                                       | Ghi chú                                                                                                                                                                                                                                                |
| -------- | ------------------------------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Cấu hình | `WorkCategory` (+ `WorkCategoryWorkshop`), `MaterialPurpose`, `WorkReportSetting` (1 dòng) | Setting: giờ công HC/KIP, `DeadlineDayOffset`, `DeadlineTime`, `WarnDaysBefore`, `PublicWorkshopIds` (JSON)                                                                                                                                            |
| Đơn vị   | `WorkReportUnit`, `WorkReportUnitEngineer`                                                 | Unit: `OrgUnitId`, `DisplayName`, `CodePrefix`, `LaborType`, `SortOrder`, `IsActive`, `IsCustom`, `MemberOrgUnitIds` (JSON). Engineer: `StartDate`/`EndDate`                                                                                           |
| Tuần     | `WorkWeek`, `WorkWeekDeadlineOverride`                                                     | Hạn chung / hạn riêng xưởng                                                                                                                                                                                                                            |
| Form     | `WeeklyForm`                                                                               | Chụp: `WorkshopId`, `UnitName`, `CodePrefix`, `LaborType`, `CapacityMinutes`, `EngineerNames`, `MemberCount`; `PlanUnlockedUntil`, `ReportUnlockedUntil`                                                                                               |
| Kế hoạch | `WorkPlanItem` (+ `WorkPlanItemWorker`), `WorkPlanMaterial`                                | Chung (`WorkItemBase`): mã, đầu mục, thiết bị, hạng mục, `StartDate` = `EndDate`, `IsWholeUnit`, `WholeGroups` (JSON), `Engineers` (JSON), `ManualWorkerCount`, `RowVersion`. KH: `PlannedMinutes`, `WorkPermit`, `FiveS`                              |
| Báo cáo  | `WorkReportItem` (+ `WorkReportItemWorker`), `WorkReportMaterial`                          | `PlanItemId` (null = phát sinh), `PlannedMinutes`, `ActualMinutes`, `ResultPercent`, `WorkPermit`, `FiveS`, `Explanation`, `PlanWorkPermit`/`PlanFiveS`, `PlanWorkersKey`. Vật tư: `PlanMaterialId`, `PlannedQuantity`, `ActualQuantity`, `RowVersion` |
| Mã       | `WorkItemCodeCounter`                                                                      | Khóa (form, giai đoạn, đầu mục) → `LastSeq`                                                                                                                                                                                                            |
| Nhân sự  | `WorkReportAbsence`                                                                        | (đơn vị, nhân viên, ngày) unique khi chưa xóa                                                                                                                                                                                                          |

Không lưu: Số người (đếm), Chênh lệch (tính), Tuần (từ kỳ tuần). Người thực hiện xóa cứng theo dòng; các bảng nghiệp vụ
còn lại xóa mềm (`BaseEntity`).

---

## 7. API

Prefix `/api`. Đọc: cần 1 trong các quyền `work-reports.*` (trừ API công khai). Phạm vi + khóa kiểm tra trong Service.

| Nhóm       | Endpoint                                                                                                                                                                                                                                          | Quyền                                       |
| ---------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------- | ---------------------- | ------- |
| Cấu hình   | `work-categories` (GET, POST, PUT `{id}`, PATCH `{id}/active`), `material-purposes` (như trên), `work-report-settings` (GET, PUT)                                                                                                                 | ghi: `configure`                            |
| Tuần       | `work-weeks?year=&workshopId=`, `current`, `{id}`; PUT `{id}/deadline`                                                                                                                                                                            | ghi: `configure`                            |
| Đơn vị     | `work-report-units` (GET, `deleted`, `parent-options`, `{id}`, POST, PUT `{id}`, DELETE `{id}`, POST `{id}/restore`, PUT `reorder`), `{id}/engineers` (GET, PUT), `{id}/engineer-suggestions`                                                     | `manage` / `assign-engineers` / `configure` |
| Chung      | `work-reports/my-scope`, `work-reports/worker-options?unitId=&startDate=&endDate=`                                                                                                                                                                | đăng nhập                                   |
| Kế hoạch   | `work-reports/plan/`: GET `grid`, `summary`, `materials`, `forms/{id}/materials`; POST `forms/{id}/items`; PUT / DELETE `items/{id}`; POST `forms/{id}/materials`; PUT / DELETE `materials/{id}`; POST `forms/{id}/unlock`                        | `submit` hoặc `plan.*`; unlock: `unlock`    |
| Báo cáo    | `work-reports/report/`: như kế hoạch + GET `attendance`, PUT `forms/{id}/absences`                                                                                                                                                                | `submit` hoặc `report.*`                    |
| Nhập Excel | `work-reports/import/`: GET `template`; POST `preview` (multipart), `validate`, `commit`                                                                                                                                                          | `import`                                    |
| Dán Excel  | `work-reports/paste/`: POST `preview`, `validate`, `commit`                                                                                                                                                                                       | `submit` / `import` / `plan.create          | update`/`report.create | update` |
| Xuất Excel | `work-reports/export?workshopId=&weekId=&phase=`                                                                                                                                                                                                  | `export`                                    |
| Công khai  | `work-reports/public/`: `scope`, `weeks`, `weeks/current`, `daily/report?date=`, `daily/plan?date=`, `dashboard?weekId=`, `plan/{grid,summary,materials,forms/{id}/materials}`, `report/{grid,summary,attendance,materials,forms/{id}/materials}` | `[AllowAnonymous]`, chỉ GET                 |

- `summary` nhận thêm `unitIds` (Id cách dấu phẩy), `fromDate`, `toDate` (yyyy-MM-dd). Trả `rows`, `total`, `sundayRows`,
  `sundayTotal`; mỗi dòng có `dailyCapacityMinutes`, `capacityDays`, `sundayMinutes`, `sundayManpower`, `attendance` (báo cáo).
- Form trong lưới trả `canCreate`, `canUpdate`, `canDelete`, `canEditNow`, `canUnlock`, `isUnlocked`, `attendance`.
- Lỗi: 400 (dữ liệu, form khóa / chưa mở — kèm `errors` theo trường camelCase), 403 (không quyền / không phải KTV dòng),
  404, 409 (rowVersion lệch, `data` = bản mới nhất).

---

## 8. Bản đồ file — Server (`Modules/WorkReports`)

### 8.1 Controllers (mỏng, chỉ gọi Service)

| File                                                                                     | Nhiệm vụ                                     |
| ---------------------------------------------------------------------------------------- | -------------------------------------------- |
| `WorkCategoriesController`, `MaterialPurposesController`, `WorkReportSettingsController` | Cấu hình                                     |
| `WorkWeeksController`                                                                    | Tuần, hạn nộp                                |
| `WorkReportUnitsController`                                                              | Đơn vị báo cáo, kỹ sư phụ trách              |
| `WorkReportsController`                                                                  | `my-scope`, `worker-options`                 |
| `WorkPlanController`                                                                     | `/plan/*`                                    |
| `WorkReportItemsController`                                                              | `/report/*` (+ attendance, absences)         |
| `WorkReportImportController`                                                             | `/import/*`                                  |
| `WorkReportPasteController`                                                              | `/paste/*`                                   |
| `WorkReportExportController`                                                             | `/export`                                    |
| `PublicWorkReportsController`                                                            | `/public/*` (gọi `UsePublicViewAsync` trước) |

### 8.2 Services — theo nhóm

| Nhóm                      | File                                                                                                            | Nhiệm vụ                                                                                                                                                                                       |
| ------------------------- | --------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Phạm vi & cây tổ chức** | `OrgTree`, `OrgTreeProvider`                                                                                    | Cây đơn vị (qua `IOrgUnitService`), cache theo request; xưởng, đội, tổ kíp (`IsShiftCrew`)                                                                                                     |
|                           | `WorkReportScope`, `WorkReportScopeService`                                                                     | Vai trò + phạm vi người gọi (mã quyền × sơ đồ); `GetUnitAccessAsync`; `UsePublicViewAsync`                                                                                                     |
| **Cấu hình**              | `WorkCategoryService`, `MaterialPurposeService`, `WorkReportSettingService`                                     | CRUD; đổi cấu hình → đồng bộ form                                                                                                                                                              |
| **Tuần**                  | `WorkWeekCalculator`, `WorkWeekService`, `WorkWeekGeneratorService` (hosted, 6 giờ/lần)                         | Tuần ISO, hạn hiệu lực, tạo kỳ tuần + đồng bộ form                                                                                                                                             |
| **Đơn vị**                | `WorkReportUnitService`, `WorkReportUnitSyncService`, `WorkReportUnitPrefixes`, `WorkReportUnitEngineerService` | CRUD đơn vị, tự tạo theo sơ đồ, gợi ý tiền tố, phân công kỹ sư                                                                                                                                 |
| **Form**                  | `WeeklyFormService`                                                                                             | `SyncFormsAsync`, quyền + trạng thái form (`GetContextAsync`), form xem được, khung lưới, **Tổng hợp** (`BuildSummaryAsync`, `SummaryCapacity`, tách Chủ nhật HC), mở khóa                     |
|                           | `WeeklyFormRules`, `WeeklyFormContext`                                                                          | Mở / khóa theo giai đoạn (`ReportOpensAt`), quyền tại thời điểm, số La Mã, tiêu đề                                                                                                             |
| **Dòng công việc**        | `WorkPlanService`, `WorkReportService`                                                                          | Lưới, tổng hợp (nạp dữ liệu), thêm / sửa / xóa dòng theo giai đoạn                                                                                                                             |
|                           | `WorkItemSupport`                                                                                               | Dùng chung: mã (`ResolveCodeAsync`), người thực hiện (`BuildWorkersAsync`, kiểm người vắng), KTV (`ResolveEngineersAsync`, `EnsureRowEngineerAsync`), thiết bị, rowVersion, tên người sửa cuối |
|                           | `WorkItemMapper`                                                                                                | Entity → DTO; `EffectiveActualMinutes`, `RequiredWorkerCount`                                                                                                                                  |
|                           | `WorkReportPlanSync`                                                                                            | Đồng bộ kế hoạch → báo cáo (dòng, vật tư, người, GPLV/5S, gom mã `GroupReportCodes`)                                                                                                           |
|                           | `WorkerOptionService`                                                                                           | Gợi ý người thực hiện (tổ / tổ gợi ý, kèm ngày vắng)                                                                                                                                           |
|                           | `WorkMaterialServices`                                                                                          | `WorkPlanMaterialService` / `WorkReportMaterialService` (chung `WorkMaterialServiceBase`)                                                                                                      |
| **Nhân sự**               | `WorkAttendanceCalculator`                                                                                      | Công ngày, quy đổi theo ngày / khoảng / tuần, cảnh báo vượt, `IsSundayOnly`, `CountWorkedDays`                                                                                                 |
|                           | `WorkReportAttendanceService`                                                                                   | Tab Nhân sự, tick vắng                                                                                                                                                                         |
| **Trang công khai**       | `WorkReportDashboardService`                                                                                    | Hôm nay / ngày mai, dashboard tuần                                                                                                                                                             |
| **Excel**                 | `WorkReportExportService`, `WorkReportExcelBuilder`, `WorkReportExcelChart`                                     | Xuất file (sheet tổ, Tổng hợp + Chủ nhật + biểu đồ, Vật tư); định dạng số; sửa trùng Id định dạng số của ClosedXML                                                                             |
|                           | `WorkReportExcelTemplate`                                                                                       | File mẫu nhập (phiên bản 4, `_META`, cột ẩn, HD NHẬP LIỆU)                                                                                                                                     |
|                           | `WorkReportImportReader`, `WorkReportImportParser`                                                              | Đọc file mẫu; đọc ô (ngày, phút, %, người, đầu mục…)                                                                                                                                           |
|                           | `WorkReportPasteParser`                                                                                         | Nhận dạng dòng / cột của nội dung dán                                                                                                                                                          |
|                           | `WorkReportImportService`                                                                                       | Xem trước / kiểm tra / lưu cho cả nhập file và dán: so web, mã tạm, nhận dòng theo nội dung (`ContentMatcher`), xung đột, lưu 1 transaction                                                    |
| **Tiện ích**              | `TextNormalizer`                                                                                                | Bỏ dấu, khóa so khớp                                                                                                                                                                           |
| **Realtime (không dùng)** | `WorkReportNotifier`, `Hubs/WorkReportHub`, `Hubs/WorkReportPresence`                                           | Còn map hub và gọi notifier nhưng Client không kết nối (mục 10)                                                                                                                                |

### 8.3 Còn lại

| Thư mục                | Nội dung                                                                                                                                                                                                                                                   |
| ---------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Entities/`            | Mục 6; hằng số: `WorkReportDefaults`, `LaborTypes`, `WorkReportPhases`, `FormPhaseStatuses`, `WorkPermitValues`                                                                                                                                            |
| `DTOs/`                | `WeeklyFormDto` (lưới, Tổng hợp, request lọc), `WorkItemDto`, `WorkMaterialDto`, `WorkReportAttendanceDto`, `WorkReportDashboardDto`, `WorkReportImportDto`, `WorkReportPasteDto`, `WorkReportExportDto`, cấu hình / đơn vị / tuần / scope                 |
| `Validators/`          | `WorkItemRequestValidator` (1 ngày, trong tuần, phút, GPLV, mã ≤ 50…), `WorkMaterialRequestValidator`, cấu hình / đơn vị / tuần                                                                                                                            |
| `Repositories/`        | `WeeklyFormRepository` (bộ đếm mã UPDLOCK, `LockCodesAsync` sp_getapplock), `WorkItemRepository<,>` (dòng; `GetCodeUsagesAsync`, `GetDeletedByFormIdsAsync`), `WorkMaterialRepository<>`, `WorkReportAbsenceRepository`, cấu hình / đơn vị / tuần          |
| `WorkReportsModule.cs` | Đăng ký DI + hosted service                                                                                                                                                                                                                                |
| Ngoài module           | `Data/Configurations/*` (Fluent API), `Data/Seeders/WorkReportSeeder.cs`, `Shared/Constants/PermissionCodes.cs` + `IdentitySeedData.cs` (mã quyền), `Data/Scripts/AddWorkReportPages.sql`, `SplitWorkReportManagePermissions.sql`, `FixShiftCrewUnits.sql` |

Quy tắc DI: `WeeklyFormService` **không** phụ thuộc `WorkReportUnitService`, `WorkReportUnitEngineerService`,
`WorkReportSettingService` (3 service này gọi `SyncFormsAsync`). Module khác chỉ gọi qua Service interface
(`IAssignmentService`, `IEmployeeService`, `IEquipmentService`, `IOrgUnitService`).

---

## 9. Bản đồ file — Client (`src/modules/workReports`)

| Nhóm                   | File                                                                                                      | Nhiệm vụ                                                                                                                                               |
| ---------------------- | --------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Trang**              | `pages/WorkReportPage`, `WorkReportManagementPage`, `WorkReportSettingsPage`, `FactoryWorkReportPage`     | 4 route mục 3.1                                                                                                                                        |
| **Khung trang**        | `components/WorkReportWorkspace`                                                                          | Chọn xưởng / giai đoạn / tuần, các tab, lọc tổ/kíp + ngày, nút nhập / dán / xuất; bọc `memo` các bảng nặng                                             |
| **Bảng công việc**     | `components/WorkGridView`                                                                                 | Chọn bảng theo giai đoạn, lọc ngày, xem Bảng chung / Theo sheet (`UnitSheetSlider`)                                                                    |
|                        | `components/grid/PlanGridTable`, `ReportGridTable`                                                        | Bảng kế hoạch / báo cáo, sửa tại chỗ, Lưu / Hủy, xung đột                                                                                              |
|                        | `components/grid/sheetGridShared`                                                                         | Phần chung: dựng dòng (tổ → đầu mục → dòng), cột chung, ô sửa, `useSheetEditor`, chuyển đổi form ↔ request                                             |
|                        | `components/grid/SheetGridHeaders`, `GridRowActions`, `FormUnlockButton`, `gridColumnFilters`             | Dòng tiêu đề tổ / đầu mục, nút thao tác dòng, mở khóa, lọc cột kiểu Excel                                                                              |
|                        | `components/grid/windowedRows`                                                                            | **Chỉ vẽ dòng đang nhìn thấy** khi > 150 dòng (dòng giữ chỗ trên/dưới, giữ ô dòng cũ khi cuộn)                                                         |
|                        | `components/collapsible/*`, `hooks/useCollapsedKeys`                                                      | Thu / mở tổ, đầu mục có hiệu ứng                                                                                                                       |
| **Ô nhập**             | `WorkerSelect`, `MinutesInput` (+ `utils/calculator`), `EquipmentInput`, `MaterialCodeInput`              | Người thực hiện ("Cả tổ", tổ gợi ý, ẩn người vắng, giới hạn số người), phút (`8h`, máy tính), thiết bị, mã vật tư                                      |
| **Vật tư**             | `WorkshopMaterialTable`, `MaterialFormModal`, `ExportMaterialImageButton` (+ `utils/materialImage`)       | Tab Vật tư, form vật tư, xuất ảnh                                                                                                                      |
| **Tổng hợp**           | `WorkSummaryTable`                                                                                        | Bảng chính + cột Nhân lực CN + bảng phụ Giờ công Chủ nhật + biểu đồ tròn                                                                               |
| **Nhân sự**            | `attendance/AttendanceSheet`, `AttendanceWarning`, `utils/attendanceText`                                 | Tick vắng, dòng Vắng / Có mặt / Quy đổi, cảnh báo                                                                                                      |
| **Đơn vị**             | `UnitManagementPanel`, `UnitFormModal`, `UnitEngineersModal`                                              | Tab Đơn vị & kỹ sư                                                                                                                                     |
| **Cấu hình**           | `settings/GeneralSettingForm`, `CategoryPanel`, `MaterialPurposePanel`, `WeekDeadlinePanel`               | Trang cấu hình                                                                                                                                         |
| **Nhập / dán Excel**   | `ImportExcelButton`, `import/ImportPreviewModal`, `import/PasteExcelButton`, `import/PasteColumnStrip`    | Luồng mục 4.8, 4.9                                                                                                                                     |
| **Xuất**               | `ExportExcelButton` (+ `api/workReportExport`), `ExportGridImageButton` (+ `utils/workGridImage`)         | Excel, ảnh bảng công việc                                                                                                                              |
| **Trang công khai**    | `public/PublicDailyView`, `PublicDashboardView`, `DashboardCharts`                                        | Hôm nay / ngày mai, dashboard                                                                                                                          |
| **Khác**               | `ConflictResolveModal` (+ `utils/conflictFields`), `FormStatusTag`                                        | Hộp thoại 409, trạng thái form                                                                                                                         |
| **Dữ liệu**            | `api/workReportsApi`, `hooks/useWorkReportQueries`                                                        | Gọi API, React Query (`DATA_QUERY_OPTIONS`: staleTime 5 phút)                                                                                          |
|                        | `hooks/useWorkReportLiveUpdates`                                                                          | `useWorkReportAutoRefresh`: tải lại tab đang xem mỗi 1 giờ (khi tab trình duyệt đang hiện) + `refresh()` cho nút ↻; các hook realtime cũ giữ dạng rỗng |
|                        | `hooks/workReportViewContext`                                                                             | Trang công khai / trang nhập (chọn API public)                                                                                                         |
| **Hằng số & tiện ích** | `constants/sheetTable`, `constants/workReportOptions`, `utils/sheetTableColumns`, `utils/workReportUtils` | Class bảng, lựa chọn GPLV…, gộp ô dòng tiêu đề, đếm người / "Cả tổ" (`all:n`, `grp:id:n`)                                                              |
| **Kiểu**               | `types/workReports`                                                                                       | Toàn bộ kiểu dữ liệu API                                                                                                                               |

---

## 10. Vận hành, hiệu năng, giới hạn đã biết

### 10.1 Máy chủ IIS & realtime

- Máy IIS là **Windows 11 Pro**: IIS chỉ xử lý **tối đa 10 request đồng thời cho cả máy** (dùng chung nhiều hệ thống).
  SignalR giữ 1 request / tab suốt thời gian mở → vài tab là treo mọi trang.
- Đã **tắt realtime ở Client** (05/12): không gọi `negotiate`; IIS site API chặn thêm `/api/hubs` bằng Request Filtering
  (kiểm tra lại `web.config` sau mỗi lần publish đè).
- Thay bằng tự tải lại: **1 giờ / lần** cho tab đang xem; quay lại tab trình duyệt sau ≥ 1 giờ thì tải ngay; dữ liệu
  coi là mới trong 5 phút (đổi tab trong trang không gọi lại API). Muốn thấy thay đổi của người khác: nút ↻ / F5.
  Chống ghi đè vẫn do rowVersion (409), không phụ thuộc realtime.
- Muốn bật lại realtime: chạy BE bằng Kestrel (Windows Service) hoặc chuyển lên Windows Server.
- Pool BE nên đặt `Idle Time-out = 0`, `Start Mode = AlwaysRunning`. CORS đã có `SetPreflightMaxAge(2 giờ)`.

### 10.2 Hiệu năng bảng lớn (xưởng ~1.000 dòng / tuần)

- Bảng công việc **chỉ vẽ dòng đang nhìn thấy** khi > 150 dòng (`windowedRows`): dòng giữ chỗ trên / dưới, đo cao dòng
  thật, dòng đang thu gọn không vẽ, ô của dòng đã vẽ không vẽ lại khi cuộn, vẽ dòng mới khi trình duyệt rảnh
  (`startTransition`), cuộn quá nhanh thì vẽ ngay. Ctrl+F của trình duyệt chỉ tìm trong dòng đang vẽ (lọc cột vẫn đủ).
- `WorkReportWorkspace` bọc `memo` các bảng nặng + props ổn định → đổi tab không vẽ lại bảng ẩn.

### 10.3 Khi triển khai bản mới

1. `dotnet ef database update --configuration Release` (Server đang chạy khóa `bin/Debug`).
2. Khởi động lại Server (seeder thêm mã quyền mới nếu có) → gán quyền cho role ở Phân quyền.
3. Trang + menu trên DB đang dùng: `Data/Scripts/AddWorkReportPages.sql` (chạy lặp lại an toàn).
4. Client build lại và chép thư mục build lên IIS.

### 10.4 Giới hạn đã biết (chấp nhận)

- Nhập lại file cũ mà **sửa hạng mục / ngày / thiết bị / đầu mục** của dòng đã nhập → thành dòng mới (cần "khóa dòng ẩn",
  có migration, nếu sau này hay gặp).
- 2 kỹ sư cùng làm 1 việc trong 1 ngày ghi **1 dòng** (không thêm dòng thứ 2 giống hệt qua Excel; muốn thì tích Thêm lại).
- Dòng cũ nhiều ngày (trước 01/12) vẫn hiện khoảng ngày; sửa thì lưu thành 1 ngày.
- Lọc ngày KIP dùng "ngày có việc" nên ngày nghỉ ca nằm giữa dòng nhiều ngày cũ không bỏ được.
- File mẫu nhập (sheet Tổng hợp công thức) chưa tách Chủ nhật HC (chỉ file xuất có).
- GĐ 3 chưa làm: lịch sử thay đổi từng ô, ghi thời điểm khóa, cảnh báo trước hạn trên web.
