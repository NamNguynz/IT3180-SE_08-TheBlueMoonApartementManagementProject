using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Hộ của tài khoản cư dân và giới hạn kỳ thu được xem. <see cref="LastChargeDate"/> null là xem mọi kỳ của hộ.
/// </summary>
public sealed record ResidentPeriodAccess(int HouseholdId, DateOnly? LastChargeDate)
{
    /// <summary>Kỳ có ngày tính phí <paramref name="chargeDate"/> có được xem không.</summary>
    public bool CanSee(DateOnly chargeDate) => LastChargeDate is not { } last || chargeDate <= last;
}

public interface IResidentPeriodAccessService
{
    /// <summary>Hộ và giới hạn kỳ được xem của tài khoản; null nếu tài khoản chưa gắn với nhân khẩu nào.</summary>
    Task<ResidentPeriodAccess?> GetAsync(int userId, CancellationToken ct = default);
}

/// <summary>
/// Các kỳ thu một tài khoản cư dân được xem (G5-14). Thẻ Khoản cần đóng, lịch sử nộp, mã thanh toán QR và chứng từ
/// đều dùng quy tắc này, để cùng một kỳ không chỗ thì hiện, chỗ thì ẩn:
///   - Đang ở (thường trú, tạm trú, tạm vắng): mọi kỳ của hộ.
///   - Đã chuyển đi: chỉ các kỳ có ngày tính phí không sau ngày chuyển đi (biến động "Chuyển đi" gần nhất).
///     Ví dụ chuyển đi ngày 10/12: vẫn thấy kỳ tính phí 01/12, không thấy kỳ tính phí 01/01.
///   - Đã chuyển đi mà không có biến động "Chuyển đi": không biết ngày chuyển nên không mở kỳ nào (an toàn hơn mở hết).
/// </summary>
public sealed class ResidentPeriodAccessService(IResidentPeriodAccessRepository repo) : IResidentPeriodAccessService
{
    public async Task<ResidentPeriodAccess?> GetAsync(int userId, CancellationToken ct = default)
    {
        var resident = await repo.GetResidentOfUserAsync(userId, ct);
        if (resident is null)
            return null;
        if (resident.ResidenceStatus != ResidenceStatus.DaChuyenDi)
            return new ResidentPeriodAccess(resident.HouseholdId, LastChargeDate: null);

        var movedOutOn = await repo.GetMoveOutDateAsync(resident.ResidentId, ct);
        return new ResidentPeriodAccess(resident.HouseholdId, movedOutOn ?? DateOnly.MinValue);
    }
}
