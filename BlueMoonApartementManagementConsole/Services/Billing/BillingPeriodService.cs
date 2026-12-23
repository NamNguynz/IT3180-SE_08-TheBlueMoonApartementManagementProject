using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.Extensions.Options;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Services;


/// <summary>
/// Lập kỳ thu và bảng kê số tiền phải thu theo hộ (PBI-014, US-014, LOG-033).
///
/// Có hai loại kỳ (G6-14): kỳ phí chung cư và kỳ thu hộ điện, nước, internet. Khoản thu hộ chỉ vào kỳ thu hộ, các khoản khác
/// chỉ vào kỳ phí chung cư, nên thu tiền, biên nhận, công nợ và chặn nộp thừa tự tách nhau (vì mọi thứ theo kỳ).
///
/// Cách lập bảng kê (CreateAsync):
///   1. Kiểm tra tháng, ngày tính phí, hạn nộp. Lập được kỳ của các tháng đã qua, tháng này và tháng sau
///      (lập trước để kịp báo phí cho cư dân), không lập xa hơn. Ngày tính phí phải nằm trong tháng của kỳ,
///      để phí tháng nào lấy đơn giá của tháng đó.
///   2. Kiểm tra từng khoản thu: đúng nhóm của loại kỳ, là khoản bắt buộc hoặc thu hộ, có đơn giá hiệu lực vào ngày tính phí.
///      Kỳ phí chung cư: phí gửi xe là một khoản cho mỗi loại xe, chỉ dùng giá chung, số lượng là số xe đang gửi của hộ (PBI-039);
///      khoản tính theo diện tích có thể dùng giá chung hoặc ba giá theo loại căn hộ (Chung/TheoLoai), TheoLoai cần đủ ba giá.
///      Kỳ thu hộ: đơn giá theo cách đặt giá của khoản (chung, theo loại căn, bậc thang) tại ngày tính phí, không chọn ở kỳ.
///   3. Chặn thu trùng một khoản theo chu kỳ (tháng/năm/một lần), không phân biệt phạm vi áp dụng.
///      Một tháng có tối đa một kỳ mỗi loại: nếu tháng đó đã có kỳ cùng loại thì bổ sung khoản mới vào kỳ đó thay vì lập kỳ trùng tên,
///      để báo cáo thu và công nợ tổng hợp được cả tháng (PBI-022/PBI-044).
///   4. Xác định hộ phải nộp từng khoản: khoản toàn chung cư là mọi hộ, khoản chỉ định hộ là các hộ được chọn (ít nhất một hộ).
///      Khoản internet của kỳ thu hộ: mặc định mọi hộ, hoặc chỉ các hộ có dùng internet nếu có danh sách (G6-18).
///   5. Với mỗi khoản thu và mỗi hộ phải nộp: số phải thu = đơn giá × cơ sở tính, làm tròn đến đồng, theo FeeCalculator
///      (PBI-015). Đơn giá thực tế được chụp lại ở Receivable.Rate và nguồn giá ở Receivable.RateSource.
///      Khoản thu hộ theo chỉ số: cơ sở tính là lượng dùng của tháng tiêu thụ liền trước kỳ (kỳ tháng M lấy tháng M − 1, G6-15);
///      giá riêng của căn ghi đè cách đặt giá; hộ chưa có chỉ số thì không có dòng và được báo ở PendingReadings, không từ chối cả kỳ.
///      Căn hộ thiếu diện tích cho khoản theo diện tích thì từ chối cả kỳ (cơ sở tính chưa cấu hình).
///      Hộ không phải nộp đồng nào (cơ sở tính bằng 0, hoặc số tiền làm tròn về 0) thì không có dòng, nên không hiện
///      ở trang thu tiền. Bảng kê không có dòng nào thì không lập/bổ sung kỳ.
///      Kỳ phí chung cư: loại xe đang có xe gửi mà chưa có khoản thu thì kỳ vẫn lập, kết quả kèm cảnh báo (Warnings).
///      Tắt cờ Features:ServicesV2 thì kỳ có khoản dịch vụ (ServicesV2Fees) và kỳ thu hộ bị từ chối.
///   6. Lưu kỳ thu (hoặc các khoản bổ sung) cùng đơn giá đã áp dụng và các dòng phải thu trong một lần lưu, rồi ghi nhật ký.
///      Đổi đơn giá về sau không làm thay đổi số đã chụp của kỳ này.
/// Các khoản bắt buộc của một hộ cộng lại thành một số phải nộp cho cả kỳ (gom thành một lần thu).
///
/// Bổ sung hộ nhập chỉ số muộn (SupplementAsync): thêm dòng phải thu cho hộ chưa có dòng trong các khoản điện, nước của kỳ thu hộ,
/// dùng đúng giá đã chụp của khoản; hộ đã nộp đủ rồi được bổ sung thì thành "nộp một phần" (số phải thu, đã thu tính lại mỗi lần đọc).
/// </summary>
public sealed class BillingPeriodService(
    IBillingPeriodRepository repo,
    IAuditService audit,
    INotificationPublisher notifications,
    TimeProvider clock,
    IOptions<FeatureOptions>? features = null) : IBillingPeriodService
{
    private const string Unavailable = "Tính năng không khả dụng.";

    private readonly bool _servicesV2 = features?.Value.ServicesV2 ?? true;

    public async Task<IReadOnlyList<BillingPeriodSummaryResponse>> GetAllAsync(CancellationToken ct = default) =>
        (await repo.GetSummariesAsync(ct))
            .Select(r => new BillingPeriodSummaryResponse(r.Id, r.Year, r.Month, r.Kind, r.ChargeDate, r.DueDate,
                r.ItemCount, r.HouseholdCount, r.TotalAmount, r.CreatedBy, r.CreatedAt))
            .ToList();

    public async Task<BillingPeriodResponse?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var period = await repo.GetDetailAsync(id, ct);
        if (period is null)
            return null;
        var pending = period.Kind == BillingPeriodKind.ThuHo ? await BuildPendingAsync(period, ct) : [];
        return Map(period, pending);
    }

    public async Task<FeeItemOperationResult<BillingPeriodResponse>> CreateAsync(
        int actorId, string actorName, CreateBillingPeriodRequest request, CancellationToken ct = default)
    {
        // Bước 1: loại kỳ, tháng, ngày tính phí, hạn nộp, danh sách khoản thu
        var error = ValidatePeriod(request);
        if (error is not null)
            return Invalid(error);

        var kind = request.Kind;
        if (kind == BillingPeriodKind.ThuHo)
        {
            if (!_servicesV2)
                return new(FeeItemStatus.FeatureUnavailable, Message: Unavailable);
            if (request.RateChoices is { Count: > 0 })
                return Invalid("Kỳ thu hộ lấy đơn giá theo cách đặt giá của khoản thu, không chọn đơn giá ở đây.");
        }

        // Bước 2: từng khoản thu phải hợp lệ và có đơn giá vào ngày tính phí theo cách đặt giá đã chọn
        var feeItems = (await repo.GetFeeItemsAsync(request.FeeItemIds, ct)).OrderBy(f => f.Code).ToList();
        var missing = request.FeeItemIds.Where(id => feeItems.All(f => f.Id != id)).ToList();
        if (missing.Count > 0)
            return Invalid($"Không tìm thấy khoản thu #{missing[0]}.");
        if (!_servicesV2 && feeItems.Any(ServicesV2Fees.Requires))
            return new(FeeItemStatus.FeatureUnavailable, Message: Unavailable);

        // Chế độ đơn giá chỉ chọn ở kỳ phí chung cư; kỳ thu hộ dùng cách đặt giá của khoản
        Dictionary<int, RateMode> modes = [];
        if (kind == BillingPeriodKind.PhiChungCu)
        {
            modes = ParseRateChoices(request.RateChoices ?? [], feeItems, out var choiceError);
            if (choiceError is not null)
                return Invalid(choiceError);
        }

        var methods = new Dictionary<int, PricingMethod>();
        foreach (var feeItem in feeItems)
        {
            var (method, rateError) = kind == BillingPeriodKind.ThuHo
                ? ThuHoPricing(feeItem, request.ChargeDate)
                : BillableRates(feeItem, request.ChargeDate, modes.GetValueOrDefault(feeItem.Id, RateMode.Chung));
            if (method is null)
                return Invalid(rateError!);
            methods[feeItem.Id] = method;
        }

        // Bước 3: một khoản chỉ được lập một lần trong chu kỳ của nó, dù áp dụng cho cả chung cư hay chỉ định hộ.
        // Khoản chỉ định hộ phát sinh thêm trong cùng tháng thì bổ sung vào kỳ có sẵn (xem bước 6), không lập kỳ mới.
        var billed = await repo.GetBilledItemsAsync(request.FeeItemIds, ct);
        foreach (var feeItem in feeItems)
        {
            var duplicate = billed.FirstOrDefault(b => b.FeeItemId == feeItem.Id && SameCycle(feeItem.FeeCycle, b, request));
            if (duplicate is not null)
                return new(FeeItemStatus.Conflict, Message:
                    $"Khoản thu {feeItem.Code} đã được lập trong kỳ thu tháng {duplicate.Month:00}/{duplicate.Year}.");
        }

        var households = await repo.GetHouseholdBasesAsync(ct);
        if (households.Count == 0)
            return Invalid("Chưa có hộ gia đình nào để lập bảng kê.");

        // Bước 4: hộ phải nộp của từng khoản (khoản chỉ định hộ và khoản internet thì danh sách hộ được chọn phải hợp lệ)
        var targets = request.TargetedFeeItems ?? [];
        error = ValidateTargets(feeItems, targets, households);
        if (error is not null)
            return Invalid(error);
        var payersByFeeItem = feeItems.ToDictionary(f => f.Id, f => PayersOf(f, targets, households));

        var (consumptionYear, consumptionMonth) = BillingPeriodLabels.ConsumptionMonthOf(request.Year, request.Month);
        var quantities = await ServiceQuantitiesForAsync(
            feeItems, null, kind == BillingPeriodKind.ThuHo ? (consumptionYear, consumptionMonth) : null, ct);

        // Bước 5: cơ sở tính của mọi hộ phải nộp phải hợp lệ, rồi mới tính (không lập bảng kê thiếu hộ một cách lặng lẽ)
        foreach (var feeItem in feeItems)
        {
            error = payersByFeeItem[feeItem.Id].Select(h => FeeCalculator.BasisError(feeItem, h)).FirstOrDefault(e => e is not null);
            if (error is not null)
                return Invalid(error);
        }
        // Một tháng một kỳ mỗi loại. Kỳ đã có thì giữ nguyên ngày tính phí/hạn nộp đã lập và chỉ bổ sung khoản mới;
        // đơn giá của từng khoản bổ sung vẫn được chụp theo ngày tính phí trong yêu cầu hiện tại.
        var existing = await repo.GetByMonthAsync(request.Year, request.Month, kind, ct);
        var supplement = existing is not null;
        var period = existing ?? new BillingPeriodEntity
        {
            Year = request.Year,
            Month = request.Month,
            Kind = kind,
            ChargeDate = request.ChargeDate,
            DueDate = request.DueDate,
            Note = NormalizeOptional(request.Note),
            CreatedById = actorId,
            CreatedAt = clock.GetUtcNow()
        };

        var newItems = new List<BillingPeriodItemEntity>();
        foreach (var feeItem in feeItems)
        {
            var method = methods[feeItem.Id];
            var item = new BillingPeriodItemEntity { FeeItemId = feeItem.Id, RateMode = method.Mode };
            SnapshotMethod(item, method);

            foreach (var household in payersByFeeItem[feeItem.Id])
            {
                decimal quantity;
                if (feeItem.CalculationBasis == CalculationBasis.ChiSo)
                {
                    // Hộ chưa có chỉ số của tháng tiêu thụ: chưa có dòng, được báo ở PendingReadings để bổ sung sau
                    if (quantities.ConsumptionOf(household.HouseholdId, feeItem.ServiceProviderId!.Value) is not { } consumption)
                        continue;
                    quantity = consumption;
                }
                else
                {
                    quantity = FeeCalculator.QuantityFor(feeItem, household, quantities);
                }
                if (quantity <= 0)
                    continue;

                var own = kind == BillingPeriodKind.ThuHo
                    ? FeeCalculator.OwnRateOn(feeItem, household.ApartmentId, request.ChargeDate)
                    : null;
                var line = FeeCalculator.LineFor(method, own, household.ApartmentType, quantity);
                // Không phải nộp đồng nào thì không đưa vào bảng kê, để trang thu tiền không coi hộ đó là "Đã nộp đủ"
                if (line.Amount <= 0)
                    continue;

                item.Receivables.Add(new ReceivableEntity
                {
                    HouseholdId = household.HouseholdId,
                    Quantity = quantity,
                    Rate = line.Rate,
                    Amount = line.Amount,
                    RateSource = line.Source
                });
            }
            newItems.Add(item);
        }
        if (newItems.All(i => i.Receivables.Count == 0))
            return Invalid(kind == BillingPeriodKind.ThuHo
                ? $"Bảng kê trống: chưa hộ nào có lượng dùng lớn hơn 0 ở tháng tiêu thụ {consumptionMonth:00}/{consumptionYear}, " +
                  "hoặc chưa có chỉ số, chưa lập kỳ thu hộ."
                : "Bảng kê trống: không hộ nào phải nộp số tiền lớn hơn 0 đ, chưa lập kỳ thu.");
        period.Items.AddRange(newItems);

        // Bước 6: lưu một lần (kỳ hoặc khoản bổ sung, các dòng phải thu), rồi ghi nhật ký
        if (!supplement)
            await repo.AddAsync(period, ct);
        try
        {
            await repo.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return new(FeeItemStatus.Conflict, Message:
                $"Có người vừa lập {BillingPeriodLabels.Phrase(kind, request.Year, request.Month)}, chưa lưu gì. Hãy tải lại rồi thử lại.");
        }

        var receivables = newItems.SelectMany(i => i.Receivables).ToList();
        var householdCount = receivables.Select(r => r.HouseholdId).Distinct().Count();
        var typedItemCount = newItems.Count(i => i.RateMode == RateMode.TheoLoai);
        var total = receivables.Sum(r => r.Amount);
        await audit.LogAsync(AuditAction.CreateBillingPeriod, actorName, actorId, period.Id.ToString(),
            kind == BillingPeriodKind.ThuHo
                ? $"{(supplement ? "Bổ sung khoản thu vào" : "Lập")} {BillingPeriodLabels.Phrase(kind, period.Year, period.Month)}: " +
                  $"{newItems.Count} khoản thu, {householdCount} hộ, tổng phải thu {total:N0} đ"
                : $"{(supplement ? "Bổ sung khoản thu vào kỳ thu tháng" : "Lập kỳ thu tháng")} " +
                  $"{period.Month:00}/{period.Year}: {newItems.Count} khoản thu, " +
                  $"{typedItemCount} khoản giá theo loại, {householdCount} hộ, " +
                  $"tổng phải thu {total:N0} đ", ct);

        // Thông báo cho từng hộ có dòng phải thu mới trong kỳ (một lần lưu cho cả đợt)
        await notifications.NotifyHouseholdsAsync(
            receivables.Select(r => r.HouseholdId).Distinct().ToList(),
            BillingPeriodLabels.Name(kind, period.Year, period.Month),
            $"Hộ của bạn có khoản phải nộp trong {BillingPeriodLabels.Phrase(kind, period.Year, period.Month)}. " +
            "Xem chi tiết ở mục Công nợ trên cổng cư dân.",
            actorId, ct);

        var response = (await GetByIdAsync(period.Id, ct))!;
        List<string> warnings;
        if (kind == BillingPeriodKind.ThuHo)
        {
            warnings = response.PendingReadings
                .Where(p => p.Missing.Count > 0)
                .Select(p => $"Khoản {p.Code}: {p.Missing.Count} hộ chưa có chỉ số tháng {consumptionMonth:00}/{consumptionYear}, " +
                             "chưa có dòng phải thu. Nhập chỉ số rồi bổ sung vào kỳ.")
                .ToList();
        }
        else
        {
            warnings = _servicesV2
                ? (await repo.GetVehicleTypesWithoutFeeItemAsync(ct))
                    .Select(t => $"Loại xe {t.Name} có {t.ActiveVehicles} xe đang gửi nhưng chưa có khoản thu gửi xe, chưa tính phí.")
                    .ToList()
                : [];
        }
        return new(FeeItemStatus.Success, response with { Warnings = warnings });
    }

    /// <summary>
    /// Bổ sung hộ nhập chỉ số muộn vào kỳ thu hộ (G6-15): mỗi khoản điện, nước chỉ thêm hộ chưa có dòng và đã có lượng dùng &gt; 0,
    /// dùng đúng cách đặt giá đã chụp của khoản; giá riêng của căn tra theo ngày tính phí của kỳ. Không còn hộ nào để bổ sung thì từ chối.
    /// </summary>
    public async Task<FeeItemOperationResult<BillingPeriodResponse>> SupplementAsync(
        int actorId, string actorName, int id, CancellationToken ct = default)
    {
        var period = await repo.GetForSupplementAsync(id, ct);
        if (period is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy kỳ thu.");
        if (period.Kind != BillingPeriodKind.ThuHo)
            return Invalid("Chỉ kỳ thu hộ mới bổ sung được hộ nhập chỉ số muộn.");
        if (!_servicesV2)
            return new(FeeItemStatus.FeatureUnavailable, Message: Unavailable);

        var meterItems = period.Items.Where(i => i.FeeItem.CalculationBasis == CalculationBasis.ChiSo)
            .OrderBy(i => i.FeeItem.Code).ToList();
        if (meterItems.Count == 0)
            return Invalid("Kỳ thu hộ này không có khoản điện, nước tính theo chỉ số để bổ sung.");

        var (consumptionYear, consumptionMonth) = BillingPeriodLabels.ConsumptionMonthOf(period.Year, period.Month);
        var providerIds = meterItems.Select(i => i.FeeItem.ServiceProviderId!.Value).Distinct().ToList();
        var consumptions = (await repo.GetMeterUsagesAsync(providerIds, consumptionYear, consumptionMonth, ct))
            .ToDictionary(u => (u.HouseholdId, u.ServiceProviderId), u => u.Consumption);
        var households = await repo.GetHouseholdBasesAsync(ct);

        var added = new List<ReceivableEntity>();
        foreach (var item in meterItems)
        {
            var providerId = item.FeeItem.ServiceProviderId!.Value;
            var alreadyBilled = item.Receivables.Select(r => r.HouseholdId).ToHashSet();
            var method = FeeCalculator.MethodOf(item);
            foreach (var household in households)
            {
                if (alreadyBilled.Contains(household.HouseholdId)
                    || !consumptions.TryGetValue((household.HouseholdId, providerId), out var consumption)
                    || consumption <= 0)
                    continue;

                var own = FeeCalculator.OwnRateOn(item.FeeItem, household.ApartmentId, period.ChargeDate);
                var line = FeeCalculator.LineFor(method, own, household.ApartmentType, consumption);
                if (line.Amount <= 0)
                    continue;

                var receivable = new ReceivableEntity
                {
                    HouseholdId = household.HouseholdId,
                    Quantity = consumption,
                    Rate = line.Rate,
                    Amount = line.Amount,
                    RateSource = line.Source
                };
                item.Receivables.Add(receivable);
                added.Add(receivable);
            }
        }
        if (added.Count == 0)
            return Invalid($"Không có hộ nào cần bổ sung: mọi hộ đã có chỉ số tháng {consumptionMonth:00}/{consumptionYear} " +
                           "đều đã có dòng phải thu trong kỳ này.");

        try
        {
            await repo.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return new(FeeItemStatus.Conflict, Message:
                $"Có người vừa bổ sung {BillingPeriodLabels.Phrase(period.Kind, period.Year, period.Month)}, chưa lưu gì. Hãy tải lại rồi thử lại.");
        }

        // Nhật ký chỉ ghi kỳ, số hộ và tổng tiền, không ghi chỉ số hay thông tin hộ
        await audit.LogAsync(AuditAction.SupplementBillingPeriod, actorName, actorId, period.Id.ToString(),
            $"Bổ sung hộ nhập chỉ số muộn vào {BillingPeriodLabels.Phrase(period.Kind, period.Year, period.Month)}: " +
            $"{added.Select(r => r.HouseholdId).Distinct().Count()} hộ, {added.Count} dòng, tổng {added.Sum(r => r.Amount):N0} đ", ct);

        await notifications.NotifyHouseholdsAsync(
            added.Select(r => r.HouseholdId).Distinct().ToList(),
            BillingPeriodLabels.Name(period.Kind, period.Year, period.Month),
            $"Hộ của bạn được bổ sung khoản phải nộp trong {BillingPeriodLabels.Phrase(period.Kind, period.Year, period.Month)}. " +
            "Xem chi tiết ở mục Công nợ trên cổng cư dân.",
            actorId, ct);

        return new(FeeItemStatus.Success, await GetByIdAsync(period.Id, ct));
    }

    public async Task<IReadOnlyList<HouseholdOptionResponse>> GetHouseholdOptionsAsync(CancellationToken ct = default) =>
        (await repo.GetHouseholdOptionsAsync(ct))
            .OrderBy(h => h.ApartmentCode, StringComparer.Ordinal)
            .ThenBy(h => h.HouseholdNumber, StringComparer.Ordinal)
            .Select(h => new HouseholdOptionResponse(h.HouseholdId, h.HouseholdNumber, h.ApartmentCode, h.ApartmentId))
            .ToList();

    public async Task<FeeItemOperationResult<FeeCalculationResponse>> CalculateAsync(
        int feeItemId, int householdId, DateOnly? date, RateMode mode, CancellationToken ct = default)
    {
        var feeItem = (await repo.GetFeeItemsAsync([feeItemId], ct)).SingleOrDefault();
        if (feeItem is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy khoản thu.");
        if (!_servicesV2 && ServicesV2Fees.Requires(feeItem))
            return new(FeeItemStatus.FeatureUnavailable, Message: Unavailable);

        var household = await repo.GetHouseholdBasisAsync(householdId, ct);
        if (household is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy hộ gia đình.");

        // Khoản thu hộ phụ thuộc chỉ số hoặc gói của từng hộ nên không tính thử; đơn giá xem ở chức năng tra giá của trang Điện nước
        if (feeItem.FeeType == FeeType.ThuHo)
            return new(FeeItemStatus.Invalid, Message:
                $"Khoản thu {feeItem.Code} là khoản thu hộ: số tiền phụ thuộc chỉ số hoặc gói của từng hộ khi lập kỳ thu hộ nên không tính thử. " +
                "Xem đơn giá áp dụng cho căn hộ ở chức năng tra giá của trang Điện nước.");

        // Cùng các bước kiểm như khi lập bảng kê: loại khoản thu, đơn giá theo ngày, cơ sở tính của hộ
        var day = date ?? Today();
        var (selected, error) = BillableRates(feeItem, day, mode);
        if (selected is null)
            return new(FeeItemStatus.Invalid, Message: error);

        error = FeeCalculator.BasisError(feeItem, household);
        if (error is not null)
            return new(FeeItemStatus.Invalid, Message: error);

        var quantities = await ServiceQuantitiesForAsync([feeItem], householdId, null, ct);
        var quantity = FeeCalculator.QuantityFor(feeItem, household, quantities);
        var line = FeeCalculator.LineFor(selected, null, household.ApartmentType, quantity);
        return new(FeeItemStatus.Success, new FeeCalculationResponse(
            feeItem.Id, feeItem.Code, feeItem.Name, feeItem.CalculationBasis!.Value, feeItem.Unit!,
            household.HouseholdId, household.HouseholdNumber, household.ApartmentCode,
            day, quantity, selected.Mode,
            selected.Mode == RateMode.TheoLoai ? household.ApartmentType : null,
            line.Rate, EffectiveFromOf(selected, household.ApartmentType), line.Amount));
    }

    /// <summary>
    /// Số xe của các hộ cho khoản phí gửi xe và lượng dùng của tháng tiêu thụ cho khoản điện, nước trong danh sách;
    /// không có khoản nào cần thì không đọc.
    /// </summary>
    private async Task<ServiceQuantities> ServiceQuantitiesForAsync(
        IEnumerable<FeeItemEntity> feeItems, int? householdId, (int Year, int Month)? consumptionMonth, CancellationToken ct)
    {
        var items = feeItems.ToList();
        var vehicleTypeIds = items
            .Where(f => f.CalculationBasis == CalculationBasis.PhuongTien)
            .Select(f => f.VehicleTypeId!.Value)
            .Distinct()
            .ToList();
        var providerIds = items
            .Where(f => f.CalculationBasis == CalculationBasis.ChiSo)
            .Select(f => f.ServiceProviderId!.Value)
            .Distinct()
            .ToList();

        var vehicles = vehicleTypeIds.Count == 0
            ? new List<VehicleCountRow>()
            : await repo.GetVehicleCountsAsync(vehicleTypeIds, householdId, ct);
        var meters = providerIds.Count == 0 || consumptionMonth is not { } month
            ? new List<MeterUsageRow>()
            : await repo.GetMeterUsagesAsync(providerIds, month.Year, month.Month, ct);
        return vehicles.Count == 0 && meters.Count == 0 ? ServiceQuantities.Empty : ServiceQuantities.Create(vehicles, meters);
    }

    /// <summary>
    /// Hộ thiếu chỉ số và hộ chờ bổ sung của từng khoản điện, nước trong kỳ thu hộ (G6-15): Missing là hộ chưa có chỉ số
    /// của tháng tiêu thụ, Ready là hộ đã có chỉ số (lượng dùng &gt; 0) nhưng chưa có dòng phải thu. Khoản không còn hộ nào thì bỏ.
    /// </summary>
    private async Task<IReadOnlyList<PendingReadingResponse>> BuildPendingAsync(BillingPeriodEntity period, CancellationToken ct)
    {
        var meterItems = period.Items.Where(i => i.FeeItem.CalculationBasis == CalculationBasis.ChiSo)
            .OrderBy(i => i.FeeItem.Code).ToList();
        if (meterItems.Count == 0)
            return [];

        var (consumptionYear, consumptionMonth) = BillingPeriodLabels.ConsumptionMonthOf(period.Year, period.Month);
        var providerIds = meterItems.Select(i => i.FeeItem.ServiceProviderId!.Value).Distinct().ToList();
        var consumptions = (await repo.GetMeterUsagesAsync(providerIds, consumptionYear, consumptionMonth, ct))
            .ToDictionary(u => (u.HouseholdId, u.ServiceProviderId), u => u.Consumption);
        var households = (await repo.GetHouseholdOptionsAsync(ct))
            .OrderBy(h => h.ApartmentCode, StringComparer.Ordinal)
            .ThenBy(h => h.HouseholdNumber, StringComparer.Ordinal)
            .ToList();

        var result = new List<PendingReadingResponse>();
        foreach (var item in meterItems)
        {
            var providerId = item.FeeItem.ServiceProviderId!.Value;
            var billed = item.Receivables.Select(r => r.HouseholdId).ToHashSet();
            PendingHouseholdResponse Row(HouseholdOptionRow h) => new(h.HouseholdId, h.HouseholdNumber, h.ApartmentCode);

            var missing = households.Where(h => !billed.Contains(h.HouseholdId)
                                                && !consumptions.ContainsKey((h.HouseholdId, providerId))).Select(Row).ToList();
            var ready = households.Where(h => !billed.Contains(h.HouseholdId)
                                              && consumptions.TryGetValue((h.HouseholdId, providerId), out var c) && c > 0)
                .Select(Row).ToList();
            if (missing.Count + ready.Count > 0)
                result.Add(new PendingReadingResponse(
                    item.FeeItemId, item.FeeItem.Code, item.FeeItem.ServiceProvider?.Name ?? string.Empty, missing, ready));
        }
        return result;
    }

    // ---- Quy tắc ----

    private string? ValidatePeriod(CreateBillingPeriodRequest request)
    {
        if (!Enum.IsDefined(request.Kind))
            return "Loại kỳ thu chỉ nhận PhiChungCu hoặc ThuHo.";
        if (request.Year is < 2000 or > 2100 || request.Month is < 1 or > 12)
            return "Tháng của kỳ thu không hợp lệ.";

        var periodStart = new DateOnly(request.Year, request.Month, 1);
        var periodEnd = periodStart.AddMonths(1).AddDays(-1);
        // Lập trước được kỳ của tháng sau (ví dụ cuối tháng 11 lập kỳ tháng 12), không lập xa hơn
        var today = Today();
        var nextMonthStart = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        if (periodStart > nextMonthStart)
            return $"Chỉ lập trước được kỳ thu của tháng sau ({nextMonthStart.Month:00}/{nextMonthStart.Year}), " +
                   $"chưa lập được kỳ tháng {request.Month:00}/{request.Year}.";
        if (request.ChargeDate == default)
            return "Ngày tính phí là bắt buộc.";
        // Phí của tháng nào tính theo đơn giá hiệu lực trong tháng đó, kể cả khi lập bù kỳ cũ hay lập trước kỳ tháng sau
        if (request.ChargeDate < periodStart || request.ChargeDate > periodEnd)
            return $"Ngày tính phí phải nằm trong tháng của kỳ thu ({periodStart:dd/MM/yyyy} – {periodEnd:dd/MM/yyyy}).";
        if (request.DueDate == default)
            return "Hạn nộp là bắt buộc.";
        if (request.DueDate < request.ChargeDate)
            return "Hạn nộp không được trước ngày tính phí.";

        if (request.FeeItemIds.Count == 0)
            return "Hãy chọn ít nhất một khoản thu.";
        if (request.FeeItemIds.Distinct().Count() != request.FeeItemIds.Count)
            return "Danh sách khoản thu bị trùng.";
        return null;
    }

    /// <summary>
    /// Chế độ đơn giá do người dùng chọn ở kỳ phí chung cư. Mặc định Chung nếu client cũ không gửi;
    /// TheoLoai chỉ hợp lệ với khoản tính theo diện tích.
    /// </summary>
    private static Dictionary<int, RateMode> ParseRateChoices(
        IReadOnlyList<FeeRateChoiceRequest> choices, List<FeeItemEntity> feeItems, out string? error)
    {
        var modes = new Dictionary<int, RateMode>();
        foreach (var choice in choices)
        {
            if (choice is null || choice.FeeItemId == 0)
            {
                error = "Lựa chọn đơn giá không hợp lệ.";
                return modes;
            }
            var feeItem = feeItems.FirstOrDefault(f => f.Id == choice.FeeItemId);
            if (feeItem is null)
            {
                error = $"Có lựa chọn đơn giá cho khoản thu #{choice.FeeItemId} nhưng khoản này không được chọn vào kỳ.";
                return modes;
            }
            if (modes.ContainsKey(choice.FeeItemId))
            {
                error = $"Khoản thu {feeItem.Code} có nhiều hơn một lựa chọn đơn giá.";
                return modes;
            }
            // Bậc thang là cách đặt giá của khoản thu hộ, không chọn ở kỳ thu phí chung cư
            if (choice.Mode is not (RateMode.Chung or RateMode.TheoLoai))
            {
                error = $"Khoản thu {feeItem.Code}: kỳ thu chỉ dùng đơn giá chung hoặc theo loại căn hộ.";
                return modes;
            }
            if (choice.Mode == RateMode.TheoLoai && feeItem.CalculationBasis != CalculationBasis.DienTich)
            {
                error = $"Khoản thu {feeItem.Code} không tính theo diện tích, không thể dùng đơn giá theo loại căn hộ.";
                return modes;
            }
            modes[choice.FeeItemId] = choice.Mode;
        }
        error = null;
        return modes;
    }

    /// <summary>
    /// Đơn giá dùng để thu khoản này ở kỳ phí chung cư vào ngày đã cho theo chế độ đã chọn, hoặc lý do không thu được
    /// (khoản không đưa vào kỳ thu, chưa có đơn giá, thiếu một trong ba loại căn hộ).
    /// Dùng chung cho lập bảng kê và tính thử, để hai nơi luôn cho cùng kết quả.
    /// </summary>
    private static (PricingMethod? Method, string? Error) BillableRates(
        FeeItemEntity feeItem, DateOnly day, RateMode mode)
    {
        var error = ValidateFeeItem(feeItem, BillingPeriodKind.PhiChungCu);
        if (error is not null)
            return (null, error);
        if (mode is not (RateMode.Chung or RateMode.TheoLoai))
            return (null, "Kỳ thu chỉ dùng đơn giá chung hoặc theo loại căn hộ.");

        var noType = new Dictionary<ApartmentType, EffectiveRate>();
        if (mode == RateMode.TheoLoai)
        {
            if (feeItem.CalculationBasis != CalculationBasis.DienTich)
                return (null, $"Khoản thu {feeItem.Code} không tính theo diện tích, không thể dùng đơn giá theo loại căn hộ.");

            var byType = new Dictionary<ApartmentType, EffectiveRate>();
            foreach (var (type, label) in ApartmentTypeLabels.All)
            {
                var effective = FeeCalculator.RateOn(feeItem.Rates, feeItem.TypeRates, day, type, RateMode.TheoLoai);
                if (effective is null)
                    return (null, $"Khoản thu {feeItem.Code} chưa có đơn giá hiệu lực vào ngày {day:dd/MM/yyyy} " +
                                 $"cho loại căn hộ {label}.");
                byType[type] = effective;
            }
            return (new PricingMethod(RateMode.TheoLoai, null, byType, []), null);
        }

        var common = FeeCalculator.RateOn(feeItem.Rates, feeItem.TypeRates, day, default, RateMode.Chung);
        return common is null
            ? (null, $"Khoản thu {feeItem.Code} chưa có đơn giá hiệu lực vào ngày {day:dd/MM/yyyy}.")
            : (new PricingMethod(RateMode.Chung, common, noType, []), null);
    }

    /// <summary>Cách đặt giá của khoản thu hộ vào ngày tính phí của kỳ thu hộ, hoặc lý do không lập được.</summary>
    private static (PricingMethod? Method, string? Error) ThuHoPricing(FeeItemEntity feeItem, DateOnly day)
    {
        var error = ValidateFeeItem(feeItem, BillingPeriodKind.ThuHo);
        return error is not null ? (null, error) : FeeCalculator.MethodOn(feeItem, day);
    }

    /// <summary>Chụp cách đặt giá vào khoản của kỳ: giá chung, ba giá theo loại căn hộ, hoặc các bậc.</summary>
    private static void SnapshotMethod(BillingPeriodItemEntity item, PricingMethod method)
    {
        switch (method.Mode)
        {
            case RateMode.Chung:
                item.FeeRateId = method.Common!.SourceId;
                item.Rate = method.Common.Rate;
                break;
            case RateMode.TheoLoai:
                // Chụp cả ba giá đã dùng để bảng chi tiết giải thích được kỳ thu ngay cả khi danh mục đổi giá sau này
                item.TypeRates.AddRange(ApartmentTypeLabels.All.Select(t =>
                {
                    var effective = method.ByType[t.Type];
                    return new BillingPeriodItemTypeRateEntity
                    {
                        ApartmentType = t.Type,
                        Rate = effective.Rate,
                        FeeTypeRateId = effective.SourceId,
                        EffectiveFrom = effective.EffectiveFrom
                    };
                }));
                break;
            default:
                item.Tiers.AddRange(method.Tiers.Select(t => new BillingPeriodItemTierEntity
                {
                    FromQty = t.FromQty,
                    ToQty = t.ToQty,
                    Rate = t.Rate,
                    FeeTierRateId = t.SourceId
                }));
                break;
        }
    }

    /// <summary>Ngày hiệu lực của giá đã áp dụng cho hộ, để giải thích kết quả tính thử.</summary>
    private static DateOnly EffectiveFromOf(PricingMethod method, ApartmentType apartmentType) =>
        method.Mode == RateMode.Chung ? method.Common!.EffectiveFrom : method.ByType[apartmentType].EffectiveFrom;

    /// <summary>
    /// Khoản thu đúng nhóm của loại kỳ: khoản thu hộ chỉ vào kỳ thu hộ, khoản bắt buộc và bảo trì riêng vào kỳ phí chung cư;
    /// khoản tự nguyện thu theo đợt riêng.
    /// </summary>
    private static string? ValidateFeeItem(FeeItemEntity feeItem, BillingPeriodKind kind) => feeItem switch
    {
        { FeeType: FeeType.TuNguyen } =>
            $"Khoản thu {feeItem.Code} là đóng góp tự nguyện, thu theo đợt riêng, không đưa vào kỳ thu.",
        { FeeType: FeeType.ThuHo } when kind != BillingPeriodKind.ThuHo =>
            $"Khoản thu {feeItem.Code} là khoản thu hộ, chỉ lập được ở kỳ thu hộ (chọn loại kỳ Thu hộ).",
        { FeeType: not FeeType.ThuHo } when kind == BillingPeriodKind.ThuHo =>
            $"Khoản thu {feeItem.Code} không phải khoản thu hộ, chỉ lập được ở kỳ phí chung cư.",
        _ => null
    };

    /// <summary>Khoản internet của kỳ thu hộ: gói cố định mỗi hộ, hộ không dùng được miễn (G6-18).</summary>
    private static bool IsInternetFee(FeeItemEntity feeItem) =>
        feeItem is { FeeType: FeeType.ThuHo, CalculationBasis: CalculationBasis.Ho };

    /// <summary>Khoản có danh sách hộ riêng: khoản chỉ định hộ (bắt buộc) và khoản internet (tùy chọn).</summary>
    private static bool UsesTargets(FeeItemEntity feeItem) => feeItem.FeeScope == FeeScope.ChiDinh || IsInternetFee(feeItem);

    /// <summary>
    /// Danh sách hộ của khoản chỉ định hộ và khoản internet: mỗi khoản có tối đa một danh sách, ít nhất một hộ, không trùng hộ,
    /// hộ phải tồn tại. Khoản chỉ định hộ bắt buộc có danh sách; khoản internet không có danh sách thì thu mọi hộ.
    /// Khoản toàn chung cư khác thu của mọi hộ nên không nhận danh sách hộ.
    /// </summary>
    private static string? ValidateTargets(
        List<FeeItemEntity> feeItems, IReadOnlyList<TargetedFeeItemRequest> targets, List<HouseholdBillingBasis> households)
    {
        // JSON gửi [null] hoặc householdIds chứa null thì không đọc tiếp được, báo lỗi thay vì để lỗi 500
        if (targets.Any(t => t is null || t.HouseholdIds is null))
            return "Danh sách hộ của khoản thu chỉ định không hợp lệ.";

        foreach (var target in targets)
        {
            var feeItem = feeItems.FirstOrDefault(f => f.Id == target.FeeItemId);
            if (feeItem is null)
                return $"Có danh sách hộ cho khoản thu #{target.FeeItemId} nhưng khoản này không được chọn vào kỳ.";
            if (!UsesTargets(feeItem))
                return $"Khoản thu {feeItem.Code} áp dụng toàn chung cư, không chọn hộ riêng.";
            if (targets.Count(t => t.FeeItemId == target.FeeItemId) > 1)
                return $"Khoản thu {feeItem.Code} có nhiều hơn một danh sách hộ.";
        }

        var householdIds = households.Select(h => h.HouseholdId).ToHashSet();
        foreach (var feeItem in feeItems.Where(UsesTargets))
        {
            var entry = targets.FirstOrDefault(t => t.FeeItemId == feeItem.Id);
            if (entry is null)
            {
                if (feeItem.FeeScope == FeeScope.ChiDinh)
                    return $"Khoản thu {feeItem.Code} áp dụng cho hộ chỉ định: hãy chọn ít nhất một hộ.";
                continue; // internet không có danh sách: thu mọi hộ
            }

            var selected = entry.HouseholdIds;
            if (selected.Count == 0)
                return feeItem.FeeScope == FeeScope.ChiDinh
                    ? $"Khoản thu {feeItem.Code} áp dụng cho hộ chỉ định: hãy chọn ít nhất một hộ."
                    : $"Khoản thu {feeItem.Code}: hãy chọn ít nhất một hộ dùng internet, hoặc bỏ danh sách để thu mọi hộ.";
            if (selected.Distinct().Count() != selected.Count)
                return $"Danh sách hộ của khoản thu {feeItem.Code} bị trùng.";
            var unknown = selected.FirstOrDefault(id => !householdIds.Contains(id), -1);
            if (unknown != -1)
                return $"Không tìm thấy hộ gia đình #{unknown} trong danh sách hộ của khoản thu {feeItem.Code}.";
        }
        return null;
    }

    /// <summary>
    /// Hộ phải nộp một khoản: khoản toàn chung cư là mọi hộ, khoản chỉ định hộ là các hộ đã chọn,
    /// khoản internet là các hộ đã chọn hoặc mọi hộ nếu không có danh sách.
    /// </summary>
    private static List<HouseholdBillingBasis> PayersOf(
        FeeItemEntity feeItem, IReadOnlyList<TargetedFeeItemRequest> targets, List<HouseholdBillingBasis> households)
    {
        var entry = UsesTargets(feeItem) ? targets.FirstOrDefault(t => t.FeeItemId == feeItem.Id) : null;
        if (entry is null)
            return households;

        var selected = entry.HouseholdIds.ToHashSet();
        return households.Where(h => selected.Contains(h.HouseholdId)).ToList();
    }

    /// <summary>Cùng chu kỳ với kỳ đang lập: hàng tháng thì cùng tháng, hàng năm thì cùng năm, một lần thì bất kỳ kỳ nào.</summary>
    private static bool SameCycle(FeeCycle cycle, BilledFeeItemRow billed, CreateBillingPeriodRequest request) => cycle switch
    {
        FeeCycle.Thang => billed.Year == request.Year && billed.Month == request.Month,
        FeeCycle.Nam => billed.Year == request.Year,
        _ => true // MotLan
    };

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static FeeItemOperationResult<BillingPeriodResponse> Invalid(string message) =>
        new(FeeItemStatus.Invalid, Message: message);

    private static bool IsUniqueViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                return true;
        }
        return false;
    }

    // ---- Map ----

    private static BillingPeriodResponse Map(BillingPeriodEntity period, IReadOnlyList<PendingReadingResponse> pending)
    {
        var items = period.Items.OrderBy(i => i.FeeItem.Code).ToList();
        // Dòng 0 đ (kỳ lập trước khi bỏ các dòng này) không hiện, để hộ không phải nộp gì không có trong bảng kê
        var receivables = items
            .SelectMany(i => i.Receivables.Where(r => r.Amount > 0).Select(r => (Item: i, Receivable: r)))
            .ToList();

        var households = receivables
            .GroupBy(x => x.Receivable.HouseholdId)
            .Select(g =>
            {
                var household = g.First().Receivable.Household;
                var lines = g.Select(x => new ReceivableLineResponse(
                        x.Item.FeeItemId, x.Receivable.Quantity, x.Receivable.Rate, x.Receivable.Amount, x.Receivable.RateSource))
                    .ToList();
                return new HouseholdBillResponse(household.Id, household.HouseholdNumber,
                    household.Apartment.Code, household.Apartment.Building.Name, lines, lines.Sum(l => l.Amount));
            })
            .OrderBy(h => h.Building)
            .ThenBy(h => h.ApartmentCode)
            .ToList();

        var itemResponses = items
            .Select(i => new BillingPeriodItemResponse(
                i.FeeItemId, i.FeeItem.Code, i.FeeItem.Name, i.FeeItem.FeeCycle, i.FeeItem.CalculationBasis!.Value,
                i.FeeItem.Unit!, i.RateMode, i.Rate, i.FeeRate?.EffectiveFrom,
                i.TypeRates.OrderBy(r => r.ApartmentType)
                    .Select(r => new BillingPeriodItemTypeRateResponse(
                        r.ApartmentType, r.Rate, r.EffectiveFrom))
                    .ToList(),
                i.Tiers.OrderBy(t => t.FromQty)
                    .Select(t => new BillingPeriodItemTierResponse(t.FromQty, t.ToQty, t.Rate))
                    .ToList(),
                i.Receivables.Sum(r => r.Amount)))
            .ToList();

        int? consumptionYear = null, consumptionMonth = null;
        if (period.Kind == BillingPeriodKind.ThuHo)
            (consumptionYear, consumptionMonth) = BillingPeriodLabels.ConsumptionMonthOf(period.Year, period.Month);

        return new BillingPeriodResponse(period.Id, period.Year, period.Month, period.Kind, consumptionYear, consumptionMonth,
            period.ChargeDate, period.DueDate, period.Note, period.CreatedBy.Username, period.CreatedAt,
            households.Sum(h => h.TotalAmount), itemResponses, households, pending);
    }
}
