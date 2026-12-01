# R2 — Ciclo de vida de clubes

**Estado:** implementado, pendiente de CI y aceptación del PR
**Fecha:** 2026-12-01
**Incremento:** cuarto corte vertical de R2

## Alcance

Este corte incorpora la inactivación y reactivación lógica de clubes por superadministración, fechas de transición, motivo y auditoría, revocación de sesiones tenant y bloqueo de nuevos accesos mientras el club permanece inactivo.

## Decisiones de ejecución

- Solo superadministración puede cambiar el estado de un club.
- Cada transición exige un motivo explícito y conserva `UpdatedAt`, `InactivatedAt` y `ReactivatedAt`.
- Inactivar un club no elimina cuentas, sesiones históricas ni auditoría.
- La inactivación revoca todas las sesiones tenant vigentes dentro de la misma transacción.
- La validación de cada cookie tenant reconsulta el estado del club; un club inactivo queda denegado aunque exista una cookie firmada.
- El login por slug solo resuelve clubes activos.
- Reactivar el club no revive cookies ni sesiones anteriores; cada cuenta debe autenticarse nuevamente.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release --no-restore`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 16 de integración correctas.
- La prueba de ciclo de vida inactiva el club, verifica revocación y bloqueo de login, comprueba que la cuenta se preserva, reactiva el club y valida un acceso nuevo.
- `npm run generate:client` y `npm run build`: correctos.

## Cobertura

- `AC-001-03`: cubierta en estado, baja lógica, preservación de cuentas y revocación. Los efectos sobre cuotas y pagos se completarán con sus módulos.
- `AC-001-04`: cubierta en fecha, reactivación y acceso prospectivo. La ausencia de generación retroactiva se completará con el módulo de cuotas.
- `AC-001-12`: ampliada con revalidación del estado vigente del club en backend.
- `CON-014`: aplicada en el ámbito de acceso y preservación disponible en R2.

No se declara completa `SPEC-001` ni aceptada `ACCEPTANCE-001`.

## Fuera de alcance

Generación y pago de cuotas, recuperación de contraseña, disciplinas, administradores de disciplina, identidad visual, MFA productivo, Producción, datos reales y dinero real.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- ADR-0007, ADR-0009, ADR-0013 y ADR-0017.
- CON-014.
- DEC-170 continúa bloqueando dinero real.
