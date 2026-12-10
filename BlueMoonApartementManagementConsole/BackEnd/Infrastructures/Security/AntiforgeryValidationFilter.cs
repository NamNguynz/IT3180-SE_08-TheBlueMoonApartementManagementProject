using BlueMoonApartementManagementConsole.BackEnd.Models.DTOs;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BlueMoonApartementManagementConsole.BackEnd.Infrastructures.Security;

/// <summary>
/// Bắt mọi endpoint ghi của controller (POST/PUT/PATCH/DELETE) phải có token chống CSRF hợp lệ:
/// header <c>RequestVerificationToken</c> khớp cookie antiforgery. GET/HEAD/OPTIONS/TRACE được bỏ qua.
/// Dùng thay cho AutoValidateAntiforgeryToken của MVC ViewFeatures (project chỉ dùng AddControllers).
/// </summary>
public sealed class AntiforgeryValidationFilter(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method)
            || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method))
            return;

        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            context.Result = new BadRequestObjectResult(
                new ApiError("ANTIFORGERY", "Phiên biểu mẫu đã hết hạn. Vui lòng tải lại trang rồi thử lại."));
        }
    }
}
