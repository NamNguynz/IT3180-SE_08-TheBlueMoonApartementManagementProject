using BlueMoonApartementManagementConsole.Models;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Nhãn trạng thái ô gửi xe (ParkingLabels) phủ đủ mọi giá trị của ParkingSlotStatus.
/// Thêm trạng thái mới mà quên nhãn thì chú thích lưới thiếu một dòng; test này báo ngay trên CI.
/// </summary>
public class ParkingLabelsTests
{
    [Fact]
    public void EverySlotStatus_HasExactlyOneLabel()
    {
        var labelled = ParkingLabels.All.Select(x => x.Status).ToList();

        Assert.Equal(Enum.GetValues<ParkingSlotStatus>().Order(), labelled.Order());
        Assert.Equal(labelled.Count, labelled.Distinct().Count());
    }

    [Fact]
    public void Labels_AreVietnamese_NonEmpty_AndUnique()
    {
        var labels = ParkingLabels.All.Select(x => x.Label).ToList();

        Assert.All(labels, l => Assert.False(string.IsNullOrWhiteSpace(l)));
        Assert.Equal(labels.Count, labels.Distinct().Count());
        Assert.All(ParkingLabels.All, x => Assert.NotEqual(x.Status.ToString(), x.Label));
    }

    [Fact]
    public void LabelOf_ReturnsTheLabel_AndFallsBackToEnumName()
    {
        Assert.Equal("Chỗ gửi xe", ParkingLabels.LabelOf(ParkingSlotStatus.ChoGuiXe));
        Assert.Equal("99", ParkingLabels.LabelOf((ParkingSlotStatus)99));
    }
}
