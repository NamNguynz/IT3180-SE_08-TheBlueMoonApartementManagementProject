using BlueMoonApartementManagementConsole.Infrastructure.Validation;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Chỉ số công tơ điện, nước theo hộ và theo tháng tiêu thụ (PBI-040, AC-010, AC-011, AC-012).
/// Hệ thống không kết nối API nhà cung cấp: Kế toán nhập theo hóa đơn. Internet là gói cố định nên không có chỉ số.
///
/// Cách nhập (RecordAsync), cả lô hoặc không lưu gì:
///   1. Kiểm nhà cung cấp (còn dùng, là điện hoặc nước), tháng (không sau tháng hiện tại), danh sách hộ (không rỗng, tối đa 500).
///   2. Với từng hộ: hộ phải tồn tại và không trùng trong lô; chưa có chỉ số tháng này (409), chưa có chỉ số tháng sau.
///   3. Chỉ số cũ: nếu hộ đã có chỉ số ở tháng trước đó thì chỉ số cũ phải bằng chỉ số mới của tháng gần nhất ấy
///      (không gửi thì server tự lấy); lần đầu thì bắt buộc nhập tay.
///   4. Chỉ số mới không nhỏ hơn chỉ số cũ; cả hai từ 0 đến 99.999.999,99, tối đa 2 chữ số thập phân.
///   5. Một dòng sai thì không lưu dòng nào, lỗi nêu mã căn của từng dòng.
/// Chỉ số của tháng N được kỳ thu hộ tháng N+1 lấy (G6-15). Sửa chỉ số: chỉ bản ghi mới nhất của hộ, và chỉ khi tháng đó
/// chưa có dòng phải thu. Không xóa. Không lưu số tiền: tiền do BillingPeriodService tính.
/// </summary>
public sealed class UtilityUsageService(
    IUtilityRepository repo,
    IAuditService audit,
    TimeProvider clock) : IUtilityUsageService
{
    private const int MaxReportedErrors = 10;

    /// <summary>Một lỗi của một dòng trong lô; xung đột (409) khác lỗi dữ liệu (400).</summary>
    private sealed record Problem(bool IsConflict, string Message);

    public async Task<UtilityOperationResult<UtilityReadingsResponse>> GetReadingsAsync(
        int? providerId, int? year, int? month, CancellationToken ct = default)
    {
        if (providerId is not int pid || year is not int y || month is not int m)
            return Fail<UtilityReadingsResponse>(UtilityStatus.Invalid,
                "Hãy chọn nhà cung cấp (nhaCungCap), năm (nam) và tháng (thang) cần xem chỉ số.");
        if (!IsValidMonth(y, m))
            return Fail<UtilityReadingsResponse>(UtilityStatus.Invalid, "Tháng tiêu thụ không hợp lệ.");

        var (provider, error) = await FindMeteredProviderAsync(pid, ct);
        if (provider is null)
            return Fail<UtilityReadingsResponse>(error!.Value.Status, error.Value.Message);

        var households = await repo.GetHouseholdsAsync(ct);
        var usages = (await repo.GetUsagesOfMonthAsync(pid, y, m, ct)).ToDictionary(u => u.HouseholdId);
        var before = (await repo.GetLatestBeforeAsync(pid, y, m, ct)).ToDictionary(r => r.HouseholdId);
        var later = await repo.GetHouseholdsWithLaterUsageAsync(pid, y, m, ct);
        var billed = await repo.GetBilledHouseholdIdsAsync(pid, y, m, ct);
        var (billingYear, billingMonth) = NextMonth(y, m);

        var rows = households
            .OrderBy(h => h.ApartmentCode, StringComparer.Ordinal)
            .ThenBy(h => h.HouseholdNumber, StringComparer.Ordinal)
            .Select(h =>
            {
                var hasHistory = before.TryGetValue(h.HouseholdId, out var earlier);
                var hasLater = later.Contains(h.HouseholdId);
                if (usages.TryGetValue(h.HouseholdId, out var usage))
                {
                    var isBilled = billed.Contains(h.HouseholdId);
                    var (canChange, reason) =
                        isBilled ? (false, $"Đã vào kỳ thu hộ tháng {billingMonth:00}/{billingYear}.")
                        : !provider.IsActive ? (false, "Nhà cung cấp đã ngừng sử dụng.")
                        : hasLater ? (false, "Hộ đã có chỉ số của tháng sau, chỉ sửa được chỉ số mới nhất.")
                        : (true, (string?)null);
                    return new UtilityReadingRowResponse(
                        h.HouseholdId, h.HouseholdNumber, h.ApartmentCode, usage.Id,
                        usage.PreviousReading, hasHistory, usage.CurrentReading, usage.Consumption,
                        isBilled ? UtilityReadingStatus.DaVaoKy : UtilityReadingStatus.DaNhap, canChange, reason);
                }

                var (canEnter, enterReason) =
                    !provider.IsActive ? (false, "Nhà cung cấp đã ngừng sử dụng.")
                    : hasLater ? (false, $"Hộ đã có chỉ số của tháng sau, không nhập bù tháng {m:00}/{y} được.")
                    : (true, (string?)null);
                return new UtilityReadingRowResponse(
                    h.HouseholdId, h.HouseholdNumber, h.ApartmentCode, null,
                    hasHistory ? earlier!.CurrentReading : null, hasHistory, null, null,
                    UtilityReadingStatus.ChuaNhap, canEnter, enterReason);
            })
            .ToList();

        return new(UtilityStatus.Success,
            new UtilityReadingsResponse(provider.Id, provider.Name, provider.ServiceType, provider.Unit, y, m, rows));
    }

    public async Task<UtilityOperationResult<IReadOnlyList<UtilityUsageResponse>>> RecordAsync(
        int actorId, string actorName, RecordUtilityUsageRequest request, CancellationToken ct = default)
    {
        const UtilityStatus Invalid = UtilityStatus.Invalid;
        if (request.ProviderId is not int pid || request.Year is not int y || request.Month is not int m
            || request.Readings is not { } readings)
            return Fail<IReadOnlyList<UtilityUsageResponse>>(Invalid, "Thiếu nhà cung cấp, tháng tiêu thụ hoặc danh sách chỉ số.");
        if (readings.Count == 0)
            return Fail<IReadOnlyList<UtilityUsageResponse>>(Invalid, "Hãy nhập chỉ số của ít nhất một hộ.");
        if (readings.Count > UtilityReadingRules.MaxBatchSize)
            return Fail<IReadOnlyList<UtilityUsageResponse>>(Invalid,
                $"Mỗi lần lưu tối đa {UtilityReadingRules.MaxBatchSize} hộ, đang có {readings.Count}.");
        if (!IsValidMonth(y, m))
            return Fail<IReadOnlyList<UtilityUsageResponse>>(Invalid, "Tháng tiêu thụ không hợp lệ.");
        var today = Today();
        if (y * 12 + m > today.Year * 12 + today.Month)
            return Fail<IReadOnlyList<UtilityUsageResponse>>(Invalid,
                $"Chưa nhập được chỉ số của tháng {m:00}/{y}: tháng này chưa đến.");

        var (provider, error) = await FindMeteredProviderAsync(pid, ct);
        if (provider is null)
            return Fail<IReadOnlyList<UtilityUsageResponse>>(error!.Value.Status, error.Value.Message);
        if (!provider.IsActive)
            return Fail<IReadOnlyList<UtilityUsageResponse>>(Invalid, "Nhà cung cấp đã ngừng sử dụng, không nhập chỉ số được.");

        var households = (await repo.GetHouseholdsAsync(ct)).ToDictionary(h => h.HouseholdId);
        var existing = (await repo.GetUsagesOfMonthAsync(pid, y, m, ct)).Select(u => u.HouseholdId).ToHashSet();
        var before = (await repo.GetLatestBeforeAsync(pid, y, m, ct)).ToDictionary(r => r.HouseholdId);
        var later = await repo.GetHouseholdsWithLaterUsageAsync(pid, y, m, ct);

        // Gom hết lỗi của cả lô rồi mới trả, để Kế toán sửa một lượt
        var problems = new List<Problem>();
        var entities = new List<UtilityUsageEntity>();
        var seen = new HashSet<int>();
        var now = clock.GetUtcNow();
        for (var i = 0; i < readings.Count; i++)
        {
            var item = readings[i];
            if (item is null || item.HouseholdId is not int householdId)
            {
                problems.Add(new(false, $"Dòng {i + 1}: thiếu hộ gia đình."));
                continue;
            }
            if (!households.TryGetValue(householdId, out var household))
            {
                problems.Add(new(false, $"Hộ #{householdId}: không tồn tại."));
                continue;
            }
            var who = $"Căn {household.ApartmentCode}";
            if (!seen.Add(householdId))
            {
                problems.Add(new(false, $"{who}: có hơn một dòng trong lần lưu này."));
                continue;
            }
            if (existing.Contains(householdId))
            {
                problems.Add(new(true, $"{who}: đã có chỉ số tháng {m:00}/{y}."));
                continue;
            }
            if (later.Contains(householdId))
            {
                problems.Add(new(false, $"{who}: đã có chỉ số của tháng sau, không nhập bù tháng {m:00}/{y} được."));
                continue;
            }

            var history = before.TryGetValue(householdId, out var earlier) ? earlier : null;
            var problem = ResolveReadings(who, history, item.PreviousReading, item.CurrentReading, out var previous, out var current);
            if (problem is not null)
            {
                problems.Add(problem);
                continue;
            }

            entities.Add(new UtilityUsageEntity
            {
                HouseholdId = householdId,
                ServiceProviderId = pid,
                Year = y,
                Month = m,
                PreviousReading = previous,
                CurrentReading = current,
                RecordedAt = now,
                RecordedById = actorId
            });
        }

        if (problems.Count > 0)
            return Fail<IReadOnlyList<UtilityUsageResponse>>(
                problems.All(p => p.IsConflict) ? UtilityStatus.Conflict : Invalid, Summarize(problems));

        await repo.AddUsagesAsync(entities, ct);
        try
        {
            await repo.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return Fail<IReadOnlyList<UtilityUsageResponse>>(UtilityStatus.Conflict,
                "Có chỉ số vừa được người khác nhập cho cùng tháng, chưa lưu gì. Hãy tải lại bảng rồi nhập lại.");
        }

        // Nhật ký chỉ ghi nhà cung cấp, tháng và số hộ
        await audit.LogAsync(AuditAction.RecordUtilityUsage, actorName, actorId, provider.Id.ToString(),
            $"Ghi nhận chỉ số {TypeLabel(provider.ServiceType)} của {provider.Name} tháng {m:00}/{y}: {entities.Count} hộ", ct);

        IReadOnlyList<UtilityUsageResponse> saved = entities.Select(u => Map(u, households[u.HouseholdId])).ToList();
        return new(UtilityStatus.Success, saved);
    }

    public async Task<UtilityOperationResult<UtilityUsageResponse>> UpdateAsync(
        int actorId, string actorName, int id, UpdateUtilityUsageRequest request, CancellationToken ct = default)
    {
        if (request.CurrentReading is not decimal)
            return Fail<UtilityUsageResponse>(UtilityStatus.Invalid, "Thiếu chỉ số mới.");

        var usage = await repo.GetUsageAsync(id, ct);
        if (usage is null)
            return Fail<UtilityUsageResponse>(UtilityStatus.NotFound, "Không tìm thấy chỉ số.");

        var (provider, error) = await FindMeteredProviderAsync(usage.ServiceProviderId, ct);
        if (provider is null)
            return Fail<UtilityUsageResponse>(error!.Value.Status, error.Value.Message);
        if (!provider.IsActive)
            return Fail<UtilityUsageResponse>(UtilityStatus.Invalid, "Nhà cung cấp đã ngừng sử dụng, không sửa chỉ số được.");

        var household = (await repo.GetHouseholdsAsync(ct)).Single(h => h.HouseholdId == usage.HouseholdId);
        var who = $"Căn {household.ApartmentCode}";
        var (billingYear, billingMonth) = NextMonth(usage.Year, usage.Month);
        if ((await repo.GetBilledHouseholdIdsAsync(provider.Id, usage.Year, usage.Month, ct)).Contains(usage.HouseholdId))
            return Fail<UtilityUsageResponse>(UtilityStatus.Conflict,
                $"{who}: chỉ số tháng {usage.Month:00}/{usage.Year} đã vào kỳ thu hộ tháng {billingMonth:00}/{billingYear}, không sửa được.");
        if ((await repo.GetHouseholdsWithLaterUsageAsync(provider.Id, usage.Year, usage.Month, ct)).Contains(usage.HouseholdId))
            return Fail<UtilityUsageResponse>(UtilityStatus.Conflict,
                $"{who}: đã có chỉ số của tháng sau, chỉ sửa được chỉ số mới nhất của hộ.");

        var history = (await repo.GetLatestBeforeAsync(provider.Id, usage.Year, usage.Month, ct))
            .FirstOrDefault(r => r.HouseholdId == usage.HouseholdId);
        // Không gửi chỉ số cũ thì giữ nguyên; hộ đã có tháng trước thì chỉ số cũ phải khớp tháng đó
        decimal? requestedPrevious = request.PreviousReading ?? (history is null ? usage.PreviousReading : null);
        var problem = ResolveReadings(who, history, requestedPrevious, request.CurrentReading, out var previous, out var current);
        if (problem is not null)
            return Fail<UtilityUsageResponse>(UtilityStatus.Invalid, problem.Message);

        if (previous == usage.PreviousReading && current == usage.CurrentReading)
            return new(UtilityStatus.Success, Map(usage, household));

        var changes = new List<string> { $"chỉ số mới {UtilityReadingRules.Format(usage.CurrentReading)} → {UtilityReadingRules.Format(current)}" };
        if (previous != usage.PreviousReading)
            changes.Insert(0, $"chỉ số cũ {UtilityReadingRules.Format(usage.PreviousReading)} → {UtilityReadingRules.Format(previous)}");
        usage.PreviousReading = previous;
        usage.CurrentReading = current;
        await repo.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.UpdateUtilityUsage, actorName, actorId, usage.Id.ToString(),
            $"Sửa chỉ số {TypeLabel(provider.ServiceType)} của căn {household.ApartmentCode} tháng {usage.Month:00}/{usage.Year}: " +
            string.Join(", ", changes), ct);
        return new(UtilityStatus.Success, Map(usage, household));
    }

    // ---- Quy tắc ----

    /// <summary>
    /// Chỉ số cũ và mới của một hộ. Hộ đã có chỉ số trước đó thì chỉ số cũ là chỉ số mới của tháng gần nhất ấy
    /// (<paramref name="requestedPrevious"/> trống thì tự lấy, khác thì từ chối); lần đầu thì phải có chỉ số cũ.
    /// </summary>
    private static Problem? ResolveReadings(
        string who, UtilityUsageRef? history, decimal? requestedPrevious, decimal? requestedCurrent,
        out decimal previous, out decimal current)
    {
        previous = 0;
        current = 0;
        if (requestedCurrent is not decimal newReading)
            return new(false, $"{who}: thiếu chỉ số mới.");
        if (!UtilityReadingRules.IsValidReading(newReading))
            return new(false, $"{who}: chỉ số mới phải từ 0 đến {UtilityReadingRules.Format(UtilityReadingRules.MaxReading)}, tối đa 2 chữ số thập phân.");

        if (history is not null)
        {
            if (requestedPrevious is decimal given && given != history.CurrentReading)
                return new(false,
                    $"{who}: chỉ số cũ phải bằng chỉ số mới của tháng {history.Month:00}/{history.Year} " +
                    $"({UtilityReadingRules.Format(history.CurrentReading)}), không phải {UtilityReadingRules.Format(given)}.");
            previous = history.CurrentReading;
        }
        else
        {
            if (requestedPrevious is not decimal first)
                return new(false, $"{who}: chưa có chỉ số của tháng nào trước đó, hãy nhập chỉ số cũ.");
            if (!UtilityReadingRules.IsValidReading(first))
                return new(false, $"{who}: chỉ số cũ phải từ 0 đến {UtilityReadingRules.Format(UtilityReadingRules.MaxReading)}, tối đa 2 chữ số thập phân.");
            previous = first;
        }

        if (newReading < previous)
            return new(false,
                $"{who}: chỉ số mới ({UtilityReadingRules.Format(newReading)}) nhỏ hơn chỉ số cũ ({UtilityReadingRules.Format(previous)}).");
        current = newReading;
        return null;
    }

    /// <summary>Nhà cung cấp có chỉ số: phải tồn tại và là điện hoặc nước (internet tính theo gói, không có chỉ số).</summary>
    private async Task<(ServiceProviderEntity? Provider, (UtilityStatus Status, string Message)? Error)> FindMeteredProviderAsync(
        int providerId, CancellationToken ct)
    {
        var provider = await repo.FindProviderAsync(providerId, ct);
        if (provider is null)
            return (null, (UtilityStatus.NotFound, "Không tìm thấy nhà cung cấp."));
        if (provider.ServiceType == UtilityServiceType.Internet)
            return (null, (UtilityStatus.Invalid, "Internet tính theo gói cố định mỗi tháng, không có chỉ số."));
        return (provider, null);
    }

    private static string Summarize(List<Problem> problems)
    {
        var shown = problems.Take(MaxReportedErrors).Select(p => p.Message);
        var message = string.Join(" ", shown);
        return problems.Count > MaxReportedErrors
            ? $"{message} (còn {problems.Count - MaxReportedErrors} lỗi khác). Chưa lưu dòng nào."
            : $"{message} Chưa lưu dòng nào.";
    }

    private static bool IsValidMonth(int year, int month) => year is >= 2000 and <= 2100 && month is >= 1 and <= 12;

    private static (int Year, int Month) NextMonth(int year, int month) => month == 12 ? (year + 1, 1) : (year, month + 1);

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    private static string TypeLabel(UtilityServiceType type) => type == UtilityServiceType.Dien ? "điện" : "nước";

    private static bool IsUniqueViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                return true;
        }
        return false;
    }

    private static UtilityUsageResponse Map(UtilityUsageEntity u, UtilityHouseholdRow household) =>
        new(u.Id, u.HouseholdId, household.HouseholdNumber, household.ApartmentCode, u.ServiceProviderId,
            u.Year, u.Month, u.PreviousReading, u.CurrentReading, u.Consumption, u.RecordedAt);

    private static UtilityOperationResult<T> Fail<T>(UtilityStatus status, string message) =>
        new(status, Message: message);
}
