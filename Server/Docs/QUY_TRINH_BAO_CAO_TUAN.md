# QUY TRÌNH KẾ HOẠCH TUẦN & BÁO CÁO TUẦN

Tóm tắt luồng làm việc, công thức tính và các tình huống lỗi của chức năng Kế hoạch / Báo cáo công việc tuần. Cập nhật 01/12/2026.
Chi tiết thiết kế, dữ liệu và API xem [HUONG_DAN_BAO_CAO_TUAN.md](HUONG_DAN_BAO_CAO_TUAN.md).

---

## 1. Tổng quan

| Khái niệm        | Ý nghĩa                                                                                                                                    |
| ---------------- | ------------------------------------------------------------------------------------------------------------------------------------------ |
| Đơn vị báo cáo   | 1 tổ trên sơ đồ tổ chức (hoặc đơn vị tự đặt). Tổ hành chính tính giờ **HC**, tổ kíp A/B/C (dưới nhóm "Kỹ sư … - Theo ca") tính giờ **KIP** |
| Form tuần        | Dữ liệu của 1 đơn vị trong 1 tuần, gồm 2 giai đoạn: **Kế hoạch** và **Báo cáo**                                                            |
| Tuần             | Thứ 2 → Chủ nhật, số tuần theo ISO; tháng lấy theo ngày thứ 2                                                                              |
| Dòng từ kế hoạch | Dòng báo cáo tự sinh từ 1 dòng kế hoạch                                                                                                    |
| Việc phát sinh   | Dòng thêm thẳng ở báo cáo, không có trong kế hoạch (nền cam nhạt)                                                                          |
| Việc không làm   | Dòng từ kế hoạch không thực hiện: để trống (12) Thực tế, ghi lý do ở (17) Diễn giải (bỏ chức năng Hủy từ 01/12/2026)                       |

### Dòng thời gian của tuần N

```
            Tuần N−1                    Tuần N                       Tuần N+1
  ───────────────────────────┬──────────────────────────────┬────────────────────
  Lập KẾ HOẠCH tuần N        │ T2 11:00: khóa kế hoạch N     │
                             │   = cùng lúc mở BÁO CÁO N     │ T2 11:00: khóa báo cáo N
                             │ (kế hoạch tự đồng bộ sang)    │ (cùng lúc khóa kế hoạch N+1)
```

- Hạn mặc định: **thứ 2, 11:00**. Admin chỉnh hạn theo tuần (toàn nhà máy hoặc riêng xưởng).
- Báo cáo tuần N **mở đúng lúc kế hoạch tuần N đến hạn** (đổi hạn kế hoạch thì giờ mở báo cáo đổi theo). Trước giờ đó báo cáo hiện "Chưa mở". Kế hoạch chỉ còn mở song song với báo cáo khi được mở khóa sau hạn.
- Cảnh báo sắp hết hạn trên web trước 2 ngày.
- Quá hạn → **không ai sửa được** cho tới khi người có quyền `unlock` mở khóa (tối đa 30 ngày, khóa lại được ngay).

---

## 2. Quy trình từng bước

### Bước 0 — Chuẩn bị (quản trị / quản đốc, làm 1 lần)

1. Admin cấu hình: đầu mục công việc (A→I), mục đích vật tư, hằng số giờ công HC/KIP, hạn nộp, xưởng hiện trên trang công khai.
2. Hệ thống **tự tạo đơn vị báo cáo** cho mọi tổ đang hoạt động trên sơ đồ (khi mở lưới hoặc tác vụ nền 6 giờ/lần), kèm form tuần hiện tại và tuần kế hoạch.
3. Quản đốc chỉnh đơn vị: tên, tiền tố mã, thứ tự; xóa / ngừng dùng đơn vị không báo cáo; thêm đơn vị tự đặt (chọn tổ gợi ý người thực hiện).
4. Phân công kỹ sư phụ trách (KTV) cho từng tổ/kíp. Kỹ sư trên sơ đồ chỉ là **gợi ý**, phải được xác nhận:
   - Tổ HC: đội trưởng/phó hoặc quản đốc/phó.
   - Tổ kíp: chỉ quản đốc/phó.

### Bước 1 — Lập kế hoạch tuần N (trong tuần N−1)

1. KTV vào **Báo cáo tuần** → chọn tuần N → giai đoạn **Kế hoạch tuần tới**.
2. Bấm **+ Thêm dòng** trong đầu mục cần nhập, điền:
   - (3) Đầu mục, (5) Thiết bị (chọn danh mục hoặc gõ), (6) Hạng mục — **bắt buộc**.
   - (7) Ngày thực hiện — **bắt buộc, chỉ 1 ngày** (việc nhiều ngày thì mỗi ngày 1 dòng).
   - (9) Người thực hiện: "Cả tổ" hoặc chọn từng người / gõ tên tự do.
   - (10) KTV phụ trách: mặc định người nhập, chọn thêm KTV cùng tổ.
   - (8) Số người — tự đếm theo (9). Chưa biết ai làm (người có thể nghỉ hôm đó) thì để trống (9) và gõ số người vào (8) (cả trên web và file Excel).
   - (11) Giờ công kế hoạch (phút) — **bắt buộc**; gõ `8h` tự đổi.
   - (15) GPLV, (16) 5S dự kiến — chép sang báo cáo làm giá trị mặc định (30/11/2026).
   - (18) Ghi chú.
3. Lưu → hệ thống cấp **mã công việc** (vd `TCDKB-LV3-07`).
4. Thêm **vật tư dự kiến** (gắn với mã công việc, số lượng KH).
5. Có thể nhập hàng loạt bằng Excel (Bước 4).
6. Đến **thứ 2 tuần N, 11:00** → kế hoạch tự khóa.

### Bước 2 — Báo cáo tuần N (từ lúc kế hoạch tuần N đến hạn, mặc định T2 11:00)

Khi báo cáo mở, **mỗi dòng kế hoạch tự có 1 dòng báo cáo** (kèm vật tư kế hoạch). Không cần bấm "Đưa vào".

**a) Dòng từ kế hoạch**

- Cột (1)–(11) chỉ xem, trừ (9); **không xóa**.
- Nhập: (9) Người thực hiện, (12) Thực tế, (14) Kết quả %, (15) GPLV, (16) 5S, (17) Diễn giải, (18) Ghi chú.
- (9) Người thực hiện:
  - Kế hoạch chỉ ghi số người ở (8) → ô (9) đỏ "Chọn n người": chọn **đúng n** người.
  - Kế hoạch có tên → đổi được người, nhưng **số người giữ đúng như kế hoạch**.
  - Người **vắng đúng ngày** (tab Nhân sự tổ) → tên **chữ đỏ**; phải đổi người khác mới lưu được dòng.
  - "Cả tổ" → theo kế hoạch (tự trừ người vắng), không đổi.
- (15) GPLV, (16) 5S có sẵn giá trị của kế hoạch (sửa được). Chưa sửa thì không tính là "đã nhập"; kế hoạch đổi (khi mở khóa) thì đổi theo, đã sửa ở báo cáo thì giữ.
- Dòng chưa nhập: bấm vào ô "Nhập" ở cột (12)–(18) → vào chế độ sửa → **Lưu**. Sau khi lưu mới hiện nút bút để sửa lại.

**b) Việc trong kế hoạch không làm**

- Để trống (12) Thực tế (không tính giờ công) và ghi lý do ở **(17) Diễn giải**. Không có nút Hủy.

**c) Việc phát sinh**

- Bấm **+ Thêm dòng** → điền như kế hoạch, **bắt buộc** (11) Giờ KH; nhập (12) Thực tế để được tính công.
- Sửa / xóa mọi cột.

**d) Vật tư**

- Vật tư kế hoạch: điền **số lượng thực tế** (không làm thì nhập 0, không xóa).
- Thêm vật tư phát sinh gắn với mã công việc.

**e)** Đến **thứ 2 tuần N+1, 11:00** → báo cáo tự khóa, số liệu hiện trên trang công khai cho BGĐ.

### Bước 3 — Sửa kế hoạch sau khi báo cáo đã mở

Chỉ làm được khi kế hoạch được **mở khóa**.

| Thao tác trên kế hoạch                        | Ảnh hưởng tới báo cáo                                                                                                           |
| --------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------- |
| Thêm dòng                                     | Tự thêm dòng báo cáo tương ứng                                                                                                  |
| Sửa dòng                                      | Cột (3)–(11) của dòng báo cáo cập nhật theo; GPLV / 5S đổi theo nếu báo cáo chưa sửa 2 ô này; phần đã nhập ở báo cáo giữ nguyên |
| Đổi người / số người ở (8)(9)                 | (9) của báo cáo **lấy lại theo kế hoạch** (bỏ người KS đã chọn); không đổi người thì giữ người KS đã chọn                       |
| Xóa dòng — báo cáo **chưa có số liệu**        | Xóa luôn dòng báo cáo                                                                                                           |
| Xóa dòng — báo cáo **đã có số liệu**          | **Bị chặn**: để trống (12), ghi lý do ở (17) của báo cáo                                                                        |
| Thêm / sửa / xóa vật tư kế hoạch              | Vật tư báo cáo cập nhật theo; vật tư đã nhập SL thực tế → thành vật tư phát sinh                                                |

Báo cáo đã khóa thì **không** đồng bộ nữa.

### Bước 4 — Nhập Excel (kế hoạch hoặc báo cáo)

1. Bấm **Nhập Excel** → **Tải file mẫu** (đúng xưởng, tuần, giai đoạn đang chọn).
2. Điền file. Quy tắc:
   - **Ô trống = giữ giá trị trên web**. Muốn xóa giá trị thì sửa trên web.
   - Không xóa dòng nào trên web qua Excel.
   - Dòng mới: để trống mã (4) hoặc ghi **mã tạm** (vd `M1`) để gắn vật tư.
   - (7) chỉ ghi 1 ngày. Báo cáo: (9) của dòng từ kế hoạch ghi đúng số người kế hoạch; tên đỏ = người vắng, phải đổi.
3. Tải file lên → **Màn xem trước** (chưa ghi gì vào DB):

   | Biểu tượng (cột cuối) | Trạng thái                                       |
   | --------------------- | ------------------------------------------------ |
   | ✔ xanh                | Mới / Sửa / Không đổi                            |
   | ✖ đỏ                  | Lỗi — phải sửa ngay trên màn xem trước           |
   | ! cam                 | Xung đột — dòng bị sửa trên web sau khi tải file |
   | – xám                 | Bỏ qua                                           |
   - Ô khác web nền xanh (rê chuột xem giá trị web); ô lỗi viền đỏ.
   - Sửa ô → **tự kiểm tra lại** sau 0,6 giây.
   - Dòng mới: nút thùng rác để bỏ khỏi lần nhập. Dòng có sẵn: tích **Bỏ qua** để không lưu. Dòng xung đột: tích **Ghi đè** để lưu bản trong file.

4. Bấm **Lưu** → lưu mọi dòng hợp lệ trong **1 giao dịch**: lỗi giữa chừng thì không dòng nào được lưu.

---

## 3. Công thức tính

### 3.1 Trên từng dòng

| Cột                | Công thức / quy tắc                                                                                                                                                      |
| ------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| (1) TT             | Đánh số trong từng đầu mục                                                                                                                                               |
| (4) Mã công việc   | `{Tiền tố đơn vị}-{Hậu tố đầu mục}-{STT 2 số}`. STT = số lớn nhất đã cấp trong (form, đầu mục) + 1; số đã cấp **không dùng lại** kể cả khi xóa. Đổi đầu mục → cấp mã mới |
| (8) Số người       | Đếm người ở (9). "Cả tổ" = số nhân viên của tổ trên sơ đồ lúc lưu (báo cáo: trừ người vắng). Báo cáo, dòng từ kế hoạch: = số người kế hoạch (phải chọn đủ)               |
| (11), (12) gõ `8h` | `Số người × 8 × 60` phút. Gõ số trần = số phút                                                                                                                           |
| (13) Chênh lệch    | `(12) Thực tế − (11) Kế hoạch`. **Trống** khi chưa nhập (12)                                                                                                             |
| (14) Kết quả       | 0–100%, Excel ghi `0,9` hiểu là 90%                                                                                                                                      |

### 3.2 Giờ công được tính

| Loại dòng                          | Giờ KH tính vào                                    | Giờ thực tế tính vào |
| ---------------------------------- | -------------------------------------------------- | -------------------- |
| Dòng kế hoạch (giai đoạn Kế hoạch) | (11)                                               | —                    |
| Dòng báo cáo có nhập (12)          | (11)                                               | (12)                 |
| Dòng báo cáo **chưa nhập** (12)    | (11)                                               | **0** (chưa tính)    |

### 3.3 Tổng hợp theo tổ/kíp

```
Tổng phút        = Σ phút của mọi dòng được tính (kể cả đầu mục không hiện cột)
                   - Kế hoạch: cộng (11)
                   - Báo cáo : cộng (12) (chưa nhập = 0)
Nhân lực quy đổi = Tổng phút ÷ Giờ công hiệu dụng/tuần (làm tròn 2 số)
Số đầu mã vật tư = số MÃ vật tư khác nhau (không cộng số lượng; chưa có mã thì đếm theo tên)
```

Giờ công hiệu dụng/tuần (chụp vào form, admin chỉnh được):

| Loại | Công thức                                  | Kết quả             |
| ---- | ------------------------------------------ | ------------------- |
| HC   | `7,5 giờ × 60 × 6 ngày`                    | **2.700 phút**      |
| KIP  | `((2 × 10 × 7/3 × 4,33) − 24) ÷ 4,33 × 60` | **≈ 2.467,44 phút** |

Ví dụ: tổ HC báo cáo tổng 5.400 phút → nhân lực quy đổi = 5.400 ÷ 2.700 = **2,00 người**.

Lọc theo ngày ở tab Tổng hợp: giờ công hiệu dụng = **công ngày × số ngày làm** trong khoảng lọc.

| Loại | Công ngày                           | Số ngày làm                                                 |
| ---- | ----------------------------------- | ----------------------------------------------------------- |
| HC   | 2.700 ÷ 6 = **450 phút** (7,5 × 60) | Ngày trong khoảng, bỏ Chủ nhật (chỉ chọn Chủ nhật = 1 ngày) |
| KIP  | 2.467,44 ÷ 7 ≈ **352,49 phút**      | Mọi ngày trong khoảng                                       |

Ví dụ: lọc 30/11, tổ HC 4.500 phút → 4.500 ÷ 450 = **10,00 người**.

Dòng tổng xưởng = cộng các tổ (tổng phút, giờ hiệu dụng, nhân lực).

### 3.4 Dashboard / trang công khai

```
% thực hiện = Giờ thực tế ÷ Giờ kế hoạch
```

- Giờ kế hoạch lấy **theo kế hoạch, gồm cả việc không làm**; việc không làm có (12) trống = 0 giờ thực tế, nên % thực hiện phản ánh việc không làm.
- "Báo cáo hôm nay" = dòng có khoảng ngày phủ ngày chọn; "Kế hoạch ngày mai" = dòng kế hoạch phủ ngày kế tiếp.

### 3.5 Xuất Excel

- Ô (12) trống = chưa nhập / không làm.
- File mẫu nhập (phiên bản 4): Chênh lệch = `IF(L="", "", N(K) − N(L))`; Tổng hợp cộng (12) theo đầu mục.

### 3.6 Xuất ảnh PNG (01/12/2026)

- Nút **Xuất ảnh** ở tab Bảng công việc: ảnh bảng công việc theo **tổ/kíp và khoảng ngày đang lọc**, đủ cột như web, không có cột Thao tác.
- Số liệu in đúng như ô trên web (không cộng thêm tổng ở dòng tổ/kíp).

---

## 4. Quyền — ai làm được gì

| Vai trò                      | Thêm / sửa / xóa                                  | Ghi chú                                             |
| ---------------------------- | ------------------------------------------------- | --------------------------------------------------- |
| Kỹ sư phụ trách (`submit`)   | Tổ/kíp được phân công                             | Chỉ sửa / xóa **dòng có tên mình ở cột (10)**       |
| Đội trưởng/phó, quản đốc/phó | Khi được cấp `plan.*` / `report.*`                | Mọi dòng trong đội / xưởng                          |
| Người có `unlock`            | Mở / khóa lại form quá hạn                        | Theo phạm vi chức vụ                                |
| Người có `assign-engineers`  | Phân công kỹ sư                                   | Tổ kíp chỉ quản đốc/phó                             |
| Nhập Excel                   | Cần `work-reports.import` + quyền thêm/sửa của tổ |                                                     |
| BGĐ / mọi người              | Chỉ xem trang công khai                           | Chỉ xưởng được bật công khai                        |

Mọi kiểm tra quyền, khóa, dữ liệu đều chạy lại ở Server; giao diện chỉ ẩn/hiện nút.

---

## 5. Các trường hợp lỗi & tình huống

### 5.1 Lỗi nhập liệu (400)

| Tình huống                                                | Thông báo / xử lý                              |
| --------------------------------------------------------- | ---------------------------------------------- |
| Chưa chọn đầu mục, Hạng mục trống, chưa nhập ngày bắt đầu | Báo đỏ ô tương ứng                             |
| Ngày ngoài tuần (T2–CN)                                   | "Ngày … phải trong tuần dd/MM – dd/MM"         |
| (7) ghi khoảng nhiều ngày                                 | "Thời gian thực hiện chỉ chọn 1 ngày"          |
| Thiếu (11) Giờ KH (kế hoạch, việc phát sinh)              | "Vui lòng nhập giờ công kế hoạch (phút)"       |
| Phút < 0 hoặc > 504.000 (50 người × 7 ngày × 24 giờ)      | Chặn gõ nhầm                                   |
| Kết quả ngoài 0–100%                                      | Báo lỗi                                        |
| GPLV > 20 ký tự                                           | Chọn Có GPLV / Không cần GPLV / Chưa có GPLV   |
| > 50 người thực hiện; "Cả tổ" mà tổ chưa có ai trên sơ đồ | Báo lỗi ô (9)                                  |
| KTV không thuộc danh sách kỹ sư phân công tổ              | Lỗi `engineerIds`                              |
| Báo cáo, dòng từ kế hoạch: chọn sai số người ở (9)        | "Kế hoạch n người: chọn đúng n người"          |
| Người thực hiện vắng ngày của dòng (tab Nhân sự tổ)       | "Người thực hiện vắng ngày làm…": đổi người    |
| Đầu mục ngừng dùng hoặc không áp dụng cho xưởng           | Báo lỗi khi thêm / đổi đầu mục                 |

### 5.2 Lỗi nghiệp vụ

| Tình huống                                                        | Kết quả                                                      |
| ----------------------------------------------------------------- | ------------------------------------------------------------ |
| Thêm / sửa khi form đã khóa (quá hạn)                             | Bị chặn; liên hệ người có quyền `unlock`                     |
| Nhập báo cáo trước lúc kế hoạch cùng tuần đến hạn                 | Trạng thái "Chưa mở", báo giờ mở                             |
| Xóa dòng báo cáo lấy từ kế hoạch                                  | Bị chặn (chỉ xóa được việc phát sinh); không làm thì ghi (17) |
| Sửa cột (1)–(11) (trừ (9)) của dòng từ kế hoạch                   | Server bỏ qua giá trị gửi lên                                |
| Xóa dòng kế hoạch mà báo cáo đã có số liệu (kể cả đã đổi người)   | Bị chặn, hướng dẫn ghi lý do ở (17) của báo cáo              |
| Kỹ sư sửa / xóa dòng của KTV khác (403)                           | "Chỉ KTV phụ trách dòng này (…) mới được sửa/xóa"            |
| Kế hoạch bị xóa từ trước nhưng báo cáo đã có số liệu (dữ liệu cũ) | Dòng báo cáo tự chuyển thành việc phát sinh                  |

### 5.3 Nhiều người cùng nhập

| Tình huống                      | Xử lý                                                                                                                |
| ------------------------------- | -------------------------------------------------------------------------------------------------------------------- |
| Người khác đang sửa dòng        | Cột Thao tác hiện tên người đó + 3 chấm nhấp nháy, nút sửa bị ẩn                                                     |
| Hai người cùng lưu 1 dòng (409) | Hộp thoại so sánh "Bản của bạn / Bản mới nhất": **Tiếp tục sửa**, **Dùng bản mới nhất**, **Ghi đè bằng bản của tôi** |
| Dòng đang sửa bị người khác xóa | Tự thoát chế độ sửa                                                                                                  |
| Mất kết nối cập nhật tức thì    | Tự nối lại (0s, 2s, 5s, 10s, rồi 30s/lần); trang vẫn dùng được, bấm Tải lại để thấy dữ liệu mới                      |

### 5.4 Nhập Excel

| Tình huống                                                                    | Kết quả                                                                                                                      |
| ----------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------- |
| File không phải file mẫu / file mẫu phiên bản cũ (từ 01/12/2026: phiên bản 4) | Từ chối: "hãy tải file mẫu mới"                                                                                              |
| Ngày bị Excel đổi ngày/tháng (máy kiểu Mỹ: gõ 1/12/2026 thành 12/01/2026)     | Ô ngày của file mẫu là ô chữ nên không bị đổi; nếu vẫn bị, ngày ngoài tuần mà đảo lại rơi vào tuần thì tự sửa, cảnh báo vàng |
| File khác xưởng / tuần / giai đoạn đang chọn                                  | Từ chối                                                                                                                      |
| Đổi tên hoặc xóa sheet tổ/kíp                                                 | Từ chối                                                                                                                      |
| File > 10 MB hoặc > 5.000 dòng                                                | Từ chối                                                                                                                      |
| Sửa ô chỉ xem (mã CV, cột (3)–(11) trừ (9) của dòng từ kế hoạch)              | Bỏ qua, có cảnh báo                                                                                                          |
| (9) dòng từ kế hoạch sai số người / ghi "Cả tổ" / có người vắng ngày đó       | Lỗi ô (9); màn xem trước tô đỏ tên vắng                                                                                      |
| Tên người thực hiện không khớp nhân viên tổ                                   | Lưu thành tên tự do (cảnh báo vàng)                                                                                          |
| Tên KTV không khớp kỹ sư phân công                                            | Lỗi, kèm danh sách chọn được                                                                                                 |
| Mã tạm trùng mã web hoặc trùng mã tạm khác                                    | Lỗi                                                                                                                          |
| Kỹ sư nhập dòng của KTV khác                                                  | Dòng bị **Bỏ qua** (ghi lý do)                                                                                               |
| Dòng bị sửa trên web sau khi tải file                                         | Xung đột: mặc định giữ bản web, tích Ghi đè để lưu bản file                                                                  |
| Lỗi khi đang lưu                                                              | "Không lưu được – sheet hàng n: …", không dòng nào được lưu                                                                  |

### 5.5 Thay đổi sơ đồ tổ chức

| Thay đổi                            | Ảnh hưởng                                                   |
| ----------------------------------- | ----------------------------------------------------------- |
| Thêm / điều chuyển / nghỉ nhân viên | Danh sách chọn người cập nhật ngay; dòng cũ giữ tên         |
| Tạo tổ mới                          | Tự thành đơn vị báo cáo                                     |
| Gán kỹ sư mới trên sơ đồ            | Chỉ là gợi ý, cần xác nhận phân công                        |
| Đổi tên tổ / KTV / loại giờ công    | Form chưa khóa báo cáo cập nhật; form đã khóa giữ nguyên    |
| Ngừng dùng tổ                       | Không tạo form mới; form có dữ liệu giữ nguyên              |
| Chuyển tổ sang xưởng khác           | Form chưa khóa đi theo xưởng mới; form đã khóa giữ xưởng cũ |

---

## 6. Lưu ý vận hành

- Sau khi cập nhật code: chạy migration `dotnet ef database update --configuration Release`, rồi **khởi động lại Server**.
- IIS cần bật **WebSocket Protocol** để cập nhật tức thì nhanh; chưa bật thì tự dùng long polling.
- Giờ "Sửa lần cuối" lưu theo UTC, hiển thị theo giờ máy (VN).
- Migration 01/12/2026 (`RemoveReportCancelAddPlanWorkersKey`): dòng đã hủy trước đây → Diễn giải "Không thực hiện: {lý do}", (12) trống.
- Cột GPLV: dữ liệu cũ "Có" / "Không" giữ nguyên; giá trị mới lưu "Có GPLV" / "Không cần GPLV" / "Chưa có GPLV".
