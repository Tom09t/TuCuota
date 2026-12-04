# R6.8 — Entorno de prueba en Railway

**Estado:** preparado en código; la cuenta y los secretos los carga Tomi.
**Decisión:** Railway Hobby, elegido por Tomi el 2026-12-04 (costo estimado USD 10–15 por mes).
**Límites (DEC-170, AGENTS.md):**
- Es un entorno de **prueba**: nada de Producción, datos reales ni dinero real.
- La pasarela arranca con el **simulador**. Mercado Pago sandbox se configura después, cuando Tomi lo pida.
- Ningún secreto va al repositorio ni al chat. Todos se cargan en las variables de Railway.

## Qué se publica

| Servicio Railway | Origen | Para qué |
|---|---|---|
| `Postgres` | Plantilla PostgreSQL de Railway | Base de datos |
| `evidencias` | Bucket de Railway (privado, compatible S3) | Evidencias de pagos inciertos (R6.6), cifradas por la app |
| `app` | Repo `Tom09t/TuCuota`, rama `main`, `containers/app.Dockerfile` | API + interfaz web en un solo servicio, con dominio público https |
| `worker` | Mismo repo, `containers/worker.Dockerfile` | Generación mensual de cuotas y alertas comerciales (Quartz) |

La imagen `app` sirve la SPA desde la misma API, así hay un solo dominio, cookies del mismo origen y una sola URL para webhooks. En desarrollo se sigue usando `compose.yml`, con nginx aparte.

## Cómo queda protegida la base

- **Dos usuarios.** El paso previo al deploy (`dotnet TuCuota.Api.dll migrate`) se conecta con el usuario administrador de Railway (`ConnectionStrings__PostgreSqlAdmin`). Crea o rota el rol `tucuota_app`, aplica todas las migraciones y crea el superadministrador inicial. La app corre como `tucuota_app`, que no es dueño de las tablas ni superusuario, así que **RLS por club y disciplina lo aplica PostgreSQL**.
- **Arranque bloqueado.** En `ASPNETCORE_ENVIRONMENT=Testing` la app **no arranca** si su usuario es superusuario o tiene BYPASSRLS.
- **Producción rechazada.** El comando `migrate` se niega a correr con el entorno `Production`.
- **Permisos.** La migración `AddR6AppRolePrivileges` completa los permisos de las tablas de acceso de R1–R2, que se habían creado antes de existir el rol restringido. Una prueba verifica que todas las tablas tienen permisos para el rol y que el rol no puede quitar el RLS forzado.
- **Anillo de claves.** Las claves de Data Protection se guardan en `access.data_protection_keys`. Cubren cookies, tokens de pasarela y la clave de cada evidencia. Sin esto, cada reinicio cerraría las sesiones y dejaría ilegibles los tokens y las evidencias. En prueba se guardan sin cifrado adicional; **Producción exige protegerlas con KMS o certificado**.
- **Proxy.** Detrás del proxy de Railway se confía sólo en el último salto de `X-Forwarded-Proto`/`X-Forwarded-For`, para cookies `Secure` y límites por IP.

## Pasos para Tomi (una sola vez)

1. **Cuenta.** Crear la cuenta en [railway.com](https://railway.com), pasar al plan **Hobby** (USD 5/mes con USD 5 de uso incluido) y conectar GitHub con acceso al repo `Tom09t/TuCuota`.
2. **Proyecto.** Crear un proyecto nuevo, por ejemplo `tucuota-prueba`. Elegir región **US East** o la más cercana disponible; la del bucket no se puede cambiar después.
3. **Postgres.** *New → Database → PostgreSQL*. Dejar el nombre `Postgres`.
4. **Bucket.** *New → Bucket*, con nombre `evidencias`.
5. **Servicio `app`.** *New → GitHub Repo → Tom09t/TuCuota*. Renombrarlo a `app`. En **Settings**:
   - *Build → Dockerfile path*: `containers/app.Dockerfile`. Otra opción es la variable `RAILWAY_DOCKERFILE_PATH`.
   - *Deploy → Pre-deploy command*: `dotnet TuCuota.Api.dll migrate`
   - *Deploy → Healthcheck path*: `/health/ready`
   - *Networking → Generate Domain*, puerto **8080**.
6. **Variables de `app`.** Cargarlas en *Variables → Raw Editor* (lista abajo). Los tres valores marcados *generar* se crean con un gestor de contraseñas, con 32 o más caracteres. No se escriben en ningún otro lado.
7. **Servicio `worker`.** *New → GitHub Repo* de nuevo, renombrarlo a `worker`:
   - *Dockerfile path*: `containers/worker.Dockerfile`
   - Sin dominio.
   - Variables (abajo).
   - Desplegarlo **después** del primer deploy correcto de `app`, que es el que crea el esquema.
8. **Prueba de humo.** Abrir el dominio generado:
   - Ingresar con el superadministrador.
   - Crear un club y una disciplina.
   - Pagar una cuota desde el portal con el simulador.
   - Subir una evidencia en un pago incierto.

   Si la subida de evidencia falla, avisar: puede ser el estilo de URL del bucket (`ForcePathStyle`) o la escritura condicional.

### Variables de `app`

```
ASPNETCORE_ENVIRONMENT=Testing
PORT=8080
ConnectionStrings__PostgreSqlAdmin=Host=${{Postgres.PGHOST}};Port=${{Postgres.PGPORT}};Database=${{Postgres.PGDATABASE}};Username=${{Postgres.PGUSER}};Password=${{Postgres.PGPASSWORD}}
TuCuota__Database__AppRolePassword=<generar>
ConnectionStrings__PostgreSql=Host=${{Postgres.PGHOST}};Port=${{Postgres.PGPORT}};Database=${{Postgres.PGDATABASE}};Username=tucuota_app;Password=${{TuCuota__Database__AppRolePassword}}
TuCuota__BootstrapAdministrator__Email=<correo del superadministrador>
TuCuota__BootstrapAdministrator__Password=<generar>
TuCuota__DataProtection__PersistToDatabase=true
TuCuota__Proxy__TrustForwardedHeaders=true
TuCuota__Portal__UseTestMailbox=true
TuCuota__Payments__Gateway=Simulator
TuCuota__Payments__WebhookSecret=<generar>
TuCuota__Payments__Evidence__ServiceUrl=${{evidencias.ENDPOINT}}
TuCuota__Payments__Evidence__Bucket=${{evidencias.BUCKET}}
TuCuota__Payments__Evidence__AccessKey=${{evidencias.ACCESS_KEY_ID}}
TuCuota__Payments__Evidence__SecretKey=${{evidencias.SECRET_ACCESS_KEY}}
TuCuota__Payments__Evidence__Region=${{evidencias.REGION}}
TuCuota__Payments__Evidence__ForcePathStyle=false
```

### Variables de `worker`

```
DOTNET_ENVIRONMENT=Testing
ConnectionStrings__PostgreSql=${{app.ConnectionStrings__PostgreSql}}
```

## Qué se ve en el entorno de prueba

- **Correos.** No salen correos reales: van al **buzón de prueba** (`/api/dev/guardian-mailbox`), que leen sólo los administradores. Ahí aparecen los códigos OTP del portal y del alta de cuenta receptora. El buzón vive en memoria y se vacía con cada reinicio.
- **Simulador de pago.** Está en `/simulador-pago/...` y no mueve dinero. Sus endpoints de resolución son anónimos, como en desarrollo: cualquiera con el enlace puede aprobar o rechazar un pago **simulado**.
- **Superadministrador.** El primero se crea con las variables `BootstrapAdministrator`. Cambiar esas variables después no cambia la contraseña de uno existente.
- **Rotación.** La contraseña del rol `tucuota_app` se rota cambiando `TuCuota__Database__AppRolePassword`. El siguiente pre-deploy la aplica y la app la toma en el mismo deploy.

## Pendiente para pasar a Mercado Pago sandbox (cuando Tomi lo pida)

- `TuCuota__Payments__Gateway=MercadoPago`, credenciales de la app de prueba y `PublicBaseUrl` con el dominio de Railway.
- URLs de webhook (`order`, `mp-connect`) en el panel de Mercado Pago.
- Validar OAuth del vendedor y un pago Checkout Pro de punta a punta (pendiente de R6.4).
