using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Tests.Integration;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Tests.Architecture;

/// <summary>
/// Model của AppDbContext và migration phải khớp nhau: sửa entity mà quên thêm migration thì test này báo ngay,
/// không đợi đến lúc app chạy trên DB thật. Không cần kết nối database (chỉ so model với snapshot).
/// </summary>
public class ModelMigrationTests
{
    [Fact]
    public void Model_HasNoPendingChanges_AgainstLatestMigration()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=never_connected;Username=none")
            .Options;
        using var db = new AppDbContext(options, new PersonalDataEncryptor(BlueMoonAppFactory.PersonalDataKey));

        Assert.False(db.Database.HasPendingModelChanges(),
            "Model có thay đổi chưa có migration. Chạy: dotnet ef migrations add <Tên> --project BlueMoonApartementManagementConsole");
    }
}
