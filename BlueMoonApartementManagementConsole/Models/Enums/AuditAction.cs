
namespace BlueMoonApartementManagementConsole.Models.Enums;

    public enum AuditAction
    {
        LoginSuccess,
        LoginFailed,
        LoginLocked,
        Logout,
        Register,
        ApproveAccount,
        CreateAccount,
        DisableAccount,
        EnableAccount,
        UnlockAccount,
        ResetPassword,
        ChangePassword,
        GrantRole,
        RevokeRole,
        CreateApartmentProfile,
        UpdateApartmentProfile,
        UpdateApartmentStatus,
        CreateHouseholdProfile,
        UpdateHouseholdProfile,
        RecordResidentChange,
        SubmitResidentClaim,
        ApproveResidentClaim,
        RejectResidentClaim,
        CreateFeeItem,
        ChangeRate,
        CreateBillingPeriod,
        RecordPayment,
        RecordDebtReminder,
        CreateBuilding,
        ExportReport
    }
