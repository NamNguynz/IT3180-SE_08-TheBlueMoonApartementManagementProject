using System.Globalization;
using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public interface IPaymentService
{
    Task<PeriodCollectionResponse?> GetPeriodAsync(int periodId, CancellationToken ct = default);
    Task<HouseholdPaymentDetailResponse?> GetHouseholdAsync(int periodId, int householdId, CancellationToken ct = default);
    Task<FeeItemOperationResult<RecordPaymentResponse>> RecordAsync(
        int actorId, string actorName, RecordPaymentRequest request, PaymentProofUpload? proof, CancellationToken ct = default);

    /// <summary>Mở ảnh minh chứng của một lần nộp để controller trả về cho người dùng có quyền tài chính.</summary>
    Task<(Stream Stream, string ContentType)?> GetProofAsync(int paymentId, CancellationToken ct = default);
}
