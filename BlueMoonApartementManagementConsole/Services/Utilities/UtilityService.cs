using BlueMoonApartementManagementConsole.Infrastructure.Validation;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Nhà cung cấp điện, nước, internet (PBI-040, AC-012). Hệ thống không kết nối API của nhà cung cấp: dữ liệu do BQT nhập.
/// Số tài khoản lưu bản mã (G6-7) và không bao giờ ghi vào nhật ký. Đơn giá nằm ở khoản thu của module Billing.
/// </summary>
public sealed class UtilityService(
    IUtilityRepository repo,
    IFeeItemRepository feeItems,
    IAuditService audit,
    TimeProvider clock) : IUtilityService
{
    public async Task<IReadOnlyList<ServiceProviderResponse>> GetProvidersAsync(CancellationToken ct = default) =>
        (await repo.GetProvidersAsync(ct)).Select(Map).ToList();

    public async Task<UtilityOperationResult<ServiceProviderResponse>> CreateProviderAsync(
        int actorId, string actorName, CreateServiceProviderRequest request, CancellationToken ct = default)
    {
        if (request.ServiceType is not UtilityServiceType type || !Enum.IsDefined(type))
            return Fail(UtilityStatus.Invalid, "Hãy chọn loại dịch vụ: điện, nước hoặc internet.");

        var (fields, error) = ValidateFields(request.Name, request.Unit, request.Phone, request.BankAccount);
        if (error is not null)
            return Fail(UtilityStatus.Invalid, error);

        if (await repo.ProviderNameExistsAsync(type, fields.Name, null, ct))
            return Fail(UtilityStatus.Conflict, "Đã có nhà cung cấp cùng tên trong loại dịch vụ này.");

        var entity = new ServiceProviderEntity
        {
            Name = fields.Name,
            ServiceType = type,
            Phone = fields.Phone,
            BankAccount = fields.BankAccount,
            Unit = fields.Unit,
            IsActive = true,
            CreatedAt = clock.GetUtcNow()
        };
        await repo.AddProviderAsync(entity, ct);
        try
        {
            await repo.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return Fail(UtilityStatus.Conflict, "Đã có nhà cung cấp cùng tên trong loại dịch vụ này.");
        }

        // Nhật ký chỉ ghi tên và loại: không ghi số điện thoại, số tài khoản
        await audit.LogAsync(AuditAction.CreateServiceProvider, actorName, actorId, entity.Id.ToString(),
            $"Thêm nhà cung cấp {entity.Name} ({TypeLabel(entity.ServiceType)})", ct);
        return Ok(entity);
    }

    public async Task<UtilityOperationResult<ServiceProviderResponse>> UpdateProviderAsync(
        int actorId, string actorName, int id, UpdateServiceProviderRequest request, CancellationToken ct = default)
    {
        if (request.IsActive is not bool isActive)
            return Fail(UtilityStatus.Invalid, "Thiếu trạng thái sử dụng của nhà cung cấp.");

        var (fields, error) = ValidateFields(request.Name, request.Unit, request.Phone, request.BankAccount);
        if (error is not null)
            return Fail(UtilityStatus.Invalid, error);

        var entity = await repo.GetProviderAsync(id, ct);
        if (entity is null)
            return Fail(UtilityStatus.NotFound, "Không tìm thấy nhà cung cấp.");

        if (await repo.ProviderNameExistsAsync(entity.ServiceType, fields.Name, id, ct))
            return Fail(UtilityStatus.Conflict, "Đã có nhà cung cấp cùng tên trong loại dịch vụ này.");

        // Khoản thu của nhà cung cấp đã dùng đơn vị này để đặt đơn giá, nên đổi đơn vị sẽ làm đơn giá sai nghĩa
        if (fields.Unit != entity.Unit && await feeItems.ServiceProviderHasFeeItemAsync(id, ct))
            return Fail(UtilityStatus.Conflict, "Nhà cung cấp đã có khoản thu, không đổi được đơn vị tính.");

        var changes = new List<string>();
        if (entity.Name != fields.Name) changes.Add($"đổi tên từ {entity.Name}");
        if (entity.Phone != fields.Phone) changes.Add("đổi số điện thoại");
        if (entity.BankAccount != fields.BankAccount) changes.Add("đổi số tài khoản");
        if (entity.Unit != fields.Unit) changes.Add($"đổi đơn vị từ {entity.Unit} sang {fields.Unit}");
        if (entity.IsActive != isActive) changes.Add(isActive ? "dùng lại" : "ngừng sử dụng");

        entity.Name = fields.Name;
        entity.Phone = fields.Phone;
        entity.BankAccount = fields.BankAccount;
        entity.Unit = fields.Unit;
        entity.IsActive = isActive;
        try
        {
            await repo.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return Fail(UtilityStatus.Conflict, "Đã có nhà cung cấp cùng tên trong loại dịch vụ này.");
        }

        await audit.LogAsync(AuditAction.UpdateServiceProvider, actorName, actorId, entity.Id.ToString(),
            $"Cập nhật nhà cung cấp {entity.Name}: {(changes.Count == 0 ? "không đổi" : string.Join(", ", changes))}", ct);
        return Ok(entity);
    }

    // ---- Quy tắc ----

    private sealed record Fields(string Name, string Unit, string? Phone, string? BankAccount);

    private static (Fields Fields, string? Error) ValidateFields(
        string? rawName, string? rawUnit, string? rawPhone, string? rawBankAccount)
    {
        var empty = new Fields(string.Empty, string.Empty, null, null);
        var name = rawName?.Trim() ?? string.Empty;
        if (name.Length == 0 || name.Length > 100)
            return (empty, "Tên nhà cung cấp là bắt buộc, tối đa 100 ký tự.");

        var unit = rawUnit?.Trim() ?? string.Empty;
        if (unit.Length == 0 || unit.Length > ServiceProviderRules.MaxUnitLength)
            return (empty, $"Đơn vị tính là bắt buộc, tối đa {ServiceProviderRules.MaxUnitLength} ký tự.");

        var phone = ServiceProviderRules.Normalize(rawPhone);
        if (phone is not null && !ServiceProviderRules.IsValidPhone(phone))
            return (empty, "Số điện thoại gồm 8–15 chữ số, có thể bắt đầu bằng dấu +.");

        var bankAccount = ServiceProviderRules.Normalize(rawBankAccount);
        if (bankAccount is not null && !ServiceProviderRules.IsValidBankAccount(bankAccount))
            return (empty, "Số tài khoản chỉ gồm chữ số, từ 6 đến 20 ký tự.");

        return (new Fields(name, unit, phone, bankAccount), null);
    }

    private static string TypeLabel(UtilityServiceType type) => type switch
    {
        UtilityServiceType.Dien => "điện",
        UtilityServiceType.Nuoc => "nước",
        _ => "internet"
    };

    private static bool IsUniqueViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                return true;
        }
        return false;
    }

    private static ServiceProviderResponse Map(ServiceProviderEntity p) =>
        new(p.Id, p.Name, p.ServiceType, p.Phone, p.BankAccount, p.Unit, p.IsActive);

    private static UtilityOperationResult<ServiceProviderResponse> Ok(ServiceProviderEntity entity) =>
        new(UtilityStatus.Success, Map(entity));

    private static UtilityOperationResult<ServiceProviderResponse> Fail(UtilityStatus status, string message) =>
        new(status, Message: message);
}
