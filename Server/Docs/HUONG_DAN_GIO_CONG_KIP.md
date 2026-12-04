# GIỜ CÔNG & NHÂN LỰC QUY ĐỔI CỦA TỔ KÍP (module `WorkReports`)

> Chốt với người dùng 04/12/2026. **File này thay phần công thức KIP** ở `HUONG_DAN_BAO_CAO_TUAN.md` mục 3.6, 29 (Tổng hợp lọc ngày) và 31 (Nhân sự tổ). Chỗ nào ở đó còn ghi "KIP công ngày = tuần ÷ 7 ≈ 352,49" là **cách cũ, đã bỏ**.
> Trạng thái: 🟨 **đã code 04/12/2026, chờ người dùng kiểm tra trên web** (BE + FE theo mục 6; `HUONG_DAN_BAO_CAO_TUAN.md` mục 3.6, 29, 31 đã trỏ về file này). Ghi chú code: tài liệu nhắc "dòng không bị hủy" nhưng chức năng hủy đã bỏ (01/12/2026, mục 33) nên chỉ xét phút &gt; 0.

---

## 1. Chế độ làm việc của kíp (thực tế)

- Mỗi xưởng có **3 kíp A, B, C**. **Mỗi kíp là 1 đơn vị báo cáo riêng** (tổ `GROUP` dưới nhóm "Kỹ sư … - Theo ca", `LaborType = KIP`, mục 23 của HUONG_DAN). Ví dụ "Tổ Cơ điện - Kíp A", "… - Kíp B", "… - Kíp C" là 3 dòng riêng ở Tổng hợp.
- Mỗi người (và cả kíp) **làm 12 giờ, nghỉ 24 giờ**, luân phiên. Chu kỳ 36 giờ → **2 ca mỗi 3 ngày**. Mỗi ngày lịch có 2 ca (ngày / đêm) do 2 trong 3 kíp làm, kíp còn lại nghỉ.
- **Ngày kíp đi làm: cả kíp cùng làm 1 ca.** Ca 12 giờ tính **10 giờ hiệu dụng = 600 phút/người** (trừ 2 giờ nghỉ giữa ca).
- Ngày kíp nghỉ ca: kíp không có việc, không khai giờ công.

## 2. Hai hằng số và ý nghĩa

| Hằng số                                                                                                | Giá trị                                                    | Dùng khi                                                                      | Ý nghĩa                                                                                                                                   |
| ------------------------------------------------------------------------------------------------------ | ---------------------------------------------------------- | ----------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| **Giờ công tuần KIP** (`WorkReportSetting.ShiftMinutesPerWeek`, chụp vào `WeeklyForm.CapacityMinutes`) | **2.467,44 phút** = `((2×10×7/3 × 4,33) − 24) / 4,33 × 60` | Xem **cả tuần, không lọc ngày**                                               | Định mức 1 người/tuần: 7 ngày × 2/3 ca/ngày × 10 giờ = 46,67 giờ; quy ra tháng (× 4,33), trừ 24 giờ nghỉ/tháng, quy lại tuần = 41,124 giờ |
| **Công 1 ca KIP** (mới, `WorkReportDefaults.ShiftMinutesPerShift`)                                     | **600 phút**                                               | Xem **theo ngày / khoảng ngày** (Tổng hợp có lọc ngày, tab Nhân sự theo ngày) | 1 người làm 1 ca trong ngày kíp đi làm                                                                                                    |

Vì sao theo ngày dùng **600**, không dùng 352,49 hay 528,74:

- **352,49** = 2.467,44 ÷ 7 là **bình quân mỗi ngày lịch** (gồm cả ngày kíp nghỉ ca). Đem so với ngày kíp đi làm thì quy đổi bị **cao gấp ~1,7 lần** → cảnh báo vượt sai. Ví dụ Kíp B ngày 04/12/2026: 15.885 phút ÷ 352,49 = **45,07** > 29 người có mặt (sai thực tế).
- **528,74** = 2.467,44 ÷ (7 × 2/3) là 1 ca **đã trừ 24 giờ nghỉ/tháng**. Nhưng ngày nghỉ của từng người **đã được tick vắng** ở tab Nhân sự (có mặt giảm theo) → trừ thêm lần nữa là trừ 2 lần. Ví dụ trên ra 30,04 > 29, vẫn cảnh báo sai.
- **600** = 10 giờ hiệu dụng của 1 ca, không trừ nghỉ (giống tổ HC dùng 450 = 7,5 giờ/ngày, không trừ nghỉ). Ví dụ trên ra **26,48 ≤ 29**, đúng thực tế (bình quân 15.885 ÷ 29 ≈ 548 phút/người, dưới 600).
- Tổng cả tuần vẫn dùng 2.467,44 (định mức tuần đã tính 2/3 số ngày đi ca và nghỉ tháng).

## 3. Quy tắc tính (chỉ áp dụng đơn vị `LaborType = KIP`; HC giữ nguyên)

### 3.1 "Ngày có việc" của kíp

- Trong khoảng đang xem (đã cắt theo tuần), một ngày là **ngày có việc** khi có ít nhất 1 dòng của kíp **phủ ngày đó** (cột (7) từ ngày bắt đầu → ngày kết thúc), **dòng không bị hủy và có phút > 0**.
  - Báo cáo: phút = giờ thực tế (12); dòng chưa nhập thực tế thì theo quy tắc phút đang dùng ở chỗ đó (Tổng hợp: chưa nhập = chưa tính, mục 26; tab Nhân sự: trống = kế hoạch, mục 31).
  - Kế hoạch: phút = (11).
- Ngày kíp không có dòng nào (ngày nghỉ ca, hoặc chưa nhập) **không tính** vào số ngày → không làm giảm quy đổi, không cảnh báo.
- Dòng nhiều ngày: phút **chia đều** cho các ngày trong khoảng của dòng (như hiện tại, KIP tính mọi ngày kể cả Chủ nhật); mỗi ngày đó đều là ngày có việc. Hệ thống không biết lịch ca thật nên không bỏ được ngày nghỉ ca nằm giữa 1 dòng nhiều ngày — chấp nhận.

### 3.2 Tổng hợp (tab Tổng hợp, `SummaryCapacity`)

| Trường hợp                                                  | Giờ công hiệu dụng của kíp                 | Nhân lực quy đổi                                                     |
| ----------------------------------------------------------- | ------------------------------------------ | -------------------------------------------------------------------- |
| **Không lọc ngày**                                          | `CapacityMinutes` của form (2.467,44)      | tổng phút ÷ 2.467,44 (= số người theo định mức tuần) — **không đổi** |
| **Có lọc ngày** (1 ngày, nhiều ngày, kể cả chọn đủ T2 → CN) | **600 × số ngày có việc** trong khoảng lọc | tổng phút ÷ (600 × n) (= số người bình quân mỗi ca)                  |
| Có lọc ngày nhưng **0 ngày có việc**                        | 0                                          | 0, không cảnh báo                                                    |

- DTO dòng: `dailyCapacityMinutes = 600`, `capacityDays = n` (số ngày **có việc**, không phải số ngày lịch). Tooltip / chú thích ghi "600 phút/ca × n ngày có việc = … phút".
- Lưu ý: lọc đủ 7 ngày **không** ra lại 2.467,44 (khác HC). Hai con số trả lời 2 câu hỏi khác nhau: không lọc = "cần bao nhiêu người trong tuần theo định mức"; có lọc = "bình quân mỗi ca cần bao nhiêu người". Dòng **Tổng cộng** vẫn = cộng quy đổi các dòng.

### 3.3 Tab Nhân sự & cảnh báo vượt (`WorkAttendanceCalculator`)

- **Theo ngày**: quy đổi ngày = phút của ngày ÷ **600**. Ngày không có việc: quy đổi 0, không cảnh báo. **Vượt** khi quy đổi (làm tròn 2 số) > có mặt ngày đó (quân số − vắng).
- **Khoảng nhiều ngày** (Tổng hợp có lọc ngày): so quy đổi của khoảng (mục 3.2) với **có mặt bình quân trên các ngày có việc**; vượt chỉ khi quy đổi khoảng lớn hơn.
- **Cả tuần** (không lọc ngày; cột cuối tab Nhân sự): giữ như cũ — quy đổi tuần = tổng phút ÷ 2.467,44, so có mặt bình quân 7 ngày; vượt chỉ khi quy đổi tuần lớn hơn.
- **Chỉ đỏ ngày vượt** (chốt 04/12/2026): ngày lẻ vượt chỉ tô đỏ ô của ngày đó; **không** làm đỏ ô cả tuần / ô khoảng ngày (giống quy tắc 03/12/2026 của HC).
- **Có mặt** của kíp vẫn = quân số kíp − người vắng hôm đó. Ngày kíp đi làm thì đúng là số người vào ca, nên so với quy đổi theo 600 là đúng.
- Cả xưởng: như cũ (cộng quy đổi, có mặt các tổ/kíp có quân số).

### 3.4 Tổ hành chính (HC) — không đổi

- Công ngày 450 phút (2.700 ÷ 6), ngày làm T2 → T7 (chỉ chọn Chủ nhật thì tính 1 ngày); không lọc ngày dùng 2.700.

## 4. Ví dụ kiểm tra (dùng làm test)

| #   | Dữ liệu                                                                          | Kết quả đúng                                                                |
| --- | -------------------------------------------------------------------------------- | --------------------------------------------------------------------------- |
| 1   | Kíp B, lọc 04/12/2026, 15.885 phút, có mặt 29                                    | n = 1, giờ công 600, quy đổi **26,48**, không cảnh báo (cách cũ: 45,07, đỏ) |
| 2   | Kíp B, lọc 03/12 → 05/12, việc ngày 03 và 04 (ngày 05 nghỉ ca), tổng 31.000 phút | n = 2, giờ công 1.200, quy đổi **25,83**                                    |
| 3   | Kíp C, lọc 1 ngày kíp nghỉ ca (0 phút)                                           | n = 0, quy đổi 0, không cảnh báo                                            |
| 4   | Kíp A, không lọc ngày, tổng 59.000 phút                                          | 59.000 ÷ 2.467,44 = **23,91** (không đổi so với cũ)                         |
| 5   | Tab Nhân sự kíp B ngày 04/12: 15.885 phút, quân số 30, vắng 1                    | quy đổi 26,48, có mặt 29, không đỏ                                          |
| 6   | Tổ HC, lọc 1 ngày thứ 3, 4.500 phút                                              | 4.500 ÷ 450 = **10** (không đổi)                                            |

## 5. Không đổi

- Cấu hình `ShiftMinutesPerWeek` (2.467,44) và cách chụp vào form; xuất Excel (cả tuần); dashboard / trang Hôm nay (không dùng quy đổi theo ngày); dữ liệu DB (không migration).
- 600 là hằng số trong code (`WorkReportDefaults.ShiftMinutesPerShift`). Muốn chỉnh trên web thì thêm cột cấu hình sau (cần migration) — chưa làm.

## 6. Việc code (khi người dùng bảo làm)

**BE**

- `Entities/WorkReportSetting.cs`: thêm `WorkReportDefaults.ShiftMinutesPerShift = 600m`.
- `Services/WorkAttendanceCalculator.cs`: `DailyCapacity` KIP = 600; tính "ngày có việc" (phút ngày > 0) cho KIP; quy đổi / có mặt bình quân của khoảng theo ngày có việc; cả tuần giữ 2.467,44; sửa chú thích đầu file.
- `Services/WeeklyFormService.cs` (`SummaryCapacity.Of`): KIP có lọc ngày → đếm ngày có việc từ các dòng đã lọc (cần truyền danh sách khoảng ngày của dòng có phút > 0), daily = 600; HC giữ nguyên; sửa chú thích.
- `DTOs/WeeklyFormDto.cs`: sửa chú thích `DailyCapacityMinutes` / `CapacityDays`.

**FE**

- Chỗ hiện "… phút/ngày × n ngày" (tooltip / chú thích Tổng hợp, `utils/attendanceText.ts` nếu có): KIP ghi "600 phút/ca × n ngày có việc".

**Tài liệu sau khi code**: sửa `HUONG_DAN_BAO_CAO_TUAN.md` mục 3.6, 29, 31 trỏ về file này + nhật ký; đổi trạng thái file này.
