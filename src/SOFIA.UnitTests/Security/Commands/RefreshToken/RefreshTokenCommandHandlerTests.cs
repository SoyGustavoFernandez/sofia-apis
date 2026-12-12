using SOFIA.Application.Common.Models;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Security.Commands.RefreshToken;
using SOFIA.Domain.Entities;
using DomainRefreshToken = SOFIA.Domain.Entities.RefreshToken;

namespace SOFIA.UnitTests.Security.Commands.RefreshToken;

public class RefreshTokenCommandHandlerTests
{
    private const string RawToken = "raw-refresh-token";

    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<IJwtProvider> _jwtProviderMock = new();
    private static readonly Guid TenantId = Guid.NewGuid();
    private Cuenta _cuenta = CuentaFactory.WithBaseBranch(TenantId, TenantId);
    private readonly Empresa _empresa = EmpresaFactory.WithId(TenantId);
    private readonly List<DomainRefreshToken> _tokens = [];
    private readonly List<AuditoriaEventoSeguridad> _eventos = [];
    private readonly RefreshTokenCommandHandler _handler;

    public RefreshTokenCommandHandlerTests()
    {
        _ = _jwtProviderMock
            .Setup(j => j.Generate(It.IsAny<Cuenta>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()))
            .Returns("fake.jwt.token");
        _ = _dbContextMock
            .Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _handler = new RefreshTokenCommandHandler(
            _dbContextMock.Object,
            _jwtProviderMock.Object,
            new Mock<ICurrentUser>().Object,
            NullLogger<RefreshTokenCommandHandler>.Instance);
    }

    private void SetupContext()
    {
        var auditoria = new List<AuditoriaEventoSeguridad>().BuildMockDbSet();
        _ = auditoria.Setup(d => d.Add(It.IsAny<AuditoriaEventoSeguridad>())).Callback<AuditoriaEventoSeguridad>(_eventos.Add);
        _ = _dbContextMock.Setup(c => c.AuditoriasEventosSeguridad).Returns(auditoria.Object);
        var tokensDbSet = _tokens.BuildMockDbSet();
        _ = tokensDbSet.Setup(d => d.Add(It.IsAny<DomainRefreshToken>()));
        _ = _dbContextMock.Setup(c => c.RefreshTokens).Returns(tokensDbSet.Object);

        var cuentasDbSet = new List<Cuenta> { _cuenta }.BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.Cuentas).Returns(cuentasDbSet.Object);

        _ = _dbContextMock.Setup(c => c.Empresas).Returns(new List<Empresa> { _empresa }.BuildMockDbSet().Object);
    }

    private DomainRefreshToken AddToken(string rawToken, DateTimeOffset? expiresAt = null)
    {
        var token = DomainRefreshToken.Create(_cuenta.Id, Hash(rawToken), expiresAt ?? DateTimeOffset.UtcNow.AddDays(7));
        _tokens.Add(token);
        return token;
    }

    private static void RevokeAt(DomainRefreshToken token, DateTimeOffset revokedAt)
    {
        token.Revoke();
        typeof(DomainRefreshToken).GetProperty(nameof(DomainRefreshToken.RevokedAt))!.SetValue(token, revokedAt);
    }

    private static string Hash(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    [Fact]
    public async Task Handle_ShouldRotateToken_WhenTokenIsActive()
    {
        var stored = AddToken(RawToken);
        SetupContext();

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = result.Value.RefreshToken.Should().NotBe(RawToken);
        _ = stored.IsRevoked.Should().BeTrue(because: "the presented token must be rotated out");
    }

    [Fact]
    public async Task Handle_ShouldReturnUnauthorizedAndIssueNoToken_WhenBaseBranchBelongsToAnotherTenant()
    {
        _cuenta = CuentaFactory.WithBaseBranch(TenantId, Guid.NewGuid());
        var stored = AddToken(RawToken);
        SetupContext();

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
        _ = result.Error.Code.Should().Be("Auth.InvalidRefreshToken", because: "the rejection reason must not leak");
        _ = stored.IsRevoked.Should().BeFalse();
        _jwtProviderMock.Verify(j => j.Generate(It.IsAny<Cuenta>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldRotateTheToken_WhenThePlatformOperatorsCompanyIsNotVigente()
    {
        _empresa.Suspender();
        _ = _cuenta.AsPlatformOperator();
        var stored = AddToken(RawToken);
        SetupContext();

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue(because: "the operator must keep its session to reactivate companies, its own included");
        _ = stored.IsRevoked.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_ShouldReturnUnauthorizedWithoutRevokingAndIssueNoToken_WhenCompanyIsNotVigente()
    {
        _empresa.Suspender();
        var stored = AddToken(RawToken);
        SetupContext();

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
        _ = result.Error.Code.Should().Be("Auth.InvalidRefreshToken");
        _ = stored.IsRevoked.Should().BeFalse(because: "a revoked cookie replayed after reactivation would be treated as theft");
        _jwtProviderMock.Verify(j => j.Generate(It.IsAny<Cuenta>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldReturnUnauthorized_WhenCompanyIsDeleted()
    {
        _empresa.IsDeleted = true;
        _ = AddToken(RawToken);
        SetupContext();

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.StatusCode.Should().Be(401);
        _jwtProviderMock.Verify(j => j.Generate(It.IsAny<Cuenta>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldReturnUnauthorized_WhenTokenIsExpired()
    {
        _ = AddToken(RawToken, DateTimeOffset.UtcNow.AddMinutes(-1));
        SetupContext();

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Handle_ShouldRevokeAllSessions_WhenRotatedTokenIsReplayedAfterGracePeriod()
    {
        var replayed = AddToken(RawToken);
        RevokeAt(replayed, DateTimeOffset.UtcNow.AddMinutes(-5));
        var currentSession = AddToken("current-session-token");
        var stampBefore = _cuenta.SecurityStamp;
        SetupContext();

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
        _ = currentSession.IsRevoked.Should().BeTrue(because: "a replayed token means the cookie was stolen");
        _ = _cuenta.SecurityStamp.Should().NotBe(stampBefore, because: "live access tokens must stop working too");
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldRecordTheReuse_WhenRotatedTokenIsReplayedAfterGracePeriod()
    {
        var replayed = AddToken(RawToken);
        RevokeAt(replayed, DateTimeOffset.UtcNow.AddMinutes(-5));
        SetupContext();

        _ = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = _eventos.Should().ContainSingle().Which.TipoAccion.Should().Be(AuditEventos.SesionReuso);
    }

    [Fact]
    public async Task Handle_ShouldKeepOtherSessions_WhenRotatedTokenIsReplayedWithinGracePeriod()
    {
        var replayed = AddToken(RawToken);
        replayed.Revoke();
        var currentSession = AddToken("current-session-token");
        var stampBefore = _cuenta.SecurityStamp;
        SetupContext();

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
        _ = currentSession.IsRevoked.Should().BeFalse(because: "two tabs refreshing at once is not theft");
        _ = _cuenta.SecurityStamp.Should().Be(stampBefore);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldReturnUnauthorized_WhenAConcurrentRefreshRotatedTheTokenFirst()
    {
        _ = AddToken(RawToken);
        SetupContext();
        _ = _dbContextMock
            .Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("stale RowVersion"));

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401, because: "the losing refresh must look like any invalid token, not a server error");
        _ = result.Error.Code.Should().Be("Auth.InvalidRefreshToken");
    }

    [Fact]
    public async Task Handle_ShouldReturnUnauthorized_WhenRevokingAReplayedSessionHitsAConcurrentChange()
    {
        var replayed = AddToken(RawToken);
        RevokeAt(replayed, DateTimeOffset.UtcNow.AddMinutes(-5));
        _ = AddToken("current-session-token");
        SetupContext();
        _ = _dbContextMock
            .Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("stale RowVersion"));

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Handle_ShouldReturnUnauthorized_WhenTokenIsUnknown()
    {
        SetupContext();

        var result = await _handler.Handle(new RefreshTokenCommand(RawToken), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.StatusCode.Should().Be(401);
    }
}
