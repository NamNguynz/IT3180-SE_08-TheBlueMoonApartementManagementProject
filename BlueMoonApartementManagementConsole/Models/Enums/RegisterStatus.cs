using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BlueMoonApartementManagementConsole.Models.Enums;

    public enum RegisterStatus 
    {
        Success,
        UsernameTaken,
        InvalidUsername,
        InvalidFullName,
        InvalidPassword,
        InvalidRole
    }
