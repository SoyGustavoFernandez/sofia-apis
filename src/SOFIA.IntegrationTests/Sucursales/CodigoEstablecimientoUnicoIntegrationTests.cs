using Microsoft.EntityFrameworkCore;
using SOFIA.Domain.Entities;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Sucursales;

// The unique index is the last guard when two requests race past the handler check
public class CodigoEstablecimientoUnicoIntegrationTests(SofiaWebAppFactory factory) : BaseIntegrationTest(factory)
{

    // The branch company column has a foreign key, so each company must exist before its branches
    private async Task CambiarAEmpresaNuevaAsync()
    {
        CurrentUser.Empresa = null;
        var ruc = string.Concat(Enumerable.Range(0, 11).Select(_ => Random.Shared.Next(10)));
        var empresa = Empresa.Create($"Farmacia {Guid.NewGuid():N}"[..20], ruc).Value!;
        _ = DbContext.Empresas.Add(empresa);
        _ = await DbContext.SaveChangesAsync();
        CurrentUser.Empresa = empresa.Id;
    }

    private async Task<Sucursal> SeedAsync(string? codigo)
    {
        var sucursal = Sucursal.Create($"Suc{Guid.NewGuid():N}"[..20], "Av. Test 123", $"LIC{Guid.NewGuid():N}"[..10], empresaId: CurrentUser.Empresa).Value!;
        _ = sucursal.ConfigurarFacturacion(codigo, "ticket80");
        _ = DbContext.Sucursales.Add(sucursal);
        _ = await DbContext.SaveChangesAsync();
        return sucursal;
    }

    [Fact]
    public async Task Save_ShouldFail_WhenTheCompanyRepeatsAnEstablishmentCode()
    {
        await CambiarAEmpresaNuevaAsync();
        _ = await SeedAsync("0001");

        var act = () => SeedAsync("0001");

        _ = await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Save_ShouldAllowManyBranchesWithoutCode_WhenTheCodeIsNull()
    {
        await CambiarAEmpresaNuevaAsync();
        _ = await SeedAsync(null);

        var act = () => SeedAsync(null);

        _ = await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Save_ShouldAllowTheSameCode_WhenItBelongsToAnotherCompany()
    {
        await CambiarAEmpresaNuevaAsync();
        _ = await SeedAsync("0002");
        await CambiarAEmpresaNuevaAsync();

        var act = () => SeedAsync("0002");

        _ = await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Save_ShouldAllowTheCodeAgain_WhenTheBranchWasDeleted()
    {
        await CambiarAEmpresaNuevaAsync();
        var primera = await SeedAsync("0003");
        _ = DbContext.Sucursales.Remove(primera);
        _ = await DbContext.SaveChangesAsync();

        var act = () => SeedAsync("0003");

        _ = await act.Should().NotThrowAsync();
    }
}
