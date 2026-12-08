# Seed dữ liệu demo căn hộ / nhân khẩu

`demo-apartments-residents.sql` tạo:

- 1 tòa `Tòa A`, 30 tầng.
- 150 căn hộ: 25 kiot (tầng 1–5), 120 nhà ở (tầng 6–29), 5 penthouse (tầng 30).
- 125 hộ có người ở, 250 nhân khẩu, 15 bản ghi biến động nhân khẩu.
- Kiot không có hộ gia đình/nhân khẩu, trạng thái `DangChoThue`.

## Chạy seed

Script **xóa dữ liệu cũ liên quan** (kỳ thu, phiếu thu, nhắc nợ, căn hộ, hộ, nhân khẩu, biến động) rồi tạo lại từ đầu. Người dùng và danh mục khoản thu được giữ lại. Chạy khi DB đang không có người dùng thao tác.

```powershell
# Từ thư mục gốc repo, sau khi đã apply migration.
$env:PGPASSWORD = '<mật-khẩu-postgres>'
psql -h localhost -p 5432 -U postgres -d BlueMoon -f database\seeds\demo-apartments-residents.sql
```

Nếu chưa có schema:

```powershell
cd BlueMoonApartementManagementConsole
dotnet ef database update
```

Chạy lại nhiều lần không tạo trùng: script luôn xóa phần dữ liệu demo rồi insert lại với Id cố định và cập nhật sequence.

## Lưu ý về mã hóa

- Các cột `IdentityNumber`, `IdentityIssuePlace`, `Ethnicity`, `Religion`, `PreviousResidence` và `resident_changes.Place` được ghi ở dạng `v1:<base64>` (AES-256-GCM).
- `IdentityNumberHash` là HMAC-SHA256 hex của CCCD bản rõ, khớp với `PersonalDataEncryptor.HashIdentity`.
- Script được sinh với `PII_ENC_KEY` đang cấu hình trên máy này. Nếu dùng DB với `PII_ENC_KEY` khác, dữ liệu mã hóa sẽ không giải mã được và tra cứu CCCD sẽ sai; cần tạo lại script bằng cùng khóa và thuật toán của ứng dụng.
- Schema không có cột riêng cho điện thoại/email, nên một phần nhân khẩu có thông tin liên hệ giả trong `residents."Notes"`.

## Kiểm tra nhanh

```sql
select "Type", count(*) from apartments group by "Type" order by "Type";
select count(*) as households from households;
select count(*) as residents from residents;
select count(*) from residents
where "IdentityNumber" not like 'v1:%'
   or "IdentityNumberHash" !~ '^[0-9a-f]{64}$';
```
