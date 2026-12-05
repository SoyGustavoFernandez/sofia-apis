using FluentAssertions;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.SeriesFiscales.Domain;

public class SunatDatosFiscalesTests
{
    private static string Cifrado() => Guid.NewGuid().ToString("N");

    private static Sucursal NuevaSucursal() => Sucursal.Create("Central", "Av. Lima 123", "LIC-001").Value!;

    private static Medicamento NuevoMedicamento(AfectacionIgv afectacion) =>
        Medicamento.Create("COD", "Producto", Guid.NewGuid(), Guid.NewGuid(), CondicionVenta.VentaLibreOTC, 5, afectacion).Value!;

    [Fact]
    public void Create_TenantConfig_BindsTheCompany()
    {
        var empresaId = Guid.NewGuid();
        var apiKey = Cifrado();

        var config = SunatTenantConfig.Create(empresaId, apiKey, null, true, DateTime.UtcNow).Value!;

        _ = config.TenantId.Should().Be(empresaId);
        _ = config.ApiKeyCifrada.Should().Be(apiKey);
        _ = config.Habilitado.Should().BeTrue();
        _ = config.WebhookSecretCifrado.Should().BeNull();
    }

    [Fact]
    public void Create_TenantConfigWithoutApiKey_Fails() =>
        _ = SunatTenantConfig.Create(Guid.NewGuid(), " ", null, true, DateTime.UtcNow).Error.Code.Should().Be("SunatConfiguracion.ApiKey.Invalida");

    [Fact]
    public void Update_TenantConfigWithoutWebhookSecret_KeepsTheStoredOne()
    {
        var secreto = Cifrado();
        var config = SunatTenantConfig.Create(Guid.NewGuid(), Cifrado(), secreto, true, DateTime.UtcNow).Value!;

        var result = config.Update(Cifrado(), null, false, DateTime.UtcNow);

        _ = result.IsSuccess.Should().BeTrue();
        _ = config.WebhookSecretCifrado.Should().Be(secreto);
        _ = config.Habilitado.Should().BeFalse();
    }

    [Fact]
    public void ConfigurarFacturacion_NewBranch_DefaultsToTicket80WithoutCode()
    {
        var sucursal = NuevaSucursal();

        _ = sucursal.FormatoImpresion.Should().Be(FormatoImpresion.Ticket80);
        _ = sucursal.CodigoEstablecimiento.Should().BeNull();
    }

    [Fact]
    public void ConfigurarFacturacion_NullKeepsAndEmptyCodeClears()
    {
        var sucursal = NuevaSucursal();
        _ = sucursal.ConfigurarFacturacion("0001", FormatoImpresion.A4).IsSuccess.Should().BeTrue();

        _ = sucursal.ConfigurarFacturacion(null, null).IsSuccess.Should().BeTrue();

        _ = sucursal.CodigoEstablecimiento.Should().Be("0001");
        _ = sucursal.FormatoImpresion.Should().Be(FormatoImpresion.A4);

        _ = sucursal.ConfigurarFacturacion(string.Empty, null).IsSuccess.Should().BeTrue();

        _ = sucursal.CodigoEstablecimiento.Should().BeNull();
    }

    [Theory]
    [InlineData("1", null, "Sucursal.CodigoEstablecimiento.Invalido")]
    [InlineData("00A1", null, "Sucursal.CodigoEstablecimiento.Invalido")]
    [InlineData("00001", null, "Sucursal.CodigoEstablecimiento.Invalido")]
    [InlineData(null, "letter", "Sucursal.FormatoImpresion.Invalido")]
    public void ConfigurarFacturacion_InvalidValue_FailsWithoutChanges(string? codigo, string? formato, string error)
    {
        var sucursal = NuevaSucursal();

        var result = sucursal.ConfigurarFacturacion(codigo, formato);

        _ = result.Error.Code.Should().Be(error);
        _ = sucursal.CodigoEstablecimiento.Should().BeNull();
        _ = sucursal.FormatoImpresion.Should().Be(FormatoImpresion.Ticket80);
    }

    [Fact]
    public void Update_MedicamentoWithoutAffectation_KeepsTheStoredOne()
    {
        var medicamento = NuevoMedicamento(AfectacionIgv.Exonerado);

        _ = medicamento.Update("COD", "Producto", Guid.NewGuid(), Guid.NewGuid(), CondicionVenta.VentaLibreOTC, 5).IsSuccess.Should().BeTrue();

        _ = medicamento.AfectacionIgv.Should().Be(AfectacionIgv.Exonerado);
    }

    [Fact]
    public void Create_MedicamentoWithUnknownAffectation_Fails()
    {
        var result = Medicamento.Create("COD", "Producto", Guid.NewGuid(), Guid.NewGuid(), CondicionVenta.VentaLibreOTC, 5, (AfectacionIgv)9);

        _ = result.Error.Code.Should().Be("Medicamento.AfectacionIgv.Invalida");
    }

    [Fact]
    public void Update_ServicioAffectation_ChangesOnlyWhenSent()
    {
        var servicio = ServicioCatalogo.Create("Inyectable", 10).Value!;
        _ = servicio.AfectacionIgv.Should().Be(AfectacionIgv.Gravado);

        _ = servicio.Update("Inyectable", 10, false, false, AfectacionIgv.Inafecto).IsSuccess.Should().BeTrue();
        _ = servicio.Update("Inyectable", 12, false, false).IsSuccess.Should().BeTrue();

        _ = servicio.AfectacionIgv.Should().Be(AfectacionIgv.Inafecto);
        _ = servicio.Update("Inyectable", 12, false, false, (AfectacionIgv)9).Error.Code.Should().Be("ServicioCatalogo.AfectacionIgv.Invalida");
    }

    [Fact]
    public void Create_SaleLines_SnapshotTheAffectation()
    {
        _ = DetalleVenta.Create(Guid.NewGuid(), 1, 10, 5).Value!.AfectacionIgv.Should().Be(AfectacionIgv.Gravado);
        _ = DetalleVenta.Create(Guid.NewGuid(), 1, 10, 5, afectacionIgv: AfectacionIgv.Exonerado).Value!.AfectacionIgv.Should().Be(AfectacionIgv.Exonerado);
        _ = VentaServicio.Create(Guid.NewGuid(), Guid.NewGuid(), 10, AfectacionIgv.Inafecto).Value!.AfectacionIgv.Should().Be(AfectacionIgv.Inafecto);
    }
}
