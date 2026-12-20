namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Loại kỳ thu (G6-14). Phí chung cư và thu hộ điện, nước, internet đi hai kỳ riêng nên thu tiền, biên nhận, công nợ,
/// nhắc nợ và chặn nộp thừa tự tách nhau (vì mọi thứ theo kỳ). Một tháng có tối đa một kỳ mỗi loại.
/// </summary>
public enum BillingPeriodKind { PhiChungCu, ThuHo }
