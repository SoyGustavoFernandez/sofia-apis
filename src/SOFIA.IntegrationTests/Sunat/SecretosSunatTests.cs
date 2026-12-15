using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SOFIA.Application.Sunat;
using SOFIA.Infrastructure.Sunat;

namespace SOFIA.IntegrationTests.Sunat;

public class SecretosSunatTests
{
    private static readonly Guid Company = Guid.NewGuid();

    private static SecretosSunat Build(string? key = null) => new(Options.Create(new SunatBillingOptions
    {
        EncryptionKey = key ?? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
    }));

    private static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    [Theory]
    [InlineData(PropositoSecretoSunat.ApiKey)]
    [InlineData(PropositoSecretoSunat.WebhookSecret)]
    public void Descifrar_SameCompanyAndPurpose_ReturnsTheSecret(PropositoSecretoSunat purpose)
    {
        var secrets = Build();
        var secret = NewSecret();

        var encrypted = secrets.Cifrar(secret, Company, purpose).Value;

        _ = encrypted.Should().StartWith("v2.").And.NotContain(secret);
        _ = secrets.Descifrar(encrypted, Company, purpose).Value.Should().Be(secret);
    }

    [Fact]
    public void Cifrar_SameSecretTwice_UsesADifferentNonce()
    {
        var secrets = Build();
        var secret = NewSecret();

        var first = secrets.Cifrar(secret, Company, PropositoSecretoSunat.ApiKey).Value;
        var second = secrets.Cifrar(secret, Company, PropositoSecretoSunat.ApiKey).Value;

        _ = first.Should().NotBe(second);
    }

    [Fact]
    public void Descifrar_OtherCompanyPurposeOrKey_Fails()
    {
        var secrets = Build();
        var encrypted = secrets.Cifrar(NewSecret(), Company, PropositoSecretoSunat.ApiKey).Value!;

        var results = new[]
        {
            secrets.Descifrar(encrypted, Guid.NewGuid(), PropositoSecretoSunat.ApiKey),
            secrets.Descifrar(encrypted, Company, PropositoSecretoSunat.WebhookSecret),
            Build().Descifrar(encrypted, Company, PropositoSecretoSunat.ApiKey)
        };

        _ = results.Should().OnlyContain(r => r.IsFailure && r.Error.Code == "Sunat.Secreto.Invalido");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    [InlineData(-1)]
    public void Descifrar_TamperedByte_Fails(int position)
    {
        var secrets = Build();
        var encrypted = secrets.Cifrar(NewSecret(), Company, PropositoSecretoSunat.ApiKey).Value!;
        var prefix = encrypted[..(encrypted.LastIndexOf('.') + 1)];
        var data = Convert.FromBase64String(encrypted[prefix.Length..]);
        data[position < 0 ? data.Length - 1 : position] ^= 1;

        var result = secrets.Descifrar(prefix + Convert.ToBase64String(data), Company, PropositoSecretoSunat.ApiKey);

        _ = result.Error.Code.Should().Be("Sunat.Secreto.Invalido");
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain")]
    [InlineData("v1.")]
    [InlineData("v1.not base64")]
    [InlineData("v1.AAAA")]
    public void Descifrar_Garbage_Fails(string value) =>
        Build().Descifrar(value, Company, PropositoSecretoSunat.ApiKey).Error.Code.Should().Be("Sunat.Secreto.Invalido");

    private static SecretosSunat BuildRotated(byte[] current, params byte[][] previous) => new(Options.Create(new SunatBillingOptions
    {
        EncryptionKey = Convert.ToBase64String(current),
        PreviousEncryptionKeys = [.. previous.Select(Convert.ToBase64String)]
    }));

    private static string LegacyV1(byte[] key, string secret)
    {
        var plain = Encoding.UTF8.GetBytes(secret);
        var data = new byte[12 + plain.Length + 16];
        RandomNumberGenerator.Fill(data.AsSpan(0, 12));
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(data.AsSpan(0, 12), plain, data.AsSpan(12, plain.Length), data.AsSpan(12 + plain.Length), Encoding.UTF8.GetBytes($"sofia.sunat.v1|{Company:D}|{PropositoSecretoSunat.ApiKey}"));
        return "v1." + Convert.ToBase64String(data);
    }

    [Fact]
    public void Descifrar_SecretSavedBeforeARotation_StillReadsWithThePreviousKey()
    {
        var oldKey = RandomNumberGenerator.GetBytes(32);
        var newKey = RandomNumberGenerator.GetBytes(32);
        var secret = NewSecret();
        var saved = BuildRotated(oldKey).Cifrar(secret, Company, PropositoSecretoSunat.ApiKey).Value!;

        var afterRotation = BuildRotated(newKey, oldKey);

        _ = afterRotation.Descifrar(saved, Company, PropositoSecretoSunat.ApiKey).Value.Should().Be(secret);
        _ = afterRotation.Cifrar(secret, Company, PropositoSecretoSunat.ApiKey).Value.Should().Contain($".{SunatBillingOptions.KeyIdOf(newKey)}.", "new secrets use the current key");
    }

    [Fact]
    public void Descifrar_SecretOfARetiredKeyThatWasNotKept_Fails()
    {
        var oldKey = RandomNumberGenerator.GetBytes(32);
        var saved = BuildRotated(oldKey).Cifrar(NewSecret(), Company, PropositoSecretoSunat.ApiKey).Value!;

        var result = BuildRotated(RandomNumberGenerator.GetBytes(32)).Descifrar(saved, Company, PropositoSecretoSunat.ApiKey);

        _ = result.Error.Code.Should().Be("Sunat.Secreto.Invalido");
    }

    [Fact]
    public void Descifrar_LegacyV1Secret_ReadsWithTheCurrentOrAPreviousKey()
    {
        var oldKey = RandomNumberGenerator.GetBytes(32);
        var secret = NewSecret();
        var legacy = LegacyV1(oldKey, secret);

        _ = BuildRotated(oldKey).Descifrar(legacy, Company, PropositoSecretoSunat.ApiKey).Value.Should().Be(secret);
        _ = BuildRotated(RandomNumberGenerator.GetBytes(32), oldKey).Descifrar(legacy, Company, PropositoSecretoSunat.ApiKey).Value.Should().Be(secret);
    }

    [Fact]
    public void Cifrar_WithoutKey_Fails()
    {
        var secrets = Build(string.Empty);

        _ = secrets.Cifrar(NewSecret(), Company, PropositoSecretoSunat.ApiKey).Error.Code.Should().Be("Sunat.Cifrado.NoConfigurado");
        _ = secrets.Descifrar("v1.AAAA", Company, PropositoSecretoSunat.ApiKey).Error.Code.Should().Be("Sunat.Cifrado.NoConfigurado");
    }

    [Fact]
    public void Cifrar_EmptyOrTooLongSecret_Fails()
    {
        var secrets = Build();

        _ = secrets.Cifrar(" ", Company, PropositoSecretoSunat.ApiKey).Error.Code.Should().Be("Sunat.Secreto.Requerido");
        _ = secrets.Cifrar("a", Guid.Empty, PropositoSecretoSunat.ApiKey).Error.Code.Should().Be("Sunat.Secreto.Requerido");
        _ = secrets.Cifrar(new string('a', 800), Company, PropositoSecretoSunat.ApiKey).Error.Code.Should().Be("Sunat.Secreto.DemasiadoLargo");
    }
}
