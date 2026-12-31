using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Empresas.Commands.RegistrarEmpresa;
using SOFIA.Domain.Entities;

namespace SOFIA.UnitTests.Empresas.Commands.RegistrarEmpresa;

public class RegistrarEmpresaCommandHandlerTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<IPasswordHasher> _passwordHasherMock = new();
    private readonly Mock<IJwtProvider> _jwtProviderMock = new();
    private readonly Mock<INuevaEmpresaNotifier> _notifierMock = new();
    private readonly Mock<IPermissionCatalog> _catalogMock = new();
    private readonly List<Rol> _roles = [];
    private readonly List<PermisoRol> _permisos = [];
    private readonly List<AuditoriaEventoSeguridad> _eventos = [];
    private readonly RegistrarEmpresaCommandHandler _handler;

    private readonly List<AceptacionTerminos> _aceptaciones = [];

    private const string FakeToken = "fake.jwt.token";
    private const string HashedPassword = "hashed_password";

    public RegistrarEmpresaCommandHandlerTests()
    {
        _ = _passwordHasherMock.Setup(p => p.Hash(It.IsAny<string>())).Returns(HashedPassword);
        _ = _jwtProviderMock
            .Setup(j => j.Generate(It.IsAny<Cuenta>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()))
            .Returns(FakeToken);

        _ = _catalogMock.Setup(c => c.All).Returns(Catalogo);

        _handler = new RegistrarEmpresaCommandHandler(
            _dbContextMock.Object,
            _passwordHasherMock.Object,
            _jwtProviderMock.Object,
            _notifierMock.Object,
            new Mock<ICurrentUser>().Object,
            _catalogMock.Object);
    }

    private static readonly (string Module, string Action)[] Catalogo =
    [
        ("Ventas", "Leer"), ("Ventas", "Crear"), ("Ventas", "Anular"), ("Pacientes", "Leer"),
        ("Seguridad", "Leer"), ("Seguridad", "Crear"), ("Empresas", "Leer"), ("Empresas", "Actualizar"), ("Auditoria", "AnonimizarDatos"),
    ];

    private void SetupEmptyContext()
    {
        var auditoria = new List<AuditoriaEventoSeguridad>().BuildMockDbSet();
        _ = auditoria.Setup(d => d.Add(It.IsAny<AuditoriaEventoSeguridad>())).Callback<AuditoriaEventoSeguridad>(_eventos.Add);
        _ = _dbContextMock.Setup(c => c.AuditoriasEventosSeguridad).Returns(auditoria.Object);
        var aceptacionesDbSet = new List<AceptacionTerminos>().BuildMockDbSet();
        _ = aceptacionesDbSet.Setup(d => d.Add(It.IsAny<AceptacionTerminos>())).Callback<AceptacionTerminos>(_aceptaciones.Add);
        _ = _dbContextMock.Setup(c => c.AceptacionesTerminos).Returns(aceptacionesDbSet.Object);
        var empresasDbSet = new List<Empresa>().BuildMockDbSet();
        _ = empresasDbSet.Setup(d => d.Add(It.IsAny<Empresa>()));
        _ = _dbContextMock.Setup(c => c.Empresas).Returns(empresasDbSet.Object);

        var cuentasDbSet = new List<Cuenta>().BuildMockDbSet();
        _ = cuentasDbSet.Setup(d => d.Add(It.IsAny<Cuenta>()));
        _ = _dbContextMock.Setup(c => c.Cuentas).Returns(cuentasDbSet.Object);

        var seriesDbSet = new List<SunatSerieFiscal>().BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.SUNATSeriesFiscales).Returns(seriesDbSet.Object);
        var sucursalesDbSet = new List<Sucursal>().BuildMockDbSet();
        _ = sucursalesDbSet.Setup(d => d.Add(It.IsAny<Sucursal>()));
        _ = _dbContextMock.Setup(c => c.Sucursales).Returns(sucursalesDbSet.Object);

        var empleadosDbSet = new List<Empleado>().BuildMockDbSet();
        _ = empleadosDbSet.Setup(d => d.Add(It.IsAny<Empleado>()));
        _ = _dbContextMock.Setup(c => c.Empleados).Returns(empleadosDbSet.Object);

        var rolesDbSet = new List<Rol>().BuildMockDbSet();
        _ = rolesDbSet.Setup(d => d.Add(It.IsAny<Rol>())).Callback<Rol>(_roles.Add);
        _ = _dbContextMock.Setup(c => c.Roles).Returns(rolesDbSet.Object);

        var permisosDbSet = new List<PermisoRol>().BuildMockDbSet();
        _ = permisosDbSet.Setup(d => d.Add(It.IsAny<PermisoRol>())).Callback<PermisoRol>(_permisos.Add);
        _ = _dbContextMock.Setup(c => c.PermisosRol).Returns(permisosDbSet.Object);

        var refreshTokensDbSet = new List<RefreshToken>().BuildMockDbSet();
        _ = refreshTokensDbSet.Setup(d => d.Add(It.IsAny<RefreshToken>()));
        _ = _dbContextMock.Setup(c => c.RefreshTokens).Returns(refreshTokensDbSet.Object);

        var unidadesDbSet = new List<UnidadMedida>().BuildMockDbSet();
        _ = unidadesDbSet.Setup(d => d.Add(It.IsAny<UnidadMedida>()));
        _ = _dbContextMock.Setup(c => c.UnidadesMedida).Returns(unidadesDbSet.Object);

        _ = _dbContextMock
            .Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
    }

    private static RegistrarEmpresaCommand MinimalCommand() => new()
    {
        NombreEmpresa = "Farmacia Salud",
        RUC = "20123456789",
        Usuario = "admin",
        Password = "Segura123",
        AdminNombres = "Ana Maria",
        AdminApellidoPaterno = "Quispe",
        AdminEmail = "Ana.Quispe@Farmacia.pe",
        DireccionSede = "Av. Los Olivos 123, Lima",
        AceptaTerminos = true
    };

    [Fact]
    public async Task Handle_ShouldRecordTheAcceptedTermsVersion_WhenSuccessful()
    {
        SetupEmptyContext();

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        var aceptacion = _aceptaciones.Should().ContainSingle().Subject;
        _ = aceptacion.Version.Should().Be(Application.Legal.TerminosVigentes.Version);
        _ = aceptacion.Usuario.Should().Be("admin");
        _ = aceptacion.TenantId.Should().NotBeNull();
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenRUCAlreadyTaken()
    {
        var empresaExistente = Empresa.Create("Otra Farmacia", "12345678901").Value!;
        var empresasDbSet = new List<Empresa> { empresaExistente }.BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.Empresas).Returns(empresasDbSet.Object);

        var cuentasDbSet = new List<Cuenta>().BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.Cuentas).Returns(cuentasDbSet.Object);

        var command = MinimalCommand() with { RUC = "12345678901" };

        var result = await _handler.Handle(command, CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Empresa.RUC.Duplicado");
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenUsernameAlreadyTaken()
    {
        var empresasDbSet = new List<Empresa>().BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.Empresas).Returns(empresasDbSet.Object);

        var cuentaExistente = Cuenta.Create(Guid.NewGuid(), "admin", HashedPassword).Value!;
        var cuentasDbSet = new List<Cuenta> { cuentaExistente }.BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.Cuentas).Returns(cuentasDbSet.Object);

        var result = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Auth.DuplicateUsername");
    }

    [Fact]
    public async Task Handle_ShouldReturnJWT_WhenSuccessful()
    {
        SetupEmptyContext();

        var result = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = result.Value!.AccessToken.Should().Be(FakeToken);
    }

    [Fact]
    public async Task Handle_ShouldRecordTheRegistrationWithoutPersonalData_WhenSuccessful()
    {
        SetupEmptyContext();

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        var registrado = _eventos.Should().ContainSingle().Subject;
        _ = registrado.TipoAccion.Should().Be(AuditEventos.EmpresaRegistrar);
        _ = registrado.PayloadNuevo.Should().BeNull();
    }

    [Fact]
    public async Task Handle_ShouldIssueRefreshTokenForNewAccount_WhenSuccessful()
    {
        SetupEmptyContext();
        Cuenta? capturedCuenta = null;
        RefreshToken? capturedRefreshToken = null;
        _ = _dbContextMock.Setup(c => c.Cuentas.Add(It.IsAny<Cuenta>())).Callback<Cuenta>(c => capturedCuenta = c);
        _ = _dbContextMock.Setup(c => c.RefreshTokens.Add(It.IsAny<RefreshToken>())).Callback<RefreshToken>(rt => capturedRefreshToken = rt);

        var result = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = result.Value!.RefreshToken.Should().NotBeNullOrWhiteSpace();
        _ = result.Value!.RefreshTokenExpiry.Should().BeAfter(DateTimeOffset.UtcNow.AddDays(6));
        _ = capturedRefreshToken.Should().NotBeNull();
        _ = capturedRefreshToken!.CuentaId.Should().Be(capturedCuenta!.Id);
        _ = capturedRefreshToken.TokenHash.Should().NotBe(result.Value!.RefreshToken);
    }

    [Fact]
    public async Task Handle_ShouldSaveAllFourEntities_WhenSuccessful()
    {
        SetupEmptyContext();

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _dbContextMock.Verify(c => c.Empresas.Add(It.IsAny<Empresa>()), Times.Once);
        _dbContextMock.Verify(c => c.Sucursales.Add(It.IsAny<Sucursal>()), Times.Once);
        _dbContextMock.Verify(c => c.Empleados.Add(It.IsAny<Empleado>()), Times.Once);
        _dbContextMock.Verify(c => c.Cuentas.Add(It.IsAny<Cuenta>()), Times.Once);
        _dbContextMock.Verify(c => c.Roles.Add(It.Is<Rol>(r => r.NombreRol == "Admin")), Times.Once);
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldCreateAdminRoleScopedToNewCompany_WhenSuccessful()
    {
        SetupEmptyContext();
        Empresa? capturedEmpresa = null;
        Rol? capturedRol = null;
        Cuenta? capturedCuenta = null;
        _ = _dbContextMock.Setup(c => c.Empresas.Add(It.IsAny<Empresa>())).Callback<Empresa>(e => capturedEmpresa = e);
        _ = _dbContextMock.Setup(c => c.Roles.Add(It.IsAny<Rol>())).Callback<Rol>(r => capturedRol = r.NombreRol == "Admin" ? r : capturedRol);
        _ = _dbContextMock.Setup(c => c.Cuentas.Add(It.IsAny<Cuenta>())).Callback<Cuenta>(c => capturedCuenta = c);

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _ = capturedRol.Should().NotBeNull();
        _ = capturedRol!.NombreRol.Should().Be("Admin");
        _ = capturedRol.TenantId.Should().Be(capturedEmpresa!.Id);
        _ = capturedCuenta!.Roles.Should().ContainSingle().Which.Should().BeSameAs(capturedRol);
    }

    [Fact]
    public async Task Handle_ShouldCreateTheBaseRolesScopedToNewCompany_WhenSuccessful()
    {
        SetupEmptyContext();
        Empresa? capturedEmpresa = null;
        _ = _dbContextMock.Setup(c => c.Empresas.Add(It.IsAny<Empresa>())).Callback<Empresa>(e => capturedEmpresa = e);

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _ = _roles.Select(r => r.NombreRol).Should().BeEquivalentTo("Admin", "Gerente", "Farmaceutico", "Tecnico", "Cajero", "Auditor");
        _ = _roles.Should().OnlyContain(r => r.TenantId == capturedEmpresa!.Id);
        _ = _permisos.Should().NotBeEmpty().And.OnlyContain(p => p.TenantId == capturedEmpresa!.Id);
        _ = _permisos.Select(p => p.RolId).Distinct().Should().OnlyContain(id => _roles.Any(r => r.Id == id && r.NombreRol != "Admin"));
    }

    [Fact]
    public async Task Handle_ShouldGiveTheCashierSalesButNotVoidingNorSecurity_WhenSuccessful()
    {
        SetupEmptyContext();

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        var cajero = _roles.Single(r => r.NombreRol == "Cajero");
        var permisos = _permisos.Where(p => p.RolId == cajero.Id).Select(p => (p.ModuloSistema, p.Accion)).ToList();
        _ = permisos.Should().Contain([("Ventas", "Crear"), ("POS", "AperturarCaja"), ("Pacientes", "Crear")]);
        _ = permisos.Should().NotContain(("Ventas", "Anular")).And.NotContain(p => p.ModuloSistema == "Seguridad");
    }

    [Fact]
    public async Task Handle_ShouldGiveTheManagerEverythingButSecurityAndCompanyEdit_WhenSuccessful()
    {
        SetupEmptyContext();

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        var gerente = _roles.Single(r => r.NombreRol == "Gerente");
        var permisos = _permisos.Where(p => p.RolId == gerente.Id).Select(p => (p.ModuloSistema, p.Accion)).ToList();
        _ = permisos.Should().BeEquivalentTo([("Ventas", "Leer"), ("Ventas", "Crear"), ("Ventas", "Anular"), ("Pacientes", "Leer"), ("Empresas", "Leer")]);
    }

    [Fact]
    public async Task Handle_ShouldGiveTheAuditorOnlyReadsOutsideSecurity_WhenSuccessful()
    {
        SetupEmptyContext();

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        var auditor = _roles.Single(r => r.NombreRol == "Auditor");
        var permisos = _permisos.Where(p => p.RolId == auditor.Id).Select(p => (p.ModuloSistema, p.Accion)).ToList();
        _ = permisos.Should().BeEquivalentTo([("Ventas", "Leer"), ("Pacientes", "Leer"), ("Empresas", "Leer")]);
    }

    [Fact]
    public async Task Handle_ShouldNotReuseExistingAdminRole_WhenOneAlreadyExists()
    {
        SetupEmptyContext();
        var adminGlobal = Rol.Create("Admin", "Legacy global admin").Value!;
        var rolesDbSet = new List<Rol> { adminGlobal }.BuildMockDbSet();
        _ = _dbContextMock.Setup(c => c.Roles).Returns(rolesDbSet.Object);
        Cuenta? capturedCuenta = null;
        _ = _dbContextMock.Setup(c => c.Cuentas.Add(It.IsAny<Cuenta>())).Callback<Cuenta>(c => capturedCuenta = c);

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _ = capturedCuenta!.Roles.Should().NotContain(adminGlobal);
        rolesDbSet.Verify(d => d.Add(It.Is<Rol>(r => r != adminGlobal && r.NombreRol == "Admin")), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldUseDefaultsForOptionalFields_WhenNotProvided()
    {
        SetupEmptyContext();
        Sucursal? capturedSucursal = null;
        _ = _dbContextMock
            .Setup(c => c.Sucursales.Add(It.IsAny<Sucursal>()))
            .Callback<Sucursal>(s => capturedSucursal = s);

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _ = capturedSucursal!.Nombre.Should().Be("Sede Principal");
        _ = capturedSucursal.Numero_Licencia.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Handle_ShouldLeaveLicenceEmpty_WhenNumeroLicenciaIsMissingOrBlank(string? numeroLicencia)
    {
        SetupEmptyContext();
        Sucursal? capturedSucursal = null;
        _ = _dbContextMock
            .Setup(c => c.Sucursales.Add(It.IsAny<Sucursal>()))
            .Callback<Sucursal>(s => capturedSucursal = s);

        var result = await _handler.Handle(MinimalCommand() with { NumeroLicencia = numeroLicencia }, CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = capturedSucursal!.Numero_Licencia.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_ShouldStoreTrimmedLicence_WhenNumeroLicenciaIsProvided()
    {
        SetupEmptyContext();
        Sucursal? capturedSucursal = null;
        _ = _dbContextMock
            .Setup(c => c.Sucursales.Add(It.IsAny<Sucursal>()))
            .Callback<Sucursal>(s => capturedSucursal = s);

        _ = await _handler.Handle(MinimalCommand() with { NumeroLicencia = "  LIC-0001  " }, CancellationToken.None);

        _ = capturedSucursal!.Numero_Licencia.Should().Be("LIC-0001");
    }

    [Fact]
    public async Task Handle_ShouldStoreTrimmedAddressOnMainBranch_WhenSuccessful()
    {
        SetupEmptyContext();
        Sucursal? capturedSucursal = null;
        _ = _dbContextMock
            .Setup(c => c.Sucursales.Add(It.IsAny<Sucursal>()))
            .Callback<Sucursal>(s => capturedSucursal = s);

        var result = await _handler.Handle(MinimalCommand() with { DireccionSede = "  Jr. Cusco 456, Miraflores  " }, CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = capturedSucursal!.Direccion_Fisica.Should().Be("Jr. Cusco 456, Miraflores");
    }

    [Fact]
    public async Task Handle_ShouldUseProvidedOptionalFields_WhenSupplied()
    {
        SetupEmptyContext();
        Sucursal? capturedSucursal = null;
        _ = _dbContextMock
            .Setup(c => c.Sucursales.Add(It.IsAny<Sucursal>()))
            .Callback<Sucursal>(s => capturedSucursal = s);

        var command = MinimalCommand() with
        {
            NombreSede = "Local Norte",
            DireccionSede = "Av. Lima 123",
            NumeroLicencia = "LIC-001"
        };

        _ = await _handler.Handle(command, CancellationToken.None);

        _ = capturedSucursal!.Nombre.Should().Be("Local Norte");
        _ = capturedSucursal.Direccion_Fisica.Should().Be("Av. Lima 123");
        _ = capturedSucursal.Numero_Licencia.Should().Be("LIC-001");
    }

    [Fact]
    public async Task Handle_ShouldStoreRUCOnCompany_WhenSuccessful()
    {
        SetupEmptyContext();
        Empresa? capturedEmpresa = null;
        _ = _dbContextMock.Setup(c => c.Empresas.Add(It.IsAny<Empresa>())).Callback<Empresa>(e => capturedEmpresa = e);

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _ = capturedEmpresa!.RUC!.Value.Should().Be("20123456789");
    }

    [Fact]
    public async Task Handle_ShouldFailWithoutSaving_WhenRUCIsEmpty()
    {
        SetupEmptyContext();

        var result = await _handler.Handle(MinimalCommand() with { RUC = "" }, CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _ = result.Error.Code.Should().Be("Ruc.Vacio");
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldCreateAdminEmployeeWithNamesAndNormalizedEmail_WhenSuccessful()
    {
        SetupEmptyContext();
        Empleado? capturedEmpleado = null;
        _ = _dbContextMock.Setup(c => c.Empleados.Add(It.IsAny<Empleado>())).Callback<Empleado>(e => capturedEmpleado = e);

        _ = await _handler.Handle(MinimalCommand() with { AdminApellidoMaterno = "Rojas" }, CancellationToken.None);

        _ = capturedEmpleado!.Nombres.Should().Be("Ana Maria");
        _ = capturedEmpleado.Apellido_Paterno.Should().Be("Quispe");
        _ = capturedEmpleado.Apellido_Materno.Should().Be("Rojas");
        _ = capturedEmpleado.Email.Should().Be("ana.quispe@farmacia.pe");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Handle_ShouldStoreNoMaternalSurname_WhenNotProvided(string? apellidoMaterno)
    {
        SetupEmptyContext();
        Empleado? capturedEmpleado = null;
        _ = _dbContextMock.Setup(c => c.Empleados.Add(It.IsAny<Empleado>())).Callback<Empleado>(e => capturedEmpleado = e);

        var result = await _handler.Handle(MinimalCommand() with { AdminApellidoMaterno = apellidoMaterno }, CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = capturedEmpleado!.Apellido_Materno.Should().BeNull();
        _ = capturedEmpleado.Nombre_Completo.Should().Be("Ana Maria Quispe");
    }

    [Fact]
    public async Task Handle_ShouldCreateTheBasicUnitsForTheNewCompany_WhenSuccessful()
    {
        SetupEmptyContext();
        Empresa? capturedEmpresa = null;
        List<UnidadMedida> unidades = [];
        _ = _dbContextMock.Setup(c => c.Empresas.Add(It.IsAny<Empresa>())).Callback<Empresa>(e => capturedEmpresa = e);
        _ = _dbContextMock.Setup(c => c.UnidadesMedida.Add(It.IsAny<UnidadMedida>())).Callback<UnidadMedida>(unidades.Add);

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        _ = unidades.Select(u => u.Codigo).Should().Equal("UND", "CJA", "BLS", "FRC");
        _ = unidades.Should().OnlyContain(u => u.TenantId == capturedEmpresa!.Id);
    }

    [Fact]
    public async Task Handle_ShouldNotifyTheNewCompanyOnce_WhenSuccessful()
    {
        SetupEmptyContext();
        List<NuevaEmpresaAviso> avisos = [];
        _ = _notifierMock.Setup(n => n.NotificarAsync(It.IsAny<NuevaEmpresaAviso>())).Callback<NuevaEmpresaAviso>(avisos.Add).Returns(Task.CompletedTask);

        _ = await _handler.Handle(MinimalCommand(), CancellationToken.None);

        var aviso = avisos.Should().ContainSingle().Subject;
        _ = aviso.NombreEmpresa.Should().Be("Farmacia Salud");
        _ = aviso.Ruc.Should().Be("20123456789");
        _ = aviso.AdminNombre.Should().Be("Ana Maria Quispe");
        _ = aviso.AdminEmail.Should().Be("ana.quispe@farmacia.pe");
    }

    [Fact]
    public async Task Handle_ShouldNotNotify_WhenTheRegistrationFails()
    {
        SetupEmptyContext();

        _ = await _handler.Handle(MinimalCommand() with { RUC = "" }, CancellationToken.None);

        _notifierMock.Verify(n => n.NotificarAsync(It.IsAny<NuevaEmpresaAviso>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldNotSave_WhenValidationFails()
    {
        SetupEmptyContext();

        // NombreEmpresa vacío → Empresa.Create falla
        var command = MinimalCommand() with { NombreEmpresa = "" };

        var result = await _handler.Handle(command, CancellationToken.None);

        _ = result.IsFailure.Should().BeTrue();
        _dbContextMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
