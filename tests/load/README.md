# Load test 50 phiên (NFR-006)

Thư mục này chứa kịch bản load test thủ công, **không chạy trong CI** vì cần môi trường demo/test ổn định.

## Cài k6

- Windows: `winget install k6` hoặc tải từ https://k6.io/docs/get-started/installation/
- macOS: `brew install k6`
- Docker: `docker run --rm -i grafana/k6 run - <tests/load/browse.js`

## Chạy

```powershell
k6 run `
  -e BASE_URL=http://localhost:5105 `
  -e USERNAME=<tài khoản test> `
  -e PASSWORD=<mật khẩu> `
  tests/load/browse.js
```

Tùy chọn: `-e VUS=50 -e DURATION=2m` để đổi số phiên và thời lượng.

## Kịch bản làm gì

1. Mỗi VU (virtual user) mở `/login`, lấy token antiforgery và `_handler` của đúng form đăng nhập.
2. Đăng nhập bằng tài khoản được truyền vào.
3. Mở trang chủ và trang Hồ sơ căn hộ.
4. Nghỉ 1 giây rồi lặp lại.

## Ngưỡng đạt

- `http_req_failed` < 1%.
- p95 thời gian phản hồi < 1,5 giây.

## Lưu ý

- Mỗi VU là một phiên đăng nhập thật, dùng **cùng một tài khoản**; đây là load test hạ tầng, không phải kiểm quyền.
- Chạy trên database test/demo đã backup. Không chạy trên dữ liệu thật vì sẽ sinh nhiều bản ghi phiên và nhật ký đăng nhập.
- Kết quả cần lưu vào `docs/testing/evidence/` kèm ngày chạy, phiên bản mã và cấu hình máy.
