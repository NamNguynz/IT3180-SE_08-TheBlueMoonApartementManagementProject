using BlueMoonApartementManagementConsole.Models.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace BlueMoonApartementManagementConsole.Infrastructure.Features;

/// <summary>
/// Cổng phát hành của API quản lý dịch vụ v2.0 (AC-013): khi cờ Features:ServicesV2 tắt, mọi lệnh gọi (đọc lẫn ghi)
/// trả 400 FEATURE_UNAVAILABLE và action không chạy, nên dữ liệu không đổi.
/// Là authorization filter (không phải action filter) vì mọi controller có [ApiController]: ModelStateInvalidFilter
/// chạy trước action filter, nên body sai sẽ nhận lỗi kiểm dữ liệu thay vì FEATURE_UNAVAILABLE.
/// Thứ tự lỗi: [Authorize] (401, 403) → AntiforgeryValidationFilter (400 ANTIFORGERY, chỉ lệnh ghi) → cổng này.
/// </summary>
public sealed class ServicesV2GateFilter(IOptions<FeatureOptions> features) : IAuthorizationFilter
{
    public const string Code = "FEATURE_UNAVAILABLE";
    public const string Message = "Tính năng không khả dụng.";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (features.Value.ServicesV2)
            return;

        context.Result = new BadRequestObjectResult(new ApiError(Code, Message));
    }
}

/// <summary>Gắn vào controller dịch vụ (route api/gui-xe, api/dien-nuoc): xem <see cref="ServicesV2GateFilter"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ServicesV2GateAttribute() : TypeFilterAttribute(typeof(ServicesV2GateFilter));
