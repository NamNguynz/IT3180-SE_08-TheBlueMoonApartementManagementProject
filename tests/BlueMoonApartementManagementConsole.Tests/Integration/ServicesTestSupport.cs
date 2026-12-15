using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>Ba tài khoản đại diện ba vai trò dùng chung cho test API và trang dịch vụ.</summary>
public sealed record ServiceRoles(AppUserEntity Bqt, AppUserEntity Accountant, AppUserEntity Resident);

/// <summary>Dùng chung cho các test tích hợp của nhóm dịch vụ (PBI-039, PBI-040): dựng app với cờ ServicesV2, đăng nhập, tạo vai trò.</summary>
public static class ServicesTestSupport
{
    /// <summary>App đã đặt cờ Features:ServicesV2 (cùng database test). Gọi bằng <c>await using</c>.</summary>
    public static WebApplicationFactory<Program> WithServicesV2(BlueMoonAppFactory factory, bool enabled) =>
        factory.WithWebHostBuilder(builder => builder.UseSetting("Features:ServicesV2", enabled ? "true" : "false"));

    /// <summary>Một "trình duyệt" của app: cookie riêng, không tự đi theo redirect, gọi qua https.</summary>
    public static HttpClient NewBrowserOf(WebApplicationFactory<Program> app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    public static async Task<HttpClient> LoginAsync(
        WebApplicationFactory<Program> app, AppUserEntity user, UserRole role, string password)
    {
        var client = NewBrowserOf(app);
        await UiFlow.LoginOkAsync(client, user.Username, password, role);
        return client;
    }

    /// <summary>BQT (do admin cấp), Kế toán (do BQT cấp) và Cư dân. Tên tài khoản có hậu tố để không trùng giữa các lớp test.</summary>
    public static async Task<ServiceRoles> SeedRolesAsync(TestAccounts accounts, string suffix)
    {
        var adminId = await accounts.AdminIdAsync();
        var bqt = await accounts.SeedAsync($"bqt_{suffix}", UserRole.BQT, grantedById: adminId);
        var accountant = await accounts.SeedAsync($"ketoan_{suffix}", UserRole.KE_TOAN, grantedById: bqt.Id);
        var resident = await accounts.SeedAsync($"cudan_{suffix}", UserRole.CU_DAN);
        return new(bqt, accountant, resident);
    }
}
