using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using SOFIA.Domain.Entities;
using SOFIA.Infrastructure.Authentication;

namespace SOFIA.IntegrationTests.Security;

public class JwtKeyRotationTests
{
    private const string OldKey = "old-key-old-key-old-key-old-key-1234";
    private const string NewKey = "new-key-new-key-new-key-new-key-5678";

    private static JwtOptions Options(string key, params string[] previous) => new()
    {
        SecretKey = key,
        PreviousSecretKeys = previous,
        Issuer = "sofia",
        Audience = "sofia-spa",
        ExpiryMinutes = 5,
    };

    private static string Token(JwtOptions options) =>
        new JwtProvider(Microsoft.Extensions.Options.Options.Create(options)).Generate(Cuenta.Create(Guid.NewGuid(), "usuario", "hash").Value!);

    private static bool Validates(string token, JwtOptions options)
    {
        var parameters = new TokenValidationParameters
        {
            ValidIssuer = options.Issuer,
            ValidAudience = options.Audience,
            IssuerSigningKeys = options.ValidationKeys(),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        };
        return new JwtSecurityTokenHandler().ValidateToken(token, parameters, out _) is not null;
    }

    [Fact]
    public void Generate_PutsTheKeyFingerprintInTheHeader()
    {
        var token = new JwtSecurityTokenHandler().ReadJwtToken(Token(Options(NewKey)));

        _ = token.Header.Kid.Should().Be(JwtOptions.KeyIdOf(NewKey));
        _ = token.Header.Kid.Should().NotContain(NewKey);
    }

    [Fact]
    public void ValidationKeys_AcceptsATokenSignedWithAPreviousKey_AfterRotation()
    {
        var token = Token(Options(OldKey));

        _ = Validates(token, Options(NewKey, OldKey)).Should().BeTrue();
    }

    [Fact]
    public void ValidationKeys_RejectsATokenSignedWithARetiredKey_WhenItWasNotKept()
    {
        var token = Token(Options(OldKey));

        var act = () => Validates(token, Options(NewKey));

        _ = act.Should().Throw<SecurityTokenException>();
    }

    [Fact]
    public void Generate_AlwaysSignsWithTheCurrentKey()
    {
        var token = Token(Options(NewKey, OldKey));

        _ = new JwtSecurityTokenHandler().ReadJwtToken(token).Header.Kid.Should().Be(JwtOptions.KeyIdOf(NewKey));
        _ = Validates(token, Options(NewKey)).Should().BeTrue();
    }

    [Fact]
    public void EnsureValid_RejectsAShortPreviousKey()
    {
        var act = () => Options(NewKey, "short").EnsureValid();

        _ = act.Should().Throw<InvalidOperationException>().WithMessage("*previous key*");
    }
}
