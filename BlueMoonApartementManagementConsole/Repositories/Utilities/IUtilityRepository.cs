using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IUtilityRepository
{
    Task<IReadOnlyList<ServiceProviderEntity>> GetProvidersAsync(CancellationToken ct = default);

    /// <summary>Đọc không theo dõi, cho module khác (Billing chỉ đọc nhà cung cấp, RX1).</summary>
    Task<ServiceProviderEntity?> FindProviderAsync(int id, CancellationToken ct = default);

    /// <summary>Đọc có theo dõi để sửa.</summary>
    Task<ServiceProviderEntity?> GetProviderAsync(int id, CancellationToken ct = default);

    /// <summary>So khớp không phân biệt hoa thường trong cùng loại dịch vụ; unique index của DB thì phân biệt hoa thường.</summary>
    Task<bool> ProviderNameExistsAsync(UtilityServiceType type, string name, int? exceptId, CancellationToken ct = default);

    Task AddProviderAsync(ServiceProviderEntity provider, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
