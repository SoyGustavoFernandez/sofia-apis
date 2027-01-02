using FluentAssertions;
using SOFIA.Application.Security;

namespace SOFIA.UnitTests.Security;

public class PasswordRecoveryEmailTests
{
    private const string Link = "https://app.sofia.test/auth/reset-password#token=abc-123&usuario=ana";

    [Fact]
    public void Build_ShouldFillBothPartsFromTheEmbeddedTemplates()
    {
        var message = PasswordRecoveryEmail.Build("ana@farmacia.pe", "Ana", "ana", "Botica Sur", Link);

        _ = message.To.Should().Be("ana@farmacia.pe");
        _ = message.Subject.Should().Be(PasswordRecoveryEmail.Subject + " - Botica Sur");
        _ = message.TextBody.Should().Contain("de la empresa Botica Sur en Kompila Farmacia");
        _ = message.TextBody.Should().Contain("Hola, Ana:").And.Contain(Link).And.Contain("1 hora").And.NotContain("{{");
        _ = message.HtmlBody.Should().Contain("<!DOCTYPE html>").And.Contain("href=\"https://app.sofia.test/auth/reset-password#token=abc-123&amp;usuario=ana\"").And.NotContain("{{");
    }

    [Fact]
    public void Build_ShouldHtmlEncodeTheEmployeeName_InTheHtmlPart()
    {
        var message = PasswordRecoveryEmail.Build("ana@farmacia.pe", "<script>x</script>", "ana", "<b>Botica</b>\r\nSur", Link);

        _ = message.HtmlBody.Should().Contain("&lt;script&gt;x&lt;/script&gt;").And.NotContain("<script>");
        _ = message.HtmlBody.Should().Contain("&lt;b&gt;Botica&lt;/b&gt;").And.NotContain("<b>");
        _ = message.Subject.Should().NotContain("\n").And.NotContain("\r");
    }
}
