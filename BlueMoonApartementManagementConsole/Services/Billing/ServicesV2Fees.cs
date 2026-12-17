using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Khoản thu nào thuộc nhóm dịch vụ v2.0. Tắt cờ Features:ServicesV2 thì không lập kỳ, tính thử hay đổi giá
/// được các khoản này (AC-013); kỳ đã lập trước đó vẫn thu tiền và báo cáo bình thường.
/// </summary>
public static class ServicesV2Fees
{
    public static bool Requires(FeeItemEntity feeItem) => Requires(feeItem.FeeType, feeItem.CalculationBasis);

    public static bool Requires(FeeType feeType, CalculationBasis? basis) =>
        feeType == FeeType.ThuHo || basis is CalculationBasis.PhuongTien or CalculationBasis.ChiSo;
}
