using SOFIA.API.Extensions;

namespace SOFIA.IntegrationTests.Api;

public class ExportExtensionsTests
{
    [Fact]
    public void ToPeruString_ShouldShowThePreviousDay_WhenUtcTimeIsEarlyMorning()
    {
        var utc = new DateTime(2026, 12, 11, 3, 30, 0, DateTimeKind.Utc);

        var text = utc.ToPeruString("dd/MM/yyyy HH:mm");

        _ = text.Should().Be("10/12/2026 22:30");
    }

    [Fact]
    public void ToPeruString_ShouldTreatUnspecifiedKindAsUtc()
    {
        var unspecified = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Unspecified);

        var text = unspecified.ToPeruString("HH:mm");

        _ = text.Should().Be("07:00");
    }

    [Fact]
    public void ToPeruString_ShouldReturnNull_WhenNullableValueIsNull()
    {
        DateTime? value = null;

        _ = value.ToPeruString("dd/MM/yyyy").Should().BeNull();
    }

    [Fact]
    public void ToPeruString_ShouldConvertDateTimeOffset()
    {
        var instant = new DateTimeOffset(2026, 12, 11, 2, 0, 0, TimeSpan.Zero);

        _ = instant.ToPeruString("dd/MM/yyyy HH:mm").Should().Be("10/12/2026 21:00");
    }
}
