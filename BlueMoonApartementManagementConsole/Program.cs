using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Data.Seed;
using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Infrastructure;
using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Infrastructure.Validation;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Globalization;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<IPasswordHasher<AppUserEntity>, PasswordHasher<AppUserEntity>>();
// PBI-030: thiếu PII_ENC_KEY thì app dừng ngay khi khởi động (lúc tạo AppDbContext để chạy migration)
builder.Services.AddSingleton<IPersonalDataEncryptor>(sp =>
    new PersonalDataEncryptor(sp.GetRequiredService<IConfiguration>()[PersonalDataEncryptor.ConfigKey]));
builder.Services.AddScoped<IAppUserRepo, AppUserRepo>();
builder.Services.AddScoped<ICommunityRepository, CommunityRepository>();
builder.Services.AddScoped<ICommunityService, CommunityService>();
builder.Services.AddScoped<INotificationPublisher, NotificationPublisher>();
builder.Services.AddSingleton<IComplaintAttachmentStore, ComplaintAttachmentStore>();
builder.Services.AddScoped<IApartmentProfileRepository, ApartmentProfileRepository>();
builder.Services.AddScoped<IAuditRepository, AuditRepository>();
builder.Services.AddScoped<IAuditService, AuditService>();
// Khóa tạm khi nhập sai mật khẩu nhiều lần (đăng nhập và đổi mật khẩu, issue #69). Mặc định 5 lần, 15 phút;
// chỉnh bằng mục cấu hình "Lockout", ví dụ biến môi trường Lockout__Minutes=1 khi dev test bằng tay
builder.Services.AddOptions<LoginLockoutOptions>()
    .Bind(builder.Configuration.GetSection(LoginLockoutOptions.Section))
    .Validate(o => o.MaxFailedAttempts >= 1 && o.Minutes >= 1, "Lockout: MaxFailedAttempts và Minutes phải từ 1 trở lên.")
    .ValidateOnStart();
// Cờ phát hành (AC-013). Không cấu hình thì bật; tắt bằng Features__ServicesV2=false. Giá trị sai (vd "abc") làm app dừng lúc khởi động.
builder.Services.AddOptions<FeatureOptions>()
    .Bind(builder.Configuration.GetSection(FeatureOptions.Section))
    .ValidateOnStart();
builder.Services.AddScoped<IAccountManagementService, AccountManagementService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IAuthSessionService, AuthSessionService>();
builder.Services.AddScoped<IBuildingRepository, BuildingRepository>();
builder.Services.AddScoped<IBuildingService, BuildingService>();
builder.Services.AddScoped<IDashboardRepository, DashboardRepository>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IApartmentProfileService, ApartmentProfileService>();
builder.Services.AddScoped<IResidentListRepository, ResidentListRepository>();
builder.Services.AddScoped<IResidentListService, ResidentListService>();
builder.Services.AddScoped<IResidentPeriodAccessRepository, ResidentPeriodAccessRepository>();
builder.Services.AddScoped<IResidentPeriodAccessService, ResidentPeriodAccessService>();
builder.Services.AddScoped<IResidentPortalRepository, ResidentPortalRepository>();
builder.Services.AddScoped<IResidentPortalService, ResidentPortalService>();
builder.Services.AddScoped<IResidentServicesService, ResidentServicesService>();
builder.Services.AddScoped<IResidentChangeRepository, ResidentChangeRepository>();
builder.Services.AddScoped<IResidentChangeService, ResidentChangeService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IFeeItemRepository, FeeItemRepository>();
builder.Services.AddScoped<IFeeItemService, FeeItemService>();
builder.Services.AddScoped<IMaintenanceRepository, MaintenanceRepository>();
builder.Services.AddScoped<IMaintenanceService, MaintenanceService>();
builder.Services.AddScoped<IBillingPeriodRepository, BillingPeriodRepository>();
builder.Services.AddScoped<IBillingPeriodService, BillingPeriodService>();
builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
if (string.Equals(builder.Configuration["PaymentProof:Provider"], "Supabase", StringComparison.OrdinalIgnoreCase))
{
    // Môi trường không có đĩa bền (Vercel): lưu ảnh chứng từ trong Supabase Storage bucket private.
    builder.Services.AddSingleton<HttpClient>();
    builder.Services.AddSingleton<IPaymentProofStore, SupabasePaymentProofStore>();
}
else
{
    builder.Services.AddSingleton<IPaymentProofStore, PaymentProofStore>();
}
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IContributionRepository, ContributionRepository>();
builder.Services.AddScoped<IContributionService, ContributionService>();
builder.Services.AddScoped<IOnlinePaymentRepository, OnlinePaymentRepository>();
builder.Services.AddScoped<IResidentPaymentService, ResidentPaymentService>();
builder.Services.AddScoped<IBankTransactionService, BankTransactionService>();
builder.Services.AddScoped<IReconciliationService, ReconciliationService>();
builder.Services.AddScoped<IFeeDocumentRepository, FeeDocumentRepository>();
builder.Services.AddScoped<IFeeDocumentService, FeeDocumentService>();
builder.Services.AddScoped<IResidenceReportRepository, ResidenceReportRepository>();
builder.Services.AddScoped<IResidenceReportService, ResidenceReportService>();
builder.Services.AddScoped<IDebtRepository, DebtRepository>();
builder.Services.AddScoped<IDebtService, DebtService>();
builder.Services.AddScoped<IDebtReportRepository, DebtReportRepository>();
builder.Services.AddScoped<IIncomeReportRepository, IncomeReportRepository>();
builder.Services.AddScoped<IDebtReportService, DebtReportService>();
builder.Services.AddScoped<IIncomeReportService, IncomeReportService>();
builder.Services.AddScoped<IReportExcelService, ReportExcelService>();
builder.Services.AddScoped<IParkingRepository, ParkingRepository>();
builder.Services.AddScoped<IParkingService, ParkingService>();
builder.Services.AddScoped<IResidentParkingService, ResidentParkingService>();
// Số chỗ đỗ tối đa mỗi nhân khẩu được tự đăng ký (mặc định 3, đổi bằng Parking__MaxSlotsPerResident).
builder.Services.Configure<ParkingOptions>(builder.Configuration.GetSection(ParkingOptions.SectionName));
builder.Services.AddScoped<IUtilityRepository, UtilityRepository>();
builder.Services.AddScoped<IUtilityService, UtilityService>();
builder.Services.AddScoped<IUtilityUsageService, UtilityUsageService>();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
// Migration chạy DDL và khóa bảng nên cần kết nối session/direct; phần chạy app có thể dùng transaction pooler.
// Không đặt biến này thì dùng chung DefaultConnection như trước.
var migrationConnection = builder.Configuration.GetConnectionString("MigrationConnection");
// Trên serverless nhiều instance cùng khởi động, mỗi instance chạy migration sẽ làm cạn connection của Supabase.
// Đặt Database__MigrateOnStartup=false khi migration đã chạy riêng; mặc định true để Render giữ hành vi cũ.
var migrateOnStartup = builder.Configuration.GetValue("Database:MigrateOnStartup", true);

builder.Services.AddDbContext<AppDbContext>(o =>
    // 60 giây: đủ cho lần đọc key ring/lệnh đầu tiên khi Supabase chậm; mặc định 30 giây từng gây timeout đăng nhập.
    o.UseNpgsql(connectionString, npgsql => npgsql.CommandTimeout(60)));

// Key ring của cookie/antiforgery lưu trong DB Supabase: nhiều instance Vercel dùng chung,
// không mất khi container bị tạo lại (trước đây gây "Unprotect ticket failed").
builder.Services.AddDataProtection()
    .PersistKeysToDbContext<AppDbContext>();

builder.Services.AddControllers(o =>
    {
        // Mọi endpoint ghi của controller (POST/PUT/PATCH/DELETE) phải kèm token chống CSRF.
        // JS gửi header RequestVerificationToken lấy từ #csrfToken của layout.
        o.Filters.Add<AntiforgeryValidationFilter>();
    })
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Lỗi kiểm tra dữ liệu trả {code, message} tiếng Việt, không lộ thông điệp mặc định tiếng Anh (issue #54).
builder.Services.Configure<ApiBehaviorOptions>(o =>
{
    o.InvalidModelStateResponseFactory = context =>
    {
        var messages = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .SelectMany(entry => entry.Value!.Errors.Select(error =>
                ValidationMessages.Translate(entry.Key, error.ErrorMessage)))
            .Distinct()
            .ToList();

        return new BadRequestObjectResult(
            new ApiError("INVALID", messages.Count > 0 ? string.Join(" ", messages) : "Dữ liệu không hợp lệ."));
    };
});

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(o =>
        {
            o.LoginPath = "/login";
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.ExpireTimeSpan = TimeSpan.FromMinutes(10); // NFR-008: 10 phút không tương tác
            o.SlidingExpiration = true;
            o.Events.OnRedirectToLogin = ctx =>
            {
                if (ctx.Request.Path.StartsWithSegments("/api"))
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                else
                    ctx.Response.Redirect(ctx.RedirectUri);
                return Task.CompletedTask;
            };
            o.Events.OnRedirectToAccessDenied = ctx =>
            {
                if (ctx.Request.Path.StartsWithSegments("/api"))
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                else
                    ctx.Response.Redirect("/403");
                return Task.CompletedTask;
            };
            o.Events.OnValidatePrincipal = async ctx =>
            {
                // File tĩnh (JS/CSS/ảnh/font/_framework) không cần kiểm phiên: tránh một truy vấn DB
                // cho mỗi file, vốn làm nghẽn pooler khi chạy serverless. API và chứng từ không có phần mở rộng file.
                var path = ctx.HttpContext.Request.Path.Value ?? string.Empty;
                if (Path.HasExtension(path))
                    return;

                var users = ctx.HttpContext.RequestServices.GetRequiredService<IAppUserRepo>();

                var userId = ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var user = int.TryParse(userId, out var id) ? await users.GetByIdAsync(id, ctx.HttpContext.RequestAborted) : null;

                // Bị vô hiệu hóa, bị xóa, chưa được duyệt, hoặc mật khẩu đã đổi/được cấp lại sau khi phiên này đăng nhập
                // (SecurityStamp khác, lỗi G2): đăng xuất ngay. Cookie cũ không có claim này cũng bị đăng xuất.
                if (user is null || !user.IsActive || user.Status != UserStatus.Approved
                    || ctx.Principal?.FindFirstValue(AppClaimTypes.SecurityStamp) != user.SecurityStamp)
                {
                    ctx.RejectPrincipal();
                    await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    return;
                }

                // Vai trò active lấy từ claim của phiên; nếu vai trò đó không còn được cấp thì quay về vai trò mạnh nhất.
                // Danh sách available_roles luôn đọc từ DB nên cấp/xóa quyền có hiệu lực ở request kế tiếp.
                var available = user.RoleList;
                var active = Enum.TryParse<UserRole>(ctx.Principal?.FindFirstValue("active_role"), out var requested)
                             && available.Contains(requested)
                    ? requested
                    : AppUserEntity.StrongestRole(available);

                var claims = ctx.Principal!.Claims
                    .Where(c => c.Type is not (ClaimTypes.Role or "must_change_password" or "active_role" or "available_roles"))
                    .ToList();
                claims.Add(new Claim(ClaimTypes.Role, active.ToString()));
                claims.Add(new Claim("active_role", active.ToString()));
                claims.Add(new Claim("available_roles", string.Join(",", available)));
                claims.Add(new Claim("must_change_password", user.MustChangePassword ? "1" : "0"));

                ctx.ReplacePrincipal(new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));

                // NFR-008 (PO chốt 11/12/2026): phiên hết hạn tối đa 10 phút kể từ thao tác cuối.
                // SlidingExpiration mặc định chỉ gia hạn sau nửa thời hạn, nên phải yêu cầu gia hạn mỗi request hợp lệ.
                ctx.ShouldRenew = true;
            };
        });

builder.Services.AddAuthorization(o =>
{
    o.AddPolicy("QuanTriHeThong", p => p.RequireRole(UserRole.BQT.ToString()));
    o.AddPolicy("TaiChinh", p => p.RequireRole(UserRole.BQT.ToString(), UserRole.KE_TOAN.ToString()));
    o.AddPolicy("CuDan", p => p.RequireRole(UserRole.CU_DAN.ToString()));
});

var app = builder.Build();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Use(async (ctx, next) =>
{
    var mustChange = ctx.User.FindFirst("must_change_password")?.Value == "1";
    var path = ctx.Request.Path.Value ?? string.Empty;

    var allowed = Path.HasExtension(path)
               || path.StartsWith("/ho-so", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/api/ho-so", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/logout", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/login", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/403", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/_", StringComparison.OrdinalIgnoreCase);

    if (mustChange && !allowed)
    {
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new ApiError("PASSWORD_CHANGE_REQUIRED", "Vui lòng đổi mật khẩu tạm trước khi tiếp tục."));
            return;
        }

        ctx.Response.Redirect("/ho-so");
        return;
    }

    await next();
});

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.Use(async (ctx, next) =>
{
    // POST tới route không tồn tại bị re-execute sang /not-found bằng POST; trang Blazor chỉ xử lý
    // GET nên đọc form với Content-Type rỗng và trả 500. Đổi method cho lần re-execute,
    // status gốc (405) vẫn được giữ.
    if (ctx.Request.Path.StartsWithSegments("/not-found") && !HttpMethods.IsGet(ctx.Request.Method))
        ctx.Request.Method = HttpMethods.Get;

    await next();
});

// Phải nằm sau UseStatusCodePagesWithReExecute và UseExceptionHandler: hai middleware này
// chạy lại pipeline từ vị trí của chúng, nếu antiforgery ở trước thì trang /not-found và /Error
// sẽ thiếu middleware xử lý antiforgery metadata.
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapPost("/logout", async (HttpContext ctx, IAuditService audit) =>
{
    var username = ctx.User.Identity?.Name ?? "unknown";
    int? userId = int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    await audit.LogAsync(AuditAction.Logout, username, userId, userId?.ToString());
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).RequireAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUserEntity>>();

    if (migrateOnStartup)
    {
        if (!string.IsNullOrWhiteSpace(migrationConnection))
            db.Database.GetDbConnection().ConnectionString = migrationConnection;

        await MigrationBaselineRepair.ApplyAsync(db, app.Logger);
        await db.Database.MigrateAsync();

        // PBI-030: mã hóa dữ liệu nhân khẩu còn lưu bản rõ từ trước, để máy dev không phải xóa database
        var encryptedRows = await PersonalDataBackfill.EncryptLegacyRowsAsync(db);
        if (encryptedRows > 0)
            app.Logger.LogInformation("Đã mã hóa dữ liệu cá nhân của {Count} nhân khẩu còn lưu bản rõ.", encryptedRows);

        // PBI-039: bảng loại xe còn trống thì thêm 4 loại ban đầu (BQT thêm, sửa, ngừng dùng sau đó)
        await VehicleTypeSeeder.SeedAsync(db);

        // Seed admin chỉ khi vừa migrate: tắt migrate (serverless) thì không mở kết nối lúc khởi động,
        // tránh container không kịp lắng nghe cổng. DB đã migrate/seed thì bỏ qua.
        if (!await db.Users.AnyAsync(u => u.Role == UserRole.BQT))
        {
            // Thiếu ADMIN_INIT_PWD, hoặc không dài 8 – 100 ký tự (issue #67), thì app dừng và báo lỗi cấu hình
            var admin = AdminSeeder.CreateInitialAdmin(app.Configuration["ADMIN_INIT_PWD"], hasher);
            admin.AddRole(UserRole.BQT);
            db.Users.Add(admin);
            await db.SaveChangesAsync();
        }

        // PBI-039: khoản phí gửi xe mặc định theo đề bài. Đặt sau khi có tài khoản admin vì khoản thu cần người tạo.
        var features = scope.ServiceProvider.GetRequiredService<IOptions<FeatureOptions>>().Value;
        var parkingFees = await ParkingFeeSeeder.SeedAsync(
            db, features.ServicesV2, scope.ServiceProvider.GetRequiredService<TimeProvider>());
        if (parkingFees.Count > 0)
        {
            var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();
            foreach (var fee in parkingFees)
                await audit.LogAsync(AuditAction.CreateFeeItem, AdminSeeder.Username, fee.CreatedById, fee.Id.ToString(),
                    $"Tạo khoản thu {fee.Code} - {fee.Name} (mặc định khi khởi động)");
        }
    }
}

app.Run();
