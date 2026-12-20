using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

public interface IUtilityService
{
    Task<IReadOnlyList<ServiceProviderResponse>> GetProvidersAsync(CancellationToken ct = default);

    Task<UtilityOperationResult<ServiceProviderResponse>> CreateProviderAsync(
        int actorId, string actorName, CreateServiceProviderRequest request, CancellationToken ct = default);

    Task<UtilityOperationResult<ServiceProviderResponse>> UpdateProviderAsync(
        int actorId, string actorName, int id, UpdateServiceProviderRequest request, CancellationToken ct = default);
}
