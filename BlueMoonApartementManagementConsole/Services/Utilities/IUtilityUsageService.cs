using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

public interface IUtilityUsageService
{
    /// <summary>Bảng nhập chỉ số của mọi hộ cho một nhà cung cấp điện hoặc nước và một tháng tiêu thụ.</summary>
    Task<UtilityOperationResult<UtilityReadingsResponse>> GetReadingsAsync(
        int? providerId, int? year, int? month, CancellationToken ct = default);

    /// <summary>Lưu chỉ số của nhiều hộ cho một tháng tiêu thụ: cả lô hoặc không lưu gì.</summary>
    Task<UtilityOperationResult<IReadOnlyList<UtilityUsageResponse>>> RecordAsync(
        int actorId, string actorName, RecordUtilityUsageRequest request, CancellationToken ct = default);

    /// <summary>Sửa chỉ số mới nhất của hộ khi tháng đó chưa vào kỳ thu hộ.</summary>
    Task<UtilityOperationResult<UtilityUsageResponse>> UpdateAsync(
        int actorId, string actorName, int id, UpdateUtilityUsageRequest request, CancellationToken ct = default);
}
