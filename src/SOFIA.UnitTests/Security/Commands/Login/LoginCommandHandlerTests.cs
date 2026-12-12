using SOFIA.Application.Common.Models;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Security.Commands.Login;
using SOFIA.Domain.Entities;
using DomainRefreshToken = SOFIA.Domain.Entities.RefreshToken;

namespace SOFIA.UnitTests.Security.Commands.Login;

public class LoginCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<IPasswordHasher> _passwordHasherMock = new();
    private readonly Mock<IJwtProvider> _jwtProviderMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private static readonly Guid TenantId = Guid.NewGuid();
    private readonly Cuenta _cuenta = CuentaFactory.WithBaseBranch(TenantId, TenantId, passwordHash: "real_hash");
    private readonly Empresa _empresa = EmpresaFactory.WithId(TenantId);
    private readonly LoginCommandHandler _handler;
    private readonly List<AuditoriaEventoSeguridad> _eventos = [];

    public LoginCommandHandlerTests()
    {
        var auditoria = new List<AuditoriaEventoSeguridad>().BuildMockDbSet();
        _ = auditoria.Setup(d => d.Add(It.IsAny<AuditoriaEventoSeguridad>())).Callback<AuditoriaEventoSeguridad>(_eventos.Add);
        _ = _dbContextMock.Setup(c => c.AuditoriasEventosSeguridad).Returns(auditoria.Object);
        _ = _dbContextMock.Setup(c => c.Cuentas).Returns(new List<Cuenta> { _cuenta }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.Empresas).Returns(new List<Empresa> { _empresa }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.RefreshTokens).Returns(new List<DomainRefreshToken>().BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _ = _passwordHasherMock.Setup(p => p.Hash(It.IsAny<string>())).Returns("dummy_hash");
        _ = _jwtProviderMock
            .Setup(j => j.Generate(It.IsAny<Cuenta>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()))
            .Returns("fake.jwt.token");

        _handler = new LoginCommandHandler(
            _dbContextMock.Object,
            _passwordHasherMock.Object,
            _jwtProviderMock.Object,
            _currentUserMock.Object,
            NullLogger<LoginCommandHandler>.Instance);
    }

    [Fact]
    public async Task Handle_ValidCredentials_ReturnsTokens()
    {
        _ = _passwordHasherMock.Setup(p => p.Verify("Clave123", "real_hash")).Returns(true);

        var result = await _handler.Handle(new LoginCommand("usuario", "Clave123"), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = result.Value!.AccessToken.Should().Be("fake.jwt.token");
    }

    [Theory]
    [InlineData(true, AuditEventos.LoginOk)]
    [InlineData(false, AuditEventos.LoginFallido)]
    public async Task Handle_KnownAccount_RecordsTheAttempt(bool passwordOk, string evento)
    {
        _ = _passwordHasherMock.Setup(p => p.Verify("Clave123", "real_hash")).Returns(passwordOk);

        _ = await _handler.Handle(new LoginCommand("usuario", "Clave123"), CancellationToken.None);

        var registrado = _eventos.Should().ContainSingle().Subject;
        _ = registrado.TipoAccion.Should().Be(evento);
        _ = registrado.RegistroIdAfectado.Should().Be(_cuenta.Id);
        _ = registrado.PayloadNuevo.Should().BeNull();
    }

    [Fact]
    public async Task Handle_FifthWrongPassword_RecordsTheLockout()
    {
        for (var i = 0; i < 5; i++)
        {
            _ = await _handler.Handle(new LoginCommand("usuario", "mala"), CancellationToken.None);
        }

        _ = _eventos.Should().HaveCount(5);
        _ = _eventos[^1].TipoAccion.Should().Be(AuditEventos.CuentaBloqueo);
    }

    [Fact]
    public async Task Handle_LockedAccount_ReturnsSameErrorAsWrongPassword()
    {
        for (var i = 0; i < 5; i++)
        {
            _cuenta.RegisterFailedAttempt();
        }

        _ = _passwordHasherMock.Setup(p => p.Verify("Clave123", "real_hash")).Returns(true);
        var locked = await _handler.Handle(new LoginCommand("usuario", "Clave123"), CancellationToken.None);
        var unknown = await _handler.Handle(new LoginCommand("no-existe", "Clave123"), CancellationToken.None);

        _ = locked.IsFailure.Should().BeTrue();
        _ = locked.Error.Should().Be(unknown.Error, because: "the lock state must not confirm that the account exists");
        _ = locked.StatusCode.Should().Be(unknown.StatusCode);
    }

    [Fact]
    public async Task Handle_BaseBranchOfAnotherTenant_ReturnsSameErrorAsWrongPasswordAndIssuesNoToken()
    {
        var cuenta = CuentaFactory.WithBaseBranch(TenantId, Guid.NewGuid(), "intruso", "intruso_hash");
        _ = _dbContextMock.Setup(c => c.Cuentas).Returns(new List<Cuenta> { cuenta }.BuildMockDbSet().Object);
        _ = _passwordHasherMock.Setup(p => p.Verify("Clave123", "intruso_hash")).Returns(true);

        var result = await _handler.Handle(new LoginCommand("intruso", "Clave123"), CancellationToken.None);
        var unknown = await _handler.Handle(new LoginCommand("no-existe", "Clave123"), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Should().Be(unknown.Error, because: "the rejection reason must not leak");
        _ = result.StatusCode.Should().Be(401);
        _jwtProviderMock.Verify(j => j.Generate(It.IsAny<Cuenta>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task Handle_UnknownUsername_StillVerifiesPassword()
    {
        var result = await _handler.Handle(new LoginCommand("no-existe", "Clave123"), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _passwordHasherMock.Verify(p => p.Verify("Clave123", It.IsAny<string>()), Times.Once, "skipping BCrypt would leak account existence through timing");
    }

    [Fact]
    public async Task Handle_CompanyNotVigenteAndValidPassword_ReturnsForbiddenAndIssuesNoToken()
    {
        _empresa.Suspender();
        _ = _passwordHasherMock.Setup(p => p.Verify("Clave123", "real_hash")).Returns(true);

        var result = await _handler.Handle(new LoginCommand("usuario", "Clave123"), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(403);
        _ = result.Error.Code.Should().Be("Auth.EmpresaNoVigente");
        _jwtProviderMock.Verify(j => j.Generate(It.IsAny<Cuenta>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()), Times.Never);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_PlatformOperatorOfACompanyNotVigente_StillLogsIn(bool suspendida)
    {
        if (suspendida)
        {
            _empresa.Suspender();
        }
        else
        {
            _empresa.Cancelar();
        }

        _ = _cuenta.AsPlatformOperator();
        _ = _passwordHasherMock.Setup(p => p.Verify("Clave123", "real_hash")).Returns(true);

        var result = await _handler.Handle(new LoginCommand("usuario", "Clave123"), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue(because: "nobody else could reactivate the operator's own company");
        _ = result.Value!.AccessToken.Should().Be("fake.jwt.token");
    }

    [Fact]
    public async Task Handle_PlatformOperatorWithWrongPassword_ReturnsInvalidCredentials()
    {
        _empresa.Suspender();
        _ = _cuenta.AsPlatformOperator();
        _ = _passwordHasherMock.Setup(p => p.Verify("Incorrecta1", "real_hash")).Returns(false);

        var result = await _handler.Handle(new LoginCommand("usuario", "Incorrecta1"), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
        _jwtProviderMock.Verify(j => j.Generate(It.IsAny<Cuenta>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task Handle_CompanyNotVigenteAndWrongPassword_ReturnsGenericInvalidCredentials()
    {
        _empresa.Cancelar();
        _ = _passwordHasherMock.Setup(p => p.Verify("Incorrecta1", "real_hash")).Returns(false);

        var result = await _handler.Handle(new LoginCommand("usuario", "Incorrecta1"), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
        _ = result.Error.Code.Should().Be("Auth.InvalidCredentials", because: "the subscription state must only be revealed to someone who knows the password");
    }

    [Fact]
    public async Task Handle_CompanyDeleted_ReturnsForbidden()
    {
        _empresa.IsDeleted = true;
        _ = _passwordHasherMock.Setup(p => p.Verify("Clave123", "real_hash")).Returns(true);

        var result = await _handler.Handle(new LoginCommand("usuario", "Clave123"), CancellationToken.None);

        _ = result.StatusCode.Should().Be(403);
        _ = result.Error.Code.Should().Be("Auth.EmpresaNoVigente");
    }

    [Fact]
    public async Task Handle_CompanyMissing_ReturnsForbidden()
    {
        _ = _dbContextMock.Setup(c => c.Empresas).Returns(new List<Empresa>().BuildMockDbSet().Object);
        _ = _passwordHasherMock.Setup(p => p.Verify("Clave123", "real_hash")).Returns(true);

        var result = await _handler.Handle(new LoginCommand("usuario", "Clave123"), CancellationToken.None);

        _ = result.StatusCode.Should().Be(403, because: "an account without a company row must fail closed");
        _ = result.Error.Code.Should().Be("Auth.EmpresaNoVigente");
    }
}
