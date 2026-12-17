using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Số lượng của các khoản dịch vụ theo hộ, đọc từ dữ liệu của module khác lúc lập kỳ hoặc tính thử.
/// Hiện có số xe đang gửi theo loại xe (PBI-039) và lượng dùng điện, nước của tháng tiêu thụ (PBI-040).
/// </summary>
public sealed class ServiceQuantities
{
    private readonly IReadOnlyDictionary<(int HouseholdId, int VehicleTypeId), int> _vehicles;
    private readonly IReadOnlyDictionary<(int HouseholdId, int ProviderId), decimal> _meters;

    private ServiceQuantities(
        IReadOnlyDictionary<(int, int), int> vehicles, IReadOnlyDictionary<(int, int), decimal> meters)
    {
        _vehicles = vehicles;
        _meters = meters;
    }

    public static ServiceQuantities Empty { get; } = new(new Dictionary<(int, int), int>(), new Dictionary<(int, int), decimal>());

    public static ServiceQuantities FromVehicleCounts(IEnumerable<VehicleCountRow> rows) =>
        Create(rows, []);

    public static ServiceQuantities Create(IEnumerable<VehicleCountRow> vehicles, IEnumerable<MeterUsageRow> meters) =>
        new(vehicles.ToDictionary(r => (r.HouseholdId, r.VehicleTypeId), r => r.Count),
            meters.ToDictionary(r => (r.HouseholdId, r.ServiceProviderId), r => r.Consumption));

    /// <summary>Số xe đang gửi của hộ thuộc loại đã cho; 0 nếu hộ không có xe loại này.</summary>
    public int VehiclesOf(int householdId, int vehicleTypeId) =>
        _vehicles.GetValueOrDefault((householdId, vehicleTypeId));

    /// <summary>Lượng dùng của hộ ở tháng tiêu thụ; null nếu hộ chưa có chỉ số của nhà cung cấp tháng đó.</summary>
    public decimal? ConsumptionOf(int householdId, int providerId) =>
        _meters.TryGetValue((householdId, providerId), out var consumption) ? consumption : null;
}
