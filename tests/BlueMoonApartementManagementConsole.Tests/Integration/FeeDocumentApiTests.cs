using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Test tích hợp giấy báo phí và biên nhận PDF (PBI-021, AC-026) trên PostgreSQL thật: Kế toán xem và tải chứng từ của kỳ,
/// gửi giấy báo lên cổng cư dân (mỗi hộ một lần), cư dân chỉ tải được chứng từ của hộ mình, người đã chuyển đi chỉ giữ
/// chứng từ các kỳ cũ. Dữ liệu giả có tiền tố riêng, xóa khi test xong. Cần BLUEMOON_TEST_CONNECTION, nếu không các test bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-021")]
public class FeeDocumentApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _prefix = "GB" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    private readonly List<int> _periodIds = [];

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
    private static string PeriodSlug => $"phi-chung-cu-{Today.Year}-{Today.Month:00}";

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Giấy báo đã gửi giữ khóa tới thông báo, kỳ thu, hộ và tài khoản Kế toán nên xóa trước
            var notices = db.FeeNotices.Where(n => _periodIds.Contains(n.BillingPeriodId));
            var notificationIds = await notices.Select(n => n.NotificationId).ToListAsync();
            await notices.ExecuteDeleteAsync();
            await db.Notifications.Where(n => notificationIds.Contains(n.Id)).ExecuteDeleteAsync();
            await db.ResidentChanges.Where(c => c.Resident.Household.Apartment.Code.StartsWith(_prefix)).ExecuteDeleteAsync();
            // Giao dịch ngân hàng demo giữ khóa tới mã QR và lần nộp; mã QR giữ khóa tới lần nộp, kỳ, hộ, tài khoản
            var intents = db.PaymentIntents.Where(i => _periodIds.Contains(i.BillingPeriodId));
            foreach (var intentId in await intents.Select(i => i.Id).ToListAsync())
            {
                var externalPrefix = DemoBank.ExternalIdPrefix(intentId);
                await db.BankTransactions.Where(t => t.ExternalId.StartsWith(externalPrefix)).ExecuteDeleteAsync();
            }
            await intents.ExecuteDeleteAsync();
            await db.Payments.Where(p => _periodIds.Contains(p.BillingPeriodId)).ExecuteDeleteAsync();
            await db.BillingPeriods.Where(p => _periodIds.Contains(p.Id)).ExecuteDeleteAsync();
            await db.FeeRates.Where(r => r.FeeItem.Code.StartsWith(_prefix)).ExecuteDeleteAsync();
            await db.FeeItems.Where(f => f.Code.StartsWith(_prefix)).ExecuteDeleteAsync();
            await db.Apartments.Where(a => a.Code.StartsWith(_prefix)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    // ===== Test =====

    [SkippableFact]
    public async Task Accountant_ExportsNoticesAndReceipts_WithTheNumbersOfThePeriod()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "gb");
        var accountant = await LoginAsync(roles.Accountant, UserRole.KE_TOAN);
        var feeId = await CreateFeeItemAsync(admin);
        var householdA = await CreateHouseholdAsync(admin, "A", area: 50m, head: "Lê Văn Chứng"); // 50 m² × 7.000 = 350.000 đ
        var householdB = await CreateHouseholdAsync(admin, "B", area: 80m, head: "Trần Thị Từ");   // 560.000 đ
        var periodId = await CreatePeriodAsync(admin, feeId);
        var first = await RecordPaymentAsync(admin, periodId, householdA, 100_000m);
        var second = await RecordPaymentAsync(admin, periodId, householdA, 50_000m);

        // Trang Chứng từ: số của từng hộ, chưa gửi giấy báo; biên nhận mới nhất đứng trước
        var view = await ReadAsync<FeeDocumentPeriodResponse>(
            await accountant.GetAsync($"/api/chung-tu/ky-thu/{periodId}"), HttpStatusCode.OK);
        var rowA = Assert.Single(view.Households, h => h.HouseholdId == householdA);
        Assert.Equal((350_000m, 150_000m, 200_000m, PaymentStatus.NopMotPhan, (DateTimeOffset?)null),
            (rowA.AmountDue, rowA.AmountPaid, rowA.Remaining, rowA.Status, rowA.NoticeSentAt));
        var rowB = Assert.Single(view.Households, h => h.HouseholdId == householdB);
        Assert.Equal((560_000m, 0m, PaymentStatus.ChuaNop), (rowB.AmountDue, rowB.AmountPaid, rowB.Status));
        Assert.Equal([second, first], view.Receipts.Where(r => r.HouseholdId == householdA).Select(r => r.PaymentId));
        Assert.Equal($"BN-{first:D6}", view.Receipts.Single(r => r.PaymentId == first).ReceiptNumber);

        // AC-026: số trên giấy báo và biên nhận đúng theo khoản thu và hộ
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var documents = scope.ServiceProvider.GetRequiredService<IFeeDocumentService>();
            var notice = Assert.Single((await documents.BuildNoticesAsync(periodId, householdA))!);
            var line = Assert.Single(notice.Lines);
            Assert.Equal((_prefix + "_DV", (CalculationBasis?)CalculationBasis.DienTich, 50m, 7_000m, 350_000m),
                (line.Code, line.Basis, line.Quantity, line.Rate, line.Amount));
            Assert.Equal((350_000m, 150_000m, 200_000m), (notice.AmountDue, notice.AmountPaid, notice.Remaining));
            Assert.Equal(($"{_prefix}-A", "Lê Văn Chứng", $"{_prefix}-A"),
                (notice.Household.HouseholdNumber, notice.Household.HeadName, notice.Household.ApartmentCode));
            Assert.Equal((Today.AddDays(15), Today), (notice.Period.DueDate, notice.Period.ChargeDate));

            // Biên nhận ghi tình hình của kỳ tính tới hết chính lần nộp đó
            var firstReceipt = (await documents.BuildReceiptAsync(first))!;
            Assert.Equal((100_000m, 350_000m, 100_000m, 250_000m),
                (firstReceipt.Amount, firstReceipt.AmountDue, firstReceipt.PaidToDate, firstReceipt.RemainingAfter));
            var secondReceipt = (await documents.BuildReceiptAsync(second))!;
            Assert.Equal((50_000m, 150_000m, 200_000m), (secondReceipt.Amount, secondReceipt.PaidToDate, secondReceipt.RemainingAfter));
            Assert.Equal((PaymentMethod.TienMat, "Người nộp test", $"BN-{second:D6}"),
                (secondReceipt.Method, secondReceipt.PayerName, secondReceipt.ReceiptNumber));
        }

        // Tải PDF: giấy báo một hộ, cả kỳ, một biên nhận; mỗi lần đều ghi nhật ký
        await AssertPdfAsync(await accountant.GetAsync($"/api/chung-tu/ky-thu/{periodId}/giay-bao/{householdA}"),
            $"giay-bao-phi-{PeriodSlug}-{_prefix}-A.pdf");
        await AssertPdfAsync(await accountant.GetAsync($"/api/chung-tu/ky-thu/{periodId}/giay-bao"),
            $"giay-bao-phi-{PeriodSlug}-tat-ca-cac-ho.pdf");
        await AssertPdfAsync(await accountant.GetAsync($"/api/chung-tu/bien-nhan/{first}"), $"bien-nhan-BN-{first:D6}.pdf");
        Assert.Equal(3, await CountAsync(db => db.AuditLogs.CountAsync(l =>
            l.Action == AuditAction.ExportFeeDocument && l.Username == roles.Accountant.Username)));
        // Nhật ký xuất giấy báo ghi tên kỳ để người đọc hiểu ngay, không ghi id kỳ
        var periodPhrase = $"kỳ thu tháng {Today.Month:00}/{Today.Year}";
        Assert.Equal(2, await CountAsync(db => db.AuditLogs.CountAsync(l =>
            l.Action == AuditAction.ExportFeeDocument && l.Username == roles.Accountant.Username &&
            l.Detail!.EndsWith(periodPhrase))));

        // Không có thì 404, không tạo chứng từ rỗng
        Assert.Equal(HttpStatusCode.NotFound, (await accountant.GetAsync($"/api/chung-tu/ky-thu/{periodId}/giay-bao/{int.MaxValue}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await accountant.GetAsync($"/api/chung-tu/ky-thu/{int.MaxValue}/giay-bao")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await accountant.GetAsync($"/api/chung-tu/ky-thu/{int.MaxValue}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await accountant.GetAsync($"/api/chung-tu/bien-nhan/{int.MaxValue}")).StatusCode);
    }

    [SkippableFact]
    public async Task SendNotices_GivesEachHouseholdOneNotification_AndNeverResends()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "gb");
        var accountant = await LoginAsync(roles.Accountant, UserRole.KE_TOAN);
        var feeId = await CreateFeeItemAsync(admin);
        var householdA = await CreateHouseholdAsync(admin, "A", area: 50m, head: "Lê Văn Báo");
        await CreateHouseholdAsync(admin, "B", area: 80m, head: "Trần Thị Phí");
        var periodId = await CreatePeriodAsync(admin, feeId);
        await LinkResidentAsync(householdA, roles.Resident.Id);
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);

        var sent = await ReadAsync<SendFeeNoticesResponse>(await SendNoticesAsync(accountant, periodId), HttpStatusCode.OK);
        var households = (await ReadAsync<FeeDocumentPeriodResponse>(
            await accountant.GetAsync($"/api/chung-tu/ky-thu/{periodId}"), HttpStatusCode.OK)).Households;
        Assert.Equal((households.Count, 0), (sent.Sent, sent.AlreadySent));
        Assert.All(households, h => Assert.NotNull(h.NoticeSentAt));

        // Cư dân hộ A thấy đúng một thông báo riêng của hộ mình, có hạn nộp và chỗ xem số tiền, tải PDF.
        // Thông báo không chép số tiền: số đổi theo các lần nộp, còn thông báo thì giữ nguyên
        var notifications = await ReadAsync<List<NotificationResponse>>(await resident.GetAsync("/api/cong-dong/thong-bao"), HttpStatusCode.OK);
        var mine = Assert.Single(notifications, n => n.Title == $"Giấy báo phí tháng {Today.Month:00}/{Today.Year}");
        Assert.Equal((NotificationAudience.Household, $"{_prefix}-A"), (mine.Audience, mine.HouseholdNumber));
        Assert.Contains($"hạn nộp {FeeDocumentFormat.Date(Today.AddDays(15))}", mine.Content);
        Assert.Contains("Khoản cần đóng", mine.Content);
        Assert.DoesNotContain("350.000", mine.Content);

        // Bấm gửi lần nữa: không hộ nào nhận thêm, không ghi thêm nhật ký
        var again = await ReadAsync<SendFeeNoticesResponse>(await SendNoticesAsync(accountant, periodId), HttpStatusCode.OK);
        Assert.Equal((0, households.Count), (again.Sent, again.AlreadySent));
        Assert.Equal(1, await CountAsync(db => db.Notifications.CountAsync(n => n.HouseholdId == householdA)));
        Assert.Equal(1, await CountAsync(db => db.AuditLogs.CountAsync(l =>
            l.Action == AuditAction.SendFeeNotices && l.Target == periodId.ToString())));

        Assert.Equal(HttpStatusCode.NotFound, (await SendNoticesAsync(accountant, int.MaxValue)).StatusCode);
    }

    [SkippableFact]
    public async Task Resident_GetsOnlyOwnHouseholdsDocuments_AndAfterMovingOutKeepsOnlyOldPeriods()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "gb");
        var feeId = await CreateFeeItemAsync(admin);
        var householdA = await CreateHouseholdAsync(admin, "A", area: 50m, head: "Lê Văn Nhận");
        var householdB = await CreateHouseholdAsync(admin, "B", area: 80m, head: "Trần Thị Khác");
        var periodId = await CreatePeriodAsync(admin, feeId);
        var ownPayment = await RecordPaymentAsync(admin, periodId, householdA, 100_000m);
        var otherPayment = await RecordPaymentAsync(admin, periodId, householdB, 200_000m);
        await LinkResidentAsync(householdA, roles.Resident.Id);
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);

        var documents = await GetResidentDocumentsAsync(resident);
        Assert.Contains(periodId, documents.NoticePeriodIds);
        Assert.Equal([(ownPayment, $"BN-{ownPayment:D6}")], documents.Receipts.Select(r => (r.PaymentId, r.ReceiptNumber)));
        await AssertPdfAsync(await resident.GetAsync($"/api/cu-dan/chung-tu/giay-bao/{periodId}"), $"giay-bao-phi-{PeriodSlug}-{_prefix}-A.pdf");
        await AssertPdfAsync(await resident.GetAsync($"/api/cu-dan/chung-tu/bien-nhan/{ownPayment}"), $"bien-nhan-BN-{ownPayment:D6}.pdf");

        // Biên nhận của hộ khác: 404 như không tồn tại
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync($"/api/cu-dan/chung-tu/bien-nhan/{otherPayment}")).StatusCode);

        // G5: chuyển đi trước ngày tính phí của kỳ thì kỳ đó là kỳ mới, không còn thấy chứng từ
        await MoveOutAsync(roles.Resident.Id, Today.AddDays(-1));
        documents = await GetResidentDocumentsAsync(resident);
        Assert.DoesNotContain(periodId, documents.NoticePeriodIds);
        Assert.Empty(documents.Receipts);
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync($"/api/cu-dan/chung-tu/giay-bao/{periodId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync($"/api/cu-dan/chung-tu/bien-nhan/{ownPayment}")).StatusCode);

        // Chuyển đi đúng ngày tính phí: kỳ đó là kỳ cũ, vẫn giữ giấy báo và biên nhận
        await SetMoveOutDateAsync(roles.Resident.Id, Today);
        documents = await GetResidentDocumentsAsync(resident);
        Assert.Contains(periodId, documents.NoticePeriodIds);
        Assert.Equal([ownPayment], documents.Receipts.Select(r => r.PaymentId));
        Assert.Equal(HttpStatusCode.OK, (await resident.GetAsync($"/api/cu-dan/chung-tu/bien-nhan/{ownPayment}")).StatusCode);
    }

    /// <summary>
    /// G5-14 là một quy tắc chung: kỳ nào người đã chuyển đi không được xem thì ẩn ở mọi chỗ trên cổng cư dân
    /// (thẻ Khoản cần đóng, lịch sử nộp, mã QR, chứng từ), không chỗ ẩn chỗ hiện.
    /// </summary>
    [SkippableFact]
    public async Task MovedOutResident_SeesTheSamePeriodsInDuesHistoryQrAndDocuments()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "gb");
        var feeId = await CreateFeeItemAsync(admin);
        var householdId = await CreateHouseholdAsync(admin, "A", area: 50m, head: "Lê Văn Chuyển"); // 350.000 đ
        var periodId = await CreatePeriodAsync(admin, feeId);
        var payment = await RecordPaymentAsync(admin, periodId, householdId, 100_000m);
        await LinkResidentAsync(householdId, roles.Resident.Id);
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);
        var intent = await ReadAsync<PaymentIntentResponse>(await CreateIntentAsync(resident, periodId, 50_000m), HttpStatusCode.Created);

        // Chuyển đi hôm qua: kỳ tính phí hôm nay là kỳ mới, không còn hiện ở đâu; mã QR đã tạo cũng như không tồn tại
        await MoveOutAsync(roles.Resident.Id, Today.AddDays(-1));
        Assert.Empty(await GetDuesAsync(resident));
        Assert.Empty(await GetPaymentHistoryAsync(resident));
        Assert.Empty(await GetPendingIntentsAsync(resident));
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync($"/api/cu-dan/thanh-toan/{intent.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync($"/api/cu-dan/thanh-toan/{intent.Id}/qr")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await CreateIntentAsync(resident, periodId, 50_000m)).StatusCode);
        Assert.DoesNotContain(periodId, (await GetResidentDocumentsAsync(resident)).NoticePeriodIds);

        // Chuyển đi đúng ngày tính phí: kỳ đó là kỳ cũ, mọi chỗ đều thấy lại
        await SetMoveOutDateAsync(roles.Resident.Id, Today);
        var due = Assert.Single(await GetDuesAsync(resident));
        Assert.Equal((periodId, 250_000m), (due.BillingPeriodId, due.Remaining));
        Assert.Equal([payment], (await GetPaymentHistoryAsync(resident)).Select(p => p.Id));
        Assert.Equal([intent.Id], (await GetPendingIntentsAsync(resident)).Select(i => i.Id));
        Assert.Contains(periodId, (await GetResidentDocumentsAsync(resident)).NoticePeriodIds);
    }

    /// <summary>
    /// "Người ghi nhận" trên biên nhận: họ tên người thu hoặc người khớp tay. Lần nộp hệ thống tự ghi khi khớp chuyển
    /// khoản QR lưu người tạo mã (chính cư dân) làm người ghi, nên biên nhận ghi là hệ thống, không in tên cư dân.
    /// </summary>
    [SkippableFact]
    public async Task Receipt_NamesTheAccountant_OrTheSystemForQrAutoMatch()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "gb");
        var accountant = await LoginAsync(roles.Accountant, UserRole.KE_TOAN);
        var feeId = await CreateFeeItemAsync(admin);
        var householdId = await CreateHouseholdAsync(admin, "A", area: 50m, head: "Lê Văn Biên"); // 350.000 đ
        var periodId = await CreatePeriodAsync(admin, feeId);
        await LinkResidentAsync(householdId, roles.Resident.Id);
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);

        // Kế toán thu tiền mặt
        var cash = await RecordPaymentAsync(accountant, periodId, householdId, 100_000m);

        // Chuyển khoản đúng mã QR: hệ thống tự ghi lần nộp
        var (_, exact) = await PayByQrAsync(resident, periodId, 50_000m, DemoTransferKind.Dung);
        Assert.Equal(BankReceiveOutcome.DaKhop, exact.Outcome);
        var autoMatched = PaymentIdOf(exact.ReceiptNumber!);

        // Chuyển thiếu: giao dịch vào hàng đợi, Kế toán khớp tay
        var (underIntent, under) = await PayByQrAsync(resident, periodId, 20_000m, DemoTransferKind.Thieu);
        Assert.Equal(BankReceiveOutcome.ChoDoiSoat, under.Outcome);
        var externalPrefix = DemoBank.ExternalIdPrefix(underIntent.Id);
        var queued = Assert.Single(await ReadAsync<List<BankTransactionResponse>>(
            await accountant.GetAsync("/api/doi-soat?trangThai=ChuaKhop"), HttpStatusCode.OK),
            t => t.ExternalId.StartsWith(externalPrefix));
        var matched = await ReadAsync<BankTransactionResponse>(await accountant.PostAsJsonAsync($"/api/doi-soat/{queued.Id}/khop",
            new MatchBankTransactionRequest { BillingPeriodId = periodId, HouseholdId = householdId, Note = "Cư dân xác nhận chuyển thiếu" },
            Json), HttpStatusCode.OK);
        var manuallyMatched = PaymentIdOf(matched.ReceiptNumber!);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var documents = scope.ServiceProvider.GetRequiredService<IFeeDocumentService>();
            Assert.Equal(roles.Accountant.FullName, (await documents.BuildReceiptAsync(cash))!.RecordedBy);
            Assert.Equal(FeeDocumentLabels.AutoMatchedRecorder, (await documents.BuildReceiptAsync(autoMatched))!.RecordedBy);
            Assert.Equal(roles.Accountant.FullName, (await documents.BuildReceiptAsync(manuallyMatched))!.RecordedBy);
        }

        // Cư dân tải được biên nhận của lần tự khớp
        await AssertPdfAsync(await resident.GetAsync($"/api/cu-dan/chung-tu/bien-nhan/{autoMatched}"),
            $"bien-nhan-BN-{autoMatched:D6}.pdf");
    }

    [SkippableFact]
    public async Task Roles_AreEnforced_AndElectronicInvoiceIsNotCreated()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "gb");
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);
        var accountant = await LoginAsync(roles.Accountant, UserRole.KE_TOAN);
        var bqt = await LoginAsync(roles.Bqt, UserRole.BQT);
        var anonymous = factory.CreateHttpsClient();

        // Chứng từ của kỳ: Kế toán và BQT; Cư dân bị chặn, chưa đăng nhập thì 401
        Assert.Equal(HttpStatusCode.NotFound, (await bqt.GetAsync($"/api/chung-tu/ky-thu/{int.MaxValue}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await resident.GetAsync("/api/chung-tu/ky-thu/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await resident.GetAsync("/api/chung-tu/bien-nhan/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/chung-tu/ky-thu/1")).StatusCode);

        // Chứng từ của hộ mình: chỉ Cư dân
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.GetAsync("/api/cu-dan/chung-tu")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/cu-dan/chung-tu")).StatusCode);

        // Tài khoản cư dân chưa liên kết hộ: không có chứng từ nào
        var documents = await GetResidentDocumentsAsync(resident);
        Assert.Empty(documents.NoticePeriodIds);
        Assert.Empty(documents.Receipts);
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync("/api/cu-dan/chung-tu/giay-bao/1")).StatusCode);

        // AC-026: Kế toán chọn xuất hóa đơn điện tử thì trang chỉ giải thích, không có chứng từ nào được tạo
        var page = await (await accountant.GetAsync("/chung-tu")).Content.ReadAsStringAsync();
        Assert.Contains("data-action=\"einvoice\"", page);
        // Câu giải thích nằm trong thuộc tính data-message nên được mã hóa HTML; trình duyệt giải mã khi JS đọc dataset
        Assert.Contains(FeeDocumentLabels.EInvoiceUnavailable, WebUtility.HtmlDecode(page));
    }

    // ===== Hỗ trợ =====

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private Task<HttpClient> LoginAsync(AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(factory, user, role, TestAccounts.Password);

    private async Task<int> CountAsync(Func<AppDbContext, Task<int>> count)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await count(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static Task<HttpResponseMessage> SendNoticesAsync(HttpClient client, int periodId) =>
        client.PostAsync($"/api/chung-tu/ky-thu/{periodId}/gui-giay-bao", content: null);

    private static async Task<ResidentDocumentsResponse> GetResidentDocumentsAsync(HttpClient resident) =>
        await ReadAsync<ResidentDocumentsResponse>(await resident.GetAsync("/api/cu-dan/chung-tu"), HttpStatusCode.OK);

    private static async Task<List<ResidentDueResponse>> GetDuesAsync(HttpClient resident) =>
        await ReadAsync<List<ResidentDueResponse>>(await resident.GetAsync("/api/cu-dan/khoan-can-dong"), HttpStatusCode.OK);

    private static async Task<List<ResidentPaymentResponse>> GetPaymentHistoryAsync(HttpClient resident) =>
        await ReadAsync<List<ResidentPaymentResponse>>(await resident.GetAsync("/api/cu-dan/lich-su-thanh-toan"), HttpStatusCode.OK);

    private static async Task<List<PaymentIntentResponse>> GetPendingIntentsAsync(HttpClient resident) =>
        await ReadAsync<List<PaymentIntentResponse>>(await resident.GetAsync("/api/cu-dan/thanh-toan/dang-cho"), HttpStatusCode.OK);

    private static Task<HttpResponseMessage> CreateIntentAsync(HttpClient resident, int periodId, decimal amount) =>
        resident.PostAsJsonAsync("/api/cu-dan/thanh-toan",
            new CreatePaymentIntentRequest { BillingPeriodId = periodId, Amount = amount }, Json);

    /// <summary>Cư dân tạo mã QR rồi chuyển khoản ở ngân hàng demo (từng kiểu chuyển có test riêng ở PBI-020).</summary>
    private static async Task<(PaymentIntentResponse Intent, DemoTransferResponse Transfer)> PayByQrAsync(
        HttpClient resident, int periodId, decimal amount, DemoTransferKind kind)
    {
        var intent = await ReadAsync<PaymentIntentResponse>(await CreateIntentAsync(resident, periodId, amount), HttpStatusCode.Created);
        var transfer = await ReadAsync<DemoTransferResponse>(await resident.PostAsJsonAsync(
            $"/api/ngan-hang-demo/{intent.Reference}/chuyen-khoan", new DemoTransferRequest { Kind = kind }, Json), HttpStatusCode.OK);
        return (intent, transfer);
    }

    /// <summary>Số biên nhận "BN-000123" là id lần nộp có 6 chữ số.</summary>
    private static int PaymentIdOf(string receiptNumber) => int.Parse(receiptNumber["BN-".Length..]);

    private static async Task AssertPdfAsync(HttpResponseMessage response, string fileName)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"{response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {Encoding.UTF8.GetString(bytes)}");
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(fileName, response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }

    private async Task<int> RecordPaymentAsync(HttpClient admin, int periodId, int householdId, decimal amount)
    {
        using var form = PaymentApiTestHelpers.PaymentForm(periodId, householdId, amount, PaymentMethod.TienMat);
        var recorded = await ReadAsync<RecordPaymentResponse>(await admin.PostAsync("/api/thu-tien", form), HttpStatusCode.Created);
        return recorded.Payment.Id;
    }

    /// <summary>Gắn tài khoản cư dân vào nhân khẩu của hộ (bước duyệt liên kết đã có test riêng ở PBI cổng cư dân).</summary>
    private async Task LinkResidentAsync(int householdId, int userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var updated = await db.Residents.Where(r => r.Household.Id == householdId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.UserId, (int?)userId));
        Assert.Equal(1, updated);
    }

    /// <summary>Nhân khẩu của tài khoản chuyển đi từ ngày <paramref name="fromDate"/> (biến động có test riêng ở PBI-007).</summary>
    private async Task MoveOutAsync(int userId, DateOnly fromDate)
    {
        var adminId = await _accounts.AdminIdAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var resident = await db.Residents.SingleAsync(r => r.UserId == userId);
        resident.ResidenceStatus = ResidenceStatus.DaChuyenDi;
        db.ResidentChanges.Add(new ResidentChangeEntity
        {
            HouseholdId = resident.HouseholdId,
            ResidentId = resident.Id,
            Type = ResidentChangeType.ChuyenDi,
            FromDate = fromDate,
            RecordedById = adminId,
            RecordedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private async Task SetMoveOutDateAsync(int userId, DateOnly fromDate)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var updated = await db.ResidentChanges
            .Where(c => c.Resident.UserId == userId && c.Type == ResidentChangeType.ChuyenDi)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.FromDate, fromDate));
        Assert.Equal(1, updated);
    }

    private async Task<int> CreateFeeItemAsync(HttpClient admin)
    {
        var fee = await ReadAsync<FeeItemResponse>(await admin.PostAsJsonAsync("/api/khoan-thu", new CreateFeeItemRequest
        {
            Code = _prefix + "_DV",
            Name = "Phí test giấy báo",
            FeeType = FeeType.BatBuoc,
            FeeScope = FeeScope.Chung,
            FeeCycle = FeeCycle.Thang,
            CalculationBasis = CalculationBasis.DienTich,
            Unit = "m²",
            Rate = 7_000m,
            EffectiveFrom = Today
        }, Json), HttpStatusCode.Created);
        return fee.Id;
    }

    private async Task<int> CreateHouseholdAsync(HttpClient admin, string suffix, decimal area, string head)
    {
        var buildingId = await TestBuilding.IdAsync(admin, "Tòa test giấy báo phí");
        var apartment = await ReadAsync<ApartmentProfileResponse>(await admin.PostAsJsonAsync("/api/can-ho", new CreateApartmentRequest
        {
            Code = $"{_prefix}-{suffix}",
            BuildingId = buildingId,
            Type = ApartmentType.CanHo,
            Floor = 5,
            Area = area,
            BedroomCount = 2,
            Status = ApartmentStatus.DangChoThue
        }, Json), HttpStatusCode.Created);

        var household = await ReadAsync<HouseholdProfileResponse>(await admin.PostAsJsonAsync(
            $"/api/ho-gia-dinh/can-ho/{apartment.Id}", new CreateHouseholdRequest
            {
                HouseholdNumber = $"{_prefix}-{suffix}",
                HouseNumber = $"{_prefix}-{suffix}",
                RegisteredAt = new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero),
                Residents = [new ResidentProfileRequest
                {
                    FullName = head,
                    DateOfBirth = new DateTimeOffset(1988, 7, 8, 0, 0, 0, TimeSpan.Zero),
                    Gender = "Nam",
                    Relationship = ResidentRelationship.ChuHo
                }]
            }, Json), HttpStatusCode.Created);
        return household.Id;
    }

    private async Task<int> CreatePeriodAsync(HttpClient admin, int feeId)
    {
        var period = await ReadAsync<BillingPeriodResponse>(await admin.PostAsJsonAsync("/api/ky-thu", new CreateBillingPeriodRequest
        {
            Year = Today.Year,
            Month = Today.Month,
            ChargeDate = Today,
            DueDate = Today.AddDays(15),
            FeeItemIds = [feeId]
        }, Json), HttpStatusCode.Created);
        _periodIds.Add(period.Id);
        return period.Id;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }
}
