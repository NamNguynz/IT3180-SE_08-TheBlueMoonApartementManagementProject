using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IResidentListRepository
{
    Task<PagedResult<ResidentListRow>> QueryAsync(ResidentListQuery query, CancellationToken ct = default);

    /// <summary>Toàn bộ dòng khớp bộ lọc (không phân trang), dùng để xuất danh sách.</summary>
    Task<List<ResidentListRow>> QueryAllAsync(ResidentListQuery query, CancellationToken ct = default);
}
