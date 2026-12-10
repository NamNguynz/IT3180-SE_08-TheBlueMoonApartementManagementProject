using BlueMoonApartementManagementConsole.Models.DTOs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace BlueMoonApartementManagementConsole.Infrastructure.FileStorage;

/// <summary>
/// Lưu ảnh minh chứng của lần nộp vào thư mục ngoài wwwroot. File không được phục vụ tĩnh mà chỉ trả
/// qua endpoint có policy TaiChinh, nên không lộ URL công khai cho người ngoài tổ chức.
/// </summary>
public interface IPaymentProofStore
{
    /// <summary>Lưu nội dung ảnh với tên ngẫu nhiên; trả về tên file tương đối cần lưu vào DB.</summary>
    Task<string> SaveAsync(PaymentProofUpload upload, CancellationToken ct = default);

    /// <summary>Mở ảnh đã lưu; trả về null nếu không tìm thấy hoặc tên file không hợp lệ.</summary>
    Task<(Stream Stream, string ContentType)?> OpenAsync(string storedName, CancellationToken ct = default);

    /// <summary>Xóa file khi lần nộp không được lưu (dọn dẹp sau lỗi DB).</summary>
    Task DeleteAsync(string storedName, CancellationToken ct = default);
}
