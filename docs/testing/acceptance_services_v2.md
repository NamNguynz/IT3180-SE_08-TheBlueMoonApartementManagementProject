# Kiểm thử chấp nhận: Quản lý dịch vụ v2.0

> Dành cho thành viên khác trong nhóm nghiệm thu PBI-039 và PBI-040 do Ly (DEV-3) thực hiện. Người kiểm thử chạy các bước bên dưới, ghi kết quả thực tế và ký ở cuối tài liệu.

## 1. Mục đích và phạm vi

- **AC-010 (PBI-039, PBI-040)** — BQT tạo và cập nhật phương tiện. Kế toán nhập lượng dùng. Dữ liệu gắn đúng hộ và căn hộ, dùng để tính phí.
- **AC-011** — Hệ thống từ chối dữ liệu sai, căn hộ không tồn tại hoặc dữ liệu chồng lấn. Dữ liệu bị từ chối không đi vào bảng kê phí.
- **AC-012 (PBI-040)** — Kế toán nhập trực tiếp chỉ số điện, nước và chọn hộ sử dụng gói internet khi lập kỳ. Thiếu dữ liệu bắt buộc thì từ chối. Luồng nhập liệu không kết nối API nhà cung cấp.
- **AC-013** — Chức năng dịch vụ ngoài release báo “Tính năng không khả dụng.”
- **DoD** — Kiểm tra phân quyền (AC-016), nhật ký thao tác ghi (AC-017) và việc loại dữ liệu nhạy cảm khỏi nhật ký (NFR-009). Kiểm tra cư dân chỉ xem dịch vụ của hộ mình (G6-5).

Phạm vi đối với **Bảo trì riêng** chỉ gồm thông báo không khả dụng. Chuông thông báo cho cư dân nằm ngoài đợt nghiệm thu này.

## 2. Môi trường và cách chạy

| Mục | Thiết lập |
|---|---|
| Kiểm thử tự động | .NET 10, PostgreSQL 16, Node. Test xUnit cần database riêng có tên chứa `IntegrationTest`. |
| Chạy tay | App local với database mới, chẳng hạn `BlueMoon_AT_V2`, theo [README](../../README.md). Mở `http://localhost:5105/` bằng trình duyệt. |
| Cờ phát hành | Bật `Features:ServicesV2` khi chuẩn bị dữ liệu và chạy V12. Giữ lại dữ liệu V12 để chạy phần giao diện của V8 sau đó. |

Từ thư mục gốc repo, đặt `BLUEMOON_TEST_CONNECTION` bằng thông tin database test của máy bạn. Bỏ `Password` nếu PostgreSQL local không yêu cầu mật khẩu.

```bash
export BLUEMOON_TEST_CONNECTION='Host=localhost;Port=5432;Database=BlueMoon_IntegrationTest;Username=<user>;Password=<password>'
dotnet test tests/BlueMoonApartementManagementConsole.Tests --filter 'Acceptance~V'
node --test tests/js/*.test.mjs
```

`Acceptance~V` chọn **105 test .NET**. Để chạy một case, ví dụ V4, thay bộ lọc bằng `--filter 'Acceptance=V4'`. Kiểm tra số lượng và số `Skipped` trước khi ghi kết quả. Một test có thể kiểm tra nhiều case nên tổng số từng case lớn hơn 105. Bộ Node kiểm tra logic giao diện với DOM giả.

## 3. Dữ liệu test (dữ liệu giả)

Các test tự động tự tạo dữ liệu. Bảng dưới dùng để chuẩn bị phần chạy tay. Tạo `Tòa V`, ba căn và hồ sơ hộ tương ứng. Mỗi hộ có số nhân khẩu đang cư trú như trong bảng.

| Hộ | Mã căn | Loại hình | Số nhân khẩu | Hạn mức xe | Cư dân đã liên kết hộ |
|---|---|---|---:|---:|---|
| A (`HK-V-01`) | `AT-V-01` | Căn hộ ở | 3 | 2 | `atv_cudana` |
| B (`HK-V-02`) | `AT-V-02` | Kiot | 2 | 1 | `atv_cudanb` |
| C (`HK-V-03`) | `AT-V-03` | Penthouse | 1 | 0 | |

Dùng tài khoản `admin` ở vai trò BQT và tài khoản Kế toán đã được duyệt. Thêm nhân khẩu giả `Nguyễn An Vũ` (12/03/1990) vào hộ A và `Trần Bình Vũ` (21/05/1992) vào hộ B. Đăng ký hai tài khoản Cư dân. Vào **Hộ của tôi → Yêu cầu liên kết**, nhập số hộ khẩu, họ tên và ngày sinh đúng hồ sơ rồi dùng BQT duyệt tại **Duyệt liên kết cư dân**.

| Đối tượng | Dữ liệu |
|---|---|
| Bãi và xe | Bãi `V1` có 2 hàng × 2 cột. Hộ A gửi hai xe máy `29A11111`, `29A22222`. Hộ B gửi ô tô `30A33333`. |
| Đơn giá gửi xe | Xe máy 70.000 đ/xe/tháng. Ô tô 1.200.000 đ/xe/tháng. App tạo sẵn hai khoản này khi bật cờ. |
| Nhà cung cấp | `Điện V` (`kWh`), `Nước V` (`m³`), `Internet V` (`gói`). Chọn loại tương ứng Điện, Nước, Internet. |
| Điện | Bậc 0–50 giá 2.000 đ/kWh, bậc 50–100 giá 2.500 đ/kWh, trên 100 giá 3.000 đ/kWh. |
| Nước | Theo loại căn. Căn hộ ở 15.000, Kiot 20.000, Penthouse 30.000 đ/m³. |
| Internet | 200.000 đ/hộ/tháng, riêng `AT-V-01` có giá 150.000 đ. Hộ B không sử dụng. |
| Thời điểm | Tháng M là tháng hiện tại, N là tháng liền trước. Tạo đơn giá điện, nước và internet có hiệu lực từ hôm nay. Lập hai kỳ tháng M, ngày tính phí là hôm nay và hạn nộp là ngày cuối tháng M. |
| Chỉ số tháng N (cũ → mới) | Điện A `100 → 220`, B `0 → 40`, C `0 → 33,5` nhập muộn. Nước `0 → 10` cho mỗi hộ. |

## 4. Test case

### V1. Gắn phương tiện với hộ và tính phí gửi xe (AC-010)

> **Tự động** (`Acceptance=V1`, 12 test). Ví dụ tính phí nằm ở `ParkingFeeApiTests.Period_ChargesVehiclesBeingParked_AndKeepsAmountsWhenTheRateChanges`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | BQT tạo bãi, gán chỗ cho hộ, đăng ký và cập nhật phương tiện của hộ. Tra lại theo căn hoặc theo biển số đầy đủ. | Bãi có đủ ô. Chỗ và xe thuộc đúng hộ. Biển số được chuẩn hóa và vẫn hiện đúng khi tra cứu. |
| 2 | Lập kỳ **Phí chung cư** có phí xe máy và ô tô. Dùng 2 xe máy và 1 ô tô đang gửi. Nếu đặt cả ba xe trong một hộ thì cần ít nhất 4 nhân khẩu. | Tiền gửi xe là 2 × 70.000 + 1 × 1.200.000 = **1.340.000 đ**. Xe đã ngừng trước khi lập kỳ không tính tiền. Xe đang gửi thuộc loại chưa có khoản thu sinh cảnh báo. |
| 3 | Đổi đơn giá sau ngày tính phí rồi xem lại bảng kê cũ. | Số lượng, đơn giá và số tiền của kỳ đã lập giữ nguyên. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V2. Nhập điện, nước theo hộ và tính đúng tháng, đúng giá (AC-010, AC-012)

> **Tự động** (`Acceptance=V2`, 9 test). Xem `UtilityBillingApiTests.Electricity_ByTiers_IsOneLinePerHousehold_FromTheMonthBeforeThePeriod_AndAudits` và `UtilityBillingApiTests.Water_ByApartmentType_UsesThePriceOfTheApartmentType`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | Kế toán lưu chỉ số điện, nước cho từng hộ ở tháng N, sau đó lập kỳ **Thu hộ** tháng N+1. | Bảng kê ghi tháng tiêu thụ N và dùng đúng chỉ số của từng hộ. Từ lần nhập kế tiếp, chỉ số mới của lần liền trước được dùng làm chỉ số cũ. |
| 2 | Tính điện cho hộ dùng 120 kWh hoặc 100 kWh với giá ở mục 3. | 120 kWh có một dòng **285.000 đ** (100.000 + 125.000 + 60.000). Đúng 100 kWh có một dòng **225.000 đ**. |
| 3 | Tính tiền cho cùng lượng nước 10 m³ của căn hộ ở và kiot. Đặt giá điện riêng 2.200 đ/kWh cho một căn dùng 120 kWh rồi lập kỳ có ngày tính phí trong thời gian giá riêng có hiệu lực. | Nước lần lượt 150.000 đ và 200.000 đ. Tiền điện của căn có giá riêng là **264.000 đ**. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V3. Chọn hộ dùng internet và bổ sung chỉ số muộn (AC-010, AC-012, G6-15, G6-18)

> **Tự động** (`Acceptance=V3`, 5 test). Xem `UtilityBillingApiTests.Internet_HouseholdsNotUsingItAreExempt_AndAnApartmentCanHaveItsOwnPrice` và `UtilityBillingApiTests.HouseholdsWithoutAReading_DoNotBlockThePeriod_ThenAreSupplementedWithTheSnapshotPrice`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | Lập kỳ thu hộ với khoản internet. Bỏ chọn hộ B, giữ hộ A và C. | Mặc định các hộ đều được chọn. Hộ A có một suất giá riêng 150.000 đ, C có một suất giá chung 200.000 đ, B không có dòng internet. |
| 2 | Lập kỳ khi hộ C chưa có chỉ số điện tháng N. Sau đó nhập chỉ số muộn và bấm **Bổ sung** trong bảng kê. | Kỳ lập được và liệt kê hộ C ở **Hộ chờ chỉ số** cho khoản điện. Bổ sung tạo một dòng theo đơn giá đã chụp của kỳ. Chạy lại không tạo dòng trùng. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V4. Từ chối phương tiện hoặc chỗ đỗ không hợp lệ (AC-011)

> **Tự động** (`Acceptance=V4`, 11 test). Xem `ParkingApiTests.InvalidBodies_AreReportedInVietnamese_WithErrorCode` và `ParkingApiTests.Quota_CountsResidentsExceptMovedAway_AndRejectsTheNextVehicleWithVehicleLimit`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | Gửi yêu cầu thiếu trường, thiếu biển bắt buộc, sai định dạng biển hoặc gắn hộ không tồn tại. Thử cả một biển trùng sau khi bỏ dấu chấm, gạch nối và khoảng trắng. | Yêu cầu bị từ chối với thông báo tiếng Việt. Xe trùng biển trả 409. |
| 2 | Hộ A đã có hai xe, thử đăng ký xe thứ ba. Thử đăng ký xe đầu tiên cho hộ C. | Cả hai thao tác bị từ chối theo hạn mức `n − 1`. Nhân khẩu “đã chuyển đi” không tính vào `n`. |
| 3 | Gắn xe vào ô đã có xe hoặc ô cấp cho hộ khác. Tra lại danh sách sau các lần thử. | Hệ thống từ chối. Số xe và chỗ đỗ giữ nguyên, bảng kê phí không phát sinh thêm tiền từ dữ liệu bị từ chối. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V5. Từ chối cả lô chỉ số sai và khóa chỉ số đã vào kỳ (AC-011, AC-012)

> **Tự động** (`Acceptance=V5`, 9 test). Xem `UtilityUsageApiTests.ABatch_IsAllOrNothing_AndNamesEveryBadApartment` và `UtilityUsageApiTests.AMonthAlreadyInTheUtilityPeriod_IsLockedForThatHouseholdOnly`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | Gửi cùng lô một dòng đúng, một dòng thiếu chỉ số mới và một dòng mới nhỏ hơn cũ. | Báo các mã căn có lỗi. Không lưu dòng nào của lô. |
| 2 | Thử nhập tháng tương lai, nhập trùng hộ và tháng hoặc bỏ chỉ số cũ ở lần nhập đầu. | Hệ thống từ chối các yêu cầu và giữ nguyên chỉ số đã lưu. |
| 3 | Thử sửa chỉ số đã được tính vào kỳ thu hộ. | Bản ghi bị khóa. Số tiền của kỳ giữ nguyên. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V6. Từ chối nhà cung cấp hoặc đơn giá sai (AC-011)

> **Tự động** (`Acceptance=V6`, 8 test). Xem `UtilityProviderApiTests.InvalidData_IsRejected_AndNothingIsStored` và `UtilityFeeApiTests.CreateUtilityFee_InvalidData_IsRejected_AndNothingIsStored`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | Tạo nhà cung cấp thiếu tên, sai loại, thiếu đơn vị hoặc có số tài khoản chứa chữ, dài ngoài 6–20 chữ số. | Hệ thống báo lỗi, không lưu bản ghi sai. |
| 2 | Tạo giá điện có bậc hở hoặc chồng nhau. Thử tạo khoản cho nhà cung cấp đã ngừng, cho loại xe đã ngừng hoặc đặt mức giá bằng 0. | Hệ thống từ chối và không lưu khoản thu. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V7. Tách kỳ thu hộ và báo cáo doanh thu (AC-010, G6-8, G6-14)

> **Tự động** (`Acceptance=V7`, 7 test). Xem `UtilityBillingApiTests.TheTwoKindsOfPeriod_ShareAMonthButNotMoneyOrDebt` và `UtilityBillingApiTests.UtilityMoney_IsNotRevenue_NotOnTheHomePage_AndNotInTheIncomeReport`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | Lập kỳ **Phí chung cư** có gửi xe và kỳ **Thu hộ** có điện, nước, internet trong cùng tháng. Thử đưa một khoản của loại này sang loại kia. | Hai kỳ có bảng kê và công nợ riêng. Yêu cầu trộn nhóm khoản bị từ chối. |
| 2 | Ghi nhận hai lần nộp cho cùng hộ, mỗi lần vào một kỳ. Xem biên nhận và công nợ. | Mỗi biên nhận gắn đúng kỳ. Đã thu và còn thiếu được tính riêng cho từng kỳ. |
| 3 | Xem **Báo cáo thu và công nợ**, **Báo cáo thu chi** và trang chủ. | Báo cáo công nợ lọc được **Thu hộ**. Khoản thu hộ không cộng vào doanh thu ở báo cáo thu chi và trang chủ. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V8. Tắt cờ phát hành (AC-013, G6-9)

> **Tự động** (`Acceptance=V8`, 14 test) phần API, khởi động và HTML trả về. **Chạy tay** bước 4–6 để quan sát menu, tab và form trên trình duyệt qua hai lần khởi động với cờ khác nhau.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | Tắt cờ khi khởi động test host. Gọi API gửi xe, điện nước, dịch vụ cư dân và thử lập kỳ có phí gửi xe hoặc kỳ thu hộ. | Tài khoản có quyền nhận `FEATURE_UNAVAILABLE` và thông báo “Tính năng không khả dụng.” Dữ liệu giữ nguyên. |
| 2 | Thu tiền cho kỳ đã lập khi cờ còn bật. | Ghi nhận thu tiền và xem biên nhận được. |
| 3 | Khởi động test host với một giá trị cờ sai như `abc`. | App dừng ngay ở bước cấu hình. |
| 4 | **Chạy tay.** Sau V12, dừng app và chạy `Features__ServicesV2=false dotnet run` từ thư mục project. Đăng nhập BQT, rồi Kế toán. Mở `/dich-vu/gui-xe`, `/dich-vu/dien-nuoc` và `/dich-vu/bao-tri` bằng URL. | Menu **Dịch vụ khác** ẩn. Ba trang báo không khả dụng. |
| 5 | **Chạy tay.** Mở **Kỳ thu**, thử chọn khoản gửi xe và loại **Thu hộ**. Vào **Thu tiền**, nộp thêm cho một kỳ đã lập. | Khoản gửi xe bị khóa, không lập được kỳ thu hộ. Kỳ cũ vẫn nhận tiền. |
| 6 | **Chạy tay.** Mở **Hộ của tôi** với tài khoản cư dân A. Sau đó khởi động lại app với `Features__ServicesV2=true` và kiểm tra lại. | Tab **Dịch vụ** ẩn khi tắt và hiện lại khi bật. **Khoản cần đóng** dùng được ở cả hai trạng thái. **Bảo trì riêng** tiếp tục báo không khả dụng. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V9. Phân quyền BQT, Kế toán và Cư dân (AC-016, G6-4)

> **Tự động** (`Acceptance=V9`, 15 test). Xem `ParkingApiTests.Accountant_CanReadButEveryWrite_IsForbidden_AndDataStaysTheSame` và `UtilityUsageApiTests.AccountantAndBqtCanRecord_ResidentAndAnonymousCannot_AndNothingIsStored`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | BQT tạo bãi, quản lý xe, nhà cung cấp và đơn giá. Kế toán mở các trang này rồi thử ghi cấu hình qua API. | BQT có thao tác ghi. Kế toán xem được cấu hình nhưng API ghi cấu hình trả 403. Dữ liệu giữ nguyên. |
| 2 | Kế toán lưu chỉ số điện, nước hợp lệ và lập kỳ. Sau đó dùng tài khoản cư dân thử gọi các API của nhân viên. | Kế toán lưu và lập kỳ được. Cư dân nhận 403. Yêu cầu chưa xác thực qua API nhận 401. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V10. Cư dân chỉ xem dịch vụ của hộ mình (G6-5)

> **Tự động** (`Acceptance=V10`, 14 test). Xem `ResidentServicesApiTests.EachResident_SeesOnlyTheVehiclesParkingFeesAndReadingsOfTheirOwnHousehold` và `ResidentServicesApiTests.HandTypedHouseholdIds_AreIgnored_TheResidentStillGetsTheirOwnHousehold`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | Tạo xe, phí và chỉ số khác nhau cho A, B. Dùng hai tài khoản cư dân để gọi `/api/cu-dan/dich-vu`. | Mỗi tài khoản chỉ nhận xe, phí gửi xe, chỉ số và tiền điện nước của hộ liên kết. |
| 2 | Gõ `/api/cu-dan/dich-vu?hoGiaDinh=<id-hộ-B>` khi đăng nhập bằng tài khoản A. Thử URL API nhân viên với id của hộ B. | API cư dân vẫn chỉ trả hộ A. API nhân viên từ chối truy cập. Tài khoản cư dân chưa liên kết hộ nhận 404 từ API dịch vụ cư dân. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V11. Nhật ký thao tác ghi và bảo vệ dữ liệu (AC-017, NFR-009)

> **Tự động** (`Acceptance=V11`, 8 test). Xem `ParkingApiTests.EveryWrite_IsAudited_WithoutPlateOrCiphertext`, `UtilityProviderApiTests.CreateAndUpdate_StoreTheBankAccountEncrypted_AndNeverLogItOrThePhone`, `UtilityUsageApiTests.FirstReadingNeedsThePreviousOne_ThenTheNextMonthTakesItFromHistory_AndAudits` và `UtilityUsageApiTests.OnlyTheLatestReadingOfAHouseholdCanBeEdited_AndEveryEditIsLogged`.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | Tạo bãi, đăng ký xe có biển, lưu nhà cung cấp có số tài khoản. Nhập chỉ số theo lô, sửa một chỉ số trước khi lập kỳ thu hộ rồi xem nhật ký của từng thao tác. | Đúng người thao tác, hành động và đối tượng. Không ghi biển số hoặc số tài khoản. Khi nhập theo lô, nhật ký ghi nhà cung cấp, tháng và số hộ, không ghi giá trị chỉ số. Khi sửa, nhật ký ghi mã căn, tháng và giá trị trước và sau khi sửa để đối soát. |
| 2 | Thử thao tác gửi xe bị từ chối rồi kiểm tra nhật ký. | Không có bản ghi thành công cho thao tác đã bị từ chối. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

### V12. Đi hết luồng trên trình duyệt (PBI-039, PBI-040)

> **Tự động** (`Acceptance=V12`, 2 test) đối chiếu các phần tử mà script dùng trên trang Điện nước và Kỳ thu. **Chạy tay** các bước bên dưới vì cần xem lưới tô bằng chuột, bố cục bảng, hộp thoại chọn hộ và Blazor enhanced navigation trên trình duyệt thật.

| # | Bước | Kết quả mong đợi |
|---|---|---|
| 1 | BQT vào **Dịch vụ khác → Gửi xe → Bãi và chỗ đỗ**. Tạo bãi `V1` có 2 hàng × 2 cột. Chọn **Tô chỗ gửi xe**, tô ba ô, để một ô trống rồi bấm **Lưu**. Chọn **Gán hộ**, gán hai ô cho A và một ô cho B. Mở **Phương tiện** và đăng ký xe theo mục 3. | Lưới có ba chỗ đã gán và một ô trống. Mỗi xe gắn đúng hộ, chỗ đỗ và biển số. |
| 2 | BQT mở **Phí gửi xe** để kiểm hai giá có sẵn. Vào **Điện nước**, tạo ba nhà cung cấp trong tab **Nhà cung cấp** và đặt giá ở tab **Đơn giá** theo mục 3. Đặt giá riêng internet của A. | Xem hoặc tra lại được đúng giá cho mỗi loại xe, loại căn, bậc điện và căn A. |
| 3 | Kế toán vào **Điện nước → Chỉ số**. Chọn tháng N và từng nhà cung cấp điện, nước. Thử một dòng mới nhỏ hơn cũ, sửa lại, rồi qua bước xem lại và lưu. Chừa chỉ số điện C để nhập sau. | Dòng sai báo lỗi. Dữ liệu hợp lệ lưu được và hiển thị lại đúng hộ, đúng tháng. |
| 4 | Kế toán vào **Kỳ thu**. Lập **Phí chung cư** tháng M chỉ với hai khoản gửi xe. Lập tiếp **Thu hộ** tháng M với ba khoản điện, nước, internet. Bỏ chọn B ở hộp thoại chọn hộ internet rồi xác nhận. | Bảng kê phí chung cư có A 140.000 đ và B 1.200.000 đ tiền xe. Bảng kê thu hộ có A 585.000 đ và B 280.000 đ. B không có dòng internet. C ở danh sách chờ chỉ số điện. |
| 5 | Nhập chỉ số điện C ở tháng N. Vào bảng kê thu hộ, mở **Hộ chờ chỉ số** và bấm **Bổ sung**. | Bảng kê thêm 67.000 đ tiền điện cho C và bỏ C khỏi danh sách chờ. Hộp thoại, bảng kê và phần giải thích bậc giá đọc được. |
| 6 | Vào **Thu tiền**, chọn hộ A. Thu 50.000 đ vào kỳ Phí chung cư và 100.000 đ vào kỳ Thu hộ. Mở hai biên nhận rồi kiểm **Công nợ**, **Báo cáo thu và công nợ** và **Báo cáo thu chi**. | Hai biên nhận có đúng loại kỳ. A còn thiếu 90.000 đ phí chung cư và 485.000 đ thu hộ. Báo cáo công nợ lọc riêng được Thu hộ. Thu chi không cộng 100.000 đ đã thu hộ vào doanh thu. |
| 7 | Đăng nhập lần lượt cư dân A và B. Mở **Hộ của tôi → Dịch vụ** và **Khoản cần đóng**. | A và B xem đúng xe, phí và chỉ số của hộ mình. Hai kỳ tháng M hiện riêng. Ở hộ A, khoản internet có đơn giá đã tính là 150.000 đ. |
| 8 | Ở các trang **Gửi xe**, **Điện nước**, **Kỳ thu**, **Thu tiền**, **Công nợ** và **Hộ của tôi**, thử F5 tại trang, đi từ menu, rồi Back/Forward. Sau mỗi cách vào, mở lại tab hoặc bảng. | Tab, bảng và nút điều hướng hoạt động. Mỗi lần bấm chỉ đổi tab hoặc mở hộp thoại một lần. Giữ lại hai kỳ để kiểm tra V8. |

| Kết quả thực tế | Pass/Fail | Ghi chú |
|---|---|---|
| | | |

## 5. Giới hạn và câu hỏi

| Mục | Ghi nhận |
|---|---|
| G6-18 | Chờ PO xác nhận cách miễn phí internet cho hộ không dùng, với danh sách hộ dùng do Kế toán chọn khi lập kỳ. Mặc định chọn tất cả. |
| NFR-004 | Bộ test hiệu năng hiện đo danh sách nhân khẩu và trang hồ sơ căn hộ với 210 căn. Cùng bộ test có đo báo cáo công nợ theo NFR-005. Trang dịch vụ chưa được đo theo NFR-004. |
| Biển số | Định dạng do nhóm đề xuất. Sau chuẩn hóa, biển có 2 số, 1–2 chữ cái và 4–6 số cuối. |
| Lưới chỗ đỗ | Tô ô bằng chuột hoặc cảm ứng. Chưa thao tác tô ô bằng bàn phím. |
| Cổng cư dân | Chưa có chuông thông báo dịch vụ. |
| Bảo trì riêng | Trang luôn báo “Tính năng không khả dụng.” |

## 6. Tổng hợp và ký nghiệm thu

Lần chạy tự động của người làm được lưu để tham khảo tại [bằng chứng ngày 18/12/2026](evidence/2026-12-18_ket_qua_test.md). Thành viên nghiệm thu điền kết quả từ lần chạy của mình.

| Test case | Pass/Fail | Ghi chú |
|---|---|---|
| V1. Gửi xe và phí tháng | | |
| V2. Chỉ số, tháng tiêu thụ và đơn giá | | |
| V3. Internet và bổ sung chỉ số | | |
| V4. Dữ liệu phương tiện sai | | |
| V5. Dữ liệu chỉ số sai | | |
| V6. Nhà cung cấp và đơn giá sai | | |
| V7. Tách kỳ và doanh thu | | |
| V8. Cờ phát hành | | |
| V9. Phân quyền | | |
| V10. Phạm vi hộ của cư dân | | |
| V11. Nhật ký | | |
| V12. Luồng trên trình duyệt | | |

| Mục | Xác nhận |
|---|---|
| Người kiểm thử (thành viên khác) | |
| Ngày kiểm thử | |
| Kết luận | ☐ Đạt  ☐ Không đạt |
| Chữ ký | |
| PO xác nhận G6-18 | |
