namespace BlueMoonApartementManagementConsole.Infrastructure.FileStorage;

public sealed record ComplaintAttachmentUpload(string FileName, string ContentType, long Length, Stream Content);

public interface IComplaintAttachmentStore
{
    Task<string> SaveAsync(ComplaintAttachmentUpload upload, CancellationToken ct = default);
    Task<(Stream Stream, string ContentType)?> OpenAsync(string storedName, CancellationToken ct = default);
    Task DeleteAsync(string storedName, CancellationToken ct = default);
}
