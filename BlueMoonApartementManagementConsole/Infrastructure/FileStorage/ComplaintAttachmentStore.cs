using Microsoft.AspNetCore.Hosting;

namespace BlueMoonApartementManagementConsole.Infrastructure.FileStorage;

public sealed class ComplaintAttachmentStore(IWebHostEnvironment env) : IComplaintAttachmentStore
{
    public const long MaxFileBytes = 5L * 1024 * 1024;
    public const int MaxFiles = 3;
    private const string RelativeDirectory = "App_Data/complaints";

    private static readonly IReadOnlyDictionary<string, string> ContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".pdf"] = "application/pdf"
        };

    private string DirectoryPath => Path.Combine(env.ContentRootPath, RelativeDirectory);

    public async Task<string> SaveAsync(ComplaintAttachmentUpload upload, CancellationToken ct = default)
    {
        var error = Validate(upload);
        if (error is not null)
            throw new InvalidOperationException(error);

        var extension = Path.GetExtension(upload.FileName).ToLowerInvariant();
        Directory.CreateDirectory(DirectoryPath);
        var storedName = $"{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(DirectoryPath, storedName);
        await using var output = new FileStream(
            path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        await upload.Content.CopyToAsync(output, ct);
        return storedName;
    }

    public static string? Validate(ComplaintAttachmentUpload upload)
    {
        var extension = Path.GetExtension(upload.FileName).ToLowerInvariant();
        if (upload.Length <= 0)
            return "Tệp đính kèm không được để trống.";
        if (upload.Length > MaxFileBytes)
            return "Mỗi tệp đính kèm không được vượt quá 5 MB.";
        if (!ContentTypes.TryGetValue(extension, out var expectedType)
            || !string.Equals(upload.ContentType, expectedType, StringComparison.OrdinalIgnoreCase))
            return "Tệp đính kèm chỉ chấp nhận JPG, PNG hoặc PDF.";
        return null;
    }

    public Task<(Stream Stream, string ContentType)?> OpenAsync(string storedName, CancellationToken ct = default)
    {
        var path = ResolvePath(storedName);
        if (path is null || !File.Exists(path))
            return Task.FromResult<(Stream Stream, string ContentType)?>(null);

        var contentType = ContentTypes[Path.GetExtension(storedName)];
        Stream stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
        return Task.FromResult<(Stream Stream, string ContentType)?>((stream, contentType));
    }

    public Task DeleteAsync(string storedName, CancellationToken ct = default)
    {
        var path = ResolvePath(storedName);
        if (path is not null && File.Exists(path))
            File.Delete(path);
        return Task.CompletedTask;
    }

    private string? ResolvePath(string storedName)
    {
        if (string.IsNullOrWhiteSpace(storedName)
            || storedName.Contains('/') || storedName.Contains('\\') || storedName.Contains("..")
            || !string.Equals(Path.GetFileName(storedName), storedName, StringComparison.Ordinal)
            || !ContentTypes.ContainsKey(Path.GetExtension(storedName)))
            return null;

        return Path.Combine(DirectoryPath, storedName);
    }
}
