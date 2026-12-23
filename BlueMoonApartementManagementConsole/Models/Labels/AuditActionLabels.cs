using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Models;

/// <summary>
/// Nhãn tiếng Việt của từng loại thao tác trong nhật ký, dùng chung cho ô lọc Hành động và bảng ở trang Nhật ký
/// (audit-log.js đọc nhãn từ các option mà trang sinh ra từ danh sách này).
/// Thêm giá trị mới vào AuditAction thì thêm nhãn ở đây; test N7 báo lỗi nếu quên.
/// </summary>
public static class AuditActionLabels
{
    /// <summary>Thứ tự hiển thị ở ô lọc: tài khoản, hồ sơ căn hộ/hộ khẩu, khoản thu, gửi xe.</summary>
    public static IReadOnlyList<(AuditAction Action, string Label)> All { get; } =
    [
        (AuditAction.LoginSuccess, "Đăng nhập thành công"),
        (AuditAction.LoginFailed, "Đăng nhập thất bại"),
        (AuditAction.LoginLocked, "Bị khóa tạm thời"),
        (AuditAction.Logout, "Đăng xuất"),
        (AuditAction.Register, "Đăng ký"),
        (AuditAction.ApproveAccount, "Xác nhận tài khoản"),
        (AuditAction.CreateAccount, "Tạo tài khoản mới"),
        (AuditAction.DisableAccount, "Vô hiệu hóa tài khoản"),
        (AuditAction.EnableAccount, "Kích hoạt tài khoản"),
        (AuditAction.UnlockAccount, "Mở khóa tài khoản"),
        (AuditAction.ResetPassword, "Reset mật khẩu"),
        (AuditAction.ChangePassword, "Thay đổi mật khẩu"),
        (AuditAction.GrantRole, "Cấp vai trò"),
        (AuditAction.RevokeRole, "Xóa vai trò"),
        (AuditAction.CreateApartmentProfile, "Tạo hồ sơ căn hộ"),
        (AuditAction.UpdateApartmentProfile, "Cập nhật hồ sơ căn hộ"),
        (AuditAction.UpdateApartmentStatus, "Đổi trạng thái căn hộ"),
        (AuditAction.CreateHouseholdProfile, "Tạo hồ sơ hộ khẩu"),
        (AuditAction.UpdateHouseholdProfile, "Cập nhật hồ sơ hộ khẩu"),
        (AuditAction.RecordResidentChange, "Ghi nhận biến động nhân khẩu"),
        (AuditAction.SubmitResidentClaim, "Gửi yêu cầu liên kết cư dân"),
        (AuditAction.ApproveResidentClaim, "Duyệt liên kết cư dân"),
        (AuditAction.RejectResidentClaim, "Từ chối liên kết cư dân"),
        (AuditAction.CreateFeeItem, "Tạo khoản thu"),
        (AuditAction.ChangeRate, "Điều chỉnh giá khoản thu"),
        (AuditAction.CreateBillingPeriod, "Lập kỳ thu"),
        (AuditAction.RecordPayment, "Ghi nhận thu tiền"),
        (AuditAction.RecordDebtReminder, "Ghi nhận nhắc nộp"),
        (AuditAction.CreateBuilding, "Tạo tòa nhà"),
        (AuditAction.CreateVehicleType, "Thêm loại xe"),
        (AuditAction.UpdateVehicleType, "Cập nhật loại xe"),
        (AuditAction.CreateParkingZone, "Tạo bãi gửi xe"),
        (AuditAction.UpdateParkingSlots, "Cập nhật chỗ gửi xe"),
        (AuditAction.AssignParkingSlot, "Gán chỗ gửi xe cho hộ"),
        (AuditAction.CreateVehicle, "Đăng ký phương tiện"),
        (AuditAction.UpdateVehicle, "Cập nhật phương tiện"),
        (AuditAction.StopVehicle, "Ngừng gửi xe"),
        (AuditAction.CreateServiceProvider, "Thêm nhà cung cấp dịch vụ"),
        (AuditAction.UpdateServiceProvider, "Cập nhật nhà cung cấp dịch vụ"),
        (AuditAction.SetApartmentRate, "Đặt giá riêng cho căn hộ"),
        (AuditAction.StopApartmentRate, "Ngừng giá riêng của căn hộ"),
        (AuditAction.RecordUtilityUsage, "Ghi nhận chỉ số điện nước"),
        (AuditAction.UpdateUtilityUsage, "Sửa chỉ số điện nước"),
        (AuditAction.SupplementBillingPeriod, "Bổ sung hộ vào kỳ thu hộ"),
        (AuditAction.CreateContributionCampaign, "Tạo đợt đóng góp"),
        (AuditAction.RecordContribution, "Ghi nhận đóng góp"),
        (AuditAction.AutoMatchBankTransfer, "Tự động khớp chuyển khoản"),
        (AuditAction.ManualMatchBankTransfer, "Khớp tay chuyển khoản"),
        (AuditAction.RejectBankTransfer, "Từ chối giao dịch chuyển khoản"),
        (AuditAction.ExportReport, "Xuất báo cáo"),
        (AuditAction.SendFeeNotices, "Gửi giấy báo phí lên cổng cư dân"),
        (AuditAction.ExportFeeDocument, "Xuất giấy báo phí, biên nhận"),
        (AuditAction.CreateMaintenanceExpense, "Ghi chi quỹ bảo trì"),
        (AuditAction.CreateApartmentOwnership, "Ghi nhận chủ sở hữu căn hộ"),
        (AuditAction.EndApartmentOwnership, "Kết thúc quyền sở hữu căn hộ"),
        (AuditAction.Unknown, "Không xác định")
    ];
}
