using System.Data;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>
/// Truy vấn báo cáo thu và công nợ. Mọi tổng hợp (phải thu, thực thu, còn nợ, số hộ) đều do
/// PostgreSQL GROUP BY; ứng dụng chỉ đọc kết quả đã gom nhóm và phân trang bằng LIMIT/OFFSET.
/// </summary>
public interface IDebtReportRepository
{
    Task<DebtReportRepository.Data> LoadAsync(
        DebtReportQuery query,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<string?> GetPeriodLabelAsync(int periodId, CancellationToken ct = default);
}
