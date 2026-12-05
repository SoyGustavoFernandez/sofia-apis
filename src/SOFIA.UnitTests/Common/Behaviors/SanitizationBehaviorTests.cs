using FluentAssertions;
using Moq;
using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat.Commands.GuardarConfiguracionSunat;
using SOFIA.Application.Sunat.Commands.RecibirWebhookSunat;
using SOFIA.Domain.Common;

namespace SOFIA.UnitTests.Common.Behaviors;

public class SanitizationBehaviorTests
{
    private readonly Mock<ISanitizer> _sanitizer = new();

    public SanitizationBehaviorTests() =>
        _sanitizer.Setup(s => s.Sanitize(It.IsAny<string>())).Returns((string valor) => $"limpio:{valor}");

    [Fact]
    public async Task Handle_BillingSecrets_AreNeverRewritten()
    {
        var command = new GuardarConfiguracionSunatCommand(Guid.NewGuid(), "a<b>&c", "whsec_<x>", true, DateTime.UtcNow);
        GuardarConfiguracionSunatCommand? recibido = null;

        _ = await new SanitizationBehavior<GuardarConfiguracionSunatCommand, Result>(_sanitizer.Object)
            .Handle(command, _ => { recibido = command; return Task.FromResult(Result.Success()); }, CancellationToken.None);

        _ = recibido!.ApiKey.Should().Be("a<b>&c");
        _ = recibido.WebhookSecret.Should().Be("whsec_<x>");
    }

    [Fact]
    public async Task Handle_WebhookSignature_IsNeverRewritten()
    {
        var command = new RecibirWebhookSunatCommand(Guid.NewGuid(), "t=1,v1=<abc>", [1]);

        _ = await new SanitizationBehavior<RecibirWebhookSunatCommand, Result>(_sanitizer.Object)
            .Handle(command, _ => Task.FromResult(Result.Success()), CancellationToken.None);

        _ = command.FirmaWebhook.Should().Be("t=1,v1=<abc>");
        _sanitizer.Verify(s => s.Sanitize(It.IsAny<string>()), Times.Never);
    }
}
