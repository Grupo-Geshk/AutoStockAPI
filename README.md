# Auto Stock · API

Backend de **Auto Stock**, el sistema de inventario y ventas del autorepuesto de AutoClient:
catálogo, bodega por zonas (A Venta · B Taller · C Cuarentena), cotizaciones y ventas, caja,
compras, devoluciones, pedidos especiales, solicitudes del Taller y aprobaciones.

- .NET 10 · ASP.NET Core (minimal APIs) · EF Core 10 · PostgreSQL 16+
- Monolito modular: `Domain` → `Application` → `Infrastructure` → `Api`
- El diseño completo (documento interno, fuera del repositorio) está en `docs/DISENO.md` de la copia local. La demo (front) es la especificación funcional.

## Decisiones vigentes (1-dic-2026)

| Tema | Estado |
|---|---|
| Facturación electrónica (PAC) | **Abierta.** `NullFiscalProvider`: las facturas se numeran internamente con estado `sin_pac`. Al elegir el PAC se agrega una implementación de `IFiscalProvider`. |
| Hosting | **Railway**, en el mismo proyecto que AutoClient (servicio y base propios). |
| Cantidades | **Decimales desde el inicio** (`numeric(12,3)`). Litro, Galón y Metro admiten decimales; las demás unidades son enteras y se rastrean por unidad. |
| Cobros del Taller | **No pasan por esta caja.** AutoClient cobra sus servicios; aquí solo entra el costo de las piezas por eventos. |

## Estructura

```
src/
  AutoStock.Domain          entidades, reglas y máquinas de estado (sin dependencias)
  AutoStock.Application     casos de uso por módulo (un servicio por módulo, sin MediatR)
  AutoStock.Infrastructure  EF Core + PostgreSQL, auditoría, numeración, JWT, correo, PDF, AutoClient, PAC
  AutoStock.Api             rutas HTTP, autenticación, errores, idempotencia, tareas programadas
tests/
  AutoStock.Domain.Tests        reglas de dominio (sin base)
  AutoStock.Integration.Tests   API real contra PostgreSQL
```

## Correr en local

Requisitos: SDK de .NET 10 y PostgreSQL.

```bash
cp .env.example .env          # completa la conexión y Jwt__Key
dotnet run --project src/AutoStock.Api
```

Al arrancar aplica las migraciones y siembra lo básico (configuración, zonas, numeración, unidades
de venta, categorías y vehículos de la demo). Swagger queda en `/swagger` en desarrollo.

Primer acceso: pon `ADMIN_EMAIL` y `ADMIN_NAME` en `.env`. Si no hay usuarios, se crea ese
Administrador y le llega un enlace para crear su contraseña (sin `Resend__ApiKey`, el enlace sale en
el log). Los Administradores entran con un código por correo además de la contraseña.

## Migraciones

```bash
dotnet tool install --global dotnet-ef
dotnet ef migrations add NombreDelCambio -p src/AutoStock.Infrastructure -s src/AutoStock.Api -o Persistence/Migrations
dotnet ef database update -p src/AutoStock.Infrastructure -s src/AutoStock.Api
```

Para producción se puede generar un bundle y correrlo antes de desplegar
(`MIGRATE_ON_START=false` en ese caso):

```bash
dotnet ef migrations bundle -p src/AutoStock.Infrastructure -s src/AutoStock.Api -o efbundle --self-contained -r linux-x64
./efbundle --connection "$ConnectionStrings__Default"
```

## Pruebas

```bash
dotnet test --solution AutoStock.slnx
```

Las de integración necesitan una base **desechable** (se borra al empezar y su nombre debe contener
`test`). Sin la variable se saltan:

```bash
export AUTOSTOCK_TEST_DB="Host=localhost;Port=5432;Database=autostock_test;Username=autostock;Password=..."
```

## Despliegue en Railway

1. En el proyecto de AutoClient: **New → GitHub Repo** con este repositorio. Railway usa el `Dockerfile`.
2. **New → Database → PostgreSQL** (una base propia para Auto Stock, no la de AutoClient) y en el
   servicio agrega la variable `DATABASE_URL=${{Postgres.DATABASE_URL}}`.
3. Variables del servicio (ver `.env.example`): `Jwt__Key`, `App__PublicBaseUrl`, `Cors__Origins`,
   `Resend__ApiKey`, `Resend__From`, `ADMIN_EMAIL`, `ADMIN_NAME`, `SUPPORT_EMAIL`, `SUPPORT_PASSWORD`
   y, cuando se conecte el Taller, `AutoClient__BaseUrl`, `AutoClient__OutboundKey`, `AutoClient__InboundKey`.
4. Healthcheck: `/health`. Railway pasa el puerto en `PORT` y la API lo toma sola.

## Respaldos

`.github/workflows/backup.yml` corre cada noche (2:00 a. m. de Panamá): hace `pg_dump`, lo cifra con
AES-256 y lo guarda 30 días como artefacto del repositorio. Necesita dos secretos en GitHub
(**Settings → Secrets and variables → Actions**):

- `BACKUP_DATABASE_URL`: la URL pública de la base (en Railway, `DATABASE_PUBLIC_URL`).
- `BACKUP_PASSPHRASE`: una frase larga. Guárdala también fuera de GitHub: sin ella no se puede restaurar.

Se puede correr a mano desde **Actions → Respaldo diario → Run workflow**. Para restaurar:

```bash
gpg --decrypt autostock-AAAA-MM-DD.dump.gpg > autostock.dump
pg_restore --clean --if-exists --no-owner -d "$DATABASE_URL" autostock.dump
```

Conviene probar una restauración una vez al mes en una base aparte.

## Convenciones de la API

- JSON en camelCase; estados en snake_case (`precio_por_autorizar`).
- Errores como ProblemDetails con `code` estable y `title` en español listo para mostrar.
- Acciones que mueven dinero o existencias exigen la cabecera `Idempotency-Key` (un reintento
  devuelve la misma respuesta y no duplica).
- Sesión: token de acceso de 15 min (`Authorization: Bearer`) y refresh rotativo en cookie HttpOnly.
- AutoClient llama a `/api/integrations/autoclient/*` con la cabecera `X-Api-Key`.
