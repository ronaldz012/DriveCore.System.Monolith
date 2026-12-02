# Pendiente 02 — Simplificación total de autenticación/autorización (permisos planos + un rol por usuario + Microsoft Identity self-hosted)

> Estado: **fase 1 (M1+M2) aplicada y verificada en `test_update_feature`** ·
> **fase 2a (switch de enforcement) completa en código** — pendiente aplicar M3 (`ExtendAuthUser`)
> y smoke test · fase 2b (login Identity) pendiente.
> Prioridad: **magna**. Migraciones: generar sin aplicar; el usuario aplica.
> Modelo final tras revisión: permisos = **claims de Identity** (`AspNetRoleClaims`,
> `ClaimType='permission'`, `"feature.action"`), NO text[] ni tabla Permission.

---

## 1. El problema de hoy

- **Autorización**: RBAC anidado por sucursal — `UserBranchRole (usuario, sucursal, rol)` →
  `Role` → `RoleFeaturePermission (RoleId, FeatureKey, Permissions text[])`, doble gate por
  `Branch.AllowedFeatureKeys` y `Plan.AllowedFeatureKeys`. Tres capas para saber si un
  vendedor puede abrir el POS.
- **Doble mecanismo de autorización paralelo**: bypass por `UserType {Standard, TenantAdmin,
  Owner}` (admins saltan `RequireFeatureFilter`) + permisos por rol. Dos sistemas, dos filtros
  (`RequireFeatureFilter` + `RequireUserTypeFilter`), dos ramas en `BuildAsync`.
- **`TenantAdmin` es un nivel teórico**: no hay pagos implementados, no protege nada real.
- **Sin gestión de roles**: no existe endpoint para editar un rol; los templates del plan
  (`DefaultRolesTemplate` JSON) son la única fuente.
- **Autenticación**: Auth0 externo (JWKS + JWE + `ExternalAuthId`), JWT sin claims propios,
  dependencia de terceros para un sistema de pocos usuarios B2B.
- **Bug montado**: `SessionStateService.Invalidate()` **nunca se llama** — cambiar
  permisos/sucursales de un usuario tarda hasta 30 min en reflejarse.

## 2. Fase 1 — Autorización (permisos planos, un rol por usuario)

### 2.1 Modelo nuevo

```
Role:        Id, TenantId, Name, IsSystem, Permissions: List<string>   ← columna text[]
User:        + RoleId (UN rol por usuario, repetido en todas sus branches)
UserBranch:  PK (UserId, BranchId)                                       ← asignación independiente del rol
Permission:  NO es tabla — catálogo de constantes en el backend
Feature:     queda como tabla (catálogo para el menú/rutas del front)
```

### 2.2 Permisos como strings sueltos — formato `{feature}.{action}`

```csharp
public static class Permissions
{
    public const string ProductsRead    = "products.read";
    public const string UsersCreate     = "users.create";
    public const string BranchesCreate  = "branches.create";
    public const string RolesManage     = "roles.manage";
    public const string TenantsPlan     = "tenants.plan";
    // ...
    public record Definition(string Key, string DisplayName, string FeatureKey);
    public static readonly IReadOnlyList<Definition> All = [ /* ~30 */ ];
}
```

- **El estándar de facto** (Casbin, K8s): `resource.action`.
- **2 niveles, SIN capa de módulo**: los feature keys ya son únicos a nivel global
  ("products", "pos", "sales") — el prefijo de módulo sería redundancia. El módulo queda
  como **metadato de `Feature`** (menú del front + filtro Warehouse del
  `BranchFeatureKeysResolver`), nunca en el string. Colisión futura ("reports" en dos
  módulos) → se califica el feature key (`inv_reports`), no se agrega capa a todos.
  Se conservan los feature keys actuales → `AllowedFeatureKeys` y `[RequireFeature]` intactos.
- Display names en la constante, no en DB. Un endpoint serializa el catálogo para el front.
- Integridad: los use cases validan contra `Permissions.All` — sin FK que obligue a migrar
  el catálogo con cada acción nueva.

### 2.3 Filtro por plan y branch — SIN cambios de mecanismo

```
permiso "products.create"  →  feature key = parte antes del punto ("products")
visible en branch  ⟺  "products" ∈ Branch.AllowedFeatureKeys
```

`Plan.AllowedFeatureKeys` y `Branch.AllowedFeatureKeys` sobreviven tal cual. El armado de
sesión: permisos del rol (1 query) + branches asignadas (1 query) + intersect por feature key,
repetido por branch en el DTO (shape actual intacto → front no cambia).

### 2.4 UserType → bool `IsTenantOwner` — el enum muere entero

- **Columna `Users."IsTenantOwner" boolean`** reemplaza a `UserType {Standard, TenantAdmin,
  Owner}`. El enum solo servía para ordenar (`Type >= TenantAdmin`, el bypass); muerto el
  bypass, no queda jerarquía — queda un hecho binario de la cuenta.
- **Invisible a la autorización**: los permisos del Owner salen de su rol sistema, como
  cualquier usuario. `IsTenantOwner` SOLO alimenta invariantes de dominio:
  `DeleteUser` → no se puede borrar; `UpdateUser` → no se le cambia el rol.
- Es ancla de cuenta: cuando exista facturación es el dueño legal (como Shopify:
  el Owner no es un permiso, es quién paga).
- Backfill: `IsTenantOwner = ("Type" = 2)`; los `Type = 1` (TenantAdmin) → `false`
  + rol "Administrador" (punto 2.6).
- Muere: `ToggleUserType`, `CanDemoteToStandard()`, `RequireUserTypeFilter`,
  `[RequireUserType]`, rama admin de `BuildAsync`, wildcard `"*"`, columna `Type`.
- String descartado (2 valores no justifican parsing); enum de 2 valores descartado
  (invita a reintroducir niveles; si una jerarquía vuelve a hacer falta, el enum se
  reintroduce con una migración — camino inverso no).

### 2.5 Operaciones de administración = permisos como cualquier feature

```
users.read · users.create · users.update · users.password_reset
branches.create · branches.update
roles.read · roles.manage
tenants.plan
```

Controllers admin (`UserController`, `RoleController`, `BranchController`) pasan de
`[RequireUserType(TenantAdmin)]` a `[RequirePermission("users.create")]` etc. —
**un solo mecanismo de autorización en todo el sistema**.

### 2.6 Templates sembrados (responden la pregunta del "Supervisor")

| Template | Set | Equivalente hoy |
|---|---|---|
| Vendedor | pos/sales/closures | igual |
| Almacenero | receptions/transfers/products | igual |
| Supervisor | todo negocio | igual (hoy NO crea usuarios — paridad) |
| **Administrador** (nuevo) | negocio + users.*/branches.*/roles.*/tenants.plan | ex-TenantAdmin |
| **Owner** (sistema) | absolutamente todo | bypass actual |

"No falta una escala — la escala muere": quien quiera un supervisor que también dé de alta
personal, crea un rol custom. Sin código nuevo.

### 2.7 Guardas de negocio (nuevas, una línea c/u)

1. **Rol sistema no editable** (`IsSystem`): nadie le vacía los permisos al Owner.
2. **Anti-escalada**: al asignar rol en `CreateUser`/`UpdateUser`,
   `si rolDestino.Permisos ⊄ misPermisos → Error` (como Shopify staff).

## 3. Fase 2 — Autenticación (ASP.NET Core Identity self-hosted, cookies)

### 3.1 Decisiones de diseño

- **Identity SOLO autentica** (quién sos). La autorización (qué podés) es nuestra fase 1.
- `AuthUser : IdentityUser<Guid>` con `TenantId`, `Type`, `Status` — **el Id de Identity ES
  el Id del User actual** (una tabla, sin link).
- `AuthDbContext : IdentityDbContext<AuthUser, IdentityRole<Guid>, Guid>` — tablas
  `AspNetRoles`/`AspNetUserRoles` se crean y quedan **vacías para siempre** (no usamos
  el sistema de roles de Identity; nuestro vínculo es `User.RoleId`).
- **Cookies**: `Domain=.mitalla.net`, `Secure`, `HttpOnly`. app y api comparten registrable
  domain → same-site, sin SameSite=None ni `credentials: 'include'` obligatorio.
- Claims dentro de la cookie al `SignInAsync`: `UserId`, `TenantId` →
  `TenantMiddleware` pasa de 85 líneas (~20: lee 2 claims, setea
  `ITenantConnectionContext`). El middleware NO baja a policies: debe correr para toda
  request antes de resolver el DbContext (los `[AllowAnonymous]`/`[ApiKey]` las saltan).
- **CSRF (nuevo, obligatorio)**: con cookies aparece. Antiforgery de .NET o header
  `X-Requested-With` exigido en pipeline.
- **Status check antes del sign-in** (Identity no sabe de `User.Status`).
- Lockout: 5 intentos / 10 min. Password policy: defaults de Identity (8/mayúscula/dígito).
- **Muere**: Auth0 entero (JWKS, JWE, `SpaClientSecret`, `ExternalAuthId`, `Auth0Seeder`).
- **Migración de usuarios**: Auth0 no entrega hashes → seed de `AspNetUsers` SIN contraseña +
  **reseteo forzado en el primer login**. Reset del usuario: superadmin genera token desde
  el panel (`GeneratePasswordResetTokenAsync`). Reset del Owner: contactar a plataforma
  (hasta habilitar email).

### 3.2 Por qué self-hosted y no Clerk/Auth0

- Escala: pocos usuarios B2B por tenant, alta desde el panel propio — los proveedores
  justifican con B2C masivo, social, M2M. Aqui solo pagamos complejidad.
- Identity trae hashing, lockout, tokens, policies de fábrica — "manejar contraseñas"
  es en realidad configurar.
- Ventaja real: control total y cero dependencia. Transferencia de usuarios: pocos → un
  mensaje de "restablecé tu contraseña" y listo.

## 4. Migración de datos (AuthDbContext, `__EFMigrationsHistory_shared`)

### Migración 1 — crear lo nuevo + backfill (reversible)

```
ALTER Roles ADD Permissions text[]
ALTER Users ADD RoleId (nullable primero), IsTenantOwner bool DEFAULT false
CREATE UserBranch
INSERT Roles.Permissions   ← expandir RoleFeaturePermission: "{FeatureKey}.{action}"
INSERT UserBranch          ← SELECT DISTINCT UserId, BranchId FROM UserBranchRole
UPDATE Users.RoleId        ← regla: rol de la membership más reciente; conflictos
                               (roles distintos por sucursal) → reporte para revisar
UPDATE Users.IsTenantOwner ← true WHERE "Type" = 2
INSERT rol "Administrador" ← por tenant, asignado a los Type=TenantAdmin
INSERT rol "Owner" sistema ← por tenant, asignado a los Type=Owner
```

Validar strings contra catálogo; los que no mapeen → reporte (no fallo la migración).

### Migración 2 — código al modelo nuevo (tablas viejas siguen vivas, rollback = drop de lo nuevo)

### Migración 3 — cleanup final (solo con código nuevo corriendo)

```
DROP UserBranchRole, RoleFeaturePermission
DROP Feature.AvailableActions
⚠ Antes de dropearla, reemplazar `SystemRoleFactory.AllPermissionsFromFeatures` (hoy siembra
Owner/Administrador leyendo ese catálogo) por una lista explícita o derivada del plan.
Si no, todo tenant nuevo nace sin permisos de Owner/Administrador.
ALTER Users.RoleId NOT NULL (si aplica)
DROP Users."Type"
```

## 5. Contratos externos que NO cambian

| Contrato | Estado |
|---|---|
| `GET /api/Auth/Me` shape | **idéntico** — permisos repetidos por branch (filtrados por `AllowedFeatureKeys`) hasta que el front pida el shape plano |
| `RequireFeatureFilter` → `RequirePermissionFilter` | misma mecánica, valida `"{feature}.{action}"`; los 64 atributos siguen |
| `ActorContext` + header `X-Branch-Id` | intacto — fuente pasa a ser `UserBranch` |
| Inventory / Sales / `TenantMiddleware` (conectividad) | **cero cambios** |
| `POST/PUT /api/User` (DTO `BranchRoles`) | mismo shape; se valida un solo RoleId |
| `POST /api/Role` (DTO de permisos) | **CAMBIA**: lista de strings — pantalla de roles del front se adapta |
| Login (fase 2) | **CAMBIA**: cookie, sin Bearer; interceptor simplifica; logout + pantalla de reseteo nuevas |

## 6. Bugs/deuda montados en el mismo pase

1. `SessionStateService.Invalidate()` nunca se llama → invocar en `UpdateUser` (y
   en todo lo que cambie permisos/sucursales de un usuario).
2. `AddRole` no valida actions contra el catálogo → con constantes, valida contra `Permissions.All`.
3. `CounterKeys.cs`: consts muertos por `ToName()` — limpiar si se toca Common (opcional).

## 7. Plan del fin de semana

| Bloque | Qué | Quién |
|---|---|---|
| **Viernes** | Fase 1 completa: constantes, entidades, config, migración 1 + backfill, `BuildAsync` unificado, `CreateUser`/`UpdateUser`/`AddRole`/seeders, `RequirePermissionFilter`, guardas, fix `Invalidate`, ~14 tests reescritos | agente |
| **Sábado (día de ventas — SOLO copia)** | Usuario aplica migración 1 en `copy_talla_oct_2`, smoke de fase 1; agente arranca fase 2: `AuthUser`, `AuthDbContext : IdentityDbContext`, cookies+claims+antiforgery, login/logout/reset, muerte de Auth0, `TenantMiddleware` reducido | ambos |
| **Domingo AM (ventana de update)** | Aplicar migraciones en producción, deploy, smoke real, frontend (login cookie, interceptor sin Bearer, logout, reseteo, pantalla de roles) | usuario + agente corrige |

Rollback: las tablas viejas viven hasta migración 3; Auth0 no se borra del dashboard hasta
confirmar login nuevo en producción.

## 8. Estimación

| Tramo | Horas enfocadas |
|---|---|
| Fase 1: modelo + migración 1 + backfill | 3–4 h |
| Fase 1: switch enforcement + use cases + seeders + guardas + tests | 4–5 h |
| Fase 2: Identity + cookies + endpoints + antiforgery + muerte de Auth0 | 4–5 h |
| Fase 2: TenantMiddleware reducido + migración de usuarios + smoke | 2–3 h |
| **Backend total** | **~14–17 h** |
| Frontend (login, interceptor, logout, reseteo, pantalla de roles) | ~1 día |
| Migraciones aplicadas por el usuario | 3 ventanas |

**Veredicto**: es fin de semana completo punta a punta, con el sábado blindado para
producción. NO intentar en una sola noche.

## 9. Fuera de alcance (documentado)

- Facturación/suscripción real (`tenants.plan` queda de placeholder de permiso).
- Gate por **acción** (hoy el gate plan/branch es por feature entera; si se necesita apagar
  una acción puntual por branch, pasaría a `AllowedPermissionIds` — no asumir para siempre).
- Recepción parcial de permisos "por branch" (modelo granular `UserBranchPermission`) —
  descartado: es lo que justamente se elimina.
- Clerk/Auth0 re-evaluación si el sistema crece a B2C masivo.
- Email para reseteo de contraseñas (hasta entonces: token generado por el admin del tenant;
  Owner: contactar plataforma).

---

## 10. Registro de ejecución (nov 2026)

### Slice 1 — modelo paralelo + M1/M2 ✅
- Entidades `AuthUser : IdentityUser<Guid>` / `AuthRole : IdentityRole<Guid>` en `Domain/Entities/` (subcarpeta paralela; Domain se queda).
- `AuthDbContext : IdentityDbContext<AuthUser, AuthRole, Guid>`; legacy como `LegacyUsers`/`LegacyRoles` con `ToTable` a las tablas físicas; `IAuthDbContext` implementado explícito → use cases intactos.
- M1 `AddIdentityAuthTables` (schema puro) + M2 `MapLegacyAuthData` (backfill con `CASE u."Type"` para RoleId — un `COALESCE` habría dado Owner a todos — + guard `DO` que aborta si un no-owner recibe rol Owner). Aplicadas y verificadas en `test_update_feature`: owners 2=2, pares de branches 3=3, claims por rol exactos (Owner 32, Supervisor 21, Almacenero 11, Vendedor 8), contraseñas NULL.
- Correcciones durante revisión: `RoleNameIndex` no-unique (roles se repiten por tenant); índice único `(RoleId, ClaimType, ClaimValue)` en claims; índices `TenantId` en AspNetUsers/AspNetRoles/UserBranches; FK policy documentada: `TenantId` nunca es FK (discriminador).
- Permisos como **claims** (decisión del usuario sobre text[]): `AspNetRoleClaims` con `ClaimType='permission'`, un claim por string. Sin catálogo en código (archivo `Permissions.cs` eliminado a pedido).

### Slice 2a — switch de enforcement ✅ (pendiente aplicar M3 + smoke)
- `SessionStateService.BuildAsync`: un solo camino (AuthUser → rol → claims + `UserBranches`); rama admin y wildcard `"*"` eliminados. `Me` mantiene shape (permissions por branch = parte del claim sin el prefijo) + campo aditivo `TenantWidePermissions` (claims de admin, no gateados por branch).
- Bypass de admin eliminado de `RequireFeatureFilter`; nuevo `RequirePermissionFilter` + `[RequirePermission("users.create")]` para admin controllers. `RequireUserTypeFilter`/`RequireUserTypeAttribute` ELIMINADOS.
- Use cases reescritos al modelo nuevo: `CreateUser` (RoleId + BranchIds, sin Auth0, anti-escalada), `UpdateUser` (diff de branches, guarda anti-escalada, owner intocable, `InvalidateUser` — fix del bug de los 30 min), `UpdateUserStatus`, `GetUserDetails`, `GetAllUsers`, `UserIntegrationService`, `AddRole` (strings sueltos, validación mínima `feature.action`), `GetRoleById`, `GetRoles`.
- ELIMINADOS: `CreateTenantAdmin`, `ToggleUserType` + endpoints (`PATCH /api/User/{id}/type`, `POST /api/User/tenant-admin`).
- `CreateTenant` y `TenantSeeder` al modelo nuevo (SystemRoleFactory: Owner/Administrador derivan sus claims del catálogo `Features.AvailableActions`; el Owner recibe `UserBranches` porque ya no hay bypass).
- `Tenant.OwnerUser` ahora apunta a `AuthUser` (FK a AspNetUsers, ids preservados).
- M3 `ExtendAuthUser`: `AspNetUsers` + `FirstName`/`LastName`/`IsActive` con backfill desde `Users` legacy. **Generada, NO aplicada.**
- Tests: reescritos (CreateUser 5, UpdateUser 7, AddRole 2, GetRoles 2, GetRole 3, CreateTenant 4). Suite: 185/185 (30 Auth, 102 Inv, 53 Sales), 0 warnings.

### Caveats de la ventana 2a → 2b
- Login sigue por Auth0 (`ExternalAuthId` contra tabla legacy). Usuarios creados durante esta ventana viven solo en AspNetUsers → no pueden loguearse hasta 2b.
- DTOs de admin cambiaron de shape (breaking, deploy simultáneo pactado): `POST/PUT /api/User` (`RoleId` + `BranchIds`), `POST /api/Role` (lista de strings), `GetUsers`/`GetUserDetails` sin `IsAdmin`/`UserType`.
- `GetAllUsers` con `Filter` usa `ILike` → no cubierto por tests InMemory (limitación conocida del proyecto).

### Slice 2b — pendiente
`AddIdentityCore` + cookies `.mitalla.net` + antiforgery + `POST /api/Auth/login|logout|password-setup` + muerte de Auth0 (JWKS/JWE/`ExternalAuthId`) + `TenantMiddleware` reducido (claims en cookie) + `Auth0Seeder` fuera + plataforma `[ApiKey]` para reseteo de owners.

### Slice 2b — login Identity self-hosted ✅ (smoke punta a punta OK)
- `AddIdentityCore<AuthUser>` (lockout 5/10min, RequireUniqueEmail) + `AddSignInManager` + token providers; roles de Identity no usados (link = `AuthUser.RoleId`).
- Cookies: `AddIdentityCookies` con `SameAsRequest`, `SameSite=Lax`, `Domain` desde `Cookie:Domain` (".mitalla.net" en prod, "" en dev), 401/403 en vez de redirects, sliding 8h. Claims: `AppClaimsPrincipalFactory` agrega `tenantId` a la cookie.
- Query filter de AuthUser permite tenant-null (login/setup cruzan tenants a propósito); no afecta queries post-auth.
- Endpoints: `POST /api/Auth/login|logout|password-setup`, `GET /api/Auth/antiforgery`, `POST /api/User/{id}/password-reset` (gated `users.password_reset`, con anti-escalada).
- CSRF: middleware propio (`AntiforgeryMiddleware`) — `IAntiforgery.ValidateRequestAsync` en métodos no-safe, ApiKey excluido; los filtros MVC no existen sin Razor (falló el primer intento, documentado).
- Auth0 muerto: JWKS/JWE/JwtBearer fuera de Program.cs, `IAuth0ProvisioningService`/`Auth0ProvisioningService`/`Auth0Seeder`/`Auth0Settings` eliminados, hack cookie→Bearer fuera, `SessionStateService.AuthenticateByUserIdAsync` (perfil desde AuthUser), `UserDetailResponse` sin `UserType`.
- CORS ahora lee `Cors:Origins` (vacío = allow-all para dev; prod: ["https://app.mitalla.net"]).
- **Bug cazado por el smoke**: usuarios creados manualmente quedaban con SecurityStamp NULL → UserManager.CreateAsync en CreateUser/CreateTenant/TenantSeeder (normaliza, stamps, hash).
- Smoke real (DB descartable): health, antiforgery, login OK/incorrecto/setup-required, cookie de sesión, `Me` completo (Owner, 6 features PointOfSale / 3 Warehouse por AllowedFeatureKeys, 10 tenant-wide, plan usage), logout invalida, reset-token → password-setup → login con nueva clave. Todo 200/401/400 según esperado.
- Suite: 185/185, 0 warnings. Pendiente del usuario: smoke en `test_update_feature` + frontend.

### Slice 2c — rescate por plataforma ✅ (cierra el runbook del cutover)
- `POST /api/system/User/set-password` `[ApiKey]` (route siguiendo Feature/Tenant):
  setea contraseña directamente (RemovePassword+AddPassword), limpia lockout
  (AccessFailedCount/LockoutEnd) y `Status → Ready`. Cross-tenant por diseño.
  Es el bootstrap del owner el día del corte Y el mecanismo permanente de rescate
  (reemplaza la idea del SQL manual y la del token-vía-plataforma).
- Tests: 5 (set+lockout+status, replace de existente, not found, inactive, política de
  password — PasswordValidator alineado con producción en TestUserManager).
- Política de password: defaults de Identity (8 + mayúscula + dígito + símbolo).
- Doc frontend: `.pendings/03-frontend-migracion-auth.md` (dos fases; §3.4 = endpoint).
- Suite: 190/190 (35 Auth, 102 Inv, 53 Sales).

### Slice 2c (cont.) — gap del owner migrado + M4 ✅
- **Gap cazado en el ensayo**: los owners/TenantAdmins migrados no tenían `UserBranchRole`
  (el bypass viejo los saltaba) → M2 no les creó `UserBranches` → el owner nuevo veía 0
  branches. Fix: **M4 `GrantSystemRoleBranchAccess`** (data-only, idempotente) — usuarios
  con rol OWNER/ADMINISTRADOR reciben `UserBranches` por cada branch de su tenant.
  Aplicada y verificada en `test_update_feature` (owner ve Oruro con 3 features
  inventory-only y Campero con 6 — el filtro por AllowedFeatureKeys funciona completo).
- `CreateBranch` ahora **auto-asigna la branch al creador** (sin bypass, si no ni el owner
  vería su propia branch nueva). `TenantSeeder` perdió su loop manual (duplicaría PK).
- Ensayo punta a punta del runbook del domingo sobre `test_update_feature`:
  ApiKey rescue (owner+vendedora) → política de password rechaza débil → login owner →
  Me con branches+tenantWide → login vendedora → Me con sus 8 permisos exactos.

### Pre-deploy (nov 2026) — ajustes finales del runbook
- **Password policy relajada**: 8 + mayúscula + minúscula + dígito, **sin símbolos**
  (defaults de Identity traían símbolo — los usuarios de POS nunca lo recuerdan).
- **`SetupPassword` limpia el lockout** (AccessFailedCount/LockoutEnd): quien probó
  ownership con el token del admin no espera una ventana de bloqueo ajena.
- **DataProtection: default, sin configurar** (decisión del usuario): keys en
  `~/.aspnet/DataProtectionKeys` del usuario del servicio systemd — auto-gestionadas,
  sobreviven publishes. Único cuidado: no cambiar el usuario del servicio.
- Sesión: 7 días deslizantes.
- Lockout: 5 intentos / 10 min, temporal (auto-desbloqueo), sesiones activas intocables.

## Runbook del cutover (domingo)
0. Commit+push de todo; generar ApiKey real (`openssl rand -base64 32`, como env var).
1. Backup: `pg_dump <db_prod> > backup_pre_auth_$(date +%F).sql`
2. VPS: `git pull`
3. Update DB (sin downtime, el build viejo ignora las tablas nuevas) — CON --connection
   explícito a producción (el appsettings del repo apunta a DEV):
   `dotnet ef database update --project ../modules/Module.Auth/Module.Auth.csproj
     --startup-project System.Api.csproj --context AuthDbContext --connection "<prod>"`
4. `dotnet publish` + verificar appsettings de deploy: ConnectionStrings PROD,
   agregar `Cookie.Domain=".mitalla.net"` + `Cors.Origins=["https://app.mitalla.net"]`,
   MANTENER sección Auth0 (seguro del rollback), SystemApiKey por env var del unit.
5. `systemctl restart` (cutover) + deploy frontend Fase 1 el mismo minuto.
6. Rescate: `POST /api/system/User/set-password` (ApiKey) del owner → owner loguea →
   `POST /api/User/{id}/password-reset` (curl) para el resto → cada usuario hace
   password-setup desde el front.
7. Verificación: Me owner (branches+tenantWide) · Me vendedor (permisos exactos) ·
   venta real en POS · recepción/transferencia · logout/login.
8. Rollback: redeploy build viejo + frontend viejo; tablas nuevas se quedan; Auth0 vivo.
9. Post-cutover: regla CF `/api/Auth/login` (10 req/min/IP → challenge) · borrar Auth0
   del appsettings + decommission + rotar token M2M · M5 drop legacy tras días estables.

### Product Stats + permisos products.stats / products.cost (dic 2026)
- **Dos acciones nuevas en `products`**: `stats` (página de análisis, gate de los endpoints)
  y `cost` (costos/márgenes en catálogo y stats). Revenue en stats reusa `sales.readAll`
  (data de ventas, permiso de ventas — sin acoples nuevos).
- **Migración `AddProductStatsPermissions`** (AuthDbContext, data-only):
  agrega las acciones al JSON de `Features.AvailableActions` e inserta claims por rol:
  `products.stats` ← roles con `sales.readAll` (Owner/Admin/Supervisor);
  `products.cost` ← roles con `products.update` (agrega Almacenero). Vendedor queda
  fuera de ambos. Idempotente; Down revierte claims y JSON.
- **Leak cerrado**: `AverageCost`/`LastPurchaseCost`/`UnitCost` de movimientos ahora
  llegan null sin `products.cost` en detalle de producto, búsqueda, variante, escáner
  (que además ganó su `RequireFeature("products","read")` que no tenía) y movimientos.
  Hasta hoy un Vendedor veía el costo promedio y el último precio de compra.
- **Endpoints nuevos** `api/Product/stats/summary` y `api/Product/stats/variants`
  (`products.stats`, multi-branch por X-Branch-Id): KPIs + breakdowns por talla/color/
  categoría/marca/sucursal + tabla paginada de variantes. Métricas: unidades, stock,
  stock a costo, margen nominal, sell-through, semanas de cobertura, muertos
  (sin venta N días con stock). Máscara por capabilities: canSeeCost / canSeeRevenue.
- **Contrato con el frontend**: `.pendings/04-product-stats-frontend-contract.md`
  (endpoints, query params, JSONs, reglas de null).
- Implementación: contrato `IProductSalesStatsService` en Common (agregados por
  sucursal×variante) implementado en Module.Sales; reader + 2 use cases en Module.Inventory.
- Tests: 12 de stats en Test.Inventory + 3 del servicio en Test.Sales. **205 verdes**,
  build 0 errores.
