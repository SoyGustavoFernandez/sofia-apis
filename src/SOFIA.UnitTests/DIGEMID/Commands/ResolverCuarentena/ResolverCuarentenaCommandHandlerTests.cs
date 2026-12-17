using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.DIGEMID.Commands.ResolverCuarentena;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.DIGEMID.Commands.ResolverCuarentena;

public class ResolverCuarentenaCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<ISucursalAccess> _sucursalAccessMock = new();
    private readonly Guid _sucursalId = Guid.NewGuid();
    private readonly Guid _loteId = Guid.NewGuid();
    private readonly Empleado _regente = Empleado.Create(Guid.NewGuid(), "Rosa", "Quispe", "Mamani").Value!;
    private readonly List<DigemidInventarioCuarentena> _cuarentenas = [];
    private readonly List<DigemidActaDestruccion> _actas = [];
    private readonly List<DigemidActaDetalle> _detalles = [];
    private readonly InventarioSucursal _inventario;

    public ResolverCuarentenaCommandHandlerTests() => _inventario = InventarioSucursal.Create(_sucursalId, _loteId, 50m).Value!;

    private DigemidInventarioCuarentena Registro(decimal cantidad, bool deDevolucion = false, Guid? sucursalId = null)
    {
        var registro = DigemidInventarioCuarentena.Create(
            sucursalId ?? _sucursalId, _loteId, deDevolucion ? Guid.NewGuid() : null, cantidad, "Motivo", EstadoResolucionCuarentena.Retenido, Guid.NewGuid()).Value!;
        _cuarentenas.Add(registro);
        return registro;
    }

    private ResolverCuarentenaCommandHandler Handler()
    {
        _ = _dbContextMock.Setup(c => c.DigemidInventarioCuarentena).Returns(_cuarentenas.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.LotesEnSucursal).Returns(new List<InventarioSucursal> { _inventario }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.Empleados).Returns(new List<Empleado> { _regente }.BuildMockDbSet().Object);
        var actas = _actas.BuildMockDbSet();
        _ = actas.Setup(d => d.Add(It.IsAny<DigemidActaDestruccion>())).Callback<DigemidActaDestruccion>(_actas.Add);
        _ = _dbContextMock.Setup(c => c.DIGEMIDActasDestruccion).Returns(actas.Object);
        var detalles = _detalles.BuildMockDbSet();
        _ = detalles.Setup(d => d.Add(It.IsAny<DigemidActaDetalle>())).Callback<DigemidActaDetalle>(_detalles.Add);
        _ = _dbContextMock.Setup(c => c.DIGEMIDActasDetalle).Returns(detalles.Object);

        return new ResolverCuarentenaCommandHandler(_dbContextMock.Object, _sucursalAccessMock.Object);
    }

    private ActaDestruccionDatos Acta(string numero = "ACTA-1") => new(numero, "EcoResiduos SAC", null, DateTime.UtcNow, _regente.Id);

    private Task<SOFIA.Domain.Common.Result<Guid>> Resolver(string resolucion, ActaDestruccionDatos? acta, params DigemidInventarioCuarentena[] registros) =>
        Handler().Handle(new ResolverCuarentenaCommand([.. registros.Select(r => r.Id)], resolucion, acta), CancellationToken.None);

    [Theory]
    [InlineData(true, 80)]
    [InlineData(false, 50)]
    public async Task Handle_Release_ShouldReturnToStockOnlyTheUnitsThatHadLeftIt(bool deDevolucion, int esperado)
    {
        var registro = Registro(30m, deDevolucion);

        var result = await Resolver(EstadoResolucionCuarentena.Liberado, null, registro);

        _ = result.IsSuccess.Should().BeTrue();
        _ = registro.EstadoResolucion.Should().Be(EstadoResolucionCuarentena.Liberado);
        _ = _inventario.CantidadFisica.Should().Be(esperado);
        _ = _actas.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, 20)]
    [InlineData(true, 50)]
    public async Task Handle_Destroy_ShouldRecordTheActAndDiscountOnlyUnitsStillInStock(bool deDevolucion, int esperado)
    {
        var registro = Registro(30m, deDevolucion);

        var result = await Resolver(EstadoResolucionCuarentena.Destruido, Acta(), registro);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _inventario.CantidadFisica.Should().Be(esperado);
        var detalle = _detalles.Should().ContainSingle().Subject;
        _ = detalle.ActaId.Should().Be(_actas.Single().Id);
        _ = detalle.RegistroCuarentenaId.Should().Be(registro.Id);
        _ = detalle.CantidadDestruida.Should().Be(30m);
    }

    [Fact]
    public async Task Handle_ReturnToSupplier_ShouldDiscountStockWithoutAct()
    {
        var registro = Registro(30m);

        var result = await Resolver(EstadoResolucionCuarentena.Devuelto, null, registro);

        _ = result.IsSuccess.Should().BeTrue();
        _ = _inventario.CantidadFisica.Should().Be(20m);
        _ = _actas.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_ShouldAddUpRecordsOfTheSameLot_AndRejectMoreThanTheStock()
    {
        var result = await Resolver(EstadoResolucionCuarentena.Devuelto, null, Registro(30m), Registro(30m));

        _ = result.Error.Code.Should().Be("DigemidInventarioCuarentena.StockInsuficiente");
        _ = result.StatusCode.Should().Be(409);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldRejectNamingTheLot_WhenItHasNoStockRecord()
    {
        var registro = Registro(30m, deDevolucion: true);
        var handler = Handler();
        _ = _dbContextMock.Setup(c => c.LotesEnSucursal).Returns(new List<InventarioSucursal>().BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.LotesInventario).Returns(new List<LoteInventario>().BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.Medicamentos).Returns(new List<Medicamento>().BuildMockDbSet().Object);

        var result = await handler.Handle(new ResolverCuarentenaCommand([registro.Id], EstadoResolucionCuarentena.Liberado, null), CancellationToken.None);

        _ = result.Error.Code.Should().Be("Stock.SinRegistro");
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldRejectARecordAlreadyResolved()
    {
        var registro = Registro(5m);
        _ = registro.Resolver(EstadoResolucionCuarentena.Liberado);

        var result = await Resolver(EstadoResolucionCuarentena.Devuelto, null, registro);

        _ = result.Error.Code.Should().Be("DigemidInventarioCuarentena.YaResuelto");
        _ = result.StatusCode.Should().Be(409);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldReturnNotFound_WhenTheRecordIsOfABranchTheUserCannotSee()
    {
        _ = _sucursalAccessMock.Setup(s => s.GetAllowedSucursalesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new HashSet<Guid> { Guid.NewGuid() });

        var result = await Resolver(EstadoResolucionCuarentena.Liberado, null, Registro(5m));

        _ = result.StatusCode.Should().Be(404);
        _ = result.Error.Code.Should().Be("DigemidInventarioCuarentena.NotFound");
    }

    [Fact]
    public async Task Handle_Destroy_ShouldRejectARepeatedActNumber()
    {
        _actas.Add(DigemidActaDestruccion.Create("ACTA-1", "Otra SAC", null, DateTime.UtcNow, _regente.Id, null).Value!);

        var result = await Resolver(EstadoResolucionCuarentena.Destruido, Acta(), Registro(5m));

        _ = result.Error.Code.Should().Be("DigemidActaDestruccion.Numero.Duplicado");
        _ = result.StatusCode.Should().Be(409);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
