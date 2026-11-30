# R1 — Fundación de contenedores reproducibles

**Estado:** en construcción
**Alcance:** empaquetado y ejecución local controlada; sin publicación, cloud ni Producción

## Resultado del corte

- Tres imágenes multi-stage: `tucuota-api`, `tucuota-worker` y `tucuota-web`.
- Bases oficiales fijadas simultáneamente por versión y digest multi-arquitectura.
- Imágenes finales de API y worker sin SDK, con ICU y `tzdata`, usuario `app` no root y filesystem de sólo lectura en Compose.
- SPA compilada con Node y servida por NGINX unprivileged en el puerto no privilegiado `8080`.
- Compose de Desarrollo con PostgreSQL 18.7, credenciales marcadas `development-only`, volumen local y datos exclusivamente sintéticos.
- La API puede aplicar migraciones sólo cuando el ambiente es `Development` y `TuCuota:ApplyDevelopmentMigrations` está habilitado explícitamente.
- CI valida Compose y construye las tres imágenes sin publicarlas.

## Uso local

```powershell
docker compose up --build
```

La SPA queda en `http://localhost:8080` y la API técnica también se expone directamente en `http://localhost:8081`. El recorrido principal usa el proxy de la SPA para `/api`, `/health` y `/openapi`.

Para detener el entorno sin eliminar el volumen:

```powershell
docker compose down
```

El volumen `tucuota-development_postgres-development` contiene únicamente datos locales sintéticos. Su eliminación es una operación explícita y queda fuera de este documento.

## Límites

Este corte no publica imágenes, crea registries, aprovisiona infraestructura, selecciona proveedor, configura TLS, secretos/KMS, backups, correo, storage ni observabilidad administrada. Tampoco genera todavía SBOM, firma, attestations o escaneo de imágenes; esos controles continúan pendientes en R1.

La migración automática está prohibida fuera de `Development`. Producción mantiene migraciones separadas y controladas conforme ADR-0016.

No se habilitan datos reales, credenciales productivas, proveedores financieros ni dinero real.

## Trazabilidad

- ADR-0001 y ADR-0012 para stack y hosts.
- ADR-0013 para health checks y observabilidad portable.
- ADR-0016 para imágenes, ambientes y flujo de despliegue.
- ADR-0017 para ejecución no root, secretos fuera de imágenes y cadena de suministro.
- Base transversal de SPEC/ACCEPTANCE-030, 032 y 034, sin declararlas cumplidas.
- DEC y RN vigentes se aplican bajo la precedencia de CON-011.
- DEC-170 permanece bloqueante para dinero real.
