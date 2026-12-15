using System.Net.Http.Headers;
using BlueMoonApartementManagementConsole.Models.DTOs;
using Microsoft.Extensions.Configuration;

namespace BlueMoonApartementManagementConsole.Infrastructure.FileStorage;

/// <summary>
/// Lưu ảnh minh chứng trong Supabase Storage (bucket private) khi môi trường không có đĩa bền (Vercel).
/// Tên object giữ đúng quy ước của bản local: một tên file đơn giản, không chứa dấu / hay ..
/// nên cột ProofImagePath trong DB không đổi.
/// Cấu hình: PaymentProof:Provider=Supabase, PaymentProof:Bucket, PaymentProof:SupabaseUrl,
/// PaymentProof:ServiceRoleKey (hoặc biến SUPABASE_URL / SUPABASE_SERVICE_ROLE_KEY).
/// </summary>
public sealed class SupabasePaymentProofStore(HttpClient http, IConfiguration config) : IPaymentProofStore
{
    private readonly string _baseUrl =
        (config["PaymentProof:SupabaseUrl"] ?? config["SUPABASE_URL"] ?? string.Empty).TrimEnd('/');
    private readonly string _serviceKey =
        config["PaymentProof:ServiceRoleKey"] ?? config["SUPABASE_SERVICE_ROLE_KEY"] ?? string.Empty;
    private readonly string _bucket = config["PaymentProof:Bucket"] ?? "payment-proofs";

    private void EnsureConfigured()
    {
        if (_baseUrl.Length == 0 || _serviceKey.Length == 0)
            throw new InvalidOperationException(
                "Thiếu cấu hình Supabase Storage: PaymentProof:SupabaseUrl và PaymentProof:ServiceRoleKey.");
    }

    private HttpRequestMessage Request(HttpMethod method, string storedName)
    {
        var request = new HttpRequestMessage(
            method, $"{_baseUrl}/storage/v1/object/{_bucket}/{Uri.EscapeDataString(storedName)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _serviceKey);
        request.Headers.TryAddWithoutValidation("apikey", _serviceKey);
        return request;
    }

    public async Task<string> SaveAsync(PaymentProofUpload upload, CancellationToken ct = default)
    {
        EnsureConfigured();
        // Kiểm tra lại ở tầng lưu file để không phụ thuộc vào việc service đã gọi validate hay chưa.
        var error = PaymentProofRules.Validate(upload);
        if (error is not null) throw new InvalidOperationException(error);

        var extension = Path.GetExtension(upload.FileName).ToLowerInvariant();
        var storedName = $"{Guid.NewGuid():N}{extension}";
        var contentType = PaymentProofRules.ContentTypeOf(storedName)!;

        using var request = Request(HttpMethod.Post, storedName);
        request.Headers.TryAddWithoutValidation("x-upsert", "false");
        request.Content = new StreamContent(upload.Content);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"Không lưu được chứng từ lên Supabase Storage (HTTP {(int)response.StatusCode}).");

        return storedName;
    }

    public async Task<(Stream Stream, string ContentType)?> OpenAsync(
        string storedName, CancellationToken ct = default)
    {
        EnsureConfigured();
        var contentType = PaymentProofRules.ContentTypeOf(storedName);
        if (contentType is null || !IsSimpleName(storedName))
            return null;

        using var request = Request(HttpMethod.Get, storedName);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        // Đọc vào bộ nhớ để vòng đời stream không phụ thuộc HttpResponseMessage (ảnh tối đa 5 MB).
        await using var remote = await response.Content.ReadAsStreamAsync(ct);
        var memory = new MemoryStream();
        await remote.CopyToAsync(memory, ct);
        memory.Position = 0;
        return (memory, contentType);
    }

    public async Task DeleteAsync(string storedName, CancellationToken ct = default)
    {
        if (!IsSimpleName(storedName) || PaymentProofRules.ContentTypeOf(storedName) is null)
            return;

        EnsureConfigured();
        using var request = Request(HttpMethod.Delete, storedName);
        using var response = await http.SendAsync(request, ct);
    }

    /// <summary>Cùng quy tắc với bản local: chỉ nhận tên file đơn giản do chính mình tạo.</summary>
    private static bool IsSimpleName(string? storedName) =>
        !string.IsNullOrWhiteSpace(storedName)
        && !storedName.Contains('/') && !storedName.Contains('\\') && !storedName.Contains("..")
        && string.Equals(Path.GetFileName(storedName), storedName, StringComparison.Ordinal);
}
