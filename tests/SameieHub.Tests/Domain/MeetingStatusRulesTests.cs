
using SameieHub.Domain;

namespace SameieHub.Tests.Domain;

public class MeetingStatusRulesTests
{
    [Theory]
    [InlineData(MeetingStatus.Planned, MeetingStatus.Planned, false)]
    [InlineData(MeetingStatus.Planned, MeetingStatus.Held, true)]
    [InlineData(MeetingStatus.Planned, MeetingStatus.Approved, false)]
    [InlineData(MeetingStatus.Planned, MeetingStatus.Cancelled, true)]

    [InlineData(MeetingStatus.Held, MeetingStatus.Planned, true)]
    [InlineData(MeetingStatus.Held, MeetingStatus.Held, false)]
    [InlineData(MeetingStatus.Held, MeetingStatus.Approved, true)]
    [InlineData(MeetingStatus.Held, MeetingStatus.Cancelled, false)]

    [InlineData(MeetingStatus.Approved, MeetingStatus.Planned, false)]
    [InlineData(MeetingStatus.Approved, MeetingStatus.Held, true)]
    [InlineData(MeetingStatus.Approved, MeetingStatus.Approved, false)]
    [InlineData(MeetingStatus.Approved, MeetingStatus.Cancelled, false)]

    [InlineData(MeetingStatus.Cancelled, MeetingStatus.Planned, true)]
    [InlineData(MeetingStatus.Cancelled, MeetingStatus.Held, false)]
    [InlineData(MeetingStatus.Cancelled, MeetingStatus.Approved, false)]
    [InlineData(MeetingStatus.Cancelled, MeetingStatus.Cancelled, false)]
    public void CanChange_AllStatusCombinations_ReturnsExpectedResult(
        MeetingStatus from,
        MeetingStatus to,
        bool expected)
    {
        // Act
        bool actual = MeetingStatusRules.CanChange(from, to);

        // Assert
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(MeetingStatus.Planned, true)]
    [InlineData(MeetingStatus.Held, true)]
    [InlineData(MeetingStatus.Approved, false)]
    [InlineData(MeetingStatus.Cancelled, false)]
    public void CanEdit_EachStatus_ReturnsExpectedResult(
        MeetingStatus status,
        bool expected)
    {
        // Act
        bool actual = MeetingStatusRules.CanEdit(status);

        // Assert
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(MeetingStatus.Planned, MeetingStatus.Held)]
    [InlineData(MeetingStatus.Planned, MeetingStatus.Cancelled)]
    [InlineData(MeetingStatus.Held, MeetingStatus.Approved)]
    [InlineData(MeetingStatus.Held, MeetingStatus.Planned)]
    [InlineData(MeetingStatus.Approved, MeetingStatus.Held)]
    [InlineData(MeetingStatus.Cancelled, MeetingStatus.Planned)]
    public void EnsureCanChange_ValidTransition_DoesNotThrow(
    MeetingStatus from,
    MeetingStatus to)
    {
        // Act
        MeetingStatusRules.EnsureCanChange(from, to);
    }

    [Theory]
    [InlineData(MeetingStatus.Planned, MeetingStatus.Approved)]
    [InlineData(MeetingStatus.Held, MeetingStatus.Cancelled)]
    [InlineData(MeetingStatus.Approved, MeetingStatus.Cancelled)]
    public void EnsureCanChange_InvalidTransition_ThrowsException(
        MeetingStatus from,
        MeetingStatus to)
    {
        // Act og Assert
        Assert.Throws<InvalidOperationException>(() =>
            MeetingStatusRules.EnsureCanChange(from, to));
    }


    [Theory]
    [InlineData(MeetingStatus.Planned)]
    [InlineData(MeetingStatus.Held)]
    public void EnsureCanEdit_EditableStatus_DoesNotThrow(
        MeetingStatus status)
    {
        // Act
        MeetingStatusRules.EnsureCanEdit(status);
    }

    [Theory]
    [InlineData(MeetingStatus.Approved)]
    [InlineData(MeetingStatus.Cancelled)]
    public void EnsureCanEdit_LockedStatus_ThrowsException(
        MeetingStatus status)
    {
        // Act og Assert
        Assert.Throws<InvalidOperationException>(() =>
            MeetingStatusRules.EnsureCanEdit(status));
    }


    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void CanChange_InvalidFrom_ThrowsArgumentOutOfRange(
        int value)
    {
        var invalid = (MeetingStatus)value;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeetingStatusRules.CanChange(invalid, MeetingStatus.Held));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void CanChange_InvalidTo_ThrowsArgumentOutOfRange(
        int value)
    {
        var invalid = (MeetingStatus)value;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeetingStatusRules.CanChange(MeetingStatus.Planned, invalid));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void EnsureCanChange_InvalidStatus_ThrowsArgumentOutOfRange(
        int value)
    {
        var invalid = (MeetingStatus)value;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeetingStatusRules.EnsureCanChange(invalid, MeetingStatus.Held));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeetingStatusRules.EnsureCanChange(MeetingStatus.Planned, invalid));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void CanEdit_InvalidStatus_ThrowsArgumentOutOfRange(
        int value)
    {
        var invalid = (MeetingStatus)value;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeetingStatusRules.CanEdit(invalid));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void EnsureCanEdit_InvalidStatus_ThrowsArgumentOutOfRange(
        int value)
    {
        var invalid = (MeetingStatus)value;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeetingStatusRules.EnsureCanEdit(invalid));
    }


    [Fact]
    public void ApprovedMeeting_CanReopenAndThenBeEdited()
    {
        // Arrange
        var status = MeetingStatus.Approved;

        // Assert: Godkjent møte er låst.
        Assert.False(MeetingStatusRules.CanEdit(status));

        // Act: Kontroller at gjenåpning er tillatt.
        bool canReopen = MeetingStatusRules.CanChange(
            status, MeetingStatus.Held);

        // Assert
        Assert.True(canReopen);

        // Simuler statusendringen.
        status = MeetingStatus.Held;

        // Nå er møtet redigerbart igjen.
        Assert.True(MeetingStatusRules.CanEdit(status));
    }

}
