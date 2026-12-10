using System.Data;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IPaymentRepository
{
    Task<BillingPeriodEntity?> GetPeriodAsync(int periodId, CancellationToken ct = default);

    /// <summary>Số phải thu theo hộ trong kỳ; householdId khác null thì chỉ lấy một hộ.</summary>
    Task<List<HouseholdDueRow>> GetDuesAsync(int periodId, int? householdId, CancellationToken ct = default);

    Task<List<HouseholdPaidRow>> GetPaidAsync(int periodId, int? householdId, CancellationToken ct = default);
    Task<List<BillLineRow>> GetBillLinesAsync(int periodId, int householdId, CancellationToken ct = default);

    /// <summary>Các lần nộp của hộ trong kỳ, cũ trước, kèm người ghi nhận.</summary>
    Task<List<PaymentEntity>> GetPaymentsAsync(int periodId, int householdId, CancellationToken ct = default);

    /// <summary>Tên file ảnh minh chứng của một lần nộp; null với dữ liệu cũ chưa có ảnh.</summary>
    Task<string?> GetProofPathAsync(int paymentId, CancellationToken ct = default);

    /// <summary>Lưu lần nộp nếu tổng đã nộp sau khi lưu không vượt <paramref name="amountDue"/>.</summary>
    Task<PaymentSaveResult> AddAsync(PaymentEntity payment, decimal amountDue, CancellationToken ct = default);
}
