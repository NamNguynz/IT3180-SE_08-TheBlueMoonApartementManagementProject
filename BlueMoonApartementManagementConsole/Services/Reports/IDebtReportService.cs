using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Một service cho mỗi báo cáo. Màn hình và Excel đều gọi cùng phương thức,
/// chỉ khác tham số forExport (không phân trang khi xuất file).
/// </summary>
public interface IDebtReportService
{
    Task<DebtReportResult> GetAsync(DebtReportQuery query, bool forExport, CancellationToken ct = default);
}
