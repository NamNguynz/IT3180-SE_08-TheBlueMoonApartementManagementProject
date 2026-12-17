
namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Cách đặt đơn giá cho một khoản thu: Chung là một giá cho mọi loại căn hộ,
/// TheoLoai là ba giá riêng theo ApartmentType (khoản tính theo diện tích hoặc khoản thu hộ),
/// BacThang là giá theo từng mức dùng (chỉ khoản thu hộ tính theo chỉ số).
/// </summary>
public enum RateMode { Chung, TheoLoai, BacThang }
