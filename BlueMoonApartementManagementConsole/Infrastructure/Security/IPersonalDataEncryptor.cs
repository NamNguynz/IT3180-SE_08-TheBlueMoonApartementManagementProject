using System.Security.Cryptography;
using System.Text;

namespace BlueMoonApartementManagementConsole.Infrastructure.Security;

/// <summary>
/// Mã hóa dữ liệu cá nhân trước khi ghi vào CSDL (PBI-030, AC-038, NFR-007).
/// Được gắn vào EF Core bằng ValueConverter trong AppDbContext, nên service và API vẫn làm việc với bản rõ.
/// </summary>
public interface IPersonalDataEncryptor
{
    /// <summary>Mã hóa AES-256-GCM. Kết quả: "v1:" + base64(nonce | bản mã | tag). Mỗi lần gọi cho một kết quả khác.</summary>
    string Protect(string plaintext);

    /// <summary>
    /// Giải mã giá trị do <see cref="Protect"/> tạo ra. Giá trị không có tiền tố "v1:" là bản rõ lưu từ trước khi có mã hóa,
    /// được trả nguyên để PersonalDataBackfill mã hóa lại. Bản mã bị sửa hoặc sai khóa thì ném CryptographicException.
    /// </summary>
    string Unprotect(string stored);

    /// <summary>
    /// HMAC-SHA256 (hex, 64 ký tự) của số giấy tờ đã bỏ khoảng trắng hai đầu và viết hoa.
    /// Dùng để kiểm trùng CCCD, vì bản mã của cùng một số mỗi lần một khác.
    /// </summary>
    string HashIdentity(string identityNumber);

    /// <summary>
    /// HMAC-SHA256 (hex, 64 ký tự) của biển số xe sau khi chuẩn hóa (viết hoa, bỏ khoảng trắng, "-" và "."),
    /// nên mọi cách viết của cùng một biển cho cùng một kết quả, gọi lại trên kết quả cũng không đổi.
    /// Có tiền tố riêng, nên cùng một chuỗi không cho cùng hash với <see cref="HashIdentity"/>.
    /// </summary>
    string HashPlate(string plate);
}
