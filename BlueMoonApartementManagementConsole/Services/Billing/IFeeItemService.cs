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
    Task<FeeRateLookupResponse?> GetRateOnDateAsync(int id, DateOnly? date, CancellationToken ct = default);
    Task<FeeTypeRateLookupResponse?> GetTypeRatesOnDateAsync(int id, DateOnly? date, CancellationToken ct = default);
}
