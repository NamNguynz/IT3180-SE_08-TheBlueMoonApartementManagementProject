using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public interface IIncomeReportService
{
    Task<IncomeReportResult> GetAsync(IncomeReportQuery query, bool forExport, CancellationToken ct = default);
}
