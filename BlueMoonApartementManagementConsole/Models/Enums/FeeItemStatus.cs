using System.ComponentModel.DataAnnotations;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Models.Enums;

public enum FeeItemStatus
{
    Success,
    NotFound,
    Conflict,
    Invalid,
    FeatureUnavailable
}
