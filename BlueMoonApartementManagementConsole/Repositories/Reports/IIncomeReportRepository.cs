using System.Data;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>
/// Truy vấn báo cáo thu theo kỳ con. Mốc thời gian là ngày xác nhận thu (payments."RecordedAt"),
/// được đổi sang giờ Việt Nam trước khi gom nhóm. Tiền của một lần thu được phân bổ theo tỷ trọng
/// phải thu của từng loại khoản trong cùng kỳ thu, vì payment không lưu FeeItemId.
/// </summary>
public interface IIncomeReportRepository
{
    Task<IncomeReportRepository.Data> LoadAsync(
        DateOnly from,
        DateOnly to,
        ReportPeriodKind kind,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<Dictionary<int, (int Year, int Month)>> GetPeriodsAsync(CancellationToken ct = default);
}
