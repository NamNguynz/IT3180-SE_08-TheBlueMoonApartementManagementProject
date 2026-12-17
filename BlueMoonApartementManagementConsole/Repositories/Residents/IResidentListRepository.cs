using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IResidentListRepository
{
    Task<PagedResult<ResidentListRow>> QueryAsync(ResidentListQuery query, CancellationToken ct = default);

    /// <summary>
    /// Toàn bộ nhân khẩu khớp bộ lọc (không phân trang) để xuất file, trừ người đã chuyển đi.
    /// </summary>
    Task<List<ResidentExportRow>> QueryForExportAsync(ResidentListQuery query, CancellationToken ct = default);
}
