using System.Reflection;
using FluentAssertions;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Security.Domain;

public class CuentaRecoveryWindowTests
{
    private readonly Cuenta _cuenta = CuentaFactory.WithBaseBranch(Guid.NewGuid(), Guid.NewGuid());

    private void IssuedAgo(TimeSpan age) =>
        typeof(Cuenta).GetField("<RecoveryTokenExpiry>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(_cuenta, DateTimeOffset.UtcNow.Add(Cuenta.RecoveryTokenLifetime - age));

    [Fact]
    public void RecoveryTokenIssuedWithin_NoToken_IsFalse() =>
        _ = _cuenta.RecoveryTokenIssuedWithin(TimeSpan.FromMinutes(5)).Should().BeFalse();

    [Fact]
    public void RecoveryTokenIssuedWithin_FreshToken_IsTrue()
    {
        _cuenta.GenerateRecoveryToken("hash");

        _ = _cuenta.RecoveryTokenIssuedWithin(TimeSpan.FromMinutes(5)).Should().BeTrue();
    }

    [Fact]
    public void RecoveryTokenIssuedWithin_OlderThanTheWindow_IsFalse()
    {
        IssuedAgo(TimeSpan.FromMinutes(10));

        _ = _cuenta.RecoveryTokenIssuedWithin(TimeSpan.FromMinutes(5)).Should().BeFalse();
    }
}
