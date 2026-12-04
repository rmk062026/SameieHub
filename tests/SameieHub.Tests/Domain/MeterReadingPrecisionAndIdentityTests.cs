using System.Globalization;
using SameieHub.Domain;

namespace SameieHub.Tests.Domain;

public class MeterReadingPrecisionAndIdentityTests
{
    private static readonly DateTime ReadAt = new(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Registered = new(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc);

    private static decimal Number(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);

    private static MeterReading NewReading(decimal kwh)
    {
        return new MeterReading(3, new MeterReadingDetails { ReadAt = ReadAt, Kwh = kwh }, Registered);
    }

    [Theory]
    [InlineData("0.000001")]
    [InlineData("1234.567891")]
    [InlineData("9999999.999999")]
    public void Kwh_WithUpToSixDecimals_IsKeptExactly(string text)
    {
        Assert.Equal(Number(text), NewReading(Number(text)).Kwh);
    }

    [Theory]
    [InlineData("0.0000001")]
    [InlineData("1.1234567")]
    [InlineData("9999998.0000000000000000001")]
    [InlineData("9999999.9999999")]
    public void Kwh_WithMoreThanSixDecimals_IsRejectedNotRounded(string text)
    {
        var exception = Assert.Throws<ArgumentException>(() => NewReading(Number(text)));

        Assert.Equal("Kwh", exception.ParamName);
    }

    [Fact]
    public void Kwh_WithTrailingZerosAfterTheSixthDecimal_IsTheSameValueAndIsAccepted()
    {
        Assert.Equal(1.123456m, NewReading(1.1234560000m).Kwh);
    }

    [Fact]
    public void NewReadings_GetTheirOwnPublicId()
    {
        var first = NewReading(1m);
        var second = NewReading(1m);

        Assert.NotEqual(Guid.Empty, first.PublicId);
        Assert.NotEqual(first.PublicId, second.PublicId);
    }

    [Fact]
    public void NewMeters_GetTheirOwnPublicId()
    {
        var main = Meter.CreateMain(1, "Hovedmåler", Registered);
        var sub = Meter.CreateSub(1, 2, "Undermåler", 1, Registered);

        Assert.NotEqual(Guid.Empty, main.PublicId);
        Assert.NotEqual(main.PublicId, sub.PublicId);
    }

    [Fact]
    public void CorrectingDeletingAndRestoring_KeepsThePublicId()
    {
        var reading = NewReading(100m);
        var publicId = reading.PublicId;

        reading.Correct(new MeterReadingDetails { ReadAt = ReadAt, Kwh = 101m }, Registered.AddDays(1));
        reading.Delete(Registered.AddDays(2));
        reading.Restore(Registered.AddDays(3));

        Assert.Equal(publicId, reading.PublicId);
    }

    [Fact]
    public void Delete_MarksTheReadingAndKeepsItsValues()
    {
        var reading = NewReading(100.000001m);
        var now = Registered.AddDays(1);

        reading.Delete(now);

        Assert.True(reading.IsDeleted);
        Assert.Equal(now, reading.DeletedAt);
        Assert.Equal(now, reading.UpdatedAt);
        Assert.Equal(100.000001m, reading.Kwh);
        Assert.Equal(ReadAt, reading.ReadAt);
    }

    [Fact]
    public void ADeletedReading_CannotBeDeletedAgainOrCorrected()
    {
        var reading = NewReading(100m);
        reading.Delete(Registered.AddDays(1));

        Assert.Throws<InvalidOperationException>(() => reading.Delete(Registered.AddDays(2)));
        Assert.Throws<InvalidOperationException>(() => reading.Correct(reading.ToDetails(), Registered.AddDays(2)));
    }

    [Fact]
    public void Restore_OnlyWorksOnADeletedReading()
    {
        var reading = NewReading(100m);

        Assert.Throws<InvalidOperationException>(() => reading.Restore(Registered.AddDays(1)));

        reading.Delete(Registered.AddDays(1));
        reading.Restore(Registered.AddDays(2));

        Assert.False(reading.IsDeleted);
        Assert.Null(reading.DeletedAt);
    }
}
