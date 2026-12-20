using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Services;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// PBI-020 (AC-021, AC-022): bộ khớp giao dịch chỉ tự ghi lần nộp khi đủ bằng chứng; mọi trường hợp thiếu, thừa, sai nội
/// dung, hết hạn, mã đã dùng hoặc đã hủy đều vào hàng đợi kèm lý do. Kèm định dạng mã giao dịch và nhãn tiếng Việt.
/// </summary>
[Trait("PBI", "PBI-020")]
public class TransactionMatcherTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static IntentSnapshot Pending(decimal amount = 500_000m) =>
        new(PaymentIntentStatus.ChoThanhToan, amount, Now.AddMinutes(15));

    // ===== Bộ khớp =====

    [Fact]
    public void ExactAmount_ForPendingIntent_WithEnoughRemaining_Matches()
    {
        var decision = TransactionMatcher.Decide(Pending(), "in", 500_000m, remaining: 800_000m, Now);

        Assert.True(decision.IsMatch);
        Assert.Null(decision.Reason);
    }

    [Fact]
    public void TransferTypeIsCaseInsensitive()
    {
        Assert.True(TransactionMatcher.Decide(Pending(), "IN", 500_000m, 500_000m, Now).IsMatch);
    }

    [Theory]
    [InlineData("out", "Không phải giao dịch tiền vào.")]
    [InlineData("", "Không phải giao dịch tiền vào.")]
    public void MoneyOut_IsQueued(string transferType, string reason)
    {
        var decision = TransactionMatcher.Decide(Pending(), transferType, 500_000m, 500_000m, Now);

        Assert.Equal(MatchDecision.Queue(reason), decision);
    }

    [Fact]
    public void NoIntent_IsQueued()
    {
        var decision = TransactionMatcher.Decide(null, "in", 500_000m, 500_000m, Now);

        Assert.Equal("Nội dung chuyển khoản không có mã thanh toán hợp lệ.", decision.Reason);
        Assert.False(decision.IsMatch);
    }

    [Theory]
    [InlineData(PaymentIntentStatus.DaThanhToan, "Mã thanh toán này đã được thanh toán trước đó.")]
    [InlineData(PaymentIntentStatus.Huy, "Mã thanh toán đã bị hủy vì cư dân tạo mã mới cho kỳ này.")]
    [InlineData(PaymentIntentStatus.HetHan, "Tiền về sau khi mã thanh toán đã hết hạn.")]
    public void ClosedIntent_IsQueued(PaymentIntentStatus status, string reason)
    {
        var intent = new IntentSnapshot(status, 500_000m, Now.AddMinutes(15));

        Assert.Equal(MatchDecision.Queue(reason), TransactionMatcher.Decide(intent, "in", 500_000m, 500_000m, Now));
    }

    [Fact]
    public void MoneyArrivingAfterExpiry_IsQueued_EvenIfStatusNotYetUpdated()
    {
        var intent = new IntentSnapshot(PaymentIntentStatus.ChoThanhToan, 500_000m, Now.AddSeconds(-1));

        var decision = TransactionMatcher.Decide(intent, "in", 500_000m, 500_000m, Now);

        Assert.Equal("Tiền về sau khi mã thanh toán đã hết hạn.", decision.Reason);
    }

    [Fact]
    public void MoneyArrivingExactlyAtExpiry_StillMatches()
    {
        var intent = new IntentSnapshot(PaymentIntentStatus.ChoThanhToan, 500_000m, Now);

        Assert.True(TransactionMatcher.Decide(intent, "in", 500_000m, 500_000m, Now).IsMatch);
    }

    [Fact]
    public void Underpayment_IsQueued_WithBothAmounts()
    {
        var decision = TransactionMatcher.Decide(Pending(), "in", 250_000m, 500_000m, Now);

        Assert.Equal("Chuyển thiếu: nhận 250.000 đ, mã thanh toán là 500.000 đ.", decision.Reason);
    }

    [Fact]
    public void Overpayment_IsQueued_NotRecordedAboveTheIntent()
    {
        var decision = TransactionMatcher.Decide(Pending(), "in", 510_000m, 900_000m, Now);

        Assert.Equal("Chuyển thừa: nhận 510.000 đ, mã thanh toán là 500.000 đ. Không tự ghi vượt.", decision.Reason);
    }

    [Fact]
    public void HouseholdAlreadyPaidInFull_WhileWaiting_IsQueued()
    {
        var decision = TransactionMatcher.Decide(Pending(), "in", 500_000m, remaining: 0m, Now);

        Assert.Equal("Hộ đã nộp đủ kỳ này trong lúc chờ tiền về.", decision.Reason);
    }

    [Fact]
    public void HouseholdPaidPartWhileWaiting_SoIntentNowExceedsRemaining_IsQueued()
    {
        var decision = TransactionMatcher.Decide(Pending(), "in", 500_000m, remaining: 200_000m, Now);

        Assert.Equal("Hộ chỉ còn thiếu 200.000 đ (đã nộp thêm trong lúc chờ tiền về).", decision.Reason);
    }

    // ===== Mã giao dịch =====

    [Fact]
    public void NewReference_HasPrefix_LengthAndAllowedCharacters()
    {
        for (var i = 0; i < 200; i++)
        {
            var reference = PaymentReference.New();

            Assert.Equal(PaymentReference.Length, reference.Length);
            Assert.StartsWith("BM", reference);
            Assert.All(reference[2..], c => Assert.Contains(c, PaymentReference.Alphabet));
            Assert.True(PaymentReference.IsWellFormed(reference));
        }
    }

    [Fact]
    public void Alphabet_Has32DistinctCharacters_WithoutConfusingOnes()
    {
        Assert.Equal(32, PaymentReference.Alphabet.Distinct().Count());
        Assert.DoesNotContain('I', PaymentReference.Alphabet);
        Assert.DoesNotContain('O', PaymentReference.Alphabet);
        Assert.DoesNotContain('0', PaymentReference.Alphabet);
        Assert.DoesNotContain('1', PaymentReference.Alphabet);
    }

    [Theory]
    [InlineData("Thanh toan can ho A-501 ky 12/2026 BM7K3QZ9PA", new[] { "BM7K3QZ9PA" })]
    [InlineData("thanh toan bm7k3qz9pa", new[] { "BM7K3QZ9PA" })]          // ngân hàng đổi chữ thường
    [InlineData("MBVCB.123.BM7K3QZ9PA.CT tu 0123", new[] { "BM7K3QZ9PA" })] // dính liền ký tự khác
    [InlineData("BM7K3QZ9PA BM7K3QZ9PA BMABCDEFGH", new[] { "BM7K3QZ9PA", "BMABCDEFGH" })]
    [InlineData("Chuyen tien phi chung cu", new string[0])]
    [InlineData("BM7K3QZ9P", new string[0])]                               // thiếu một ký tự
    [InlineData("BMIIIIIIII", new string[0])]                              // chữ I không có trong bảng chữ
    [InlineData("", new string[0])]
    [InlineData(null, new string[0])]
    public void FindIn_ExtractsReferencesFromContent(string? content, string[] expected)
    {
        Assert.Equal(expected, PaymentReference.FindIn(content));
    }

    [Theory]
    [InlineData("BM7K3QZ9PA", true)]
    [InlineData("bm7k3qz9pa", false)]
    [InlineData("XX7K3QZ9PA", false)]
    [InlineData("BM7K3QZ9PAX", false)]
    [InlineData(null, false)]
    public void IsWellFormed_RequiresExactUppercaseFormat(string? value, bool expected)
    {
        Assert.Equal(expected, PaymentReference.IsWellFormed(value));
    }

    [Fact]
    public void TransferContent_IsAsciiOnly_AndEndsWithReference()
    {
        var content = PaymentReference.TransferContent("Đ-Tòa A-501", 2026, 3, "BM7K3QZ9PA");

        Assert.Equal("Thanh toan can ho D-Toa A-501 ky 03/2026 BM7K3QZ9PA", content);
        Assert.All(content, c => Assert.True(c < 128));
        Assert.Equal(new[] { "BM7K3QZ9PA" }, PaymentReference.FindIn(content));
    }

    // ===== Nhãn =====

    [Fact]
    public void EveryStatusAndDemoKind_HasExactlyOneVietnameseLabel()
    {
        AssertCovers(OnlinePaymentLabels.IntentStatuses.Select(x => (x.Status, x.Label)));
        AssertCovers(OnlinePaymentLabels.TransactionStatuses.Select(x => (x.Status, x.Label)));
        AssertCovers(OnlinePaymentLabels.DemoTransfers.Select(x => (x.Kind, x.Label)));
    }

    private static void AssertCovers<T>(IEnumerable<(T Value, string Label)> labels) where T : struct, Enum
    {
        var list = labels.ToList();
        Assert.Equal(Enum.GetValues<T>().Order(), list.Select(x => x.Value).Order());
        Assert.All(list, x => Assert.False(string.IsNullOrWhiteSpace(x.Label)));
        Assert.All(list, x => Assert.NotEqual(x.Value.ToString(), x.Label));
        Assert.Equal(list.Count, list.Select(x => x.Label).Distinct().Count());
    }
}
