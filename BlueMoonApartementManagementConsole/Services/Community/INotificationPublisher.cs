namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Phát thông báo tự động khi có sự kiện nghiệp vụ (hộ được lập kỳ thu, có yêu cầu xác thực...).
/// Khác với <see cref="ICommunityService.CreateNotificationAsync"/> là thông báo do BQT soạn tay.
/// </summary>
public interface INotificationPublisher
{
    /// <summary>Việc cần Ban quản trị xử lý; chỉ tài khoản BQT thấy.</summary>
    Task NotifyManagementBoardAsync(
        string title, string content, int actorId, CancellationToken ct = default);

    /// <summary>Thông báo cho một hộ gia đình (mọi nhân khẩu đang ở của hộ).</summary>
    Task NotifyHouseholdAsync(
        int householdId, string title, string content, int actorId, CancellationToken ct = default);

    /// <summary>Thông báo cùng nội dung cho nhiều hộ, lưu một lần (dùng khi lập kỳ thu cho cả chung cư).</summary>
    Task NotifyHouseholdsAsync(
        IReadOnlyCollection<int> householdIds, string title, string content, int actorId, CancellationToken ct = default);

    /// <summary>Thông báo chung cho toàn thể cư dân.</summary>
    Task NotifyAllResidentsAsync(
        string title, string content, int actorId, CancellationToken ct = default);
}
