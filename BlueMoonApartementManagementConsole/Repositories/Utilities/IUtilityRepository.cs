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

    // ===== Chỉ số công tơ =====

    /// <summary>Mọi hộ kèm mã căn, để lập bảng nhập chỉ số. Đọc bảng của module khác, chỉ đọc (RX1).</summary>
    Task<IReadOnlyList<UtilityHouseholdRow>> GetHouseholdsAsync(CancellationToken ct = default);

    /// <summary>
    /// Mọi chỉ số của một hộ kèm nhà cung cấp, tháng mới nhất trước. Cổng cư dân đọc để hiện chỉ số của chính hộ đó (G6-5);
    /// module Residents chỉ đọc (RX1).
    /// </summary>
    Task<IReadOnlyList<UtilityUsageEntity>> GetUsagesOfHouseholdAsync(int householdId, CancellationToken ct = default);

    /// <summary>Chỉ số đã nhập của một nhà cung cấp trong một tháng tiêu thụ, đọc không theo dõi.</summary>
    Task<IReadOnlyList<UtilityUsageEntity>> GetUsagesOfMonthAsync(
        int providerId, int year, int month, CancellationToken ct = default);

    /// <summary>
    /// Với mỗi hộ, chỉ số của tháng gần nhất đứng trước (năm, tháng) đã cho; hộ chưa từng có chỉ số thì không có dòng.
    /// </summary>
    Task<IReadOnlyList<UtilityUsageRef>> GetLatestBeforeAsync(
        int providerId, int year, int month, CancellationToken ct = default);

    /// <summary>Các hộ đã có chỉ số của tháng sau (năm, tháng) đã cho.</summary>
    Task<IReadOnlySet<int>> GetHouseholdsWithLaterUsageAsync(
        int providerId, int year, int month, CancellationToken ct = default);

    /// <summary>
    /// Các hộ đã có dòng phải thu cho tháng tiêu thụ này, tức là kỳ thu hộ tháng sau đã lấy chỉ số của họ.
    /// Đọc bảng phải thu của module Billing, chỉ đọc (RX1).
    /// </summary>
    Task<IReadOnlySet<int>> GetBilledHouseholdIdsAsync(
        int providerId, int year, int month, CancellationToken ct = default);

    /// <summary>Đọc có theo dõi để sửa.</summary>
    Task<UtilityUsageEntity?> GetUsageAsync(int id, CancellationToken ct = default);

    Task AddUsagesAsync(IEnumerable<UtilityUsageEntity> usages, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Một hộ và căn hộ của hộ đó.</summary>
public sealed record UtilityHouseholdRow(int HouseholdId, string HouseholdNumber, string ApartmentCode);

/// <summary>Chỉ số mới của một hộ ở một tháng, là chỉ số cũ của tháng tiếp theo.</summary>
public sealed record UtilityUsageRef(int HouseholdId, int Year, int Month, decimal CurrentReading);
