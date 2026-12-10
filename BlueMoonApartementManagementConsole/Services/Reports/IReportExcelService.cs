using ClosedXML.Excel;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Sinh file Excel ở server bằng ClosedXML (MIT). Dùng chung dữ liệu với màn hình nhờ nhận vào
/// kết quả của ReportService; không truy vấn DB riêng, không đưa số CCCD vào file.
/// </summary>
public interface IReportExcelService
{
    byte[] BuildDebt(DebtReportResult report);
    byte[] BuildIncome(IncomeReportResult report);
}
