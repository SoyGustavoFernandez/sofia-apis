using FluentAssertions;
using FluentValidation.TestHelper;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Sunat;
using SOFIA.Application.Sunat.Commands.GuardarConfiguracionSunat;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Sunat;

public class GuardarConfiguracionSunatCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _context = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Mock<ISecretosSunat> _secretos = new();
    private readonly List<SunatTenantConfig> _configs = [];
    private readonly List<SunatTenantConfig> _agregadas = [];
    private readonly Empresa _empresa = Empresa.Create("Botica QA", null).Value!;

    public GuardarConfiguracionSunatCommandHandlerTests()
    {
        _ = _currentUser.Setup(u => u.EsAdminPlataforma).Returns(true);
        _ = _context.Setup(c => c.Empresas).Returns(new List<Empresa> { _empresa }.BuildMockDbSet().Object);
        _ = _context.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _ = _secretos.Setup(s => s.Cifrar(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<PropositoSecretoSunat>()))
            .Returns((string valor, Guid empresa, PropositoSecretoSunat proposito) => Result.Success($"v1.{proposito}.{valor.Length}"));
    }

    private Task<Result> Guardar(string? apiKey, string? webhook = null, bool habilitado = true, DateTime? desde = null, Guid? empresaId = null)
    {
        var set = _configs.BuildMockDbSet();
        _ = set.Setup(s => s.Add(It.IsAny<SunatTenantConfig>())).Callback<SunatTenantConfig>(_agregadas.Add);
        _ = _context.Setup(c => c.SUNATConfiguraciones).Returns(set.Object);
        return new GuardarConfiguracionSunatCommandHandler(_context.Object, _currentUser.Object, _secretos.Object)
            .Handle(new GuardarConfiguracionSunatCommand(empresaId ?? _empresa.Id, apiKey, webhook, habilitado, desde ?? new DateTime(2026, 12, 1, 5, 0, 0, DateTimeKind.Utc)), CancellationToken.None);
    }

    [Fact]
    public async Task Handle_FirstConfiguration_EncryptsTheTrimmedSecretsBoundToTheCompany()
    {
        var apiKey = SunatTestData.ApiKey();
        var webhook = SunatTestData.Secreto();

        var result = await Guardar($"  {apiKey}\r\n", $"{webhook}\n");

        _ = result.IsSuccess.Should().BeTrue();
        var config = _agregadas.Should().ContainSingle().Subject;
        _ = config.TenantId.Should().Be(_empresa.Id);
        _ = config.Habilitado.Should().BeTrue();
        _ = config.ApiKeyCifrada.Should().NotContain(apiKey);
        _secretos.Verify(s => s.Cifrar(apiKey, _empresa.Id, PropositoSecretoSunat.ApiKey), Times.Once);
        _secretos.Verify(s => s.Cifrar(webhook, _empresa.Id, PropositoSecretoSunat.WebhookSecret), Times.Once);
    }

    [Fact]
    public async Task Handle_FirstConfigurationWithoutApiKey_IsRejected()
    {
        var result = await Guardar(null);

        _ = result.Error.Code.Should().Be("SunatConfiguracion.ApiKey.Requerida");
        _ = _agregadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_UpdateWithoutSecrets_KeepsTheStoredOnesAndChangesTheFlags()
    {
        var existente = SunatTenantConfig.Create(_empresa.Id, "v1.api.previa", "v1.webhook.previo", true, DateTime.UtcNow).Value!;
        _configs.Add(existente);

        var result = await Guardar(null, null, habilitado: false);

        _ = result.IsSuccess.Should().BeTrue();
        _ = existente.ApiKeyCifrada.Should().Be("v1.api.previa");
        _ = existente.WebhookSecretCifrado.Should().Be("v1.webhook.previo");
        _ = existente.Habilitado.Should().BeFalse();
        _ = existente.DesdeUtc.Should().Be(new DateTime(2026, 12, 1, 5, 0, 0, DateTimeKind.Utc));
        _secretos.Verify(s => s.Cifrar(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<PropositoSecretoSunat>()), Times.Never);
    }

    [Fact]
    public async Task Handle_UnspecifiedDate_IsTakenAsUtc()
    {
        _ = await Guardar(SunatTestData.ApiKey(), desde: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Unspecified));

        _ = _agregadas.Single().DesdeUtc.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public async Task Handle_CallerIsNotThePlatformOperator_IsForbidden()
    {
        _ = _currentUser.Setup(u => u.EsAdminPlataforma).Returns(false);

        var result = await Guardar(SunatTestData.ApiKey());

        _ = result.StatusCode.Should().Be(403);
        _ = _agregadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_UnknownCompany_IsNotFound()
    {
        var result = await Guardar(SunatTestData.ApiKey(), empresaId: Guid.NewGuid());

        _ = result.Error.Code.Should().Be("Empresa.NotFound");
        _ = result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Handle_EncryptionUnavailable_FailsWithoutSaving()
    {
        _ = _secretos.Setup(s => s.Cifrar(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<PropositoSecretoSunat>()))
            .Returns(Result.Failure<string>(Error.Failure("SecretosSunat.SinClave", "no key")));

        var result = await Guardar(SunatTestData.ApiKey());

        _ = result.StatusCode.Should().Be(503);
        _context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("abc def")]
    [InlineData("claveñ")]
    public void Validate_ApiKeyWithSpacesOrNonAscii_Fails(string apiKey) =>
        new GuardarConfiguracionSunatCommandValidator()
            .TestValidate(new GuardarConfiguracionSunatCommand(Guid.NewGuid(), apiKey, null, true, DateTime.UtcNow))
            .ShouldHaveValidationErrorFor("ApiKey.Invalida");

    [Fact]
    public void Validate_SecretsWithSurroundingNewlines_AreAccepted()
    {
        var result = new GuardarConfiguracionSunatCommandValidator()
            .TestValidate(new GuardarConfiguracionSunatCommand(Guid.NewGuid(), SunatTestData.ApiKey() + "\r\n", "\n" + SunatTestData.Secreto(), true, DateTime.UtcNow));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_SecretLongerThan500_Fails() =>
        new GuardarConfiguracionSunatCommandValidator()
            .TestValidate(new GuardarConfiguracionSunatCommand(Guid.NewGuid(), null, new string('a', 501), true, DateTime.UtcNow))
            .ShouldHaveValidationErrorFor("WebhookSecret.Invalido");

    [Fact]
    public void Validate_MissingDate_Fails() =>
        new GuardarConfiguracionSunatCommandValidator()
            .TestValidate(new GuardarConfiguracionSunatCommand(Guid.NewGuid(), null, null, true, default))
            .ShouldHaveValidationErrorFor(x => x.DesdeUtc);
}
