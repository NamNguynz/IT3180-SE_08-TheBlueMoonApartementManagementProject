using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Số lượng của các khoản dịch vụ theo hộ, đọc từ dữ liệu của module khác lúc lập kỳ hoặc tính thử.
/// Hiện có số xe đang gửi theo loại xe (PBI-039).
/// </summary>
public sealed class ServiceQuantities
{
    private readonly IReadOnlyDictionary<(int HouseholdId, int VehicleTypeId), int> _vehicles;

    private ServiceQuantities(IReadOnlyDictionary<(int, int), int> vehicles) => _vehicles = vehicles;

    public static ServiceQuantities Empty { get; } = new(new Dictionary<(int, int), int>());

    public static ServiceQuantities FromVehicleCounts(IEnumerable<VehicleCountRow> rows) =>
        new(rows.ToDictionary(r => (r.HouseholdId, r.VehicleTypeId), r => r.Count));

    /// <summary>Số xe đang gửi của hộ thuộc loại đã cho; 0 nếu hộ không có xe loại này.</summary>
    public int VehiclesOf(int householdId, int vehicleTypeId) =>
        _vehicles.GetValueOrDefault((householdId, vehicleTypeId));
}
