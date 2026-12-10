using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

public interface IResidentListService
{
    Task<PagedResult<ResidentListRow>> QueryAsync(ResidentListQuery query, CancellationToken ct = default);

    /// <summary>Xuất Excel toàn bộ nhân khẩu khớp bộ lọc; có ghi nhật ký vì là dữ liệu cá nhân.</summary>
    Task<byte[]> ExportAsync(
        int actorId, string actorName, ResidentListQuery query, CancellationToken ct = default);
}
