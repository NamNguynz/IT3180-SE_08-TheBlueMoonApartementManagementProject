# BlueMoon Apartment Management System
> Hệ thống quản lý chung cư BlueMoon được xây dựng trên nền tảng .NET 10 / Blazor Web App với kiến trúc N-Layer.

# Công nghệ sử dụng
* **Frontend & Backend Framework:** .NET 10 (Blazor Web App - Interactive Server / SSR)
* **ORM:** Entity Framework Core 10.0.14
* **Database:** PostgreSQL
* **UI Components:** Blazor / Custom CSS
* **Version Control:** Git & GitHub

# Cấu trúc dự án

```text
BlueMoonApartementManagementConsole/
├── docs/                   # Tài liệu thiết kế hệ thống & Sơ đồ CSDL
├── tests/                  # Các project Unit Test & Integration Test
└── src/
    └── BlueMoonApartementManagementConsole/
        ├── Components/     # Frontend (Layout & các trang Razor Pages)
        │   ├── Layout/
        │   └── Pages/
        ├── Models/         # Data Layer (Entities, DTOs, Interfaces)
        │   ├── Entities/
        │   ├── DTOs/
        │   └── Interfaces/
        ├── Services/               # Business Logic Layer
        ├── Repositories/           # Data Access Layer
        ├── Infrastructure/         # EF Core DbContext 
        │   └── DBContext
        ├── Controllers/            # Web API Endpoints (nếu có)
        └── wwwroot/                # Tài nguyên tĩnh (CSS, JS, Images)
```

# Hướng dẫn khởi chạy (Getting Started)
## Yêu cầu hệ thống (Prerequisites)
- .NET 10 SDK trở lên
- Visual Studio 2026 (với Workload ASP.NET and web development)
- PostgreSQL

## Các bước cài đặt
1. Clone repo và mở thư mục project.

   ```bash
   git clone https://github.com/NamNguynz/IT3180-SE_08-TheBlueMoonApartementManagementProject.git
   cd IT3180-SE_08-TheBlueMoonApartementManagementProject
   cd BlueMoonApartementManagementConsole
   ```

2. Lưu chuỗi kết nối PostgreSQL qua user secrets. Repo bỏ qua `appsettings.json` bằng `.gitignore` và project đã có `UserSecretsId`. Chạy các lệnh .NET từ thư mục project vừa mở ở bước 1.

   ```bash
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=BlueMoon;Username=<user>;Password=<password>"
   ```

3. Cài đặt mật khẩu tài khoản admin và khóa mã hóa dữ liệu cá nhân trước khi chạy migration.

   ```bash
   dotnet user-secrets set "ADMIN_INIT_PWD" "<mật-khẩu-vừa-sinh>"
   ```

   `ADMIN_INIT_PWD` phải dài 8–100 ký tự. Nếu sai quy tắc, app dừng và báo lỗi cấu hình khi tạo `admin` lần đầu.

   Dùng một trong hai lệnh sau để lưu khóa mã hóa `PII_ENC_KEY` (PBI-030) dưới dạng base64 từ 32 byte ngẫu nhiên. Nếu thiếu khóa, app dừng và báo “Thiếu cấu hình PII_ENC_KEY”.

   ```bash
   # macOS / Linux
   dotnet user-secrets set "PII_ENC_KEY" "$(openssl rand -base64 32)"
   ```

   ```powershell
   # Windows (PowerShell 7)
   dotnet user-secrets set "PII_ENC_KEY" ([Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)))
   ```

   **Mất khóa là mất dữ liệu đã mã hóa** (CCCD, nơi cấp, dân tộc, tôn giáo, nơi ở trước). Sao lưu khóa riêng với database. Mỗi máy có khóa riêng, nên không dùng chung bản dump database giữa các máy.

4. Cập nhật cơ sở dữ liệu. App tự chạy migration khi khởi động. Nếu muốn áp dụng trước, chạy `Update-Database` trong Package Manager Console của Visual Studio hoặc `dotnet ef database update` từ thư mục project nếu đã cài `dotnet-ef`.

   **Database dev/test tạo trước 11/12/2026** cần tạo lại sau khi nhóm gộp migration thành `InitialClean`. App có thể đánh dấu baseline đã áp dụng mà chưa tạo các bảng còn thiếu. Khi đó PostgreSQL có thể báo `42P01` lúc đăng nhập. Dùng một database mới hoặc chạy `dropdb` rồi `createdb` nếu cần dùng lại tên của database thử nghiệm. Với dữ liệu thật, sao lưu trước và giữ lại database gốc để chuyển dữ liệu.

5. Chạy `dotnet run` hoặc chọn **Start Without Debugging** trong Visual Studio (`Ctrl+F5`). Mở [http://localhost:5105/](http://localhost:5105/).

### Cờ phát hành dịch vụ v2.0

`Features:ServicesV2` mặc định bật. Để tắt khi chạy local trên macOS/Linux, dùng `Features__ServicesV2=false dotnet run`. Có thể lưu cấu hình local bằng `dotnet user-secrets set "Features:ServicesV2" "false"`. Khởi động lại app sau khi đổi cờ. Đặt lại `true` để bật. Giá trị ngoài `true` hoặc `false` làm app dừng khi khởi động.

Khi tắt cờ, menu **Dịch vụ khác** và tab **Dịch vụ** của cư dân được ẩn. Trang dịch vụ báo “Tính năng không khả dụng.” và API dịch vụ trả `FEATURE_UNAVAILABLE` cho tài khoản có quyền. Hệ thống chặn lập kỳ thu hộ và lập kỳ phí chung cư có khoản phí gửi xe. Kỳ đã lập vẫn thu tiền được.
