using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Test tích hợp thanh toán QR mô phỏng (PBI-020, AC-021, AC-022) trên PostgreSQL thật: cư dân tạo mã thanh toán,
/// ngân hàng demo (cư dân của hộ đã đăng nhập) chuyển khoản theo từng kiểu, bộ khớp tự ghi lần nộp hoặc đưa vào hàng đợi,
/// Kế toán khớp tay hoặc từ chối ở trang Đối soát. Dữ liệu giả có tiền tố riêng, xóa khi test xong.
/// Cần BLUEMOON_TEST_CONNECTION, nếu không các test bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-020")]
public class OnlinePaymentApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _prefix = "QR" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    private readonly List<int> _periodIds = [];

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Giao dịch ngân hàng giữ khóa tới mã thanh toán và lần nộp; mã giữ khóa tới lần nộp, hộ, kỳ thu, tài khoản
            // Giao dịch sai nội dung không gắn mã nào, nên nhận ra theo tiền tố mã giao dịch demo của từng mã thanh toán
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
    public async Task ExactTransfer_IsRecordedAutomatically_AndResentTransactionIsIgnored()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "qr");
        var feeId = await CreateFeeItemAsync(admin);
        var householdId = await CreateHouseholdAsync(admin, "A", area: 50m); // 50 m² × 7.000 = 350.000 đ
        var periodId = await CreatePeriodAsync(admin, feeId);
        await LinkResidentAsync(householdId, roles.Resident.Id);
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);

        // Cư dân nộp một phần bằng QR
        var intent = await ReadAsync<PaymentIntentResponse>(await CreateIntentAsync(resident, periodId, 200_000m), HttpStatusCode.Created);
        Assert.Matches("^BM[A-HJ-NP-Z2-9]{8}$", intent.Reference);
        Assert.Equal((PaymentIntentStatus.ChoThanhToan, 200_000m), (intent.Status, intent.Amount));
        Assert.EndsWith(" " + intent.Reference, intent.TransferContent);
        Assert.Equal(TimeSpan.FromMinutes(15), intent.ExpiresAt - intent.CreatedAt);
        Assert.Equal($"/ngan-hang-demo/{intent.Reference}", intent.DemoBankUrl);

        // Ảnh QR là SVG, không lưu cache
        var qr = await resident.GetAsync(intent.QrImageUrl);
        Assert.Equal(HttpStatusCode.OK, qr.StatusCode);
        Assert.Equal("image/svg+xml", qr.Content.Headers.ContentType?.MediaType);
        Assert.Contains("<svg", await qr.Content.ReadAsStringAsync());
        Assert.Contains("no-store", qr.Headers.CacheControl?.ToString());

        // Quét QR: mở trang ngân hàng demo (cư dân đã đăng nhập)
        var bank = await OpenDemoBankAsync(resident, intent.Reference);
        var bankView = await ReadAsync<DemoBankIntentResponse>(
            await bank.GetAsync($"/api/ngan-hang-demo/{intent.Reference}"), HttpStatusCode.OK);
        Assert.Equal((200_000m, intent.TransferContent, DemoBank.AccountNumber),
            (bankView.Amount, bankView.TransferContent, bankView.AccountNumber));
        Assert.Equal("Ngân hàng BlueMoon", bankView.BankName);

        // AC-021: chuyển đúng mã, đúng số tiền thì tự ghi lần nộp
        var paid = await ReadAsync<DemoTransferResponse>(await TransferAsync(bank, intent.Reference, DemoTransferKind.Dung), HttpStatusCode.OK);
        Assert.Equal(BankReceiveOutcome.DaKhop, paid.Outcome);
        Assert.Matches("^BN-\\d{6}$", paid.ReceiptNumber);

        var afterPaid = await ReadAsync<PaymentIntentResponse>(await resident.GetAsync($"/api/cu-dan/thanh-toan/{intent.Id}"), HttpStatusCode.OK);
        Assert.Equal((PaymentIntentStatus.DaThanhToan, paid.ReceiptNumber), (afterPaid.Status, afterPaid.ReceiptNumber));
        var due = Assert.Single(await ReadAsync<List<ResidentDueResponse>>(
            await resident.GetAsync("/api/cu-dan/khoan-can-dong"), HttpStatusCode.OK), d => d.BillingPeriodId == periodId);
        Assert.Equal((200_000m, 150_000m, PaymentStatus.NopMotPhan), (due.TotalPaid, due.Remaining, due.Status));

        // AC-022: ngân hàng gửi lại đúng giao dịch đó thì nhận ra trùng, không ghi thêm
        var resent = await ReadAsync<DemoTransferResponse>(await TransferAsync(bank, intent.Reference, DemoTransferKind.GuiTrung), HttpStatusCode.OK);
        Assert.Equal(BankReceiveOutcome.Trung, resent.Outcome);

        // Chuyển thêm lần nữa vào mã đã dùng: vào hàng đợi, không tự ghi
        var again = await ReadAsync<DemoTransferResponse>(await TransferAsync(bank, intent.Reference, DemoTransferKind.Dung), HttpStatusCode.OK);
        Assert.Equal(BankReceiveOutcome.ChoDoiSoat, again.Outcome);
        Assert.Contains("đã được thanh toán trước đó", again.Message);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var payment = await db.Payments.SingleAsync(p => p.BillingPeriodId == periodId && p.HouseholdId == householdId);
        Assert.Equal((200_000m, PaymentMethod.ChuyenKhoan, intent.Reference, roles.Resident.Id, (string?)null),
            (payment.Amount, payment.Method, payment.Reference, payment.RecordedById, payment.ProofImagePath));
        var transactions = await db.BankTransactions.Where(t => t.IntentId == intent.Id).OrderBy(t => t.Id).ToListAsync();
        Assert.Equal([BankTransactionStatus.DaKhop, BankTransactionStatus.ChuaKhop], transactions.Select(t => t.Status));
        Assert.Equal(payment.Id, transactions[0].PaymentId);
        Assert.Equal(1, await db.AuditLogs.CountAsync(l => l.Action == AuditAction.AutoMatchBankTransfer
            && l.Target == transactions[0].Id.ToString() && l.Username == BankTransactionService.SystemActor));
    }

    [SkippableFact]
    public async Task WrongTransfers_AreQueued_ThenAccountantMatchesOrRejects_WithReason()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "qr");
        var feeId = await CreateFeeItemAsync(admin);
        var householdId = await CreateHouseholdAsync(admin, "A", area: 50m); // 350.000 đ
        var periodId = await CreatePeriodAsync(admin, feeId);
        await LinkResidentAsync(householdId, roles.Resident.Id);
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);
        var accountant = await LoginAsync(roles.Accountant, UserRole.KE_TOAN);

        var intent = await ReadAsync<PaymentIntentResponse>(await CreateIntentAsync(resident, periodId, 350_000m), HttpStatusCode.Created);
        var bank = await OpenDemoBankAsync(resident, intent.Reference);

        // AC-022: thiếu, thừa, sai nội dung đều không tự ghi, giữ giao dịch chờ xử lý
        foreach (var kind in new[] { DemoTransferKind.Thieu, DemoTransferKind.Thua, DemoTransferKind.SaiNoiDung })
        {
            var result = await ReadAsync<DemoTransferResponse>(await TransferAsync(bank, intent.Reference, kind), HttpStatusCode.OK);
            Assert.Equal(BankReceiveOutcome.ChoDoiSoat, result.Outcome);
            Assert.Null(result.ReceiptNumber);
        }
        Assert.Equal(0, await CountAsync(db => db.Payments.CountAsync(p => p.BillingPeriodId == periodId)));

        // Cư dân thấy mã vẫn chờ, kèm lý do giao dịch gần nhất chưa ghi được
        var pending = await ReadAsync<PaymentIntentResponse>(await resident.GetAsync($"/api/cu-dan/thanh-toan/{intent.Id}"), HttpStatusCode.OK);
        Assert.Equal(PaymentIntentStatus.ChoThanhToan, pending.Status);
        Assert.StartsWith("Chuyển thừa", pending.UnmatchedNote);

        // Hàng đợi của Kế toán có đủ ba giao dịch, kèm lý do
        var queue = await ReadAsync<List<BankTransactionResponse>>(
            await accountant.GetAsync("/api/doi-soat?trangThai=ChuaKhop"), HttpStatusCode.OK);
        var mine = queue.Where(t => t.ExternalId.StartsWith(DemoBank.ExternalIdPrefix(intent.Id))).OrderBy(t => t.Id).ToList();
        Assert.Equal(3, mine.Count);
        var (under, over, wrongContent) = (mine[0], mine[1], mine[2]);
        Assert.Equal((175_000m, "Chuyển thiếu: nhận 175.000 đ, mã thanh toán là 350.000 đ."), (under.Amount, under.MatchNote));
        Assert.Equal((householdId, periodId), (under.HouseholdId, under.BillingPeriodId));
        Assert.Equal(360_000m, over.Amount);
        Assert.Equal("Nội dung chuyển khoản không có mã thanh toán hợp lệ.", wrongContent.MatchNote);
        Assert.Null(wrongContent.HouseholdId);

        // Khớp tay: bắt buộc lý do; không ghi vượt số còn thiếu
        var noNote = await ReadAsync<ApiError>(await MatchAsync(accountant, under.Id, periodId, householdId, " "), HttpStatusCode.BadRequest);
        Assert.Equal("Hãy ghi lý do khớp tay để lưu vết đối soát.", noNote.Message);
        var tooMuch = await ReadAsync<ApiError>(await MatchAsync(accountant, over.Id, periodId, householdId, "Thử ghi thừa"), HttpStatusCode.BadRequest);
        Assert.Contains("350.000 đ", tooMuch.Message);

        var matched = await ReadAsync<BankTransactionResponse>(
            await MatchAsync(accountant, under.Id, periodId, householdId, "Cư dân xác nhận chuyển thiếu"), HttpStatusCode.OK);
        Assert.Equal(BankTransactionStatus.DaKhop, matched.Status);
        Assert.Matches("^BN-\\d{6}$", matched.ReceiptNumber);
        Assert.Equal(roles.Accountant.Username, matched.ReviewedBy);

        // Giao dịch đã xử lý thì không khớp lại được
        Assert.Equal(HttpStatusCode.Conflict,
            (await MatchAsync(accountant, under.Id, periodId, householdId, "Khớp lần hai")).StatusCode);

        // Từ chối: bắt buộc lý do
        Assert.Equal(HttpStatusCode.BadRequest, (await RejectAsync(accountant, wrongContent.Id, "")).StatusCode);
        var rejected = await ReadAsync<BankTransactionResponse>(
            await RejectAsync(accountant, wrongContent.Id, "Không rõ người chuyển, hoàn tiền ngoài hệ thống"), HttpStatusCode.OK);
        Assert.Equal((BankTransactionStatus.TuChoi, "Không rõ người chuyển, hoàn tiền ngoài hệ thống"),
            (rejected.Status, rejected.ReviewNote));

        var due = Assert.Single(await ReadAsync<List<ResidentDueResponse>>(
            await resident.GetAsync("/api/cu-dan/khoan-can-dong"), HttpStatusCode.OK), d => d.BillingPeriodId == periodId);
        Assert.Equal((175_000m, 175_000m), (due.TotalPaid, due.Remaining));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var payment = await db.Payments.SingleAsync(p => p.BillingPeriodId == periodId);
        Assert.Equal((175_000m, roles.Accountant.Id, intent.Reference), (payment.Amount, payment.RecordedById, payment.Reference));
        Assert.Equal(PaymentIntentStatus.DaThanhToan, (await db.PaymentIntents.SingleAsync(i => i.Id == intent.Id)).Status);
        Assert.Equal(1, await db.AuditLogs.CountAsync(l => l.Action == AuditAction.ManualMatchBankTransfer && l.Target == under.Id.ToString()));
        Assert.Equal(1, await db.AuditLogs.CountAsync(l => l.Action == AuditAction.RejectBankTransfer && l.Target == wrongContent.Id.ToString()));
    }

    [SkippableFact]
    public async Task InvalidAmounts_NewCodeCancelsOld_OtherHouseholdsCodeIsHidden()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "qr");
        var neighbour = await _accounts.SeedAsync("cudan_qr_b", UserRole.CU_DAN);
        var feeId = await CreateFeeItemAsync(admin);
        var householdA = await CreateHouseholdAsync(admin, "A", area: 50m); // 350.000 đ
        var householdB = await CreateHouseholdAsync(admin, "B", area: 40m);
        var periodId = await CreatePeriodAsync(admin, feeId);
        await LinkResidentAsync(householdA, roles.Resident.Id);
        await LinkResidentAsync(householdB, neighbour.Id);
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);
        var neighbourClient = await LoginAsync(neighbour, UserRole.CU_DAN);

        // Số tiền sai thì từ chối, không tạo mã
        Assert.Equal("Số tiền vượt số còn thiếu (350.000 đ). Không nhận nộp thừa.",
            (await ReadAsync<ApiError>(await CreateIntentAsync(resident, periodId, 350_001m), HttpStatusCode.BadRequest)).Message);
        Assert.Equal("Số tiền thanh toán tối thiểu là 1.000 đ.",
            (await ReadAsync<ApiError>(await CreateIntentAsync(resident, periodId, 999m), HttpStatusCode.BadRequest)).Message);
        Assert.Contains("số đồng nguyên",
            (await ReadAsync<ApiError>(await CreateIntentAsync(resident, periodId, 1_000.5m), HttpStatusCode.BadRequest)).Message);
        Assert.Equal(HttpStatusCode.NotFound, (await CreateIntentAsync(resident, 999_999_999, 1_000m)).StatusCode);
        Assert.Equal(0, await CountAsync(db => db.PaymentIntents.CountAsync(i => i.BillingPeriodId == periodId)));

        // Tạo mã mới thì mã cũ của cùng kỳ bị hủy; chuyển vào mã cũ thì vào hàng đợi
        var first = await ReadAsync<PaymentIntentResponse>(await CreateIntentAsync(resident, periodId, 100_000m), HttpStatusCode.Created);
        var second = await ReadAsync<PaymentIntentResponse>(await CreateIntentAsync(resident, periodId, 120_000m), HttpStatusCode.Created);
        Assert.NotEqual(first.Reference, second.Reference);
        var pendingList = await ReadAsync<List<PaymentIntentResponse>>(await resident.GetAsync("/api/cu-dan/thanh-toan/dang-cho"), HttpStatusCode.OK);
        Assert.Equal(second.Id, Assert.Single(pendingList).Id);
        Assert.Equal(PaymentIntentStatus.Huy,
            (await ReadAsync<PaymentIntentResponse>(await resident.GetAsync($"/api/cu-dan/thanh-toan/{first.Id}"), HttpStatusCode.OK)).Status);

        var bank = await OpenDemoBankAsync(resident, first.Reference);
        var cancelled = await ReadAsync<DemoTransferResponse>(await TransferAsync(bank, first.Reference, DemoTransferKind.Dung), HttpStatusCode.OK);
        Assert.Equal(BankReceiveOutcome.ChoDoiSoat, cancelled.Outcome);
        Assert.Contains("đã bị hủy", cancelled.Message);

        // Mã của hộ khác: trả như không tồn tại (không dò được)
        Assert.Equal(HttpStatusCode.NotFound, (await neighbourClient.GetAsync($"/api/cu-dan/thanh-toan/{second.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await neighbourClient.GetAsync($"/api/cu-dan/thanh-toan/{second.Id}/qr")).StatusCode);
        Assert.Empty(await ReadAsync<List<PaymentIntentResponse>>(
            await neighbourClient.GetAsync("/api/cu-dan/thanh-toan/dang-cho"), HttpStatusCode.OK));
        // Không giả lập chuyển khoản thay hộ khác được
        Assert.Equal(HttpStatusCode.NotFound, (await neighbourClient.GetAsync($"/api/ngan-hang-demo/{second.Reference}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await TransferAsync(neighbourClient, second.Reference, DemoTransferKind.Dung)).StatusCode);
        Assert.Equal(PaymentIntentStatus.ChoThanhToan,
            (await ReadAsync<PaymentIntentResponse>(await resident.GetAsync($"/api/cu-dan/thanh-toan/{second.Id}"), HttpStatusCode.OK)).Status);

        // Ngân hàng demo: mã không có hoặc sai định dạng thì 404
        Assert.Equal(HttpStatusCode.NotFound, (await bank.GetAsync("/api/ngan-hang-demo/BMAAAAAAAA")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await TransferAsync(bank, "khong-phai-ma", DemoTransferKind.Dung)).StatusCode);
    }

    [SkippableFact]
    public async Task Roles_AreEnforced()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "qr");
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);
        var accountant = await LoginAsync(roles.Accountant, UserRole.KE_TOAN);
        var bqt = await LoginAsync(roles.Bqt, UserRole.BQT);
        var anonymous = factory.CreateHttpsClient();

        // Đối soát: Kế toán và BQT; Cư dân bị chặn, chưa đăng nhập thì 401
        Assert.Equal(HttpStatusCode.OK, (await accountant.GetAsync("/api/doi-soat")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bqt.GetAsync("/api/doi-soat/ma-thanh-toan")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await resident.GetAsync("/api/doi-soat")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/doi-soat")).StatusCode);

        // Tạo mã: chỉ Cư dân
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateIntentAsync(accountant, 1, 1_000m)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/cu-dan/thanh-toan/dang-cho")).StatusCode);

        // Ngân hàng demo: chỉ Cư dân; chưa đăng nhập thì API trả 401, trang chuyển sang đăng nhập rồi quay lại
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/ngan-hang-demo/BMAAAAAAAA")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.GetAsync("/api/ngan-hang-demo/BMAAAAAAAA")).StatusCode);
        var page = await anonymous.GetAsync("/ngan-hang-demo/BMAAAAAAAA");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Contains("/login?ReturnUrl=%2Fngan-hang-demo%2FBMAAAAAAAA", page.Headers.Location?.OriginalString);

        // Tài khoản cư dân chưa liên kết hộ
        Assert.Equal("Tài khoản chưa được liên kết với hộ gia đình nào.",
            (await ReadAsync<ApiError>(await CreateIntentAsync(resident, 1, 1_000m), HttpStatusCode.NotFound)).Message);
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync("/api/ngan-hang-demo/BMAAAAAAAA")).StatusCode);
    }

    [SkippableFact]
    public async Task DemoBankFlagOff_HidesQrPayment_AndDemoBank()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "qr");
        await using var app = factory.WithWebHostBuilder(builder => builder.UseSetting("Features:DemoBank", "false"));
        var resident = await ServicesTestSupport.LoginAsync(app, roles.Resident, UserRole.CU_DAN, TestAccounts.Password);

        var create = await resident.PostAsJsonAsync("/api/cu-dan/thanh-toan",
            new CreatePaymentIntentRequest { BillingPeriodId = 1, Amount = 1_000m }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
        var (code, _) = await UiFlow.ReadErrorAsync(create);
        Assert.Equal("FEATURE_UNAVAILABLE", code);

        var portal = await (await resident.GetAsync("/cu-dan/khoan-can-dong")).Content.ReadAsStringAsync();
        Assert.Contains("data-qr-enabled=\"false\"", portal);

        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync("/api/ngan-hang-demo/BMAAAAAAAA")).StatusCode);
        Assert.Contains("Trang ngân hàng chưa được bật.", await (await resident.GetAsync("/ngan-hang-demo/BMAAAAAAAA")).Content.ReadAsStringAsync());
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

    /// <summary>Cư dân mở trang ngân hàng demo của mã; trang phải có token chống CSRF cho demo-bank.js gửi lệnh chuyển khoản.</summary>
    private static async Task<HttpClient> OpenDemoBankAsync(HttpClient resident, string reference)
    {
        var page = await resident.GetAsync($"/ngan-hang-demo/{reference}");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Matches("id=\"csrfToken\"[^>]*data-token=\"[^\"]+\"", html);
        Assert.Contains($"data-reference=\"{reference}\"", html);
        return resident;
    }

    private static Task<HttpResponseMessage> CreateIntentAsync(HttpClient client, int periodId, decimal amount) =>
        client.PostAsJsonAsync("/api/cu-dan/thanh-toan",
            new CreatePaymentIntentRequest { BillingPeriodId = periodId, Amount = amount }, Json);

    private static Task<HttpResponseMessage> TransferAsync(HttpClient bank, string reference, DemoTransferKind kind) =>
        bank.PostAsJsonAsync($"/api/ngan-hang-demo/{reference}/chuyen-khoan", new DemoTransferRequest { Kind = kind }, Json);

    private static Task<HttpResponseMessage> MatchAsync(HttpClient client, int transactionId, int periodId, int householdId, string note) =>
        client.PostAsJsonAsync($"/api/doi-soat/{transactionId}/khop",
            new MatchBankTransactionRequest { BillingPeriodId = periodId, HouseholdId = householdId, Note = note }, Json);

    private static Task<HttpResponseMessage> RejectAsync(HttpClient client, int transactionId, string note) =>
        client.PostAsJsonAsync($"/api/doi-soat/{transactionId}/tu-choi", new RejectBankTransactionRequest { Note = note }, Json);

    /// <summary>Gắn tài khoản cư dân vào nhân khẩu của hộ (bước duyệt liên kết đã có test riêng ở PBI cổng cư dân).</summary>
    private async Task LinkResidentAsync(int householdId, int userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var updated = await db.Residents.Where(r => r.Household.Id == householdId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.UserId, (int?)userId));
        Assert.Equal(1, updated);
    }

    private async Task<int> CreateFeeItemAsync(HttpClient admin)
    {
        var fee = await ReadAsync<FeeItemResponse>(await admin.PostAsJsonAsync("/api/khoan-thu", new CreateFeeItemRequest
        {
            Code = _prefix + "_DV",
            Name = "Phí test thanh toán QR",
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

    private async Task<int> CreateHouseholdAsync(HttpClient admin, string suffix, decimal area)
    {
        var buildingId = await TestBuilding.IdAsync(admin, "Tòa test thanh toán QR");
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
                    FullName = "Lê Văn Quét",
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
