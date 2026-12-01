# R2 — Recuperación de contraseña administrativa

**Estado:** implementado, pendiente de CI y aceptación del PR
**Fecha:** 2026-12-01
**Incremento:** noveno corte vertical de R2

## Alcance

Este corte incorpora recuperación de contraseña para cuentas administrativas de club mediante un token temporal de un solo uso. La solicitud no revela si el club o la cuenta existen, queda limitada por tasa y publica la entrega en outbox. Al completar la recuperación se revocan inmediatamente todas las sesiones de la cuenta.

## Decisiones de ejecución

- La solicitud exige slug de club y correo para preservar la independencia de cuentas con el mismo correo.
- La respuesta siempre es `202 Accepted`, incluso para club o cuenta inexistentes.
- El token aleatorio tiene 256 bits, vence a los 30 minutos y sólo se persiste mediante SHA-256.
- El valor necesario para el enlace se publica en un mensaje durable de outbox; la integración con un proveedor de correo productivo permanece fuera de este corte.
- El restablecimiento exige una contraseña de entre 12 y 200 caracteres.
- El consumo marca el token como usado, rota el `SecurityStamp`, limpia el bloqueo y revoca todas las sesiones activas en la misma transacción.
- Solicitud y finalización quedan auditadas sin registrar contraseñas ni el token en la auditoría.
- En Development la cookie administrativa sigue la seguridad del request para permitir el recorrido containerizado por HTTP; fuera de Development continúa siendo siempre `Secure`.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release --no-restore`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 22 de integración correctas.
- La prueba PostgreSQL solicita la recuperación, verifica hash y outbox, consume el token, comprueba la revocación de una sesión previa, rechaza la contraseña anterior, acepta la nueva y rechaza la reutilización.
- La prueba de aislamiento comprueba además que RLS sólo expone tokens del club configurado en PostgreSQL.
- `npm run generate:client` y `npm run build`: correctos.

## Cobertura

- Regla de recuperación de `SPEC-001`: cubierta para enlace temporal, uso único y cuenta del club correspondiente.
- `AC-001-07`: ampliada con credenciales y recuperación independientes por club.
- `AC-001-12`: ampliada con validación backend, antiforgery, limitación de tasa y revocación de sesiones.

No se declara completa `SPEC-001` ni aceptada `ACCEPTANCE-001`.

## Fuera de alcance

Proveedor productivo de correo, Producción, datos reales, jugadores, categorías, inscripciones, cuotas, pagos y dinero real.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- DEC-008 y DEC-009.
- RN-0042, RN-0043 y RN-0051, consolidadas por SPEC-001.
- ADR-0009, ADR-0013 y ADR-0017.
- DEC-170 continúa bloqueando dinero real.
