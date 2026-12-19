using FluentAssertions;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Empresas.Domain;

public class EmpresaPlanTests
{
    private static Empresa Nueva(PlanSuscripcion plan = PlanSuscripcion.Botica) => Empresa.Create("Farmacia", plan: plan).Value!;

    private static DateTimeOffset EnDias(double dias) => DateTimeOffset.UtcNow.AddDays(dias);

    [Theory]
    [InlineData(PlanSuscripcion.Botica)]
    [InlineData(PlanSuscripcion.Cadena)]
    public void Trial_ShouldHaveFarmaciaLimitsWithThirtyReadings_WhateverThePlan(PlanSuscripcion plan) =>
        Nueva(plan).LimitesEn(DateTimeOffset.UtcNow).Should().Be(new LimitesPlan(3, 10, 30));

    [Theory]
    [InlineData(PlanSuscripcion.Botica, 1, 3, 30)]
    [InlineData(PlanSuscripcion.Farmacia, 3, 10, 100)]
    [InlineData(PlanSuscripcion.Cadena, 10, 30, 300)]
    public void Activated_ShouldHaveTheLimitsOfItsPlan(PlanSuscripcion plan, int sucursales, int usuarios, int lecturas)
    {
        var empresa = Nueva();

        _ = empresa.ActivarSuscripcion(EnDias(30), plan).IsSuccess.Should().BeTrue();

        _ = empresa.LimitesEn(DateTimeOffset.UtcNow).Should().Be(new LimitesPlan(sucursales, usuarios, lecturas));
    }

    [Fact]
    public void Corporativo_ShouldRequireItsThreeLimits()
    {
        var empresa = Nueva();

        var sinLimites = empresa.ActivarSuscripcion(EnDias(30), PlanSuscripcion.Corporativo, 20, 50);
        var completo = empresa.ActivarSuscripcion(EnDias(30), PlanSuscripcion.Corporativo, 20, 50, 900);

        _ = sinLimites.Error.Code.Should().Be("Empresa.Plan.LimitesRequeridos");
        _ = completo.IsSuccess.Should().BeTrue();
        _ = empresa.LimitesEn(DateTimeOffset.UtcNow).Should().Be(new LimitesPlan(20, 50, 900));
        _ = empresa.DefinirLimites(null, 50, 900).Error.Code.Should().Be("Empresa.Plan.LimitesRequeridos");
    }

    [Fact]
    public void Overrides_ShouldSurviveARenewal_AndBeDroppedOnAPlanChange()
    {
        var empresa = Nueva();
        _ = empresa.ActivarSuscripcion(EnDias(30), PlanSuscripcion.Farmacia);
        _ = empresa.DefinirLimites(4, null, null);

        _ = empresa.ActivarSuscripcion(EnDias(60));
        _ = empresa.LimitesEn(DateTimeOffset.UtcNow).Sucursales.Should().Be(4);

        _ = empresa.ActivarSuscripcion(EnDias(60), PlanSuscripcion.Cadena);
        _ = empresa.LimitesEn(DateTimeOffset.UtcNow).Sucursales.Should().Be(10);
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 1, -1)]
    public void DefinirLimites_ShouldRejectValuesOutOfRange(int sucursales, int usuarios, int lecturas) =>
        Nueva().DefinirLimites(sucursales, usuarios, lecturas).Error.Code.Should().Be("Empresa.Plan.Limite");

    [Fact]
    public void ReadingPeriod_ShouldBeTheWholeTrial_EvenWhenExtended()
    {
        var empresa = Nueva();
        _ = empresa.ExtenderTrial(EnDias(90));

        _ = empresa.PeriodoLecturasEn(EnDias(75)).Should().Be(empresa.FechaInicioTrial);
    }

    [Fact]
    public void ReadingPeriod_ShouldRestartEveryThirtyDays_WhenPaying()
    {
        var empresa = Nueva();
        _ = empresa.ActivarSuscripcion(EnDias(365));
        var inicio = empresa.InicioCicloLecturas!.Value;

        _ = empresa.PeriodoLecturasEn(inicio.AddDays(29.9)).Should().Be(inicio);
        _ = empresa.PeriodoLecturasEn(inicio.AddDays(30)).Should().Be(inicio.AddDays(30));
        _ = empresa.PeriodoLecturasEn(inicio.AddDays(75)).Should().Be(inicio.AddDays(60));

        _ = empresa.ActivarSuscripcion(EnDias(400));
        _ = empresa.InicioCicloLecturas.Should().Be(inicio);
    }

    [Fact]
    public void ReadingPacks_ShouldAddUpAndExpireWithThePeriod()
    {
        var empresa = Nueva();
        _ = empresa.ActivarSuscripcion(EnDias(365));
        var ahora = DateTimeOffset.UtcNow;

        empresa.AgregarPaquetesLecturas(1, ahora);
        empresa.AgregarPaquetesLecturas(2, ahora);

        _ = empresa.LimitesEn(ahora).LecturasIa.Should().Be(330);
        _ = empresa.LimitesEn(ahora.AddDays(31)).LecturasIa.Should().Be(30);
    }
}
