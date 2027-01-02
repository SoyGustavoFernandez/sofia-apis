# Kompila Farmacia — API REST

> API REST (backend) de Kompila Farmacia (antes SOFIA; los nombres técnicos lo conservan), plataforma SaaS de gestión para farmacias y cadenas de boticas en Perú.
> Multiempresa (cada **Empresa** es un tenant aislado) y multisucursal (**Sucursal**).
> La interfaz web vive en el repositorio hermano [sofia-web-spa](https://github.com/SoyGustavoFernandez/sofia-web-spa).

---

## 📋 Qué hace el sistema

SOFIA cubre la operación diaria de una farmacia: catálogos maestros, inventario por lotes y sucursal, punto de venta con caja, recetas médicas (con lectura y transcripción asistida por IA), devoluciones con nota de crédito, series fiscales SUNAT, cumplimiento DIGEMID y seguridad estricta basada en roles y permisos (RBAC granular).

Toda la información pertenece a una empresa: un usuario solo ve y modifica datos de su propia empresa mediante filtros globales de EF Core por `TenantId` aplicados a todas las consultas. Dentro de la empresa, el acceso a datos de sucursal depende de las sucursales permitidas al usuario (ver [Roles, permisos y sucursales](#roles-permisos-y-sucursales)).

---

## 🧩 Módulos y reglas de negocio

### Empresas (tenant) y suscripción

- **Autorregistro público** (`POST /api/v1/empresas/registrar`): crea en una transacción atómica la empresa, su sede principal, el empleado administrador, su cuenta y el rol `Admin` propio de esa empresa. El usuario queda con sesión iniciada.
  - La **dirección de la sede principal** (`direccionSede`, máximo 255 caracteres) es obligatoria. El número de licencia de esa primera sucursal es opcional: si no se envía se guarda vacío y pasa a ser obligatorio al editar la sucursal.
- La empresa nace en **periodo de prueba de 30 días** (`TrialActivo`). Estados posibles: `TrialActivo`, `Activo`, `Suspendido`, `Cancelado`.
- **Suscripción vigente**: solo se puede iniciar sesión, renovar sesión o consumir la API si la empresa está en estado `Activo`, o `TrialActivo` con la prueba sin vencer. Si la empresa deja de estar vigente (prueba vencida, `Suspendido` o `Cancelado`), los accesos abiertos se cortan en un máximo de 1 minuto (validado en la política de tokens con caché de 1 minuto). El estado `Activo` también vence en su fecha. El operador de la plataforma activa, extiende la prueba, suspende o cancela con `PUT /api/v1/empresas/{id}/suscripcion/{activar|extender-prueba|suspender|cancelar}`.
- **Planes** (`Plan` de la empresa; `POST registrar` acepta `plan` con su id y usa `farmacia` si falta o no existe):

  | Plan | Sucursales | Usuarios activos | Lecturas con IA por periodo |
  |---|---|---|---|
  | `botica` (1) | 1 | 3 | 30 |
  | `farmacia` (2) | 3 | 10 | 100 |
  | `cadena` (3) | 10 | 30 | 300 |
  | `corporativo` (4) | a medida | a medida | a medida |

  - Las lecturas con IA están apagadas en toda la plataforma (`LecturaRecetas:Habilitada`); sus límites se conservan para cuando se enciendan.
  - La prueba usa los límites de farmacia y 30 lecturas en total. Las empresas anteriores a los planes quedaron en `cadena`.
  - Las lecturas de una empresa activa se renuevan cada 30 días desde su activación. Una lectura que falla no se cuenta.
  - Una empresa que supera un límite sigue operando, pero no puede crear ni reactivar. Una carga masiva que no cabe se rechaza completa.
  - El operador ajusta límites (`PUT .../suscripcion/limites`) y agrega paquetes de 100 lecturas que vencen con el periodo (`POST .../suscripcion/lecturas-ia`).
  - Errores `409`: `Plan.LimiteSucursales`, `Plan.LimiteUsuarios`, `Plan.LimiteLecturasIa`, con `params.limite`.
- El registro crea la serie de boleta `B001` de la sede principal; su numeración se puede cambiar mientras no se haya emitido ningún comprobante.
- **Venta sin inventario** (`POST /api/v1/onboarding/producto-sin-stock`, permiso `Medicamentos:Crear`): deja un producto listo para vender sin registrar lote ni stock. Usa un lote interno sin control de stock, que no aparece en las pantallas de inventario y deja de usarse cuando el producto recibe un lote real. No aplica a productos con receta retenida ni estupefacientes.
- El RUC es único en todo el sistema.
- Una empresa solo puede **ver y editar su propia ficha**. No hay eliminación ni carga masiva de empresas desde un tenant.

### Compras

- **Orden de compra** (`/api/v1/Compras`): proveedor, sucursal que recibe y productos en unidad base o presentación. Numeración correlativa por empresa (`OC-000001`).
- Estados: `Borrador` → `Enviada` → `RecibidaParcial` → `Recibida` o `CerradaConFaltantes`. Solo el borrador se edita; se anula mientras no se haya recibido nada.
- **PDF** para enviar al proveedor (`GET /Compras/{id}/pdf`), sin precios. Se genera con QuestPDF bajo su licencia Community (gratuita con ingresos anuales menores a 1 millón de USD).
- **Recepción** (`POST /Compras/{id}/recepciones`): cantidad, lote, vencimiento y costo por línea. Sube el stock en la misma transacción, con las reglas del ingreso manual (sin lotes vencidos ni en cuarentena).
- **Cumplimiento del proveedor**: unidades recibidas ÷ pedidas en las órdenes cerradas, truncado a dos decimales. Ya no se escribe a mano.
- **Sugerencia** (`GET /Compras/sugerencias`): entre quienes tienen precio vigente, primero el de mayor cumplimiento, luego el más barato; al final los que no tienen historial.
- Permisos: `Compras` `Leer`, `Crear`, `Actualizar` (editar y enviar), `Recibir` (recibir y cerrar) y `Anular`. Crear órdenes desde la web usa además la lectura de Proveedores, Medicamentos y Presentaciones.

- **Por reponer** (`GET /Compras/por-reponer`): productos cuyo stock vendible más lo ya pedido llegó al mínimo de la sucursal (10 si no se definió). Genera un borrador por proveedor.
- **Devolución al proveedor** (`POST /Compras/{id}/devoluciones`, permiso `Compras:Devolver`): descuenta stock (también de lotes vencidos o en cuarentena), reduce la deuda y, si no hay, deja saldo a favor para la siguiente.

### Cuentas por pagar

Cada recepción crea una deuda que vence según los días de crédito del proveedor. Los pagos pueden ser parciales, no superan el saldo y se anulan sin borrarse. Permisos `CuentasPorPagar`: `Leer`, `RegistrarPago`, `AnularPago`. Un pago en efectivo hecho hoy puede salir de la caja abierta del usuario en esa sede (`descontarDeCaja`), y el arqueo lo resta, y no puede superar el efectivo que la caja tiene en ese momento; anularlo después del cierre no cambia ese cierre.

### Vencimientos y descuentos en la venta

- Vender un lote dejando otro que vence antes se permite y queda en la auditoría (`VENTA_LOTE_OMITIDO`).
- Descuento por línea con motivo (`Ventas:AplicarDescuento`), con un tope por empresa (10 % por defecto). El precio cobrado se redondea hacia arriba al céntimo y es el que usan comprobante, caja y devoluciones.

### Autenticación y sesión

| Regla | Detalle |
|---|---|
| Login | Usuario + contraseña. Devuelve un access token JWT de **15 minutos** y un refresh token de **7 días** en una cookie `HttpOnly`, `Secure`, `SameSite=None`. Mitigación de timing attack con cálculo BCrypt dummy constante si el usuario no existe. |
| Renovación | `POST /api/v1/auth/refresh` consumiendo la cookie HttpOnly. El refresh token **rota en cada uso**. Reutilizar un token ya rotado (pasados 30 segundos de la rotación, para tolerar dos pestañas renovando a la vez) se detecta como robo: revoca **todas** las sesiones de la cuenta e invalida el `SecurityStamp`. |
| Anti-CSRF | `refresh` y `logout` exigen obligatoriamente la cabecera `X-SOFIA-CSRF`. |
| Logout | Cierra **todas** las sesiones de la cuenta (revoca sus refresh tokens e invalida el `SecurityStamp`), **aunque el access token ya haya expirado**. |
| Bloqueo por intentos | **5 intentos fallidos** bloquean la cuenta durante **15 minutos**. La respuesta de la API es genérica (`Auth.InvalidCredentials`) para evitar la enumeración de usuarios. |
| Cambio de contraseña | `POST /api/v1/auth/change-password` (contraseña actual + nueva). Cierra todas las sesiones abiertas de la cuenta al rotar el `SecurityStamp`. |
| Cambio obligatorio | Las cuentas creadas por un administrador nacen con cambio forzado, y un administrador puede forzarlo en cualquier cuenta. Mientras esté pendiente, el middleware `PasswordChangeRequiredMiddleware` solo deja pasar `auth/me`, `auth/change-password` y los endpoints anónimos (login, refresh, logout, recuperación); el resto responde `403` (`Auth.CambioClaveRequerido`). |
| Recuperación | `POST /api/v1/auth/forgot-password` envía al correo del empleado un enlace con token en fragmento hash (`#token=...&usuario=...`, 1 hora de validez). `POST /api/v1/auth/reset-password` canjea el token y reinicia la clave. |
| Rate Limiting | Catch-all global: 200 req/min por IP. Auth (login, change, forgot, reset): 10 req/min por IP. Autorregistro: 5 req/hora por IP. IA recetas: 10 req/min por empresa (`empresaId`). Webhook SUNAT: 120 req/min por IP. |

### Roles, permisos y sucursales

- **RBAC granular por módulo y acción** (p. ej. `Ventas:Anular`, `Inventarios:Actualizar`, `Devoluciones:ProcesarDevolucion`).
- El rol **`Admin`** tiene bypass de permisos (acceso total). Solo un Admin puede gestionar otros administradores.
- **Sucursales accesibles**: Unión calculada de:
  1. Sucursal base del empleado.
  2. Sucursales asignadas directamente a la cuenta (`CuentasSucursales`).
  3. Sucursales asignadas a los roles del usuario (`RolesSucursales`).
- **Punto de venta y caja**: Operan siempre de forma estricta sobre la **sucursal base** del usuario en sesión.
- Las ventas (listado, detalle, anulación y devolución) y las transferencias se limitan a la **sucursal base** del usuario, incluso para el Admin.
- El Admin accede a todas las sucursales de su empresa. Los cambios de permisos se aplican de inmediato.
- **Cuentas de usuario**: alta (con cambio de contraseña obligatorio), activación/desactivación, forzar cambio de contraseña, desbloqueo, y asignación de roles y de sucursales adicionales.
- **Empleados**: el apellido materno es opcional; el correo es opcional y único por empresa (sin correo no hay recuperación de contraseña por e-mail).

### Catálogos maestros

Todos los maestros disponen de paginación, filtros de búsqueda, soft-delete y **exportación a Excel** (`POST /api/v1/{modulo}/exportar`; en DIGEMID, `digemid/catalogo/exportar`). La exportación se rechaza si supera 10 000 filas.

La baja es lógica. Bloquean la baja de un registro en uso (respuesta `409`, código `<Entidad>.InUse`): Medicamentos, Sucursales, Pacientes, Profesionales de Salud, Ingredientes Activos, Proveedores, Laboratorios, Unidades de Medida, Presentaciones de Venta, Lotes, Roles, Series Fiscales, Recetas y Empleados que son gerentes (`Empleado.EsGerente`). Aseguradoras, Jerarquías de UdM, Formulaciones Clínicas y el catálogo DIGEMID se dan de baja sin validar dependencias.

**Carga masiva** (plantilla `.xlsx` descargable → previsualización → confirmación transaccional): Máximo **5 MB** y **5 000 filas** (además se rechazan archivos que al descomprimirse superan 50 MB). *Excepción:* Aseguradoras todavía no aplica el tope de 5 MB ni el de filas en la confirmación.

| Maestro | Carga Masiva (.xlsx) | Exportación a Excel (.xlsx) |
|---|:---:|:---:|
| Sucursales | Sí | Sí |
| Roles | Sí | Sí |
| Unidades de Medida | Sí | Sí |
| Jerarquías de UdM | Sí | Sí |
| Laboratorios | Sí | Sí |
| Ingredientes Activos | Sí | Sí |
| Medicamentos | Sí | Sí |
| Proveedores | Sí | Sí |
| Aseguradoras (Seguros) | Sí | Sí |
| Pacientes | Sí | Sí |
| Profesionales de Salud | Sí | Sí |
| Catálogo DIGEMID | Sí | Sí |
| Empresas | No | Sí |
| Empleados | No | Sí |
| Presentaciones de Venta | No | Sí |
| Formulaciones Clínicas | No | Sí |
| Series Fiscales | No | Sí |

**Datos para SUNAT en los maestros**: medicamentos y servicios tienen `afectacionIgv` (`Gravado` por defecto); las sucursales tienen `codigoEstablecimiento` (4 dígitos, opcional) y `formatoImpresion` (`a4`, `ticket80` o `ticket58`, por defecto `ticket80`). La carga masiva no incluye estas columnas y deja los valores por defecto.

**Precios de proveedor**: `POST /api/v1/proveedores/precios` registra el costo neto de compra de un producto (precio × (1 − descuento/100), 4 decimales), vigente desde ese momento, y cierra el precio abierto anterior del mismo proveedor y producto. `GET /api/v1/proveedores/{id}/precios` devuelve el historial paginado (permiso `Proveedores:Leer`). Las ventas nuevas guardan el último costo vigente del producto; las anteriores no se recalculan.

### Inventario y trazabilidad

- **Lotes y vencimientos**: Número de lote del fabricante, fecha de fabricación y fecha de caducidad por producto.
- **Stock por sucursal**: Cantidad física por lote y sucursal. Registro de ingresos y ajustes; los ajustes directos de stock quedan auditados.
- **Transferencias entre sucursales**: Flujo `Iniciada` → `despachar` (descuenta stock en origen, estado `En_Transito`) → `recibir` (en destino: `Completada` o `Recibida_Parcial`). Cancelación disponible antes de recepción con devolución de stock.
- **DIGEMID**: registro de lotes en cuarentena (el estado `Retenido`, `Liberado`, `Destruido` o `Devuelto` se indica al registrar; aún no hay operación para cambiarlo después) y registro de actas de destrucción con regente responsable (solo cabecera, sin vínculo a lotes ni movimiento de stock). Un lote con cuarentena `Retenido` queda bloqueado para la venta.
- **Órdenes magistrales**: al iniciar se consumen los insumos indicados (stock de la propia sucursal; se rechazan lotes vencidos) y al completar se genera un lote nuevo del producto elaborado.

### Punto de venta (POS) y caja

- **Apertura de caja**: Una sesión abierta por cajero en su sucursal base.
- **Cierre y arqueo**: Solo el dueño de la caja o un Admin pueden cerrar. Efectivo esperado calculado por el servidor:  
  $$\text{Esperado} = \text{Apertura} + \text{Efectivo Cobrado} - \text{Vuelto Entregado} - \text{Reembolsos Efectivo}$$
  Si coincide queda `Cuadrada`; de lo contrario, `Cerrada` registrando el faltante o sobrante.
- **Venta**: Validación de stock en tiempo real y precios controlados por catálogo. Medios de pago: Efectivo, Yape/Plin, Tarjeta, Transferencia.
- **Pagos**: se admiten pagos divididos. Todo pago que no sea en efectivo exige **referencia de operación**. Solo hay vuelto si hay efectivo y no puede superar el efectivo recibido.
- **Ventas pendientes**: se pueden guardar sin pago, editar y cobrar después (`PUT /ventas/{id}/detalles`, `PUT /ventas/{id}/completar`); el cobro entra en la caja de quien la completa.
- **Lotes vencidos**: no se venden. Un lote es vendible hasta el final de su día de vencimiento.
- **Costo**: cada venta nueva guarda el último costo de compra vigente del producto (ver Precios de proveedor); las ventas anteriores no se recalculan.
- **Comprobante**: toda venta cobrada emite una boleta, o una factura si el cobro la pide (`tipoComprobante` y `clienteFactura`, ver [Facturación electrónica](#facturación-electrónica-sunat-billing-api)); se rechaza si la empresa no tiene RUC o la sucursal no tiene serie activa del tipo pedido. En la boleta, el cliente se identifica con el tipo y número de documento del paciente (DNI, CE, RUC, pasaporte); sin paciente se emite a "CLIENTE EVENTUAL". Si la empresa tiene la facturación electrónica habilitada, una boleta de más de S/ 700 sin cliente identificado se rechaza al cobrar (`Venta.Boleta.ClienteRequerido`).
- **Seguros**: la API admite una aseguradora y un monto cubierto (entre 0 y el total), que genera un reclamo marcado como `Aprobado` con un código interno; no hay integración real con aseguradoras y el POS aún no expone la opción.
- **Anulación**: requiere `Ventas:Anular`, un motivo y que la venta sea de tu sucursal base. Se bloquea si la venta tiene devoluciones. Anular una venta cobrada exige además tener **tu propia sesión de caja abierta** en la sucursal de la venta (error `Venta.Anular.SinSesionAbierta`); la venta guarda la sesión desde la que se anuló. Si se anula desde una sesión distinta de la que la cobró, la venta sigue contando en su sesión original y la sesión que anula descuenta el efectivo neto. Una venta pendiente (nunca cobrada) se anula sin sesión.
- **Control de recetas** (según la condición de venta del producto):
  - `VentaLibreOTC`: sin receta.
  - `RecetaSimple`: depende del indicador por empresa `ExigirRegistroReceta` (apagado por defecto; solo se cambia en la base de datos y se consulta con `GET /api/v1/ventas/configuracion`). Encendido, exige una receta registrada. Apagado, se puede vender sin receta registrada, pero al cobrar el cajero debe confirmar **"Receta verificada"**; queda guardado quién y cuándo lo confirmó.
  - `RecetaRetenida` y `Estupefaciente`: siempre exigen una receta registrada **con número de receta**, y admiten 1 sola dispensación.
  - `RecetaSimple` registrada: $1 + \text{RepeticionesMax}$ dispensaciones.
  - La receta debe ser del **mismo paciente** de la venta.
  - La anulación de la venta reintegra la dispensación y el stock. Una receta ya usada en ventas no se puede eliminar.

### Dashboard

`GET /api/v1/dashboard/{ventas|caja|inventario|cuarentena|devoluciones}`: un endpoint por sección, protegido con el permiso de lectura de su módulo (`Ventas`, `POS`, `Inventarios`, `DIGEMID`, `Devoluciones`). Las cifras cubren las sucursales accesibles del usuario; el Admin ve el total de la empresa con desglose por sucursal. `ventas`, `inventario` y `devoluciones` reciben `hoy` (inicio del día local del cliente).

### Comprobantes y series fiscales (SUNAT)

- Series por sucursal: `Boleta` (prefijo B), `Factura` (prefijo F), `Nota de Crédito` (prefijo B/F) y `Proforma`. Se emiten **boletas** y **facturas** (ventas cobradas) y **notas de crédito** (devoluciones); las series de Proforma se pueden configurar pero aún no se usan.
- Una sola serie activa por sucursal y tipo, salvo la nota de crédito: puede haber una activa que empiece con `B` (para boletas) y otra con `F` (para facturas). El prefijo (4 caracteres) no se repite dentro del mismo tipo. Una serie que ya emitió comprobantes solo puede cambiar de estado y no se puede eliminar.
- Incremento atómico y concurrente de correlativos con row-locking.
- Impuestos: precios con IGV incluido (tasa 18%). Cada producto y servicio tiene su **afectación IGV** (`Gravado`, `Exonerado` o `Inafecto`, por defecto `Gravado`), que se copia en cada línea vendida. Solo las líneas gravadas se desglosan en base ($\text{Total gravado} / 1.18$) e IGV; las exoneradas e inafectas se acumulan aparte (`MontoExonerado`, `MontoInafecto`). La nota de crédito sigue la afectación de las líneas devueltas.
- Los comprobantes se numeran y se guardan con estado `NoEnviado`. Si la empresa tiene la facturación electrónica habilitada, se envían a SUNAT en segundo plano (ver abajo); si no, quedan `NoEnviado` como hasta ahora. Al anular una venta su comprobante pasa a `Anulado`.

### Facturación electrónica (sunat-billing-api)

SOFIA no firma ni habla con SUNAT: delega en [sunat-billing-api](../sunat-billing-api), donde **cada empresa de SOFIA es un tenant** con su propio RUC, certificado y usuario SOL. Las credenciales de cada empresa (API key y secreto del webhook) se guardan **cifradas** en `SUNAT_Configuracion` (AES-256-GCM, ligadas a la empresa y al propósito).

**Cómo funciona**

1. La venta, la devolución y la anulación **nunca llaman por HTTP**: solo escriben el comprobante. La tabla de comprobantes es el outbox.
2. Un servicio en segundo plano (`SunatEnvioWorker`, cada `PollSeconds`) recorre las empresas habilitadas, crea un registro en `SUNAT_Envios` por cada comprobante nuevo (emitido desde `DesdeUtc`), arma el JSON una sola vez y lo envía. Si la llamada falla por red, timeout, 5xx, 408, 429 o 401/403, reintenta **el mismo cuerpo byte por byte** con backoff (30 s a 2 h). Los errores de validación tributaria (4xx) no se reintentan solos: quedan `Fallido` hasta un reintento manual.
3. La idempotencia es el `externalId` del cuerpo: venta = id de la venta, nota de crédito = id de la devolución, baja = `baja-{id de la venta}`. Repetir un envío nunca factura dos veces.
4. Al anular una venta cuyo comprobante ya fue aceptado, el worker pide la baja (comunicación de baja o resumen diario según el tipo) y el envío termina `DadoDeBaja`.
5. El webhook firmado de la API solo **despierta** el envío; el estado real siempre se consulta a la API.

**Estados del envío** (`estadoEnvio`, número en JSON):

| Valor | Estado | Significado |
|:---:|---|---|
| 0 | `Pendiente` | En cola para enviarse (o esperando su reintento). |
| 1 | `EnProceso` | La API lo recibió y espera la respuesta de SUNAT. |
| 2 | `Aceptado` | Aceptado por SUNAT. |
| 3 | `Observado` | Aceptado con observaciones de SUNAT (van en `advertencias`). |
| 4 | `Rechazado` | Rechazado por SUNAT. Es final y no se puede reintentar. |
| 5 | `Fallido` | Error que necesita a una persona (validación, mapeo, baja rechazada). Se puede reintentar. |
| 6 | `BajaEnCurso` | Se está dando de baja en SUNAT. |
| 7 | `DadoDeBaja` | Dado de baja en SUNAT. Es final. |

#### Variables de entorno y secretos

| Parámetro | Variable de entorno (API) / `.env` de Docker Compose | Obligatoria | Descripción |
|---|---|:---:|---|
| `SunatBilling:BaseUrl` | `SunatBilling__BaseUrl` / `SUNAT_BILLING_BASE_URL` | No | URL de sunat-billing-api. **Vacía = integración apagada** (la API arranca normal y no se registra el worker). Fuera de `Development` y `Testing` debe ser `https`, sin usuario ni query. |
| `SunatBilling:EncryptionKey` | `SunatBilling__EncryptionKey` / `SUNAT_BILLING_ENCRYPTION_KEY` | **Sí si hay `BaseUrl`** | Base64 de **32 bytes** aleatorios. Cifra las credenciales de todas las empresas: si la pierdes o la cambias, hay que volver a cargar la API key y el secreto de cada empresa. Si falta o es inválida, la API **no arranca**. |
| `SunatBilling:TimeoutSeconds` | `SunatBilling__TimeoutSeconds` | No | Timeout de cada llamada (1 a 600, default `90`: la API responde después de hablar con SUNAT). |
| `SunatBilling:PollSeconds` | `SunatBilling__PollSeconds` | No | Cada cuántos segundos corre el worker (1 a 3600, default `10`). |

Para generar la clave de cifrado (PowerShell 5.1 o 7):

```powershell
$bytes = New-Object byte[] 32; [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes); [Convert]::ToBase64String($bytes)
```

**Azure Key Vault**: no se usa ningún paquete de Azure en la API. Guarda la clave como secreto del Key Vault (por ejemplo `sunatbilling-encryptionkey`), referéncialo como secreto de la Container App y mapéalo a la variable `SunatBilling__EncryptionKey` (`secretref:`). `SunatBilling__BaseUrl` puede ir como variable normal. Las API keys y secretos de webhook de cada empresa **no** van en Key Vault: se cargan por el endpoint de plataforma y viven cifrados en la base. El pipeline `docker-publish.yml` solo cambia la imagen de la Container App, así que estas variables se configuran una vez en la Container App.

#### Alta de una empresa (paso a paso)

1. **Tenant en sunat-billing-api** (lo hace el operador de la plataforma): `POST /api/v1/tenants` con `X-Platform-Key`, el RUC de la empresa, sus datos fiscales, usuario SOL y certificado PFX. La respuesta trae la `apiKey` **una sola vez**. La clave de plataforma, el certificado y la clave SOL **no** se guardan en SOFIA.
2. **Webhook en sunat-billing-api**: `POST /api/v1/webhooks` con la API key de la empresa, `url` = `https://<host-de-SOFIA>/api/v1/webhooks/sunat/{empresaId}` (la ruta exacta la devuelve el `GET` del paso 3 como `rutaWebhook`) y los eventos `document.accepted`, `document.rejected`, `document.error`, `document.needs_review`, `document.voided` y `void.rejected`. La respuesta trae el `secret` una sola vez. Es opcional: sin webhook, el worker igual consulta el estado cada minuto.
3. **Configuración en SOFIA** (operador de la plataforma, cuenta con `Es_Admin_Plataforma = 1`): `PUT /api/v1/empresas/{empresaId}/facturacion-sunat` con `{ "apiKey": "...", "webhookSecret": "...", "habilitado": true, "desdeUtc": "2026-12-05T05:00:00Z" }`. `desdeUtc` es el arranque: los comprobantes emitidos antes **nunca** se envían (los vencidos serían rechazados). Verifica con `GET` que `tieneApiKey`, `tieneWebhookSecret` e `integracionDisponible` estén en `true`.
4. **Series** de cada sucursal (Series Fiscales): una `Boleta` `B…` y una `Factura` `F…` activas, y dos series de `Nota de Crédito` activas, una `B…` para boletas y otra `F…` para facturas (con la facturación habilitada, una devolución sin la serie de su letra se rechaza con `Devolucion.SerieNotaCredito.LetraNoCoincide`). No reutilices en Beta series que ya usó otro emisor ni mezcles números de SOFIA con números automáticos de la API.
5. **Sucursales**: `codigoEstablecimiento` (4 dígitos: `0000` es el domicilio fiscal y entonces no se envía dirección; `0001` en adelante son anexos registrados en SUNAT) y `formatoImpresion` (`a4`, `ticket80` o `ticket58`, por defecto `ticket80`).
6. **Afectación IGV** de cada producto y servicio que no sea gravado (`afectacionIgv`: `Exonerado` o `Inafecto`). La carga masiva no tiene esta columna: todo lo importado queda `Gravado` y se corrige editando.
7. Haz una venta de prueba y revisa `GET /api/v1/ventas/{id}/sunat` hasta ver `estadoEnvio = 2`.

Para pausar el envío de una empresa: `PUT` con `"habilitado": false` (sin `apiKey` ni `webhookSecret`, se conservan los guardados).

#### Contrato para sofia-web-spa

Todos los errores son `ProblemDetails` con `code`. Las enumeraciones viajan como **número**. Los campos nuevos de las peticiones son **opcionales**: si no se envían, todo funciona como antes.

**Enumeraciones**

| Enum | Valores |
|---|---|
| `TipoComprobante` | `0` Ticket, `1` Factura, `2` Boleta, `3` NotaCredito, `4` NotaDebito, `5` Proforma (desde una venta solo se aceptan `1` y `2`) |
| `AfectacionIgv` | `0` Gravado, `1` Exonerado, `2` Inafecto |
| `EstadoEnvioSunat` | ver la tabla de estados de arriba |
| `formatoImpresion` (texto) | `a4`, `ticket80`, `ticket58` |
| `estadoComprobante` (texto) | `NoEnviado`, `Aceptado`, `Rechazado`, `Anulado` |

**Campos nuevos en endpoints existentes**

| Endpoint | Permiso | Campos nuevos |
|---|---|---|
| `POST /api/v1/ventas` | `Ventas:Crear` | `tipoComprobante?` (`1` o `2`, por defecto boleta), `clienteFactura?` `{ ruc, razonSocial, direccion? }`: obligatorio si es factura y prohibido si no. RUC de 11 dígitos con dígito verificador válido, razón social hasta 200 caracteres, dirección hasta 200. La factura usa la serie `F…` activa de la sucursal. |
| `PUT /api/v1/ventas/{id}/completar` | `Ventas:Actualizar` | Los mismos `tipoComprobante?` y `clienteFactura?`: el tipo se elige al cobrar. |
| Respuesta de ambos (`comprobante`) | — | `clienteDireccion?`. `tipo` es `"Boleta"` o `"Factura"`. |
| `POST /api/v1/devoluciones` | `Devoluciones:ProcesarDevolucion` | Sin campos nuevos. `motivoSunatCatalogo` solo acepta `01`, `02`, `03`, `05`, `06`, `07`, `08`, `09` o `10`. |
| `POST` / `PUT /api/v1/medicamentos` | `Medicamentos:Crear` / `Actualizar` | `afectacionIgv?` (al crear, por defecto `0`; al editar, `null` conserva el valor). Las respuestas de `GET` lo devuelven. |
| `POST` / `PUT /api/v1/catalogoservicios` | `Servicios:Crear` / `Actualizar` | `afectacionIgv?`, igual que medicamentos. |
| `POST` / `PUT /api/v1/sucursales` | `Sucursales:Crear` / `Actualizar` | `codigoEstablecimiento?` (4 dígitos; `null` conserva, `""` lo borra) y `formatoImpresion?` (`null` conserva). Las respuestas de `GET` los devuelven. |
| `POST` / `PUT /api/v1/seriesfiscales` | `SeriesFiscales:Crear` / `Actualizar` | Sin campos nuevos: ahora se permiten una nota de crédito `B…` y una `F…` activas a la vez. |

**Endpoints nuevos**

| Método y ruta | Permiso | Respuesta |
|---|---|---|
| `GET /api/v1/ventas/{id}/sunat` | `Ventas:Leer` | `{ ventaId, facturacionHabilitada, formatoImpresion, comprobantes: [estado] }` con la boleta o factura y sus notas de crédito, de la más antigua a la más nueva. |
| `GET /api/v1/sunat/comprobantes/{id}/estado` | `Ventas:Leer` | `estado` de un comprobante (abajo). |
| `GET /api/v1/sunat/comprobantes/{id}/pdf?format=` | `Ventas:Leer` | PDF (`application/pdf`). `format` = `a4`, `ticket80` o `ticket58` (sin distinguir mayúsculas); sin `format` usa el `formatoImpresion` de la sucursal de la venta. |
| `GET /api/v1/sunat/comprobantes/{id}/xml` | `Ventas:Leer` | XML firmado (`application/xml`). |
| `GET /api/v1/sunat/comprobantes/{id}/cdr` | `Ventas:Leer` | CDR de SUNAT (`application/zip`). |
| `POST /api/v1/sunat/comprobantes/{id}/reintentar` | `Ventas:Actualizar` | `204`. Solo para `Fallido` (vuelve a la cola; si la API nunca recibió el documento, el JSON se reconstruye con el mismo `externalId`) o `Pendiente` (solo lo adelanta). Una baja fallida vuelve a `BajaEnCurso`. |
| `POST /api/v1/sunat/comprobantes/{id}/reemitir` | `Ventas:Actualizar` | `200` con el comprobante nuevo. Solo para `Rechazado`, una sola vez: el número rechazado queda usado y la misma operación sale con el siguiente. El cuerpo `{ "cliente": { tipoDocumento, numero, nombre, direccion } }` es opcional y corrige al cliente de una boleta o factura. Las devoluciones pasan a apuntar al comprobante nuevo. |
| `POST /api/v1/sunat/comprobantes/{id}/nota-anulacion` | `Ventas:Actualizar` | `200` con la nota de crédito. Solo cuando venció el plazo de la baja: emite una nota por el total con motivo `01`. No toca stock ni caja, porque la venta ya se anuló en SOFIA. |
| `GET /api/v1/empresas/{id}/facturacion-sunat` | Operador de plataforma | `{ empresaId, configurada, habilitado, desdeUtc, tieneApiKey, tieneWebhookSecret, integracionDisponible, rutaWebhook }`. **Nunca** devuelve los secretos. |
| `PUT /api/v1/empresas/{id}/facturacion-sunat` | Operador de plataforma | Cuerpo `{ apiKey?, webhookSecret?, habilitado, desdeUtc }`, responde `204`. `apiKey` es obligatoria la primera vez; un secreto en `null` conserva el guardado. Queda auditado (`SUNAT_CONFIG_GUARDAR`). |
| `POST /api/v1/webhooks/sunat/{empresaId}` | Anónimo con firma | Solo para sunat-billing-api: cabecera `X-Webhook-Signature: t=<unix>,v1=<hex HMAC-SHA256(secret, t + "." + cuerpo)>`, tolerancia de 5 minutos, cuerpo de hasta 64 KB. |

Los endpoints de comprobantes y de la venta están limitados a tu empresa y a la sucursal de la venta, como las ventas: otra empresa recibe `404` y otra sucursal `403`.

**`estado` de un comprobante**: `comprobanteId`, `tipoComprobante`, `serie`, `numero`, `numeroCompleto`, `estadoComprobante`, `estadoEnvio` (`null` si todavía no entró a la cola), `esBaja`, `ultimoCodigo` (último código de error o de estado, de la API o de SOFIA), `sunatCodigo`, `sunatMensaje`, `advertencias` (`[{ codigo, mensaje }]`; las observaciones de SUNAT usan `codigo = "Sunat.Nota"`), `digestValue`, `intentos`, `proximoIntentoUtc` (solo si está en cola), `enviadoUtc`, `aceptadoUtc`, `puedeReintentar`, `documentoDisponible` (si ya se pueden pedir PDF, XML y CDR), `formatoImpresion` y `facturacionHabilitada`. Nunca incluye la API key ni el id del documento en la API.

**Códigos de error nuevos** (necesitan traducción en la web):

| Código | HTTP | Cuándo |
|---|:---:|---|
| `Venta.Boleta.ClienteRequerido` | 400 | Boleta de más de S/ 700 sin cliente identificado, con la facturación habilitada. |
| `Venta.ClienteFactura.Requerido` | 400 | Factura sin `clienteFactura`. |
| `Venta.SerieFactura.NoConfigurada` | 400 | La sucursal no tiene serie de factura activa. |
| `Venta.TipoComprobante.NoPermitido` | 400 | Tipo distinto de boleta o factura. |
| `CreateVentaCommand.TipoComprobante`, `CreateVentaCommand.ClienteFactura.Requerido`, `CreateVentaCommand.ClienteFactura.SoloFactura`, `CreateVentaCommand.ClienteFactura.Ruc`, `CreateVentaCommand.ClienteFactura.RazonSocial`, `CreateVentaCommand.ClienteFactura.Direccion` (y los mismos con `CompletarVentaCommand.`) | 400 | Validación de los campos nuevos de la venta. |
| `Devolucion.SerieNotaCredito.LetraNoCoincide` | 400 | Con la facturación habilitada, la sucursal no tiene nota de crédito activa con la letra (`B`/`F`) del comprobante devuelto. |
| `ProcesarDevolucionCommand.MotivoSunatCatalogo` | 400 | Motivo fuera de `01, 02, 03, 05, 06, 07, 08, 09, 10`. |
| `Sucursal.CodigoEstablecimiento.Invalido`, `Sucursal.FormatoImpresion.Invalido`, `CreateSucursalCommand.CodigoEstablecimiento`, `CreateSucursalCommand.FormatoImpresion`, `UpdateSucursalCommand.CodigoEstablecimiento`, `UpdateSucursalCommand.FormatoImpresion` | 400 | Código de establecimiento o formato inválidos. |
| `Medicamento.AfectacionIgv.Invalida`, `ServicioCatalogo.AfectacionIgv.Invalida`, `CreateMedicamentoCommand.AfectacionIgv`, `UpdateMedicamentoCommand.AfectacionIgv`, `CreateServicioCatalogoCommand.AfectacionIgv`, `UpdateServicioCatalogoCommand.AfectacionIgv` | 400 | Afectación IGV desconocida. |
| `SunatComprobante.NotFound` / `Venta.NotFound` | 404 | El comprobante o la venta no existen en tu empresa. |
| `SunatComprobante.Forbidden` / `Venta.Forbidden` | 403 | Son de otra sucursal. |
| `SunatEnvio.NotFound` | 404 | Reintento de un comprobante que aún no entró a la cola. |
| `SunatEnvio.Reintento.NoPermitido` | 409 | Reintento de un envío que no está `Fallido` ni `Pendiente`. |
| `SunatEnvio.Identidad.Cambiada` | 409 | Al reconstruir el JSON cambió el `externalId` (no debería pasar). |
| `SunatEnvio.Peticion.Invalida` y `Sunat.*` del mapeo (`Sunat.Total.NoCuadra`, `Sunat.Linea.PrecioInvalido`, `Sunat.Lineas.Vacias`, `Sunat.Lineas.Demasiadas`, `Sunat.Producto.NoEncontrado`, `Sunat.Venta.NoEncontrada`, `Sunat.Serie.NoEncontrada`, `Sunat.TipoComprobante.NoSoportado`, `Sunat.Devolucion.NoEncontrada`, `Sunat.NotaCredito.OrigenNoEncontrado`, `Sunat.NotaCredito.OrigenNoEnviado`) | 422 | El reintento no pudo reconstruir el documento; también aparecen como `ultimoCodigo` de un envío `Fallido`. |
| `SunatArchivo.NoDisponible` | 409 | La API todavía no registró el documento (`documentoDisponible = false`). |
| `SunatArchivo.Formato.Invalido` | 400 | `format` distinto de `a4`, `ticket80` o `ticket58`. |
| `SunatFacturacion.NoConfigurada` | 409 | La empresa no tiene la facturación habilitada. |
| `SunatFacturacion.NoDisponible` | 503 | La integración está apagada en el servidor o la clave de cifrado no abre la API key. |
| `SunatConfiguracion.ApiKey.Requerida` | 400 | Primera configuración sin `apiKey`. |
| `GuardarConfiguracionSunatCommand.ApiKey.Invalida`, `GuardarConfiguracionSunatCommand.WebhookSecret.Invalido`, `GuardarConfiguracionSunatCommand.DesdeUtc` | 400 | Secretos con espacios o caracteres no ASCII, de más de 500 caracteres, o sin fecha. |
| `SunatWebhook.Firma.Invalida` / `SunatWebhook.Cuerpo.Invalido` | 401 / 400 | Solo los ve sunat-billing-api. |

Los errores que devuelve sunat-billing-api al pedir PDF, XML o CDR se reenvían con su propio `code` (por ejemplo `Document.NotFound`): `400`, `404`, `409`, `413` y `422` conservan su estado, una API caída o sin respuesta da `503` y cualquier otro error (incluidos sus `401`/`403`) da `502`, para no confundirse con la sesión de SOFIA. Los códigos locales que puede mostrar `ultimoCodigo` además de los de la API: `Sunat.Api.Timeout`, `Sunat.Api.SinConexion`, `Sunat.Api.RespuestaInvalida`, `Sunat.Baja.Solicitada`, `Sunat.Baja.Rechazada`, `Sunat.Baja.SinDocumento` y `Sunat.Baja.EstadoInesperado.<estado>`.

#### Límites conocidos de la facturación electrónica

- **Una sola instancia de la API**: el worker no reparte la cola entre réplicas; dos instancias podrían procesar el mismo envío a la vez (el `externalId` evita el doble cobro, pero no el trabajo duplicado). No escales la Container App a más de una réplica.
- El **backoff por credenciales rechazadas** (401/403 de la API) vive en memoria y se reinicia al reiniciar la API.
- No hay **líneas gratuitas ni notas de débito** en SOFIA (el cliente HTTP sí expone las notas de débito).
- Un comprobante **`Rechazado`** se corrige a mano con `reemitir`: SOFIA no lo reemite sola ni cambia una boleta por factura.
- **Baja fuera de plazo**: la nota de crédito con motivo `01` la emite una persona con `nota-anulacion`; SOFIA solo avisa que hace falta (`Void.Document.DeadlineExceeded`).
- La **carga masiva** de medicamentos y sucursales no tiene afectación IGV, código de establecimiento ni formato de impresión: usa los valores por defecto.
- El recorrido real (SOFIA, sunat-billing-api y **SUNAT Beta**) se prueba con la categoría `SunatApiReal`: boleta, factura, línea con descuento, notas de crédito, bajas, reemisión y nota de anulación (en estas dos, el rechazo y el plazo vencido se simulan, porque Beta no los produce). No corre en CI porque depende de un servicio externo; sin sus variables aparece como omitida. **Producción de SUNAT aún no se probó**, y el webhook real tampoco.
- Para ejecutarla, levanta sunat-billing-api y define `SUNAT_BILLING_E2E_URL`, `SUNAT_BILLING_E2E_PLATFORM_KEY`, `SUNAT_BILLING_E2E_SOL_USER` y `SUNAT_BILLING_E2E_SOL_PASSWORD` (las credenciales públicas de Beta están en el README de esa API): `dotnet test src/SOFIA.IntegrationTests --filter "Category=SunatApiReal"`. Cada prueba registra una empresa ficticia en esa API, así que no la apuntes a producción.

### Devoluciones y reembolsos

- Procesa devoluciones parciales o totales sobre ventas en estado `Completada` de la sucursal del usuario.
- Emisión automática de nota de crédito por las líneas devueltas. El motivo (`motivoSunatCatalogo`, catálogo 09 de SUNAT) debe ser `01`, `02`, `03`, `05`, `06`, `07`, `08`, `09` o `10`; una devolución parcial usa normalmente `07` (devolución por ítem).
- La serie de la nota de crédito toma la letra del comprobante devuelto (`B…` para boletas, `F…` para facturas). Con la facturación electrónica habilitada, si la sucursal no tiene esa serie activa la devolución se rechaza (`Devolucion.SerieNotaCredito.LetraNoCoincide`).
- El reembolso se registra en la caja abierta del cajero que procesa la devolución (es obligatoria); solo los reembolsos en efectivo descuentan del arqueo. La parte cubierta por un seguro no se reembolsa al cliente. La cantidad por línea no puede superar lo vendido menos lo ya devuelto.
- Destino de mercancía: `Reingreso_Venta` (vuelve al stock) o `Cuarentena_DIGEMID` (no vuelve al stock; el registro de cuarentena se crea aparte en el módulo DIGEMID).

### Delivery

- Un despacho por venta; no se programa para ventas anuladas ni de sucursales no permitidas.
- Estados: `Preparando` → `En_Camino` → `Entregado`. `Devuelto` solo antes de entregar. `Entregado` y `Devuelto` son finales.

### Servicios

Agenda de servicios y registro de inmunizaciones (solo API). No se registra una inmunización con un lote que estaba vencido en la fecha de aplicación.

### Inteligencia Artificial (Gemini + Presidio)

> **Apagada en toda la plataforma** mientras `LecturaRecetas:Habilitada` sea `false` (valor por defecto). Con la función apagada, analizar, activar o agregar paquetes de lecturas responde `409 Receta.AnalisisIa.NoDisponible` y ninguna foto sale del sistema. Antes de encenderla hay que decidir cómo se protegen los datos del paciente que muestra la foto.

- `POST /api/v1/recetas/analizar` (límite de carga: **10 MB**):
  1. Gemini procesa la imagen para OCR inicial.
  2. El microservicio `SOFIA.PresidioAPI` (FastAPI / spaCy) anonimiza nombres, DNI, RUC y teléfonos peruanos.
  3. Gemini razona sobre el texto anonimizado para extraer medicamentos, concentraciones y sugerencias de genéricos.
  4. Si Presidio falla o está inaccesible, la petición se aborta por diseño de privacidad (fail-closed).
  5. La API cruza cada medicamento detectado con el catálogo DIGEMID y con el maestro de la empresa, e informa stock en tu sucursal y equivalentes (máx. 20 medicamentos). Requiere el permiso `Recetas:Analizar`.

---

## 🏗️ Arquitectura de software

El backend está diseñado bajo los principios de **Clean Architecture**, **CQRS** con MediatR y **Result Pattern**.

```
sofia-apis/
├── SOFIA.Solution.slnx             # Definición moderna de la solución
├── src/
│   ├── SOFIA.Domain/               # Entidades, Enums, Value Objects, Result/Error, BaseEntity
│   ├── SOFIA.Application/          # Commands, Queries, MediatR Behaviors, FluentValidation
│   ├── SOFIA.Infrastructure/       # EF Core 10, SQL Server, Auth, MailKit, Gemini, Presidio
│   ├── SOFIA.API/                  # ASP.NET Core 10 Web API, Controllers REST, Middlewares
│   ├── SOFIA.SharedKernel/         # Punto de extensión para registros compartidos (hoy vacío)
│   ├── SOFIA.DbUp/                 # Consola DbUp con 41 scripts de migración SQL Server
│   ├── SOFIA.PresidioAPI/          # Microservicio Python 3.10 (FastAPI + spaCy)
│   ├── SOFIA.UnitTests/            # xUnit + Moq + FluentAssertions (Domain y Application)
│   ├── SOFIA.ArchitectureTests/    # NetArchTest (dependencias entre capas y autorización declarada)
│   └── SOFIA.IntegrationTests/     # Testcontainers (SQL Server 2022 real)
```

### Pipeline de MediatR
Toda petición pasa por estos behaviors, en este orden:
1. `SanitizationBehavior<,>`: elimina HTML de las cadenas de la petición con `HtmlSanitizer` (commands y queries).
2. `ValidationBehavior<,>`: ejecuta los validadores `FluentValidation`.
3. `TransactionBehavior<,>`: abre una transacción por cada command (`ICommand`); las queries no.
4. `AuditBehavior<,>`: para los commands sensibles (`IAuditableCommand`) registra un evento en `Auditoria_Eventos_Seguridad` dentro de la misma transacción.

**Operaciones auditadas** (quién, qué, cuándo, IP): anulación de ventas, devoluciones, ajustes directos de stock, apertura y cierre de caja, roles, permisos, cuentas y sucursales asignadas, cambio y restablecimiento de contraseña, series fiscales, edición de la empresa, configuración de la facturación electrónica (`SUNAT_CONFIG_GUARDAR`), reintento manual de envíos a SUNAT (`SUNAT_ENVIO_REINTENTAR`), reemisión de rechazados (`SUNAT_REEMITIR`) y nota de crédito por baja fuera de plazo (`SUNAT_NOTA_ANULACION`).

### Contrato de errores
Errores en formato `ProblemDetails` con la extensión `code` (clave i18n del frontend). Los conflictos de concurrencia y los duplicados responden `409`.

---

## 📦 Stack tecnológico

| Capa / Rol | Tecnología | Versión |
|---|---|---|
| **Runtime & SDK** | .NET SDK / C# | .NET 10.0 (`net10.0`), C# 14 (versión por defecto del SDK; no se fija `LangVersion`) |
| **API Framework** | ASP.NET Core Web API | 10.0 (`Microsoft.NET.Sdk.Web`) |
| **Versionado de API** | Asp.Versioning.Http | 10.0.0 (Prefijo `/api/v1/`) |
| **ORM / Acceso a Datos**| EF Core + SQL Server Provider | 10.0.7 |
| **Base de Datos** | Microsoft SQL Server | 2022 (`2022-latest`) |
| **Migraciones de Esquema**| DbUp SQL Server | 7.2.0 (41 scripts versionados) |
| **CQRS** | MediatR | 14.1.0 |
| **Validación** | FluentValidation | 11.11.0 |
| **Autenticación** | JWT Bearer + Refresh Token Cookie | 10.0.7 (Tokens 8.18.0) |
| **Hashing de Claves** | BCrypt.Net-Next | 4.1.0 |
| **Saneamiento HTML** | HtmlSanitizer | 9.2.1039 |
| **Exportación Excel** | ClosedXML | 0.104.2 |
| **Correo Electrónico** | MailKit / Azure Communication Email | MailKit 4.18.1 / ACS 1.1.0 |
| **Logging** | Serilog (AspNetCore, File, Enrichers)| Serilog 9.0.0 / Sinks.File 7.0.0 |
| **IA — OCR y Razonamiento**| Google Gemini API | Modelos `gemini-3.6-flash` / `gemini-2.5-pro` |
| **Anonimización PII** | Microsoft Presidio + FastAPI | Python 3.10.21, Presidio 2.2, spaCy 3.7.5 |
| **Pruebas Automatizadas**| xUnit, FluentAssertions, Moq, Testcontainers | xUnit 2.9.3, Testcontainers 4.15.0, NetArchTest 1.4.5 |
| **Calidad y Git Hooks** | Husky.Net + SonarAnalyzer | Husky.Net 0.9.1, SonarAnalyzer 9.32.0 |

---

## ⚙️ Variables de entorno y configuración

### Configuración obligatoria y opcional

Las variables en mayúsculas solo las lee `docker-compose.yml`, que las traduce a `Seccion__Clave` (excepto `SOFIA_TEST_DB_PASSWORD`, que lee directamente el proyecto de pruebas de integración). Si ejecutas la API fuera de Docker usa `Seccion__Clave` o user-secrets.

| Parámetro (`appsettings` / Secrets) | Variable de entorno (API) / variable del `.env` de Docker Compose | Obligatoria | Descripción |
|---|---|:---:|---|
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | **Sí** | Cadena de conexión a SQL Server (`SofiaDb`). |
| `Jwt:SecretKey` | `Jwt__SecretKey` / `JWT_SECRET_KEY` | **Sí** | Clave simétrica de firma JWT (mínimo 32 caracteres / 256 bits). |
| `Jwt:Issuer` | `Jwt__Issuer` | **Sí** | Emisor del token (ej. `SOFIA.API`). |
| `Jwt:Audience` | `Jwt__Audience` | **Sí** | Audiencia del token (ej. `SOFIA.Clients`). |
| `Jwt:ExpiryMinutes` | `Jwt__ExpiryMinutes` | No | Minutos de vigencia del JWT (default: `15`). |
| `PresidioApi:BaseUrl` | `PresidioApi__BaseUrl` | **Sí** | URL del microservicio Presidio (ej. `http://localhost:8001`). |
| `PresidioApi:InternalKey` | `PresidioApi__InternalKey` / `PRESIDIO_INTERNAL_KEY` | Sí (Presidio no arranca sin ella) | Clave interna compartida con Presidio en cabecera `X-Internal-Key`; la API y Presidio deben tener el mismo valor. |
| `LecturaRecetas:Habilitada` | `LecturaRecetas__Habilitada` / `LECTURA_RECETAS_HABILITADA` | No | Enciende la lectura de recetas con IA (default: `false`). La SPA tiene su propio interruptor. |
| `GeminiApi:ApiKey` | `GeminiApi__ApiKey` / `GEMINI_API_KEY` | **Sí (para IA)** | API Key para acceder a Google Gemini. |
| `GeminiApi:BaseUrl` | `GeminiApi__BaseUrl` / `GEMINI_BASE_URL` | **Sí (para IA)** | URL base de modelos de Gemini, terminada en `/v1beta/models/`. Sin valor por defecto en la API (solo `docker-compose.yml` aporta uno). |
| `GeminiApi:OcrModel` | `GeminiApi__OcrModel` / `GEMINI_OCR_MODEL` | No | Modelo para OCR (default: `gemini-3.6-flash`). |
| `GeminiApi:ReasoningModel` | `GeminiApi__ReasoningModel` / `GEMINI_REASONING_MODEL` | No | Modelo para interpretar el texto (p. ej. `gemini-2.5-pro`). Si falta, se usa `OcrModel`. |
| `App:FrontendBaseUrl` | `App__FrontendBaseUrl` / `APP_FRONTEND_BASE_URL` | **Sí** | URL base de la SPA (en Prod debe ser `https://...`). |
| `Email:Provider` | `Email__Provider` / `EMAIL_PROVIDER` | **Sí** | `Smtp`, `AzureCommunication` o `None` (este último solo en Dev/Testing). |
| `Email:FromAddress` | `Email__FromAddress` / `EMAIL_FROM_ADDRESS` | **Sí (si mail activo)** | Dirección de correo del remitente. |
| `Email:Smtp:Host` | `Email__Smtp__Host` / `EMAIL_SMTP_HOST` | **Sí (si Provider=Smtp)** | Servidor SMTP (ej. `localhost` o `mailpit`). |
| `Email:Smtp:Port` | `Email__Smtp__Port` / `EMAIL_SMTP_PORT` | **Sí (si Provider=Smtp)** | Puerto SMTP (default en código: `587`; `1025` en Mailpit). |
| `Email:Smtp:UseSsl` | `Email__Smtp__UseSsl` / `EMAIL_SMTP_USE_SSL` | No | `false` para Mailpit local, `true` para servidores externos. |
| `Email:FromDisplayName` | `Email__FromDisplayName` | No | Nombre visible del remitente (default `Kompila Farmacia`). |
| `Email:Smtp:UserName` / `Email:Smtp:Password` | `Email__Smtp__UserName` / `Email__Smtp__Password` | No | Opcionales; se configuran juntos. |
| `Email:AzureCommunication:ConnectionString` | `Email__AzureCommunication__ConnectionString` / `EMAIL_ACS_CONNECTION_STRING` | **Sí (si ACS)** | Connection string de Azure Communication Services. |
| `SunatBilling:BaseUrl` | `SunatBilling__BaseUrl` / `SUNAT_BILLING_BASE_URL` | No | URL de sunat-billing-api; vacía apaga la facturación electrónica (ver [Facturación electrónica](#facturación-electrónica-sunat-billing-api)). |
| `SunatBilling:EncryptionKey` | `SunatBilling__EncryptionKey` / `SUNAT_BILLING_ENCRYPTION_KEY` | **Sí si hay `BaseUrl`** | Base64 de 32 bytes que cifra las credenciales SUNAT de cada empresa. |
| `SunatBilling:TimeoutSeconds` / `SunatBilling:PollSeconds` | `SunatBilling__TimeoutSeconds` / `SunatBilling__PollSeconds` | No | Timeout por llamada (default `90`) y periodo del worker (default `10`). |
| `AllowedOrigins` | `AllowedOrigins__0` | **Sí en Producción** | Lista de dominios permitidos para CORS. |
| `AllowedHosts` | `AllowedHosts` | **Sí fuera de local** | Hosts aceptados; el valor por defecto solo admite `localhost`. |
| `ForwardedHeaders:KnownProxies` | `ForwardedHeaders__KnownProxies__0` | No | IPs de los proxies de confianza. Sin esto, detrás de un proxy todos los clientes comparten IP para el rate limiting y la auditoría. |
| — | `SA_PASSWORD` (`.env`) | **Sí (Docker)** | Contraseña de `sa` del contenedor SQL Server. |
| `Testing:ContainerDbPassword` | `SOFIA_TEST_DB_PASSWORD` | **Sí para IntegrationTests** | Password de SA para el contenedor de SQL Server en Testcontainers. |

---

## 🚀 Guía de ejecución paso a paso

### Requisitos previos
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (para SQL Server 2022, Presidio y Mailpit)
- Git 2.x

### Paso 1: Configurar variables y levantar servicios auxiliares con Docker
```bash
# Situarse en la carpeta del backend
cd sofia-apis

# Crear archivo de variables de entorno
cp .env.example .env   # completa SA_PASSWORD y JWT_SECRET_KEY

# Levantar SQL Server 2022, Presidio API y Mailpit
docker compose up -d sqlserver presidio-api mailpit
```

> También puedes levantar todo con `docker compose up -d`: incluye la API en `http://localhost:5000` y `sofia-dbup`, que aplica las migraciones al arrancar.

Puertos asignados en tu máquina:
- **SQL Server 2022:** `127.0.0.1,1434` (Usuario: `sa`, Contraseña: la configurada en `.env`)
- **Presidio API:** `http://localhost:8001` (Salud: `http://localhost:8001/health`)
- **Mailpit:** Bandeja Web `http://localhost:8025`, Servidor SMTP `127.0.0.1:1025`

### Paso 2: Configurar secretos de desarrollo (dotnet user-secrets)
Los proyectos `SOFIA.API` y `SOFIA.DbUp` comparten el mismo `UserSecretsId` (`d0590347-8e2f-47da-a582-fb5f430875ae`):
```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=127.0.0.1,1434;Database=SofiaDb;User Id=sa;Password=<SA_PASSWORD de tu .env>;TrustServerCertificate=True;" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "Jwt:SecretKey" "ClaveSuperSecretaDeMasDe32CaracteresLongitud!!" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "PresidioApi:BaseUrl" "http://localhost:8001" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "GeminiApi:ApiKey" "TU_GEMINI_API_KEY" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "GeminiApi:BaseUrl" "https://generativelanguage.googleapis.com/v1beta/models/" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "GeminiApi:OcrModel" "gemini-3.6-flash" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "GeminiApi:ReasoningModel" "gemini-2.5-pro" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "App:FrontendBaseUrl" "http://localhost:4200" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "Email:Provider" "Smtp" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "Email:FromAddress" "no-reply@sofia.local" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "Email:Smtp:Host" "localhost" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "Email:Smtp:Port" "1025" --project src/SOFIA.API/SOFIA.API.csproj
dotnet user-secrets set "Email:Smtp:UseSsl" "false" --project src/SOFIA.API/SOFIA.API.csproj
```

### Paso 3: Aplicar migraciones a la base de datos (DbUp)
Ejecuta la consola DbUp para aprovisionar la base `SofiaDb` y los 41 scripts versionados:
```bash
dotnet run --project src/SOFIA.DbUp/SOFIA.DbUp.csproj
```

### Paso 4: Iniciar la API
```bash
dotnet run --project src/SOFIA.API/SOFIA.API.csproj --launch-profile https
```
- API Base URL: `https://localhost:7300` (el puerto `http://localhost:5300` redirige a HTTPS)
- Health Check: `https://localhost:7300/health`
- CORS en Development permite automáticamente `http://localhost:4200` y `https://localhost:4200`.
- Para tener un primer usuario, registra una empresa desde la SPA (`/auth/register`) o con `POST /api/v1/empresas/registrar`.

---

## 🧪 Pruebas automatizadas y calidad

### Ejecución de pruebas
```bash
# 1. Pruebas Unitarias (Domain, Application, Seguridad, Validaciones)
dotnet test src/SOFIA.UnitTests/SOFIA.UnitTests.csproj

# 2. Pruebas de Arquitectura (Reglas de dependencias entre capas Clean Architecture)
dotnet test src/SOFIA.ArchitectureTests/SOFIA.ArchitectureTests.csproj

# 3. Pruebas de Integración (Requiere Docker Desktop activo)
# Configurar password del contenedor de pruebas:
dotnet user-secrets set "Testing:ContainerDbPassword" "<password>" --project src/SOFIA.IntegrationTests/SOFIA.IntegrationTests.csproj
dotnet test src/SOFIA.IntegrationTests/SOFIA.IntegrationTests.csproj
```

### Git Hooks (Husky.Net)
Se configuran automáticamente en el primer build/restore de `SOFIA.API.csproj`.
- **pre-commit**: Detección de credenciales en archivos staged (`detect-secrets`), formateo de código con `dotnet format` y ejecución de `SOFIA.ArchitectureTests`.
- **commit-msg**: Valida el formato de Conventional Commits (`tipo(alcance): descripción`). Para omitir hooks en entornos CI o Docker, definir `HUSKY=0`.
  - Tipos: `feat`, `fix`, `docs`, `style`, `refactor`, `perf`, `test`, `chore`. Alcances: `domain`, `app`, `infra`, `api`, `ia`, `db`, `test`. Ejemplo: `feat(api): agregar endpoint de sucursales`.

### Integración continua (GitHub Actions)
En push o PR a `main` y los lunes: build con SonarAnalyzer más pruebas unitarias y de arquitectura; OWASP Dependency Check (falla con CVSS ≥ 7); gitleaks sobre todo el historial.

---

## 🚧 Limitaciones conocidas y deuda técnica

| Área | Estado Actual |
|---|---|
| **Cifrado de PII en Reposo** | Los datos de pacientes y recetas no están cifrados a nivel de columna en SQL Server. |
| **Privilegios de Base de Datos** | El entorno local y `docker-compose` usan la cuenta de superusuario `sa`. Falta configurar un usuario de aplicación con mínimo privilegio. |
| **Endpoint de Anonimización** | `POST /api/v1/auditoria/anonimizar` responde `501 Not Implemented`. |
| **SUNAT** | La emisión electrónica pasa por sunat-billing-api y tiene límites propios (una sola instancia de la API, sin notas de débito, probada solo contra SUNAT Beta): ver [Límites conocidos de la facturación electrónica](#límites-conocidos-de-la-facturación-electrónica). Sin `SunatBilling:BaseUrl` los comprobantes quedan como `NoEnviado`. |
| **Consulta de auditoría** | Los eventos se registran en `Auditoria_Eventos_Seguridad`, pero no existe ninguna consulta ni endpoint para leerlos: hoy solo se pueden revisar directamente en la base de datos. |
| **Imagen de receta** | La imagen original se envía a Gemini para el OCR; solo el texto extraído se anonimiza antes del segundo paso. |
| **Cuarentena DIGEMID** | No hay operación para liberar o resolver una cuarentena registrada. |
| **Seguros** | Reclamo auto-aprobado, sin integración. |
| **Suscripciones** | Sin cobro en línea ni historial de pagos; el consumo del plan no se muestra a la empresa. |
| **Módulos solo API** | Transferencias, Delivery, Magistrales, Servicios y cuarentena/actas DIGEMID no tienen pantalla en la SPA. |
| **Eventos de dominio** | `VentaCompletadaEvent` se guarda en el outbox y se despacha, pero no tiene consumidores. |

---

## 🔗 Repositorio relacionado

- [sofia-web-spa](https://github.com/SoyGustavoFernandez/sofia-web-spa) — Frontend SPA Angular (cliente web que consume esta API).
