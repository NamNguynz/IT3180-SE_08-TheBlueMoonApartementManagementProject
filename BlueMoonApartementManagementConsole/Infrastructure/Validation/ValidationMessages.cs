using System.Text.RegularExpressions;

namespace BlueMoonApartementManagementConsole.Infrastructure.Validation;

/// <summary>
/// Chuyển lỗi model binding/DataAnnotations mặc định (tiếng Anh) sang tiếng Việt để API luôn trả
/// {code, message} theo NFR-013 và không lộ thông điệp tiếng Anh (issue #54).
/// </summary>
public static class ValidationMessages
{
    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Alias"] = "Bí danh",
        ["ApartmentId"] = "Căn hộ",
        ["ApartmentType"] = "Loại căn hộ",
        ["Area"] = "Diện tích",
        ["BedroomCount"] = "Số phòng ngủ",
        ["BillingPeriodId"] = "Kỳ thu",
        ["BankAccount"] = "Số tài khoản",
        ["BuildingId"] = "Tòa nhà",
        ["Code"] = "Mã",
        ["Cols"] = "Số cột",
        ["CurrentReading"] = "Chỉ số mới",
        ["Ethnicity"] = "Dân tộc",
        ["FeeCycle"] = "Chu kỳ",
        ["FeeItemIds"] = "Danh sách khoản thu",
        ["FeeScope"] = "Phạm vi",
        ["FeeType"] = "Loại khoản thu",
        ["Floor"] = "Tầng",
        ["FromQty"] = "Mức dùng từ",
        ["FullName"] = "Họ tên",
        ["Gender"] = "Giới tính",
        ["hoGiaDinh"] = "Hộ gia đình",
        ["Hometown"] = "Nguyên quán",
        ["HouseholdId"] = "Hộ gia đình",
        ["HouseholdIds"] = "Danh sách hộ",
        ["HouseholdNumber"] = "Số hộ khẩu",
        ["HouseNumber"] = "Số nhà",
        ["IdentityIssuePlace"] = "Nơi cấp giấy tờ",
        ["IdentityNumber"] = "Số CCCD",
        ["IsActive"] = "Trạng thái sử dụng",
        ["Items"] = "Danh sách khoản thu",
        ["Month"] = "Tháng",
        ["Name"] = "Tên",
        ["Note"] = "Ghi chú",
        ["Notes"] = "Ghi chú",
        ["Occupation"] = "Nghề nghiệp",
        ["PayerName"] = "Người nộp",
        ["Phone"] = "Số điện thoại",
        ["Place"] = "Nơi",
        ["Plate"] = "Biển số",
        ["PlaceOfBirth"] = "Nơi sinh",
        ["PreviousReading"] = "Chỉ số cũ",
        ["PreviousResidence"] = "Nơi cư trú trước",
        ["ProviderId"] = "Nhà cung cấp",
        ["Rate"] = "Đơn giá",
        ["Readings"] = "Danh sách chỉ số",
        ["Reason"] = "Lý do",
        ["Reference"] = "Nội dung chuyển khoản",
        ["Religion"] = "Tôn giáo",
        ["RequiresPlate"] = "Yêu cầu biển số",
        ["Residents"] = "Danh sách nhân khẩu",
        ["Rows"] = "Số hàng",
        ["ServiceProviderId"] = "Nhà cung cấp",
        ["ServiceType"] = "Loại dịch vụ",
        ["SlotId"] = "Chỗ đỗ",
        ["SlotIds"] = "Danh sách chỗ đỗ",
        ["Status"] = "Trạng thái",
        ["Tiers"] = "Các bậc",
        ["ToQty"] = "Mức dùng đến",
        ["Type"] = "Loại",
        ["Unit"] = "Đơn vị tính",
        ["VehicleTypeId"] = "Loại xe",
        ["Workplace"] = "Nơi làm việc",
        ["Year"] = "Năm"
    };

    private static readonly Regex VietnameseChar = new(
        "[àáảãạâầấẩẫậăằắẳẵặèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđ]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Translate(string key, string message)
    {
        var field = key.Split('.').Last();
        var label = Labels.TryGetValue(field, out var name) ? name : "Dữ liệu";

        var index = Regex.Match(key, @"\[(\d+)\]");
        if (index.Success)
            label += $" (mục {int.Parse(index.Groups[1].Value) + 1})";

        // Thông điệp do attribute tự viết bằng tiếng Việt thì giữ nguyên.
        if (message.Length > 0 && VietnameseChar.IsMatch(message))
            return message;

        if (message.Contains("is required", StringComparison.OrdinalIgnoreCase))
            return $"{label} là bắt buộc.";

        var range = Regex.Match(message, @"must be between (?<min>[^ ]+) and (?<max>[^ ]+)",
            RegexOptions.IgnoreCase);
        if (range.Success)
            return $"{label} phải nằm trong khoảng {range.Groups["min"].Value}–{range.Groups["max"].Value}.";

        var minMax = Regex.Match(message,
            @"minimum length of (?<min>\d+) and a maximum length of (?<max>\d+)", RegexOptions.IgnoreCase);
        if (minMax.Success)
            return $"{label} phải từ {minMax.Groups["min"].Value} đến {minMax.Groups["max"].Value} ký tự.";

        var maxLength = Regex.Match(message, @"maximum length of (?<n>\d+)", RegexOptions.IgnoreCase);
        if (maxLength.Success)
            return $"{label} tối đa {maxLength.Groups["n"].Value} ký tự.";

        var minLength = Regex.Match(message, @"minimum length of (?<n>\d+)", RegexOptions.IgnoreCase);
        if (minLength.Success)
            return $"{label} tối thiểu {minLength.Groups["n"].Value} ký tự.";

        // Enum sai, JSON không đọc được, số/ngày sai định dạng...
        return $"{label} không hợp lệ.";
    }
}
