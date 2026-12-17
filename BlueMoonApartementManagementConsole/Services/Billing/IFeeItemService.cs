using System.Text.RegularExpressions;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Services;

public interface IFeeItemService
{
    Task<IReadOnlyList<FeeItemResponse>> GetAllAsync(CancellationToken ct = default);
    Task<FeeItemResponse?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<FeeItemOperationResult<FeeItemResponse>> CreateAsync(
        int actorId, string actorName, CreateFeeItemRequest request, CancellationToken ct = default);
    Task<FeeItemOperationResult<FeeItemResponse>> ChangeRateAsync(
        int actorId, string actorName, int id, ChangeRateRequest request, CancellationToken ct = default);
    Task<FeeItemOperationResult<FeeItemResponse>> SetApartmentRateAsync(
        int actorId, string actorName, int id, SetApartmentRateRequest request, CancellationToken ct = default);
    Task<FeeItemOperationResult<FeeItemResponse>> StopApartmentRateAsync(
        int actorId, string actorName, int id, int apartmentId, StopApartmentRateRequest request, CancellationToken ct = default);
    Task<FeeItemOperationResult<AppliedPriceResponse>> GetAppliedPriceAsync(
        int id, int apartmentId, DateOnly? date, CancellationToken ct = default);
    Task<FeeRateLookupResponse?> GetRateOnDateAsync(int id, DateOnly? date, CancellationToken ct = default);
    Task<FeeTypeRateLookupResponse?> GetTypeRatesOnDateAsync(int id, DateOnly? date, CancellationToken ct = default);
}
