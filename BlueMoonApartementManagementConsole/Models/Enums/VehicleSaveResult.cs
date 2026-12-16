namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>Kết quả lưu xe mới có kiểm hạn mức (PBI-039).</summary>
public enum VehicleSaveResult
{
    Saved,

    /// <summary>Hộ đã đủ số xe được gửi.</summary>
    LimitExceeded,

    /// <summary>Người khác vừa ghi cùng lúc (giao dịch bị hủy) hoặc biển số/chỗ đỗ vừa được dùng.</summary>
    Conflict
}
