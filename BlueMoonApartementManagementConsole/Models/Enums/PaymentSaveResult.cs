using System.Data;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Models.Enums;

public enum PaymentSaveResult
{
    Saved,

    /// <summary>Tổng đã nộp cộng lần này vượt số phải thu (thường do người khác vừa ghi), không lưu gì.</summary>
    ExceedsDue,

    /// <summary>Hai transaction cùng ghi cho một hộ, PostgreSQL hủy một bên (lỗi 40001), không lưu gì.</summary>
    Conflict
}
