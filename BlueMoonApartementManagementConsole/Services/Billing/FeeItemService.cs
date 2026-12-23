using System.Text.RegularExpressions;
using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Services;


public sealed class FeeItemService(
    IFeeItemRepository repo,
    IAuditService audit,
    INotificationPublisher notifications,
    TimeProvider clock,
    IParkingRepository parking,
    IUtilityRepository utilities,
    IApartmentProfileRepository apartments,
    IBuildingRepository buildings,
    IOptions<FeatureOptions>? features = null) : IFeeItemService
{
    // FEA-012: PO đã chốt nghiệp vụ bảo trì riêng (16/12/2026): thu theo căn hộ, đơn giá định kỳ.
    private const bool MaintenanceFeeEnabled = true;

    private const string VehicleUnit = "xe";
    private const int MaxTiers = 10;

    private static readonly Regex CodeRegex = new("^[A-Z0-9_-]+$", RegexOptions.Compiled);

    private readonly bool _servicesV2 = features?.Value.ServicesV2 ?? true;

    public async Task<IReadOnlyList<FeeItemResponse>> GetAllAsync(CancellationToken ct = default) =>
        (await repo.GetAllAsync(ct)).Select(Map).ToList();

    public async Task<FeeItemResponse?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var entity = await repo.GetByIdAsync(id, tracking: false, ct);
        return entity is null ? null : Map(entity);
    }

    public async Task<FeeItemOperationResult<FeeItemResponse>> CreateAsync(
        int actorId, string actorName, CreateFeeItemRequest request, CancellationToken ct = default)
    {
        if (request.FeeType is not FeeType feeType || request.FeeCycle is not FeeCycle feeCycle)
            return Invalid<FeeItemResponse>("Thiếu loại khoản thu hoặc chu kỳ.");

        var code = request.Code.Trim().ToUpperInvariant();
        var name = request.Name.Trim();

        var error = ValidateCodeAndName(code, name);
        if (error is not null)
            return Invalid<FeeItemResponse>(error);

        if (await repo.CodeExistsAsync(code, null, ct))
            return Conflict<FeeItemResponse>("Mã khoản thu đã tồn tại.");

        // Tòa nhà của quỹ (không bắt buộc): kiểm tra tồn tại trước khi gắn.
        if (request.BuildingId is int buildingId
            && (await buildings.GetAllAsync(ct)).All(b => b.Id != buildingId))
            return Invalid<FeeItemResponse>("Tòa nhà không tồn tại.");

        if (request.VehicleTypeId is not null
            && (feeType == FeeType.TuNguyen || request.CalculationBasis != CalculationBasis.PhuongTien))
            return Invalid<FeeItemResponse>("Chỉ khoản phí gửi xe (tính theo phương tiện) mới gắn loại xe.");
        if (request.ServiceProviderId is not null && feeType != FeeType.ThuHo)
            return Invalid<FeeItemResponse>("Chỉ khoản thu hộ mới gắn nhà cung cấp.");

        FeeItemEntity entity;
        VehicleTypeEntity? vehicleType = null;
        ServiceProviderEntity? provider = null;
        if (feeType == FeeType.TuNguyen)
        {
            // Khoản tự nguyện không có đơn giá: không có cơ sở tính, đơn vị, cách đặt giá;
            // phạm vi luôn là toàn chung cư, hiệu lực lưu ngay trên khoản thu.
            if (request.EffectiveFrom == default)
                return Invalid<FeeItemResponse>("Ngày hiệu lực là bắt buộc.");
            if (request.EffectiveTo is { } effectiveTo && effectiveTo <= request.EffectiveFrom)
                return Invalid<FeeItemResponse>("Ngày hết hiệu lực phải sau ngày hiệu lực.");

            entity = new FeeItemEntity
            {
                Code = code,
                Name = name,
                FeeType = feeType,
                FeeScope = FeeScope.Chung,
                FeeCycle = feeCycle,
                CalculationBasis = null,
                Unit = null,
                Note = NormalizeOptional(request.Note),
                EffectiveFrom = request.EffectiveFrom,
                EffectiveTo = request.EffectiveTo,
                RateMode = RateMode.Chung,
                BuildingId = request.BuildingId,
                CreatedById = actorId,
                CreatedAt = clock.GetUtcNow()
            };
        }
        else
        {
            if (request.FeeScope is not FeeScope feeScope
                || request.CalculationBasis is not CalculationBasis basis)
                return Invalid<FeeItemResponse>("Thiếu phạm vi hoặc cơ sở tính.");

            var unit = request.Unit?.Trim() ?? string.Empty;
            error = ValidateUnit(unit)
                        ?? ValidateMode(basis, feeType, request.RateMode, request.TypeRates, request.Tiers);
            if (error is not null)
                return Invalid<FeeItemResponse>(error);

            // Chế độ Chung giữ nguyên luồng cũ; TheoLoai chỉ có ba giá riêng, BacThang chỉ có các bậc, không tạo giá chung.
            error = request.RateMode switch
            {
                RateMode.TheoLoai => ValidateTypeRates(feeType, request.TypeRates, request.EffectiveFrom, request.EffectiveTo),
                RateMode.BacThang => ValidateTierRates(feeType, request.Tiers, request.EffectiveFrom),
                _ => ValidateRate(feeType, request.Rate, request.EffectiveFrom, request.EffectiveTo)
            };
            if (error is not null)
                return Invalid<FeeItemResponse>(error);

            if (basis == CalculationBasis.PhuongTien)
            {
                var (type, failure) = await CheckVehicleFeeAsync(request, feeType, feeScope, feeCycle, unit, ct);
                if (failure is not null)
                    return failure;
                vehicleType = type;
            }

            if (feeType == FeeType.ThuHo)
            {
                var (found, failure) = await CheckUtilityFeeAsync(request, feeScope, feeCycle, basis, unit, ct);
                if (failure is not null)
                    return failure;
                provider = found;
            }

            // AC-013: kiểm sau khi dữ liệu đã hợp lệ, giống khoản bảo trì riêng
            if (!_servicesV2 && ServicesV2Fees.Requires(feeType, basis))
                return new(FeeItemStatus.FeatureUnavailable, Message: "Tính năng không khả dụng.");

            if (feeType == FeeType.BaoTriRieng && !MaintenanceFeeEnabled)
                return new(FeeItemStatus.FeatureUnavailable, Message: "Tính năng không khả dụng.");

            entity = new FeeItemEntity
            {
                Code = code,
                Name = name,
                FeeType = feeType,
                FeeScope = feeScope,
                FeeCycle = feeCycle,
                CalculationBasis = basis,
                VehicleTypeId = vehicleType?.Id,
                ServiceProviderId = provider?.Id,
                Unit = unit,
                Note = NormalizeOptional(request.Note),
                RateMode = request.RateMode,
                BuildingId = request.BuildingId,
                CreatedById = actorId,
                CreatedAt = clock.GetUtcNow(),
                Rates = request.RateMode == RateMode.Chung
                    ? [new FeeRateEntity
                        {
                            Rate = request.Rate,
                            EffectiveFrom = request.EffectiveFrom,
                            EffectiveTo = request.EffectiveTo
                        }]
                    : [],
                TypeRates = request.RateMode == RateMode.TheoLoai
                    ? request.TypeRates.Select(r => ToTypeRate(r, request.EffectiveFrom)).ToList()
                    : [],
                TierRates = request.RateMode == RateMode.BacThang
                    ? ToTierRates(request.Tiers, request.EffectiveFrom)
                    : []
            };
        }

        await repo.AddAsync(entity, ct);
        if (!await SaveAsync(ct))
            return Conflict<FeeItemResponse>(
                entity.VehicleTypeId is not null
                    ? "Mã khoản thu đã tồn tại hoặc loại xe này đã có khoản thu. Vui lòng tải lại rồi thử lại."
                    : entity.ServiceProviderId is not null
                        ? "Mã khoản thu đã tồn tại hoặc nhà cung cấp này đã có khoản thu. Vui lòng tải lại rồi thử lại."
                        : "Mã khoản thu đã tồn tại hoặc đã có đơn giá với thời điểm hiệu lực này.");

        await audit.LogAsync(AuditAction.CreateFeeItem, actorName, actorId,
            entity.Id.ToString(),
            $"Tạo khoản thu {entity.Code} - {entity.Name}" +
            (entity.FeeType == FeeType.TuNguyen
                ? " (tự nguyện)"
                : provider is not null
                    ? $" (thu hộ {provider.Name}, {RateModeLabel(entity.RateMode)})"
                    : entity.RateMode == RateMode.TheoLoai
                        ? " (đơn giá theo loại căn hộ)"
                        : vehicleType is null ? "" : $" (gửi xe: {vehicleType.Name})"), ct);

        await notifications.NotifyManagementBoardAsync(
            "Khoản thu mới",
            $"{actorName} đã tạo khoản thu {entity.Code} - {entity.Name}.",
            actorId, ct);

        return new(FeeItemStatus.Success,
            Map(entity) with { VehicleTypeName = vehicleType?.Name, ServiceProviderName = provider?.Name });
    }

    public async Task<FeeItemOperationResult<FeeItemResponse>> ChangeRateAsync(
        int actorId, string actorName, int id, ChangeRateRequest request, CancellationToken ct = default)
    {
        var entity = await repo.GetByIdAsync(id, tracking: true, ct);
        if (entity is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy khoản thu.");

        if (entity.FeeType == FeeType.TuNguyen)
            return Invalid<FeeItemResponse>("Khoản thu tự nguyện không có đơn giá để thay đổi.");

        var error = ValidateMode(entity.CalculationBasis ?? CalculationBasis.CoDinh, entity.FeeType,
            request.RateMode, request.TypeRates, request.Tiers);
        if (error is not null)
            return Invalid<FeeItemResponse>(error);

        // Khoản thu hộ đổi cách tính thì giá của cách cũ đóng lại đúng ngày hiệu lực mới
        if (entity.FeeType == FeeType.ThuHo)
            return await ChangeUtilityRateAsync(actorId, actorName, entity, request, ct);

        if (request.RateMode == RateMode.TheoLoai)
        {
            error = ValidateTypeRates(entity.FeeType, request.TypeRates, request.EffectiveFrom, null);
            if (error is not null)
                return Invalid<FeeItemResponse>(error);

            var currentTypes = entity.TypeRates.OrderByDescending(r => r.EffectiveFrom).FirstOrDefault();
            if (currentTypes is not null && request.EffectiveFrom <= currentTypes.EffectiveFrom)
                return Conflict<FeeItemResponse>("Thời điểm hiệu lực phải sau thời điểm bắt đầu của đơn giá hiện tại.");
            if (IsUnavailable(entity))
                return new(FeeItemStatus.FeatureUnavailable, Message: "Tính năng không khả dụng.");

            var changes = new List<string>();
            foreach (var input in request.TypeRates)
            {
                var label = ApartmentTypeLabels.All.First(t => t.Type == input.ApartmentType).Label;
                var current = entity.TypeRates
                    .Where(r => r.ApartmentType == input.ApartmentType)
                    .OrderByDescending(r => r.EffectiveFrom)
                    .FirstOrDefault();
                changes.Add($"{label}: {current?.Rate.ToString("N0") ?? "chưa có"} → {input.Rate:N0}");
                // Không xóa dòng cũ, chỉ đóng hiệu lực để giữ lịch sử (AC-007).
                if (current is not null && (current.EffectiveTo is null || current.EffectiveTo > request.EffectiveFrom))
                    current.EffectiveTo = request.EffectiveFrom;
            }
            entity.TypeRates.AddRange(request.TypeRates.Select(r => new FeeTypeRateEntity
            {
                ApartmentType = r.ApartmentType,
                Rate = r.Rate,
                EffectiveFrom = request.EffectiveFrom,
                EffectiveTo = null
            }));
            entity.RateMode = RateMode.TheoLoai;

            if (!await SaveAsync(ct))
                return Conflict<FeeItemResponse>("Đã có đơn giá với thời điểm hiệu lực này.");

            await audit.LogAsync(AuditAction.ChangeRate, actorName, actorId, entity.Id.ToString(),
                $"Đổi đơn giá {entity.Code} theo loại căn hộ ({string.Join(", ", changes)}) " +
                $"từ {request.EffectiveFrom:dd/MM/yyyy}", ct);
            return new(FeeItemStatus.Success, Map(entity));
        }

        error = ValidateRate(entity.FeeType, request.Rate, request.EffectiveFrom, null);
        if (error is not null)
            return Invalid<FeeItemResponse>(error);

        var currentCommon = entity.Rates.OrderByDescending(r => r.EffectiveFrom).FirstOrDefault();
        if (currentCommon is not null && request.EffectiveFrom <= currentCommon.EffectiveFrom)
            return Conflict<FeeItemResponse>("Thời điểm hiệu lực phải sau thời điểm bắt đầu của đơn giá hiện tại.");
        if (IsUnavailable(entity))
            return new(FeeItemStatus.FeatureUnavailable, Message: "Tính năng không khả dụng.");

        var oldText = currentCommon?.Rate.ToString("N0") ?? "chưa có";
        if (currentCommon is not null && (currentCommon.EffectiveTo is null || currentCommon.EffectiveTo > request.EffectiveFrom))
            currentCommon.EffectiveTo = request.EffectiveFrom;

        entity.Rates.Add(new FeeRateEntity
        {
            Rate = request.Rate,
            EffectiveFrom = request.EffectiveFrom,
            EffectiveTo = null
        });
        entity.RateMode = RateMode.Chung;

        if (!await SaveAsync(ct))
            return Conflict<FeeItemResponse>("Đã có đơn giá với thời điểm hiệu lực này.");

        await audit.LogAsync(AuditAction.ChangeRate, actorName, actorId, entity.Id.ToString(),
            $"Đổi đơn giá {entity.Code}: {oldText} → {request.Rate:N0} từ {request.EffectiveFrom:dd/MM/yyyy}", ct);

        return new(FeeItemStatus.Success, Map(entity));
    }

    /// <summary>
    /// Đổi đơn giá của khoản thu hộ (PBI-040). Giá mới phải bắt đầu sau mọi đơn giá đã có; mọi đơn giá còn hiệu lực
    /// (kể cả của cách tính khác) đóng đúng ngày đó, nên mỗi ngày chỉ có một cách tính và lịch sử được giữ nguyên (AC-007).
    /// </summary>
    private async Task<FeeItemOperationResult<FeeItemResponse>> ChangeUtilityRateAsync(
        int actorId, string actorName, FeeItemEntity entity, ChangeRateRequest request, CancellationToken ct)
    {
        var error = request.RateMode switch
        {
            RateMode.TheoLoai => ValidateTypeRates(entity.FeeType, request.TypeRates, request.EffectiveFrom, null),
            RateMode.BacThang => ValidateTierRates(entity.FeeType, request.Tiers, request.EffectiveFrom),
            _ => ValidateRate(entity.FeeType, request.Rate, request.EffectiveFrom, null)
        };
        if (error is not null)
            return Invalid<FeeItemResponse>(error);

        var latest = LatestStart(entity);
        if (latest is { } start && request.EffectiveFrom <= start)
            return Conflict<FeeItemResponse>("Thời điểm hiệu lực phải sau thời điểm bắt đầu của đơn giá hiện tại.");
        if (IsUnavailable(entity))
            return new(FeeItemStatus.FeatureUnavailable, Message: "Tính năng không khả dụng.");

        foreach (var open in entity.Rates.Where(r => r.EffectiveTo is null || r.EffectiveTo > request.EffectiveFrom))
            open.EffectiveTo = request.EffectiveFrom;
        foreach (var open in entity.TypeRates.Where(r => r.EffectiveTo is null || r.EffectiveTo > request.EffectiveFrom))
            open.EffectiveTo = request.EffectiveFrom;
        foreach (var open in entity.TierRates.Where(r => r.EffectiveTo is null || r.EffectiveTo > request.EffectiveFrom))
            open.EffectiveTo = request.EffectiveFrom;

        switch (request.RateMode)
        {
            case RateMode.TheoLoai:
                entity.TypeRates.AddRange(request.TypeRates.Select(r => ToTypeRate(r, request.EffectiveFrom)));
                break;
            case RateMode.BacThang:
                entity.TierRates.AddRange(ToTierRates(request.Tiers, request.EffectiveFrom));
                break;
            default:
                entity.Rates.Add(new FeeRateEntity { Rate = request.Rate, EffectiveFrom = request.EffectiveFrom });
                break;
        }
        entity.RateMode = request.RateMode;

        if (!await SaveAsync(ct))
            return Conflict<FeeItemResponse>("Đã có đơn giá với thời điểm hiệu lực này.");

        await audit.LogAsync(AuditAction.ChangeRate, actorName, actorId, entity.Id.ToString(),
            $"Đổi đơn giá {entity.Code} sang {DescribeRates(request)} từ {request.EffectiveFrom:dd/MM/yyyy}", ct);
        return new(FeeItemStatus.Success, Map(entity));
    }

    public async Task<FeeItemOperationResult<FeeItemResponse>> SetApartmentRateAsync(
        int actorId, string actorName, int id, SetApartmentRateRequest request, CancellationToken ct = default)
    {
        var entity = await repo.GetByIdAsync(id, tracking: true, ct);
        if (entity is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy khoản thu.");
        if (entity.FeeType != FeeType.ThuHo)
            return Invalid<FeeItemResponse>("Chỉ khoản thu hộ mới có giá riêng cho căn hộ.");

        var error = ValidateRate(entity.FeeType, request.Rate, request.EffectiveFrom, null);
        if (error is not null)
            return Invalid<FeeItemResponse>(error);

        // Chỉ đọc bảng của module Apartments (RX1)
        var apartment = await apartments.GetApartmentByIdAsync(request.ApartmentId, tracking: false, ct);
        if (apartment is null)
            return Invalid<FeeItemResponse>("Căn hộ không tồn tại.");

        var latest = LatestApartmentRate(entity, apartment.Id);
        if (latest is not null && request.EffectiveFrom <= latest.EffectiveFrom)
            return Conflict<FeeItemResponse>("Thời điểm hiệu lực phải sau thời điểm bắt đầu của giá riêng hiện tại của căn hộ.");
        if (IsUnavailable(entity))
            return new(FeeItemStatus.FeatureUnavailable, Message: "Tính năng không khả dụng.");

        if (latest is not null && (latest.EffectiveTo is null || latest.EffectiveTo > request.EffectiveFrom))
            latest.EffectiveTo = request.EffectiveFrom;
        entity.ApartmentRates.Add(new FeeApartmentRateEntity
        {
            ApartmentId = apartment.Id,
            Rate = request.Rate,
            EffectiveFrom = request.EffectiveFrom
        });
        if (!await SaveAsync(ct))
            return Conflict<FeeItemResponse>("Căn hộ này đã có giá riêng với thời điểm hiệu lực này.");

        await audit.LogAsync(AuditAction.SetApartmentRate, actorName, actorId, entity.Id.ToString(),
            $"Đặt giá riêng {entity.Code} cho căn {apartment.Code}: {Num(request.Rate)} từ {request.EffectiveFrom:dd/MM/yyyy}", ct);
        return new(FeeItemStatus.Success, Map((await repo.GetByIdAsync(entity.Id, tracking: false, ct))!));
    }

    public async Task<FeeItemOperationResult<FeeItemResponse>> StopApartmentRateAsync(
        int actorId, string actorName, int id, int apartmentId, StopApartmentRateRequest request, CancellationToken ct = default)
    {
        var entity = await repo.GetByIdAsync(id, tracking: true, ct);
        if (entity is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy khoản thu.");
        if (entity.FeeType != FeeType.ThuHo)
            return Invalid<FeeItemResponse>("Chỉ khoản thu hộ mới có giá riêng cho căn hộ.");
        if (request.EffectiveTo < Today())
            return Invalid<FeeItemResponse>("Ngày ngừng không được trước ngày hiện tại.");

        var latest = LatestApartmentRate(entity, apartmentId);
        if (latest is null || (latest.EffectiveTo is { } end && end <= request.EffectiveTo))
            return Invalid<FeeItemResponse>("Căn hộ này không có giá riêng đang áp dụng vào ngày đó.");
        if (request.EffectiveTo <= latest.EffectiveFrom)
            return Invalid<FeeItemResponse>(
                $"Ngày ngừng phải sau ngày bắt đầu của giá riêng ({latest.EffectiveFrom:dd/MM/yyyy}).");
        if (IsUnavailable(entity))
            return new(FeeItemStatus.FeatureUnavailable, Message: "Tính năng không khả dụng.");

        latest.EffectiveTo = request.EffectiveTo;
        if (!await SaveAsync(ct))
            return Conflict<FeeItemResponse>("Không lưu được thay đổi. Vui lòng tải lại rồi thử lại.");

        await audit.LogAsync(AuditAction.StopApartmentRate, actorName, actorId, entity.Id.ToString(),
            $"Ngừng giá riêng {entity.Code} của căn {latest.Apartment.Code} từ {request.EffectiveTo:dd/MM/yyyy}", ct);
        return new(FeeItemStatus.Success, Map((await repo.GetByIdAsync(entity.Id, tracking: false, ct))!));
    }

    public async Task<FeeItemOperationResult<AppliedPriceResponse>> GetAppliedPriceAsync(
        int id, int apartmentId, DateOnly? date, CancellationToken ct = default)
    {
        var entity = await repo.GetByIdAsync(id, tracking: false, ct);
        if (entity is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy khoản thu.");
        if (entity.FeeType != FeeType.ThuHo)
            return Invalid<AppliedPriceResponse>("Chỉ tra được đơn giá áp dụng của khoản thu hộ.");

        var apartment = await apartments.GetApartmentByIdAsync(apartmentId, tracking: false, ct);
        if (apartment is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy căn hộ.");

        var day = date ?? Today();
        var price = FeeCalculator.PriceOn(entity, apartment.Id, apartment.Type, day);
        if (price is null)
            return new(FeeItemStatus.NotFound, Message: "Không có đơn giá hiệu lực vào ngày này.");

        return new(FeeItemStatus.Success, new AppliedPriceResponse(
            entity.Id, apartment.Id, apartment.Code, day, price.Source, price.Rate,
            price.Tiers?.Select(t => new AppliedTierResponse(t.FromQty, t.ToQty, t.Rate)).ToList(),
            price.EffectiveFrom));
    }

    public async Task<FeeRateLookupResponse?> GetRateOnDateAsync(int id, DateOnly? date, CancellationToken ct = default)
    {
        var entity = await repo.GetByIdAsync(id, tracking: false, ct);
        if (entity is null)
            return null;

        var day = date ?? Today();
        // Cùng quy tắc chọn đơn giá với bảng kê (PBI-015)
        var rate = FeeCalculator.RateOn(entity.Rates, day);
        if (rate is null || entity.CalculationBasis is not { } basis || string.IsNullOrWhiteSpace(entity.Unit))
            return null;

        return new FeeRateLookupResponse(entity.Id, entity.Code, entity.Name,
            basis, entity.Unit, day, rate.Rate, rate.EffectiveFrom, rate.EffectiveTo);
    }

    /// <summary>
    /// Ba giá theo loại căn hộ có hiệu lực vào ngày đã cho. Thiếu loại thì danh sách ngắn hơn ba phần tử,
    /// để giao diện báo rõ chưa có giá (không fallback về giá chung).
    /// </summary>
    public async Task<FeeTypeRateLookupResponse?> GetTypeRatesOnDateAsync(
        int id, DateOnly? date, CancellationToken ct = default)
    {
        var entity = await repo.GetByIdAsync(id, tracking: false, ct);
        if (entity is null)
            return null;

        var day = date ?? Today();
        var rates = ApartmentTypeLabels.All
            .Select(t => FeeCalculator.RateOn(entity.Rates, entity.TypeRates, day, t.Type, RateMode.TheoLoai))
            .Where(r => r is not null)
            .Select(r => new FeeTypeRateResponse(
                r!.SourceId, r.ApartmentType!.Value, r.Rate, r.EffectiveFrom,
                entity.TypeRates.First(x => x.Id == r.SourceId).EffectiveTo))
            .ToList();

        return new FeeTypeRateLookupResponse(entity.Id, entity.Code, entity.Name,
            entity.CalculationBasis ?? CalculationBasis.CoDinh,
            entity.Unit ?? string.Empty, entity.RateMode, day, rates);
    }

    /// <summary>Khoản dịch vụ v2.0 khi cờ đang tắt (AC-013).</summary>
    private bool IsUnavailable(FeeItemEntity feeItem) => !_servicesV2 && ServicesV2Fees.Requires(feeItem);

    // ---- Validation rules (AC-006, AC-009) ----

    private static string? ValidateCodeAndName(string code, string name)
    {
        if (code.Length == 0 || code.Length > 30 || !CodeRegex.IsMatch(code))
            return "Mã khoản thu chỉ gồm chữ in hoa, số, gạch dưới hoặc gạch ngang, tối đa 30 ký tự.";
        if (name.Length == 0 || name.Length > 100)
            return "Tên khoản thu là bắt buộc, tối đa 100 ký tự.";
        return null;
    }

    private static string? ValidateUnit(string unit)
    {
        if (unit.Length == 0 || unit.Length > 20)
            return "Đơn vị tính là bắt buộc, tối đa 20 ký tự.";
        return null;
    }

    /// <summary>
    /// Ràng buộc của khoản phí gửi xe (PBI-039): bắt buộc, toàn chung cư, hàng tháng, đơn vị "xe",
    /// gắn một loại xe đang dùng và loại xe đó chưa có khoản thu. Giá chung đã được ValidateMode bảo đảm.
    /// </summary>
    private async Task<(VehicleTypeEntity? Type, FeeItemOperationResult<FeeItemResponse>? Failure)> CheckVehicleFeeAsync(
        CreateFeeItemRequest request, FeeType feeType, FeeScope feeScope, FeeCycle feeCycle, string unit,
        CancellationToken ct)
    {
        var error = request.VehicleTypeId is null ? "Khoản phí gửi xe phải chọn loại xe."
            : feeType != FeeType.BatBuoc ? "Khoản phí gửi xe phải là khoản thu bắt buộc."
            : feeScope != FeeScope.Chung ? "Khoản phí gửi xe áp dụng toàn chung cư (chỉ hộ có xe mới phải nộp)."
            : feeCycle != FeeCycle.Thang ? "Khoản phí gửi xe thu theo tháng."
            : unit != VehicleUnit ? $"Đơn vị tính của khoản phí gửi xe là \"{VehicleUnit}\"."
            : null;
        if (error is not null)
            return (null, Invalid<FeeItemResponse>(error));

        // Chỉ đọc bảng của module Parking (RX1)
        var type = await parking.GetVehicleTypeAsync(request.VehicleTypeId!.Value, ct);
        if (type is null)
            return (null, Invalid<FeeItemResponse>("Loại xe không tồn tại."));
        if (!type.IsActive)
            return (null, Invalid<FeeItemResponse>($"Loại xe {type.Name} đã ngừng sử dụng."));
        if (await repo.VehicleTypeHasFeeItemAsync(type.Id, ct))
            return (null, Conflict<FeeItemResponse>($"Loại xe {type.Name} đã có khoản thu gửi xe."));
        return (type, null);
    }

    /// <summary>
    /// Cách đặt giá hợp lệ với cơ sở tính và loại khoản: Chung cho mọi khoản; TheoLoai cho khoản tính theo diện tích
    /// hoặc khoản thu hộ, cần đủ ba loại căn hộ; BacThang chỉ cho khoản thu hộ tính theo chỉ số. Một khoản không vừa
    /// bậc thang vừa theo loại căn hộ.
    /// </summary>
    private static string? ValidateMode(
        CalculationBasis basis, FeeType feeType, RateMode mode,
        IReadOnlyList<FeeTypeRateRequest> typeRates, IReadOnlyList<FeeTierRequest> tiers)
    {
        if (!Enum.IsDefined(mode))
            return "Cách đặt giá không hợp lệ.";
        if (basis == CalculationBasis.ChiSo && feeType != FeeType.ThuHo)
            return "Cơ sở tính theo chỉ số chỉ dành cho khoản thu hộ.";

        switch (mode)
        {
            case RateMode.Chung:
                return tiers.Count > 0 ? "Bậc thang chỉ khai báo khi chọn cách đặt giá bậc thang." : null;

            case RateMode.TheoLoai:
                if (basis != CalculationBasis.DienTich && feeType != FeeType.ThuHo)
                    return "Đơn giá theo loại căn hộ chỉ áp dụng cho khoản thu tính theo diện tích hoặc khoản thu hộ.";
                if (tiers.Count > 0)
                    return "Khoản thu không được vừa bậc thang vừa theo loại căn hộ.";
                if (typeRates.Count != ApartmentTypeLabels.All.Count
                    || typeRates.Select(r => r.ApartmentType).Distinct().Count() != ApartmentTypeLabels.All.Count
                    || ApartmentTypeLabels.All.Any(t => typeRates.All(r => r.ApartmentType != t.Type)))
                    return "Chế độ theo loại căn hộ cần khai báo đủ ba giá: Căn hộ ở, Kiot và Penthouse.";
                return null;

            default:
                if (basis != CalculationBasis.ChiSo)
                    return "Đơn giá bậc thang chỉ áp dụng cho khoản thu hộ tính theo chỉ số (điện, nước).";
                if (typeRates.Count > 0)
                    return "Khoản thu không được vừa bậc thang vừa theo loại căn hộ.";
                return null;
        }
    }

    /// <summary>
    /// Các bậc: 1–10 bậc; bậc đầu bắt đầu từ 0; mỗi bậc sau bắt đầu đúng chỗ bậc trước kết thúc (không hở, không chồng);
    /// mức "đến" lớn hơn mức "từ"; chỉ bậc cuối được bỏ trống mức "đến". Nhập thứ tự nào cũng được, xếp theo mức "từ".
    /// </summary>
    private static string? ValidateTiers(IReadOnlyList<FeeTierRequest> tiers)
    {
        if (tiers.Count == 0)
            return "Chế độ bậc thang cần khai báo ít nhất một bậc.";
        if (tiers.Count > MaxTiers)
            return $"Tối đa {MaxTiers} bậc.";

        var ordered = tiers.OrderBy(t => t.FromQty).ToList();
        if (ordered[0].FromQty != 0)
            return "Bậc đầu tiên phải bắt đầu từ 0.";

        for (var i = 0; i < ordered.Count; i++)
        {
            var tier = ordered[i];
            var number = i + 1;
            if (tier.ToQty is { } to && to <= tier.FromQty)
                return $"Bậc {number}: mức dùng đến phải lớn hơn mức dùng từ.";

            if (i == ordered.Count - 1)
            {
                if (tier.ToQty is not null)
                    return $"Bậc cuối cùng (bậc {number}) phải không giới hạn mức dùng đến.";
            }
            else
            {
                if (tier.ToQty is not { } end)
                    return $"Bậc {number}: chỉ bậc cuối cùng được bỏ trống mức dùng đến.";
                if (ordered[i + 1].FromQty != end)
                    return $"Bậc {number + 1} phải bắt đầu đúng chỗ bậc {number} kết thúc ({Num(end)}), không hở, không chồng.";
            }
        }
        return null;
    }

    private string? ValidateTierRates(FeeType feeType, IReadOnlyList<FeeTierRequest> tiers, DateOnly effectiveFrom)
    {
        var error = ValidateTiers(tiers);
        if (error is not null)
            return error;

        var ordered = tiers.OrderBy(t => t.FromQty).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            error = ValidateRate(feeType, ordered[i].Rate, effectiveFrom, null);
            if (error is not null)
                return $"Bậc {i + 1}: {error}";
        }
        return null;
    }

    /// <summary>
    /// Ràng buộc của khoản thu hộ (PBI-040): toàn chung cư, hàng tháng, gắn một nhà cung cấp đang dùng;
    /// điện, nước tính theo chỉ số còn internet là gói cố định mỗi hộ; đơn vị tính giống nhà cung cấp; mỗi nhà cung cấp một khoản.
    /// </summary>
    private async Task<(ServiceProviderEntity? Provider, FeeItemOperationResult<FeeItemResponse>? Failure)> CheckUtilityFeeAsync(
        CreateFeeItemRequest request, FeeScope feeScope, FeeCycle feeCycle, CalculationBasis basis, string unit,
        CancellationToken ct)
    {
        var error = request.ServiceProviderId is null ? "Khoản thu hộ phải chọn nhà cung cấp."
            : feeScope != FeeScope.Chung ? "Khoản thu hộ áp dụng toàn chung cư."
            : feeCycle != FeeCycle.Thang ? "Khoản thu hộ thu theo tháng."
            : null;
        if (error is not null)
            return (null, Invalid<FeeItemResponse>(error));

        // Chỉ đọc bảng của module Utilities (RX1)
        var provider = await utilities.FindProviderAsync(request.ServiceProviderId!.Value, ct);
        if (provider is null)
            return (null, Invalid<FeeItemResponse>("Nhà cung cấp không tồn tại."));
        if (!provider.IsActive)
            return (null, Invalid<FeeItemResponse>($"Nhà cung cấp {provider.Name} đã ngừng sử dụng."));

        var expected = provider.ServiceType == UtilityServiceType.Internet ? CalculationBasis.Ho : CalculationBasis.ChiSo;
        if (basis != expected)
            return (null, Invalid<FeeItemResponse>(expected == CalculationBasis.ChiSo
                ? "Khoản thu hộ điện, nước tính theo chỉ số công tơ."
                : "Khoản thu hộ internet là gói cố định mỗi hộ, không tính theo chỉ số."));
        if (unit != provider.Unit)
            return (null, Invalid<FeeItemResponse>($"Đơn vị tính phải là \"{provider.Unit}\" như nhà cung cấp."));
        if (await repo.ServiceProviderHasFeeItemAsync(provider.Id, ct))
            return (null, Conflict<FeeItemResponse>($"Nhà cung cấp {provider.Name} đã có khoản thu."));
        return (provider, null);
    }

    private string? ValidateTypeRates(
        FeeType feeType, IReadOnlyList<FeeTypeRateRequest> rates, DateOnly effectiveFrom, DateOnly? effectiveTo)
    {
        foreach (var rate in rates)
        {
            var label = ApartmentTypeLabels.All.FirstOrDefault(t => t.Type == rate.ApartmentType).Label
                        ?? rate.ApartmentType.ToString();
            var error = ValidateRate(feeType, rate.Rate, effectiveFrom, effectiveTo);
            if (error is not null)
                return $"{label}: {error}";
        }
        return null;
    }

    private string? ValidateRate(FeeType feeType, decimal rate, DateOnly effectiveFrom, DateOnly? effectiveTo)
    {
        if (rate < 0)
            return "Đơn giá không được âm.";
        if (feeType == FeeType.BatBuoc && rate <= 0)
            return "Khoản thu bắt buộc phải có đơn giá lớn hơn 0.";
        if (feeType == FeeType.ThuHo && rate <= 0)
            return "Khoản thu hộ phải có đơn giá lớn hơn 0.";
        if (effectiveFrom < Today())
            return "Ngày hiệu lực không được trước ngày hiện tại.";
        if (effectiveTo is { } to && to <= effectiveFrom)
            return "Ngày hết hiệu lực phải sau ngày hiệu lực.";
        return null;
    }

    private static FeeTypeRateEntity ToTypeRate(FeeTypeRateRequest r, DateOnly effectiveFrom) => new()
    {
        ApartmentType = r.ApartmentType,
        Rate = r.Rate,
        EffectiveFrom = effectiveFrom,
        EffectiveTo = null
    };

    private static List<FeeTierRateEntity> ToTierRates(IReadOnlyList<FeeTierRequest> tiers, DateOnly effectiveFrom) =>
        tiers.OrderBy(t => t.FromQty)
            .Select(t => new FeeTierRateEntity
            {
                FromQty = t.FromQty,
                ToQty = t.ToQty,
                Rate = t.Rate,
                EffectiveFrom = effectiveFrom,
                EffectiveTo = null
            })
            .ToList();

    /// <summary>Ngày bắt đầu muộn nhất trong mọi đơn giá của khoản (giá chung, theo loại căn hộ, bậc thang).</summary>
    private static DateOnly? LatestStart(FeeItemEntity entity)
    {
        var starts = entity.Rates.Select(r => r.EffectiveFrom)
            .Concat(entity.TypeRates.Select(r => r.EffectiveFrom))
            .Concat(entity.TierRates.Select(r => r.EffectiveFrom))
            .ToList();
        return starts.Count == 0 ? null : starts.Max();
    }

    private static FeeApartmentRateEntity? LatestApartmentRate(FeeItemEntity entity, int apartmentId) =>
        entity.ApartmentRates
            .Where(r => r.ApartmentId == apartmentId)
            .OrderByDescending(r => r.EffectiveFrom)
            .FirstOrDefault();

    private static string Num(decimal value) => value.ToString("#,##0.##");

    private static string RateModeLabel(RateMode mode) => mode switch
    {
        RateMode.TheoLoai => "theo loại căn hộ",
        RateMode.BacThang => "bậc thang",
        _ => "giá chung"
    };

    /// <summary>Mô tả cách đặt giá cho nhật ký: chỉ có số liệu giá, không có dữ liệu cá nhân.</summary>
    private static string DescribeRates(ChangeRateRequest request) => request.RateMode switch
    {
        RateMode.TheoLoai => "theo loại căn hộ (" + string.Join(", ", request.TypeRates.Select(r =>
            $"{ApartmentTypeLabels.All.First(t => t.Type == r.ApartmentType).Label}: {Num(r.Rate)}")) + ")",
        RateMode.BacThang => "bậc thang (" + string.Join("; ", request.Tiers.OrderBy(t => t.FromQty).Select(t =>
            t.ToQty is { } to ? $"{Num(t.FromQty)}–{Num(to)}: {Num(t.Rate)}" : $"trên {Num(t.FromQty)}: {Num(t.Rate)}")) + ")",
        _ => $"giá chung {Num(request.Rate)}"
    };

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    // ---- Helpers ----

    private async Task<bool> SaveAsync(CancellationToken ct)
    {
        try
        {
            await repo.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return false;
        }
    }

    private static bool IsUniqueViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                return true;
        }
        return false;
    }

    private static FeeItemOperationResult<T> Invalid<T>(string message) =>
        new(FeeItemStatus.Invalid, Message: message);

    private static FeeItemOperationResult<T> Conflict<T>(string message) =>
        new(FeeItemStatus.Conflict, Message: message);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private FeeItemResponse Map(FeeItemEntity f) =>
        new(f.Id, f.Code, f.Name, f.FeeType, f.FeeScope, f.FeeCycle, f.CalculationBasis,
            f.RateMode, f.Unit, f.Note,
            f.Rates
                .OrderByDescending(r => r.EffectiveFrom)
                .Select(r => new FeeRateResponse(r.Id, r.Rate, r.EffectiveFrom, r.EffectiveTo))
                .ToList(),
            f.TypeRates
                .OrderBy(r => r.ApartmentType)
                .ThenByDescending(r => r.EffectiveFrom)
                .Select(r => new FeeTypeRateResponse(r.Id, r.ApartmentType, r.Rate, r.EffectiveFrom, r.EffectiveTo))
                .ToList(),
            f.EffectiveFrom,
            f.EffectiveTo,
            f.VehicleTypeId,
            f.VehicleType?.Name,
            Available: !IsUnavailable(f),
            ServiceProviderId: f.ServiceProviderId,
            ServiceProviderName: f.ServiceProvider?.Name,
            TierRates: f.TierRates
                .OrderByDescending(r => r.EffectiveFrom)
                .ThenBy(r => r.FromQty)
                .Select(r => new FeeTierRateResponse(r.Id, r.FromQty, r.ToQty, r.Rate, r.EffectiveFrom, r.EffectiveTo))
                .ToList(),
            ApartmentRates: f.ApartmentRates
                .OrderBy(r => r.Apartment?.Code, StringComparer.Ordinal)
                .ThenByDescending(r => r.EffectiveFrom)
                .Select(r => new FeeApartmentRateResponse(
                    r.Id, r.ApartmentId, r.Apartment?.Code ?? string.Empty, r.Rate, r.EffectiveFrom, r.EffectiveTo))
                .ToList(),
            BuildingId: f.BuildingId,
            BuildingName: f.Building?.Name);
}
