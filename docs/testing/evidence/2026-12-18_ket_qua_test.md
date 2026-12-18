# Kết quả chạy test ngày 18/12/2026

> Lần chạy của người thực hiện G6 để tham khảo khi [nghiệm thu dịch vụ v2.0](../acceptance_services_v2.md). Người nghiệm thu độc lập ghi kết quả của mình trong tài liệu nghiệm thu.

## 1. Môi trường

| Mục | Giá trị |
|---|---|
| Mã app | `380acfc` (main sau PR #127), với trait nghiệm thu bổ sung trên nhánh `docs/services-v2` |
| Môi trường | macOS, .NET SDK 10.0.403, PostgreSQL 16.12, Node 26.0.0 |
| Dữ liệu | Database tích hợp riêng với dữ liệu giả do test tạo, DOM giả cho test JavaScript |

## 2. Tổng hợp

| Bộ test | Lệnh (chạy ở gốc repo) | Pass | Skip | Fail | Tổng |
|---|---|---:|---:|---:|---:|
| .NET (xUnit), có PostgreSQL test | `dotnet test tests/BlueMoonApartementManagementConsole.Tests` | 877 | 0 | 0 | 877 |
| .NET theo mã nghiệm thu V1–V12, có PostgreSQL test | `dotnet test tests/BlueMoonApartementManagementConsole.Tests --filter 'Acceptance~V'` | 105 | 0 | 0 | 105 |
| JavaScript (Node) | `node --test --test-reporter=spec tests/js/*.test.mjs` | 155 | 0 | 0 | 155 |

Đặt `BLUEMOON_TEST_CONNECTION` trước khi chạy .NET. Số liệu lấy từ báo cáo `.trx` và output của `node --test`. Nhóm 105 test nằm trong 877 test .NET và được chạy riêng bằng bộ lọc trên. V8 và V12 còn các bước quan sát trên trình duyệt trong tài liệu nghiệm thu.
