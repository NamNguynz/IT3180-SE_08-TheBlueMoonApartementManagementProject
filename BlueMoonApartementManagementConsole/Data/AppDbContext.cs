namespace BlueMoonApartementManagementConsole.Data;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Reflection.Emit;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Models.Entities;

public class AppDbContext(DbContextOptions<AppDbContext> options, IPersonalDataEncryptor personalData)
    : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<AppUserEntity> Users => Set<AppUserEntity>();
    public DbSet<UserRoleEntity> UserRoles => Set<UserRoleEntity>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ApartmentEntity> Apartments => Set<ApartmentEntity>();
    public DbSet<HouseholdEntity> Households => Set<HouseholdEntity>();
    public DbSet<ResidentEntity> Residents => Set<ResidentEntity>();
    public DbSet<ResidentClaimEntity> ResidentClaims => Set<ResidentClaimEntity>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<ResidentChangeEntity> ResidentChanges => Set<ResidentChangeEntity>();
    public DbSet<FeeItemEntity> FeeItems => Set<FeeItemEntity>();
    public DbSet<FeeRateEntity> FeeRates => Set<FeeRateEntity>();
    public DbSet<FeeTypeRateEntity> FeeTypeRates => Set<FeeTypeRateEntity>();
    public DbSet<FeeTierRateEntity> FeeTierRates => Set<FeeTierRateEntity>();
    public DbSet<FeeApartmentRateEntity> FeeApartmentRates => Set<FeeApartmentRateEntity>();
    public DbSet<ServiceProviderEntity> ServiceProviders => Set<ServiceProviderEntity>();
    public DbSet<UtilityUsageEntity> UtilityUsages => Set<UtilityUsageEntity>();
    public DbSet<BillingPeriodEntity> BillingPeriods => Set<BillingPeriodEntity>();
    public DbSet<BillingPeriodItemEntity> BillingPeriodItems => Set<BillingPeriodItemEntity>();
    public DbSet<BillingPeriodItemTypeRateEntity> BillingPeriodItemTypeRates => Set<BillingPeriodItemTypeRateEntity>();
    public DbSet<BillingPeriodItemTierEntity> BillingPeriodItemTiers => Set<BillingPeriodItemTierEntity>();
    public DbSet<ReceivableEntity> Receivables => Set<ReceivableEntity>();
    public DbSet<PaymentEntity> Payments => Set<PaymentEntity>();
    public DbSet<DebtReminderEntity> DebtReminders => Set<DebtReminderEntity>();
    public DbSet<BuildingEntity> Buildings => Set<BuildingEntity>();
    public DbSet<MaintenanceExpenseEntity> MaintenanceExpenses => Set<MaintenanceExpenseEntity>();
    public DbSet<ApartmentOwnershipEntity> ApartmentOwnerships => Set<ApartmentOwnershipEntity>();
    public DbSet<VehicleTypeEntity> VehicleTypes => Set<VehicleTypeEntity>();
    public DbSet<ParkingZoneEntity> ParkingZones => Set<ParkingZoneEntity>();
    public DbSet<ParkingSlotEntity> ParkingSlots => Set<ParkingSlotEntity>();
    public DbSet<VehicleEntity> Vehicles => Set<VehicleEntity>();
    public DbSet<NotificationEntity> Notifications => Set<NotificationEntity>();
    public DbSet<NotificationReadEntity> NotificationReads => Set<NotificationReadEntity>();
    public DbSet<ComplaintEntity> Complaints => Set<ComplaintEntity>();
    public DbSet<VoteCampaignEntity> VoteCampaigns => Set<VoteCampaignEntity>();
    public DbSet<VoteOptionEntity> VoteOptions => Set<VoteOptionEntity>();
    public DbSet<BallotEntity> Ballots => Set<BallotEntity>();
    public DbSet<FacilityItemEntity> FacilityItems => Set<FacilityItemEntity>();
    public DbSet<MaintenanceTaskEntity> MaintenanceTasks => Set<MaintenanceTaskEntity>();
    public DbSet<ContributionCampaignEntity> ContributionCampaigns => Set<ContributionCampaignEntity>();
    public DbSet<ContributionEntity> Contributions => Set<ContributionEntity>();
    public DbSet<PaymentIntentEntity> PaymentIntents => Set<PaymentIntentEntity>();
    public DbSet<BankTransactionEntity> BankTransactions => Set<BankTransactionEntity>();
    public DbSet<FeeNoticeEntity> FeeNotices => Set<FeeNoticeEntity>();

    /// <summary>Đọc giá trị nhật ký cũ/lạ thành Unknown thay vì ném lỗi (không dùng out var được trong expression tree).</summary>
    private static AuditAction ParseAuditAction(string stored) =>
        Enum.TryParse<AuditAction>(stored, out var action) ? action : AuditAction.Unknown;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Key ring của DataProtection lưu trong DB để dùng chung giữa các instance (Vercel/Render nhiều container).
        modelBuilder.Entity<DataProtectionKey>(e =>
        {
            e.ToTable("data_protection_keys");
            e.HasKey(k => k.Id);
        });

        modelBuilder.Entity<AppUserEntity>(e =>
        {
            e.ToTable("users");
            e.HasKey(u => u.Id);

            e.Property(u => u.Username).HasMaxLength(50).IsRequired();
            e.HasIndex(u => u.Username).IsUnique();

            e.Property(u => u.PasswordHash).HasMaxLength(255).IsRequired();

            e.Property(u => u.FullName).HasMaxLength(100).IsRequired()
             .HasDefaultValueSql("''");

            e.Property(u => u.Role)
             .HasConversion<string>()
             .HasMaxLength(20);

            e.Property(u => u.Status)
             .HasConversion<string>()
             .HasMaxLength(20);

            e.HasOne<AppUserEntity>()
             .WithMany()
             .HasForeignKey(u => u.ApprovedById)
             .OnDelete(DeleteBehavior.SetNull);

            e.HasOne<AppUserEntity>()
             .WithMany()
             .HasForeignKey(u => u.GrantedById)
             .OnDelete(DeleteBehavior.Restrict);   // không xóa cha khi còn con

            e.HasIndex(u => u.GrantedById);

            e.Property(u => u.MustChangePassword).HasDefaultValue(false);

            // Tài khoản đã có trước migration được DB tự cấp mã ngẫu nhiên (PostgreSQL 13+)
            e.Property(u => u.SecurityStamp).HasMaxLength(64).IsRequired()
             .HasDefaultValueSql("gen_random_uuid()::text");

            e.HasMany(u => u.Roles)
             .WithOne(r => r.User)
             .HasForeignKey(r => r.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserRoleEntity>(e =>
        {
            e.ToTable("user_roles");
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).UseIdentityByDefaultColumn();

            e.Property(r => r.Role).HasConversion<string>().HasMaxLength(20).IsRequired();

            // Mỗi tài khoản chỉ có tối đa một dòng cho mỗi vai trò
            e.HasIndex(r => new { r.UserId, r.Role }).IsUnique();

            e.HasOne<AppUserEntity>()
             .WithMany()
             .HasForeignKey(r => r.GrantedById)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs");
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).UseIdentityByDefaultColumn();

            e.Property(a => a.OccurredAt).IsRequired();
            e.Property(a => a.Username).HasMaxLength(50).IsRequired();
            e.Property(a => a.Action)
             // Đọc khoan dung: nhật ký cũ có thể chứa giá trị enum đã bị đổi tên/bỏ; không được làm sập trang.
             .HasConversion(
                 value => value.ToString(),
                 stored => ParseAuditAction(stored))
             .HasMaxLength(30);
            e.Property(a => a.Target).HasMaxLength(100);
            e.Property(a => a.Detail).HasMaxLength(500);

            e.HasIndex(a => a.OccurredAt);
            e.HasIndex(a => a.Username);
        });

        modelBuilder.Entity<BuildingEntity>(e =>
        {
            e.ToTable("buildings");
            e.HasKey(b => b.Id);
            e.Property(b => b.Id).UseIdentityByDefaultColumn();
            e.Property(b => b.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(b => b.Name).IsUnique();
            e.Property(b => b.CreatedAt).IsRequired();
        });

        modelBuilder.Entity<ApartmentEntity>(e =>
        {
            e.ToTable("apartments", t =>
            {
                t.HasCheckConstraint("ck_apartments_type", "\"Type\" IN ('CanHo','Kiot','Penthouse')");
                t.HasCheckConstraint("ck_apartments_status",
                    "\"Status\" IN ('DangChoThue','DaChoThue','DangSuaChua')");
            });
            e.HasKey(a => a.Id);
            e.Property(a => a.Code).HasMaxLength(30).IsRequired();
            e.Property(a => a.BuildingId).IsRequired();
            e.HasIndex(a => a.BuildingId);
            e.HasOne(a => a.Building).WithMany(b => b.Apartments)
             .HasForeignKey(a => a.BuildingId)
             .OnDelete(DeleteBehavior.Restrict);   // không xóa tòa nhà khi còn căn hộ
            // Căn hộ có trước khi thêm loại hình nhận mặc định CanHo (căn hộ ở)
            e.Property(a => a.Type).HasConversion<string>().HasMaxLength(20)
             .HasDefaultValue(ApartmentType.CanHo);
            e.Property(a => a.Area).HasPrecision(10, 2);
            // Trạng thái lưu dạng tên enum; giá trị cũ (tiếng Việt) được conversion trong migration
            e.Property(a => a.Status).HasConversion<string>().HasMaxLength(30).IsRequired()
             .HasDefaultValue(ApartmentStatus.DangChoThue);
            e.Property(a => a.Notes).HasMaxLength(500);
            e.HasIndex(a => a.Code).IsUnique();
        });

        modelBuilder.Entity<HouseholdEntity>(e =>
        {
            e.ToTable("households");
            e.HasKey(h => h.Id);
            e.Property(h => h.HouseholdNumber).HasMaxLength(30).IsRequired();
            e.Property(h => h.HeadName).HasMaxLength(100).IsRequired();
            e.Property(h => h.HouseNumber).HasMaxLength(30).IsRequired();
            e.HasIndex(h => h.HouseholdNumber).IsUnique();
            e.HasIndex(h => h.ApartmentId).IsUnique();
            e.HasOne(h => h.Apartment)
                .WithOne(a => a.Household)
                .HasForeignKey<HouseholdEntity>(h => h.ApartmentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // PBI-030 (AC-038, NFR-007): dữ liệu cá nhân được mã hóa khi ghi, giải mã khi đọc.
        // Trường nhạy cảm thêm sau này (vd số điện thoại, số tài khoản) cũng gắn converter này.
        // Cột mã hóa để kiểu text vì bản mã dài hơn bản rõ; độ dài bản rõ do [StringLength] ở DTO kiểm.
        // Lưu ý: EF Core dựng model một lần cho mỗi loại DbContext rồi dùng lại, nên converter giữ encryptor
        // của lần dựng đầu. Mọi AppDbContext trong cùng tiến trình phải dùng cùng khóa (test dùng chung một khóa).
        var encryptor = personalData;
        // EF không đưa null qua converter (null vẫn lưu là NULL), nên dùng ! ở đây là an toàn
        var encrypted = new ValueConverter<string?, string?>(v => encryptor.Protect(v!), v => encryptor.Unprotect(v!));

        modelBuilder.Entity<ResidentEntity>(e =>
        {
            e.ToTable("residents", t =>
            {
                t.HasCheckConstraint("ck_residents_residence_status",
                    "\"ResidenceStatus\" IN ('ThuongTru','TamTru','TamVang','DaChuyenDi')");
                t.HasCheckConstraint("ck_residents_relationship",
                    "\"Relationship\" IN ('ChuHo','VoChong','Con','ChaMe','AnhChiEm','OngBa','Chau','Khac')");
            });
            e.HasKey(r => r.Id);
            e.Property(r => r.FullName).HasMaxLength(100).IsRequired();
            e.Property(r => r.Alias).HasMaxLength(100);
            e.Property(r => r.Gender).HasMaxLength(20).IsRequired();
            e.Property(r => r.PlaceOfBirth).HasMaxLength(100);
            e.Property(r => r.Hometown).HasMaxLength(100);
            e.Property(r => r.Ethnicity).HasColumnType("text").HasConversion(encrypted);
            e.Property(r => r.Religion).HasColumnType("text").HasConversion(encrypted);
            e.Property(r => r.Occupation).HasMaxLength(100);
            e.Property(r => r.Workplace).HasMaxLength(150);
            e.Property(r => r.IdentityNumber).HasColumnType("text").HasConversion(encrypted);
            e.Property(r => r.IdentityIssuePlace).HasColumnType("text").HasConversion(encrypted);
            e.Property(r => r.PreviousResidence).HasColumnType("text").HasConversion(encrypted);
            // SĐT/email liên hệ cũng là dữ liệu cá nhân: lưu mã hóa như các trường trên.
            e.Property(r => r.PhoneNumber).HasColumnType("text").HasConversion(encrypted);
            e.Property(r => r.Email).HasColumnType("text").HasConversion(encrypted);
            e.Property(r => r.Notes).HasMaxLength(500);
            // PBI-007: nhân khẩu có trước khi thêm tình trạng cư trú nhận mặc định ThuongTru
            e.Property(r => r.ResidenceStatus).HasConversion<string>().HasMaxLength(20)
             .HasDefaultValue(ResidenceStatus.ThuongTru);
            e.Property(r => r.Relationship).HasConversion<string>().HasMaxLength(20)
             .HasDefaultValue(ResidentRelationship.Khac);
            // Bản mã của cùng một số CCCD mỗi lần một khác, nên unique đặt trên hash (SaveChanges tự tính)
            e.Property(r => r.IdentityNumberHash).HasMaxLength(64);
            e.HasIndex(r => r.IdentityNumberHash).IsUnique()
                .HasFilter("\"IdentityNumberHash\" IS NOT NULL");
            // Một tài khoản chỉ gắn một nhân khẩu; tài khoản bị xóa thì nhân khẩu về chưa liên kết.
            e.HasIndex(r => r.UserId).IsUnique().HasFilter("\"UserId\" IS NOT NULL");
            e.HasOne<AppUserEntity>().WithMany()
             .HasForeignKey(r => r.UserId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(r => r.Household)
                .WithMany(h => h.Residents)
                .HasForeignKey(r => r.HouseholdId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ResidentClaimEntity>(e =>
        {
            e.ToTable("resident_claims", t =>
            {
                t.HasCheckConstraint("ck_resident_claims_kind", "\"Kind\" IN ('LienKet','TaoMoi')");
                t.HasCheckConstraint("ck_resident_claims_status", "\"Status\" IN ('ChoDuyet','ChapNhan','TuChoi')");
            });
            e.HasKey(c => c.Id);
            e.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(c => c.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(c => c.ProposedFullName).HasMaxLength(100).IsRequired();
            e.Property(c => c.ProposedHouseholdNumber).HasMaxLength(30).IsRequired();
            e.Property(c => c.ProposedDateOfBirth).HasColumnType("timestamp with time zone");
            e.Property(c => c.Note).HasMaxLength(500);
            e.Property(c => c.ReviewNote).HasMaxLength(500);
            // Mỗi tài khoản chỉ có một yêu cầu đang chờ duyệt.
            e.HasIndex(c => c.UserId).IsUnique().HasFilter("\"Status\" = 'ChoDuyet'");
            e.HasIndex(c => c.ResidentId);
            e.HasIndex(c => c.HouseholdId);
            e.HasOne(c => c.User).WithMany()
             .HasForeignKey(c => c.UserId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Resident).WithMany()
             .HasForeignKey(c => c.ResidentId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Household).WithMany()
             .HasForeignKey(c => c.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.ReviewedBy).WithMany()
             .HasForeignKey(c => c.ReviewedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-007: lịch sử biến động nhân khẩu, chỉ thêm dòng mới, không sửa/xóa
        modelBuilder.Entity<ResidentChangeEntity>(e =>
        {
            e.ToTable("resident_changes", t =>
            {
                t.HasCheckConstraint("ck_resident_changes_type",
                    "\"Type\" IN ('ChuyenDen','TamTru','TamVang','TroVe','ChuyenDi')");
                t.HasCheckConstraint("ck_resident_changes_period", "\"ToDate\" IS NULL OR \"ToDate\" > \"FromDate\"");
            });
            e.HasKey(c => c.Id);
            e.Property(c => c.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.FromDate).HasColumnType("date").IsRequired();
            e.Property(c => c.ToDate).HasColumnType("date");
            // Nơi đi/đến là dữ liệu cá nhân, mã hóa như PreviousResidence (PBI-030)
            e.Property(c => c.Place).HasColumnType("text").HasConversion(encrypted);
            e.Property(c => c.Reason).HasMaxLength(500);
            e.Property(c => c.RecordedAt).IsRequired();
            e.HasIndex(c => new { c.HouseholdId, c.FromDate });
            e.HasIndex(c => c.ResidentId);
            e.HasOne<HouseholdEntity>().WithMany()
             .HasForeignKey(c => c.HouseholdId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.Resident).WithMany()
             .HasForeignKey(c => c.ResidentId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.RecordedBy).WithMany()
             .HasForeignKey(c => c.RecordedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FeeItemEntity>(e =>
        {
            e.ToTable("fee_items", t =>
            {
                t.HasCheckConstraint("ck_fee_items_fee_type", "\"FeeType\" IN ('BatBuoc','TuNguyen','BaoTriRieng','ThuHo')");
                t.HasCheckConstraint("ck_fee_items_fee_scope", "\"FeeScope\" IN ('Chung','ChiDinh')");
                t.HasCheckConstraint("ck_fee_items_fee_cycle", "\"FeeCycle\" IN ('MotLan','Thang','Nam')");
                t.HasCheckConstraint("ck_fee_items_calculation_basis", "\"CalculationBasis\" IN ('DienTich','NhanKhau','Ho','CoDinh','PhuongTien','ChiSo')");
                // IS NOT DISTINCT FROM: dòng có CalculationBasis NULL cũng không được gắn loại xe
                t.HasCheckConstraint("ck_fee_items_vehicle_type",
                    "(\"CalculationBasis\" IS NOT DISTINCT FROM 'PhuongTien') = (\"VehicleTypeId\" IS NOT NULL)");
                t.HasCheckConstraint("ck_fee_items_vehicle_fee",
                    "\"VehicleTypeId\" IS NULL OR (\"FeeType\" = 'BatBuoc' AND \"FeeScope\" = 'Chung' AND \"FeeCycle\" = 'Thang' AND \"RateMode\" = 'Chung')");
                t.HasCheckConstraint("ck_fee_items_rate_mode", "\"RateMode\" IN ('Chung','TheoLoai','BacThang')");
                // Khoản thu hộ (PBI-040): gắn đúng một nhà cung cấp, toàn chung cư, hàng tháng, tính theo chỉ số hoặc theo hộ
                t.HasCheckConstraint("ck_fee_items_service_provider",
                    "(\"FeeType\" = 'ThuHo') = (\"ServiceProviderId\" IS NOT NULL)");
                t.HasCheckConstraint("ck_fee_items_utility_fee",
                    "\"FeeType\" <> 'ThuHo' OR (\"FeeScope\" = 'Chung' AND \"FeeCycle\" = 'Thang' " +
                    "AND \"CalculationBasis\" IS NOT NULL AND \"CalculationBasis\" IN ('ChiSo','Ho'))");
                t.HasCheckConstraint("ck_fee_items_meter_basis",
                    "\"CalculationBasis\" IS DISTINCT FROM 'ChiSo' OR \"FeeType\" = 'ThuHo'");
                t.HasCheckConstraint("ck_fee_items_tier_mode",
                    "\"RateMode\" <> 'BacThang' OR \"CalculationBasis\" IS NOT DISTINCT FROM 'ChiSo'");
                t.HasCheckConstraint("ck_fee_items_type_mode",
                    "\"RateMode\" <> 'TheoLoai' OR \"CalculationBasis\" IS NOT DISTINCT FROM 'DienTich' OR \"FeeType\" = 'ThuHo'");
            });
            e.HasKey(f => f.Id);
            e.Property(f => f.Code).HasMaxLength(30).IsRequired();
            e.HasIndex(f => f.Code).IsUnique();
            e.Property(f => f.Name).HasMaxLength(100).IsRequired();
            e.Property(f => f.FeeType).HasConversion<string>().HasMaxLength(20);
            e.Property(f => f.FeeScope).HasConversion<string>().HasMaxLength(20);
            e.Property(f => f.FeeCycle).HasConversion<string>().HasMaxLength(20);
            e.Property(f => f.CalculationBasis).HasConversion<string>().HasMaxLength(20);
            e.Property(f => f.RateMode).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(f => f.Unit).HasMaxLength(20);
            e.Property(f => f.Note).HasMaxLength(500);
            e.Property(f => f.EffectiveFrom).HasColumnType("date");
            e.Property(f => f.EffectiveTo).HasColumnType("date");
            e.HasOne<AppUserEntity>().WithMany()
             .HasForeignKey(f => f.CreatedById)
             .OnDelete(DeleteBehavior.Restrict);
            // Mỗi loại xe một khoản thu, để một xe không bị tính tiền hai lần
            e.HasIndex(f => f.VehicleTypeId).IsUnique().HasFilter("\"VehicleTypeId\" IS NOT NULL");
            e.HasOne(f => f.VehicleType).WithMany()
             .HasForeignKey(f => f.VehicleTypeId)
             .OnDelete(DeleteBehavior.Restrict);
            // Mỗi nhà cung cấp một khoản thu hộ
            e.HasIndex(f => f.ServiceProviderId).IsUnique().HasFilter("\"ServiceProviderId\" IS NOT NULL");
            e.HasOne(f => f.ServiceProvider).WithMany()
             .HasForeignKey(f => f.ServiceProviderId)
             .OnDelete(DeleteBehavior.Restrict);
            // Quỹ bảo trì có thể theo một tòa hoặc toàn chung cư (BuildingId null)
            e.HasIndex(f => f.BuildingId);
            e.HasOne(f => f.Building).WithMany()
             .HasForeignKey(f => f.BuildingId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        // Quỹ bảo trì riêng: phiếu chi gắn tòa nhà (null = toàn chung cư) và người ghi.
        modelBuilder.Entity<MaintenanceExpenseEntity>(e =>
        {
            e.ToTable("maintenance_expenses", t =>
                t.HasCheckConstraint("ck_maintenance_expenses_amount", "\"Amount\" > 0"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.SpentAt).HasColumnType("date").IsRequired();
            e.Property(x => x.Description).HasMaxLength(500).IsRequired();
            e.Property(x => x.VendorName).HasMaxLength(150);
            e.Property(x => x.ProofImagePath).HasMaxLength(200);
            e.HasIndex(x => x.BuildingId);
            e.HasIndex(x => x.SpentAt);
            e.HasOne(x => x.Building).WithMany()
             .HasForeignKey(x => x.BuildingId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RecordedBy).WithMany()
             .HasForeignKey(x => x.RecordedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // Sở hữu/thuê căn hộ tách khỏi hộ khẩu nơi ở: một người có thể ở hộ này và sở hữu nhiều căn khác.
        modelBuilder.Entity<ApartmentOwnershipEntity>(e =>
        {
            e.ToTable("apartment_ownerships", t =>
            {
                t.HasCheckConstraint("ck_apartment_ownerships_role", "\"Role\" IN ('ChuSoHuu','NguoiThue')");
                t.HasCheckConstraint("ck_apartment_ownerships_period",
                    "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.FromDate).HasColumnType("date").IsRequired();
            e.Property(x => x.ToDate).HasColumnType("date");
            // Mỗi người chỉ có một quyền đang hiệu lực trên một căn.
            e.HasIndex(x => new { x.ApartmentId, x.ResidentId }).IsUnique().HasFilter("\"ToDate\" IS NULL");
            e.HasIndex(x => x.ResidentId);
            e.HasOne(x => x.Apartment).WithMany()
             .HasForeignKey(x => x.ApartmentId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Resident).WithMany()
             .HasForeignKey(x => x.ResidentId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.CreatedBy).WithMany()
             .HasForeignKey(x => x.CreatedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-040: nhà cung cấp điện, nước, internet. Số tài khoản lưu bản mã (G6-7), không có cột băm.
        modelBuilder.Entity<ServiceProviderEntity>(e =>
        {
            e.ToTable("service_providers", t =>
                t.HasCheckConstraint("ck_service_providers_type", "\"ServiceType\" IN ('Dien','Nuoc','Internet')"));
            e.HasKey(p => p.Id);
            e.Property(p => p.Name).HasMaxLength(100).IsRequired();
            e.Property(p => p.ServiceType).HasConversion<string>().HasMaxLength(20);
            e.Property(p => p.Phone).HasMaxLength(20);
            e.Property(p => p.BankAccount).HasColumnType("text").HasConversion(encrypted);
            e.Property(p => p.Unit).HasMaxLength(20).IsRequired();
            e.HasIndex(p => new { p.ServiceType, p.Name }).IsUnique();
        });

        // PBI-040: chỉ số công tơ theo tháng tiêu thụ. Mỗi (hộ, nhà cung cấp, tháng) một bản ghi.
        modelBuilder.Entity<UtilityUsageEntity>(e =>
        {
            e.ToTable("utility_usages", t =>
            {
                t.HasCheckConstraint("ck_utility_usages_month", "\"Month\" BETWEEN 1 AND 12");
                t.HasCheckConstraint("ck_utility_usages_reading",
                    "\"PreviousReading\" >= 0 AND \"CurrentReading\" >= \"PreviousReading\"");
            });
            e.HasKey(u => u.Id);
            e.Ignore(u => u.Consumption);
            // Vừa khớp cột Quantity của dòng phải thu (10, 2), nên lượng dùng không bao giờ tràn
            e.Property(u => u.PreviousReading).HasPrecision(10, 2);
            e.Property(u => u.CurrentReading).HasPrecision(10, 2);
            e.HasIndex(u => new { u.HouseholdId, u.ServiceProviderId, u.Year, u.Month }).IsUnique();
            e.HasIndex(u => new { u.ServiceProviderId, u.Year, u.Month });
            e.HasOne(u => u.Household).WithMany()
             .HasForeignKey(u => u.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(u => u.ServiceProvider).WithMany()
             .HasForeignKey(u => u.ServiceProviderId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(u => u.RecordedBy).WithMany()
             .HasForeignKey(u => u.RecordedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FeeTierRateEntity>(e =>
        {
            e.ToTable("fee_tier_rates", t =>
            {
                t.HasCheckConstraint("ck_fee_tier_rates_rate", "\"Rate\" >= 0");
                t.HasCheckConstraint("ck_fee_tier_rates_range",
                    "\"FromQty\" >= 0 AND (\"ToQty\" IS NULL OR \"ToQty\" > \"FromQty\")");
                t.HasCheckConstraint("ck_fee_tier_rates_period", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" > \"EffectiveFrom\"");
            });
            e.HasKey(r => r.Id);
            e.Property(r => r.FromQty).HasPrecision(18, 2);
            e.Property(r => r.ToQty).HasPrecision(18, 2);
            e.Property(r => r.Rate).HasPrecision(18, 2);
            e.Property(r => r.EffectiveFrom).HasColumnType("date").IsRequired();
            e.Property(r => r.EffectiveTo).HasColumnType("date");
            // Một bảng bậc là các dòng cùng ngày hiệu lực, mỗi bậc bắt đầu ở một mức khác nhau
            e.HasIndex(r => new { r.FeeItemId, r.EffectiveFrom, r.FromQty }).IsUnique();
            e.HasOne(r => r.FeeItem).WithMany(f => f.TierRates)
             .HasForeignKey(r => r.FeeItemId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FeeApartmentRateEntity>(e =>
        {
            e.ToTable("fee_apartment_rates", t =>
            {
                t.HasCheckConstraint("ck_fee_apartment_rates_rate", "\"Rate\" >= 0");
                t.HasCheckConstraint("ck_fee_apartment_rates_period", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" > \"EffectiveFrom\"");
            });
            e.HasKey(r => r.Id);
            e.Property(r => r.Rate).HasPrecision(18, 2);
            e.Property(r => r.EffectiveFrom).HasColumnType("date").IsRequired();
            e.Property(r => r.EffectiveTo).HasColumnType("date");
            e.HasIndex(r => new { r.FeeItemId, r.ApartmentId, r.EffectiveFrom }).IsUnique();
            e.HasOne(r => r.FeeItem).WithMany(f => f.ApartmentRates)
             .HasForeignKey(r => r.FeeItemId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.Apartment).WithMany()
             .HasForeignKey(r => r.ApartmentId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FeeRateEntity>(e =>
        {
            e.ToTable("fee_rates", t =>
            {
                t.HasCheckConstraint("ck_fee_rates_rate", "\"Rate\" >= 0");
                t.HasCheckConstraint("ck_fee_rates_period", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" > \"EffectiveFrom\"");
            });
            e.HasKey(r => r.Id);
            e.Property(r => r.Rate).HasPrecision(18, 2);
            e.Property(r => r.EffectiveFrom).HasColumnType("date").IsRequired();
            e.Property(r => r.EffectiveTo).HasColumnType("date");
            // One rate starts per fee item per day.
            e.HasIndex(r => new { r.FeeItemId, r.EffectiveFrom }).IsUnique();
            e.HasOne(r => r.FeeItem).WithMany(f => f.Rates)
             .HasForeignKey(r => r.FeeItemId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FeeTypeRateEntity>(e =>
        {
            e.ToTable("fee_type_rates", t =>
            {
                t.HasCheckConstraint("ck_fee_type_rates_rate", "\"Rate\" >= 0");
                t.HasCheckConstraint("ck_fee_type_rates_period", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" > \"EffectiveFrom\"");
                t.HasCheckConstraint("ck_fee_type_rates_apartment_type", "\"ApartmentType\" IN ('CanHo','Kiot','Penthouse')");
            });
            e.HasKey(r => r.Id);
            e.Property(r => r.ApartmentType).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(r => r.Rate).HasPrecision(18, 2);
            e.Property(r => r.EffectiveFrom).HasColumnType("date").IsRequired();
            e.Property(r => r.EffectiveTo).HasColumnType("date");
            // Một giá theo loại căn hộ bắt đầu mỗi ngày cho mỗi khoản thu.
            e.HasIndex(r => new { r.FeeItemId, r.ApartmentType, r.EffectiveFrom }).IsUnique();
            e.HasOne(r => r.FeeItem).WithMany(f => f.TypeRates)
             .HasForeignKey(r => r.FeeItemId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-014: kỳ thu và bảng kê phải thu. Đã lập thì không sửa, không xóa (căn cứ thu tiền, công nợ),
        // nên khóa ngoại tới khoản thu, đơn giá, hộ, người lập đều Restrict.
        modelBuilder.Entity<BillingPeriodEntity>(e =>
        {
            e.ToTable("billing_periods", t =>
            {
                t.HasCheckConstraint("ck_billing_periods_month", "\"Month\" BETWEEN 1 AND 12");
                t.HasCheckConstraint("ck_billing_periods_due_date", "\"DueDate\" >= \"ChargeDate\"");
                t.HasCheckConstraint("ck_billing_periods_kind", "\"Kind\" IN ('PhiChungCu','ThuHo')");
            });
            e.HasKey(p => p.Id);
            e.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(p => p.ChargeDate).HasColumnType("date").IsRequired();
            e.Property(p => p.DueDate).HasColumnType("date").IsRequired();
            e.Property(p => p.Note).HasMaxLength(500);
            // Một tháng có tối đa một kỳ mỗi loại: các khoản phát sinh sau đó được bổ sung vào kỳ cùng loại có sẵn,
            // để báo cáo thu/công nợ tổng hợp được cả tháng (xem BillingPeriodService.CreateAsync).
            e.HasIndex(p => new { p.Year, p.Month, p.Kind }).IsUnique();
            e.HasOne(p => p.CreatedBy).WithMany()
             .HasForeignKey(p => p.CreatedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingPeriodItemEntity>(e =>
        {
            e.ToTable("billing_period_items", t =>
            {
                t.HasCheckConstraint("ck_billing_period_items_rate", "\"Rate\" >= 0");
                t.HasCheckConstraint("ck_billing_period_items_rate_mode", "\"RateMode\" IN ('Chung','TheoLoai','BacThang')");
            });
            e.HasKey(i => i.Id);
            e.Property(i => i.RateMode).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(i => i.Rate).HasPrecision(18, 2);
            // Một khoản thu chỉ xuất hiện một lần trong một kỳ
            e.HasIndex(i => new { i.BillingPeriodId, i.FeeItemId }).IsUnique();
            e.HasOne(i => i.BillingPeriod).WithMany(p => p.Items)
             .HasForeignKey(i => i.BillingPeriodId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(i => i.FeeItem).WithMany()
             .HasForeignKey(i => i.FeeItemId)
             .OnDelete(DeleteBehavior.Restrict);
            // Chế độ TheoLoai không có một dòng đơn giá chung để trỏ tới
            e.HasOne(i => i.FeeRate).WithMany()
             .HasForeignKey(i => i.FeeRateId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingPeriodItemTierEntity>(e =>
        {
            e.ToTable("billing_period_item_tiers", t =>
            {
                t.HasCheckConstraint("ck_billing_period_item_tiers_rate", "\"Rate\" >= 0");
                t.HasCheckConstraint("ck_billing_period_item_tiers_range",
                    "\"FromQty\" >= 0 AND (\"ToQty\" IS NULL OR \"ToQty\" > \"FromQty\")");
            });
            e.HasKey(t => t.Id);
            e.Property(t => t.FromQty).HasPrecision(18, 2);
            e.Property(t => t.ToQty).HasPrecision(18, 2);
            e.Property(t => t.Rate).HasPrecision(18, 2);
            e.HasIndex(t => new { t.BillingPeriodItemId, t.FromQty }).IsUnique();
            e.HasOne(t => t.BillingPeriodItem).WithMany(i => i.Tiers)
             .HasForeignKey(t => t.BillingPeriodItemId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(t => t.FeeTierRate).WithMany()
             .HasForeignKey(t => t.FeeTierRateId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingPeriodItemTypeRateEntity>(e =>
        {
            e.ToTable("billing_period_item_type_rates", t =>
            {
                t.HasCheckConstraint("ck_bp_item_type_rates_rate", "\"Rate\" >= 0");
                t.HasCheckConstraint("ck_bp_item_type_rates_apartment_type", "\"ApartmentType\" IN ('CanHo','Kiot','Penthouse')");
            });
            e.HasKey(r => r.Id);
            e.Property(r => r.ApartmentType).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(r => r.Rate).HasPrecision(18, 2);
            e.Property(r => r.EffectiveFrom).HasColumnType("date").IsRequired();
            // Mỗi loại căn hộ chỉ có một giá đã chụp cho một khoản thu trong kỳ
            e.HasIndex(r => new { r.BillingPeriodItemId, r.ApartmentType }).IsUnique();
            e.HasOne(r => r.BillingPeriodItem).WithMany(i => i.TypeRates)
             .HasForeignKey(r => r.BillingPeriodItemId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.FeeTypeRate).WithMany()
             .HasForeignKey(r => r.FeeTypeRateId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ReceivableEntity>(e =>
        {
            e.ToTable("receivables", t =>
            {
                t.HasCheckConstraint("ck_receivables_quantity", "\"Quantity\" > 0");
                t.HasCheckConstraint("ck_receivables_rate", "\"Rate\" >= 0");
                t.HasCheckConstraint("ck_receivables_amount", "\"Amount\" >= 0");
                t.HasCheckConstraint("ck_receivables_rate_source", "\"RateSource\" IN ('Chung','TheoLoai','BacThang','GiaRieng')");
            });
            e.HasKey(r => r.Id);
            e.Property(r => r.RateSource).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(r => r.Quantity).HasPrecision(10, 2);
            e.Property(r => r.Rate).HasPrecision(18, 2);
            e.Property(r => r.Amount).HasPrecision(18, 2);
            // Một hộ chỉ có một dòng phải thu cho mỗi khoản trong kỳ
            e.HasIndex(r => new { r.BillingPeriodItemId, r.HouseholdId }).IsUnique();
            e.HasIndex(r => r.HouseholdId);
            e.HasOne(r => r.BillingPeriodItem).WithMany(i => i.Receivables)
             .HasForeignKey(r => r.BillingPeriodItemId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.Household).WithMany()
             .HasForeignKey(r => r.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-016: các lần nộp tiền. Không sửa, không xóa; chặn ở DB cả số tiền, phương thức
        // và quy tắc chuyển khoản phải có căn cứ đối chiếu (OBS-002, OBS-003).
        modelBuilder.Entity<PaymentEntity>(e =>
        {
            e.ToTable("payments", t =>
            {
                t.HasCheckConstraint("ck_payments_amount", "\"Amount\" > 0");
                t.HasCheckConstraint("ck_payments_method", "\"Method\" IN ('TienMat','ChuyenKhoan')");
                t.HasCheckConstraint("ck_payments_transfer_reference",
                    "\"Method\" <> 'ChuyenKhoan' OR \"Reference\" IS NOT NULL");
            });
            e.HasKey(p => p.Id);
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.Property(p => p.Method).HasConversion<string>().HasMaxLength(20);
            e.Property(p => p.Reference).HasMaxLength(200);
            e.Property(p => p.PayerName).HasMaxLength(100);
            e.Property(p => p.Note).HasMaxLength(500);
            // Chỉ lưu tên file ngẫu nhiên do hệ thống tạo; null ở dữ liệu cũ trước khi yêu cầu ảnh minh chứng
            e.Property(p => p.ProofImagePath).HasMaxLength(260);
            // Tổng đã nộp của một hộ trong kỳ được đọc mỗi lần ghi (transaction Serializable dựa vào index này)
            e.HasIndex(p => new { p.BillingPeriodId, p.HouseholdId });
            e.HasOne(p => p.BillingPeriod).WithMany()
             .HasForeignKey(p => p.BillingPeriodId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(p => p.Household).WithMany()
             .HasForeignKey(p => p.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(p => p.RecordedBy).WithMany()
             .HasForeignKey(p => p.RecordedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-012: đợt đóng góp tự nguyện, không sinh khoản phải thu; tạo xong không sửa, không xóa
        modelBuilder.Entity<ContributionCampaignEntity>(e =>
        {
            e.ToTable("contribution_campaigns", t =>
            {
                t.HasCheckConstraint("ck_contribution_campaigns_dates", "\"EndDate\" >= \"StartDate\"");
                t.HasCheckConstraint("ck_contribution_campaigns_target",
                    "\"TargetAmount\" IS NULL OR \"TargetAmount\" > 0");
            });
            e.HasKey(c => c.Id);
            e.Property(c => c.Name).HasMaxLength(200).IsRequired();
            e.Property(c => c.Description).HasMaxLength(1000);
            e.Property(c => c.TargetAmount).HasPrecision(18, 2);
            e.HasIndex(c => c.Name).IsUnique();
            e.HasOne(c => c.CreatedBy).WithMany()
             .HasForeignKey(c => c.CreatedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-012: từng lần hộ đóng góp, chỉ thêm, không sửa, không xóa (như lần nộp tiền)
        modelBuilder.Entity<ContributionEntity>(e =>
        {
            e.ToTable("contributions", t =>
            {
                t.HasCheckConstraint("ck_contributions_amount", "\"Amount\" > 0");
                t.HasCheckConstraint("ck_contributions_method", "\"Method\" IN ('TienMat','ChuyenKhoan')");
                t.HasCheckConstraint("ck_contributions_transfer_reference",
                    "\"Method\" <> 'ChuyenKhoan' OR \"Reference\" IS NOT NULL");
            });
            e.HasKey(c => c.Id);
            e.Property(c => c.Amount).HasPrecision(18, 2);
            e.Property(c => c.Method).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.Reference).HasMaxLength(200);
            e.Property(c => c.ContributorName).HasMaxLength(100);
            e.Property(c => c.Note).HasMaxLength(500);
            e.Property(c => c.ProofImagePath).HasMaxLength(260);
            e.HasIndex(c => new { c.CampaignId, c.HouseholdId });
            // Báo cáo thu chi lọc theo ngày ghi nhận
            e.HasIndex(c => c.RecordedAt);
            e.HasOne(c => c.Campaign).WithMany(c => c.Contributions)
             .HasForeignKey(c => c.CampaignId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Household).WithMany()
             .HasForeignKey(c => c.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.RecordedBy).WithMany()
             .HasForeignKey(c => c.RecordedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-020: mã thanh toán QR của cư dân; mỗi hộ, mỗi kỳ tối đa một mã đang chờ thanh toán
        modelBuilder.Entity<PaymentIntentEntity>(e =>
        {
            e.ToTable("payment_intents", t =>
            {
                t.HasCheckConstraint("ck_payment_intents_amount", "\"Amount\" > 0");
                t.HasCheckConstraint("ck_payment_intents_status",
                    "\"Status\" IN ('ChoThanhToan','DaThanhToan','HetHan','Huy')");
                t.HasCheckConstraint("ck_payment_intents_expires", "\"ExpiresAt\" > \"CreatedAt\"");
            });
            e.HasKey(i => i.Id);
            e.Property(i => i.Reference).HasMaxLength(10).IsRequired();
            e.Property(i => i.Amount).HasPrecision(18, 2);
            e.Property(i => i.TransferContent).HasMaxLength(200).IsRequired();
            e.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(i => i.Reference).IsUnique();
            e.HasIndex(i => new { i.HouseholdId, i.BillingPeriodId, i.Status });
            // Hai lần bấm "Tạo mã" cùng lúc cũng không sinh được hai mã đang chờ cho cùng hộ, cùng kỳ
            e.HasIndex(i => new { i.HouseholdId, i.BillingPeriodId })
             .IsUnique()
             .HasFilter("\"Status\" = 'ChoThanhToan'")
             .HasDatabaseName("ux_payment_intents_one_pending");
            e.HasOne(i => i.Household).WithMany()
             .HasForeignKey(i => i.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(i => i.BillingPeriod).WithMany()
             .HasForeignKey(i => i.BillingPeriodId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(i => i.CreatedBy).WithMany()
             .HasForeignKey(i => i.CreatedById)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(i => i.Payment).WithMany()
             .HasForeignKey(i => i.PaymentId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-020: giao dịch ngân hàng báo về; mã giao dịch ngân hàng duy nhất để gửi trùng không xử lý hai lần
        modelBuilder.Entity<BankTransactionEntity>(e =>
        {
            e.ToTable("bank_transactions", t =>
            {
                t.HasCheckConstraint("ck_bank_transactions_amount", "\"Amount\" > 0");
                t.HasCheckConstraint("ck_bank_transactions_status",
                    "\"Status\" IN ('ChuaKhop','DaKhop','TuChoi')");
                // Đã khớp thì phải có lần nộp; còn trong hàng đợi thì chưa có
                t.HasCheckConstraint("ck_bank_transactions_payment",
                    "(\"Status\" = 'DaKhop') = (\"PaymentId\" IS NOT NULL)");
            });
            e.HasKey(b => b.Id);
            e.Property(b => b.ExternalId).HasMaxLength(100).IsRequired();
            e.Property(b => b.Gateway).HasMaxLength(30).IsRequired();
            e.Property(b => b.AccountNumber).HasMaxLength(30).IsRequired();
            e.Property(b => b.Content).HasMaxLength(500).IsRequired();
            e.Property(b => b.TransferType).HasMaxLength(10).IsRequired();
            e.Property(b => b.Amount).HasPrecision(18, 2);
            e.Property(b => b.ReferenceCode).HasMaxLength(100);
            e.Property(b => b.RawPayload).HasColumnType("text").IsRequired();
            e.Property(b => b.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(b => b.MatchNote).HasMaxLength(300);
            e.Property(b => b.ReviewNote).HasMaxLength(500);
            e.HasIndex(b => b.ExternalId).IsUnique();
            // Hàng đợi đối soát lọc theo trạng thái, mới nhất trước
            e.HasIndex(b => new { b.Status, b.ReceivedAt });
            e.HasOne(b => b.Intent).WithMany()
             .HasForeignKey(b => b.IntentId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(b => b.Payment).WithMany()
             .HasForeignKey(b => b.PaymentId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(b => b.ReviewedBy).WithMany()
             .HasForeignKey(b => b.ReviewedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-021: giấy báo phí đã gửi lên cổng cư dân; mỗi hộ, mỗi kỳ một lần nên bấm gửi lại không gửi trùng
        modelBuilder.Entity<FeeNoticeEntity>(e =>
        {
            e.ToTable("fee_notices");
            e.HasKey(n => n.Id);
            e.HasIndex(n => new { n.BillingPeriodId, n.HouseholdId }).IsUnique();
            e.HasIndex(n => n.HouseholdId);
            e.HasIndex(n => n.NotificationId);
            e.HasIndex(n => n.SentById);
            e.HasOne(n => n.BillingPeriod).WithMany()
             .HasForeignKey(n => n.BillingPeriodId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(n => n.Household).WithMany()
             .HasForeignKey(n => n.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(n => n.Notification).WithMany()
             .HasForeignKey(n => n.NotificationId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(n => n.SentBy).WithMany()
             .HasForeignKey(n => n.SentById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-019: các lần nhắc nộp, chỉ thêm, không sửa, không xóa (lưu vết đôn đốc thu)
        modelBuilder.Entity<DebtReminderEntity>(e =>
        {
            e.ToTable("debt_reminders", t =>
            {
                t.HasCheckConstraint("ck_debt_reminders_remaining", "\"Remaining\" > 0");
                t.HasCheckConstraint("ck_debt_reminders_channel",
                    "\"Channel\" IN ('GiayBao','DienThoai','TrucTiep','TinNhan')");
            });

            modelBuilder.Entity<NotificationEntity>(e =>
            {
                e.ToTable("notifications");
                e.HasKey(n => n.Id);
                e.Property(n => n.Title).HasMaxLength(150).IsRequired();
                e.Property(n => n.Content).HasMaxLength(5000).IsRequired();
                e.Property(n => n.Audience).HasConversion<string>().HasMaxLength(20).IsRequired();
                e.Property(n => n.PublishedAt).IsRequired();
                e.HasIndex(n => n.PublishedAt);
                e.HasOne(n => n.Household).WithMany().HasForeignKey(n => n.HouseholdId)
                    .OnDelete(DeleteBehavior.SetNull);
                e.HasOne(n => n.CreatedBy).WithMany().HasForeignKey(n => n.CreatedById)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<NotificationReadEntity>(e =>
            {
                e.ToTable("notification_reads");
                e.HasKey(r => r.Id);
                e.Property(r => r.ReadAt).IsRequired();
                e.HasIndex(r => new { r.NotificationId, r.UserId }).IsUnique();
                e.HasOne(r => r.Notification).WithMany(n => n.Reads).HasForeignKey(r => r.NotificationId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ComplaintEntity>(e =>
            {
                e.ToTable("complaints");
                e.HasKey(c => c.Id);
                e.Property(c => c.Code).HasMaxLength(40).IsRequired();
                e.Property(c => c.Type).HasMaxLength(50).IsRequired();
                e.Property(c => c.Content).HasMaxLength(4000).IsRequired();
                e.Property(c => c.AttachmentsJson).HasColumnType("text").IsRequired();
                e.Property(c => c.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
                e.Property(c => c.Reply).HasMaxLength(2000);
                e.Property(c => c.CreatedAt).IsRequired();
                e.Property(c => c.UpdatedAt).IsRequired();
                e.HasIndex(c => c.Code).IsUnique();
                e.HasIndex(c => new { c.HouseholdId, c.CreatedAt });
                e.HasOne(c => c.Household).WithMany().HasForeignKey(c => c.HouseholdId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasOne(c => c.CreatedBy).WithMany().HasForeignKey(c => c.CreatedById)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<VoteCampaignEntity>(e =>
            {
                e.ToTable("vote_campaigns");
                e.HasKey(c => c.Id);
                e.Property(c => c.Title).HasMaxLength(150).IsRequired();
                e.Property(c => c.Description).HasMaxLength(3000).IsRequired();
                e.Property(c => c.StartsAt).IsRequired();
                e.Property(c => c.EndsAt).IsRequired();
                e.HasIndex(c => new { c.PublishedAt, c.StartsAt, c.EndsAt });
                e.HasOne(c => c.CreatedBy).WithMany().HasForeignKey(c => c.CreatedById)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<VoteOptionEntity>(e =>
            {
                e.ToTable("vote_options");
                e.HasKey(o => o.Id);
                e.Property(o => o.Label).HasMaxLength(200).IsRequired();
                e.HasIndex(o => new { o.CampaignId, o.Label }).IsUnique();
                e.HasOne(o => o.Campaign).WithMany(c => c.Options).HasForeignKey(o => o.CampaignId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<BallotEntity>(e =>
            {
                e.ToTable("ballots");
                e.HasKey(b => b.Id);
                e.Property(b => b.SubmittedAt).IsRequired();
                e.HasIndex(b => new { b.CampaignId, b.HouseholdId }).IsUnique();
                e.HasOne(b => b.Campaign).WithMany(c => c.Ballots).HasForeignKey(b => b.CampaignId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasOne(b => b.Option).WithMany(o => o.Ballots).HasForeignKey(b => b.OptionId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasOne(b => b.Household).WithMany().HasForeignKey(b => b.HouseholdId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasOne(b => b.Resident).WithMany().HasForeignKey(b => b.ResidentId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<FacilityItemEntity>(e =>
            {
                e.ToTable("facility_items");
                e.HasKey(i => i.Id);
                e.Property(i => i.Code).HasMaxLength(30).IsRequired();
                e.Property(i => i.Name).HasMaxLength(150).IsRequired();
                e.Property(i => i.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
                e.Property(i => i.Note).HasMaxLength(1000);
                e.HasIndex(i => i.Code).IsUnique();
            });

            modelBuilder.Entity<MaintenanceTaskEntity>(e =>
            {
                e.ToTable("maintenance_tasks");
                e.HasKey(t => t.Id);
                e.Property(t => t.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
                e.Property(t => t.Assignee).HasMaxLength(100);
                e.Property(t => t.Note).HasMaxLength(2000);
                e.Property(t => t.UpdatedAt).IsRequired();
                e.HasIndex(t => new { t.ItemId, t.UpdatedAt });
                e.HasOne(t => t.Item).WithMany(i => i.MaintenanceTasks).HasForeignKey(t => t.ItemId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
            e.HasKey(r => r.Id);
            e.Property(r => r.Remaining).HasPrecision(18, 2);
            e.Property(r => r.Channel).HasConversion<string>().HasMaxLength(20);
            e.Property(r => r.Note).HasMaxLength(500);
            e.HasIndex(r => new { r.BillingPeriodId, r.HouseholdId });
            e.HasOne(r => r.BillingPeriod).WithMany()
             .HasForeignKey(r => r.BillingPeriodId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.Household).WithMany()
             .HasForeignKey(r => r.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.RemindedBy).WithMany()
             .HasForeignKey(r => r.RemindedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // PBI-039: gửi xe. Mỗi bảng thuộc module Parking; hộ chỉ được tham chiếu bằng khóa ngoại.
        modelBuilder.Entity<VehicleTypeEntity>(e =>
        {
            e.ToTable("vehicle_types");
            e.HasKey(v => v.Id);
            e.Property(v => v.Name).HasMaxLength(50).IsRequired();
            e.HasIndex(v => v.Name).IsUnique();
        });

        modelBuilder.Entity<ParkingZoneEntity>(e =>
        {
            e.ToTable("parking_zones", t =>
                t.HasCheckConstraint("ck_parking_zones_size",
                    "\"Rows\" BETWEEN 1 AND 50 AND \"Cols\" BETWEEN 1 AND 50"));
            e.HasKey(z => z.Id);
            e.Property(z => z.Code).HasMaxLength(10).IsRequired();
            e.Property(z => z.Name).HasMaxLength(100).IsRequired();
            e.Property(z => z.Note).HasMaxLength(500);
            e.HasIndex(z => z.Code).IsUnique();
        });

        modelBuilder.Entity<ParkingSlotEntity>(e =>
        {
            e.ToTable("parking_slots", t =>
            {
                t.HasCheckConstraint("ck_parking_slots_status", "\"Status\" IN ('Trong','ChoGuiXe','DaGanHo')");
                // Trạng thái "đã gán hộ" khi và chỉ khi có hộ
                t.HasCheckConstraint("ck_parking_slots_household",
                    "(\"Status\" = 'DaGanHo') = (\"HouseholdId\" IS NOT NULL)");
                t.HasCheckConstraint("ck_parking_slots_position", "\"Row\" >= 1 AND \"Col\" >= 1");
            });
            e.HasKey(s => s.Id);
            e.Property(s => s.Code).HasMaxLength(20).IsRequired();
            e.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(s => s.Code).IsUnique();
            e.HasIndex(s => new { s.ZoneId, s.Row, s.Col }).IsUnique();
            e.HasIndex(s => s.HouseholdId);
            e.HasOne(s => s.Zone).WithMany(z => z.Slots)
             .HasForeignKey(s => s.ZoneId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(s => s.Household).WithMany()
             .HasForeignKey(s => s.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<VehicleEntity>(e =>
        {
            e.ToTable("vehicles", t =>
                t.HasCheckConstraint("ck_vehicles_plate_hash", "(\"Plate\" IS NULL) = (\"PlateHash\" IS NULL)"));
            e.HasKey(v => v.Id);
            // G6-7: biển số lưu bản mã; PlateHash (SaveChanges tự tính) để kiểm trùng và tìm đúng cả biển
            e.Property(v => v.Plate).HasColumnType("text").HasConversion(encrypted);
            e.Property(v => v.PlateHash).HasMaxLength(64);
            // Biển số chỉ được trùng với xe đã ngừng gửi (biển sang tay người khác thì đăng ký lại được)
            e.HasIndex(v => v.PlateHash).IsUnique()
                .HasFilter("\"PlateHash\" IS NOT NULL AND \"IsActive\"");
            // Một chỗ đỗ không gán cho hai xe
            e.HasIndex(v => v.SlotId).IsUnique().HasFilter("\"SlotId\" IS NOT NULL");
            e.HasIndex(v => v.HouseholdId);
            e.HasIndex(v => v.ResidentId);
            e.HasOne(v => v.Household).WithMany()
             .HasForeignKey(v => v.HouseholdId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(v => v.Resident).WithMany()
             .HasForeignKey(v => v.ResidentId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(v => v.VehicleType).WithMany()
             .HasForeignKey(v => v.VehicleTypeId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(v => v.Slot).WithMany()
             .HasForeignKey(v => v.SlotId)
             .OnDelete(DeleteBehavior.Restrict);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        UpdatePersonalDataHashes();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        UpdatePersonalDataHashes();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Mọi chỗ thêm/sửa nhân khẩu và phương tiện đều được tính lại hash số giấy tờ, biển số, không phải nhớ gọi riêng.
    /// </summary>
    private void UpdatePersonalDataHashes()
    {
        foreach (var entry in ChangeTracker.Entries<ResidentEntity>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
                continue;

            var resident = entry.Entity;
            resident.IdentityNumberHash = resident.IdentityNumber is null
                ? null
                : personalData.HashIdentity(resident.IdentityNumber);
        }

        foreach (var entry in ChangeTracker.Entries<VehicleEntity>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
                continue;

            var vehicle = entry.Entity;
            vehicle.PlateHash = vehicle.Plate is null ? null : personalData.HashPlate(vehicle.Plate);
        }
    }
}
