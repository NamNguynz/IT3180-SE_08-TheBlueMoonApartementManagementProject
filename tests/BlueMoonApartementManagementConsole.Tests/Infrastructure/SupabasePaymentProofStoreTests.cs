using System.Net;
using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models.DTOs;
using Microsoft.Extensions.Configuration;

namespace BlueMoonApartementManagementConsole.Tests.Infrastructure;

/// <summary>
/// Lưu chứng từ thanh toán trên Supabase Storage (bucket private) cho môi trường không có đĩa bền.
/// Kiểm bằng HttpMessageHandler giả: đúng method/URL/header/nội dung, không gọi mạng thật.
/// </summary>
public class SupabasePaymentProofStoreTests
{
    private static readonly byte[] Image = [1, 2, 3, 4];

    private static IConfiguration Config() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PaymentProof:SupabaseUrl"] = "https://demo.supabase.co",
            ["PaymentProof:ServiceRoleKey"] = "service-key",
            ["PaymentProof:Bucket"] = "payment-proofs"
        }).Build();

    private static (SupabasePaymentProofStore Store, StubHandler Handler) Create(
        Func<HttpRequestMessage, HttpResponseMessage>? respond = null)
    {
        var handler = new StubHandler { Respond = respond ?? (_ => new HttpResponseMessage(HttpStatusCode.OK)) };
        return (new SupabasePaymentProofStore(new HttpClient(handler), Config()), handler);
    }

    private static PaymentProofUpload Upload(string fileName = "anh.jpg", string contentType = "image/jpeg") =>
        new(fileName, contentType, Image.Length, new MemoryStream(Image));

    [Fact]
    public async Task SaveAsync_UploadsToPrivateBucket_WithAuthAndContentType()
    {
        var (store, handler) = Create();

        var stored = await store.SaveAsync(Upload());

        Assert.Matches("^[0-9a-f]{32}\\.jpg$", stored);
        var request = Assert.Single(handler.Captured);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://demo.supabase.co/storage/v1/object/payment-proofs/{stored}", request.Url);
        Assert.Equal("Bearer service-key", request.Auth);
        Assert.Equal("service-key", request.ApiKey);
        Assert.Equal("image/jpeg", request.ContentType);
        Assert.Equal(Image, request.Body);
    }

    [Fact]
    public async Task SaveAsync_InvalidUpload_IsRejected()
    {
        var (store, _) = Create();
        var tooLarge = new PaymentProofUpload("anh.jpg", "image/jpeg", PaymentProofRules.MaxBytes + 1, new MemoryStream(Image));

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(tooLarge));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(Upload("anh.gif", "image/gif")));
    }

    [Fact]
    public async Task OpenAsync_ReturnsContentAndType()
    {
        var (store, handler) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Image)
        });

        var result = await store.OpenAsync("abc.jpg");

        Assert.NotNull(result);
        var memory = new MemoryStream();
        await result!.Value.Stream.CopyToAsync(memory);
        Assert.Equal(Image, memory.ToArray());
        Assert.Equal("image/jpeg", result.Value.ContentType);
        Assert.Equal(HttpMethod.Get, Assert.Single(handler.Captured).Method);
    }

    [Fact]
    public async Task OpenAsync_NotFound_ReturnsNull()
    {
        var (store, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Null(await store.OpenAsync("khong-co.jpg"));
    }

    [Theory]
    [InlineData("../bi-mat.jpg")]
    [InlineData("thu-muc/anh.jpg")]
    [InlineData("anh.gif")]
    public async Task OpenAsync_UnsafeOrUnsupportedName_ReturnsNull(string name)
    {
        var (store, handler) = Create();

        Assert.Null(await store.OpenAsync(name));
        Assert.Empty(handler.Captured);
    }

    [Fact]
    public async Task DeleteAsync_SendsDelete()
    {
        var (store, handler) = Create();

        await store.DeleteAsync("abc.png");

        var request = Assert.Single(handler.Captured);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.EndsWith("/payment-proofs/abc.png", request.Url);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public List<CapturedRequest> Captured { get; } = [];
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } =
            _ => new HttpResponseMessage(HttpStatusCode.OK);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            Captured.Add(new CapturedRequest(
                request.Method,
                request.RequestUri!.ToString(),
                request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("apikey", out var apiKey) ? apiKey.First() : null,
                request.Content?.Headers.ContentType?.ToString(),
                body));
            return Respond(request);
        }
    }

    private sealed record CapturedRequest(
        HttpMethod Method, string Url, string? Auth, string? ApiKey, string? ContentType, byte[]? Body);
}
