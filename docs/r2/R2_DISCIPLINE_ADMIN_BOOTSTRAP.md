# R2 — Primer administrador de disciplina

**Estado:** implementado, pendiente de CI y aceptación del PR
**Fecha:** 2026-12-01
**Incremento:** sexto corte vertical de R2

## Alcance

Este corte incorpora el primer administrador de cada disciplina, creado exclusivamente por superadministración, y extiende la sesión tenant con un ámbito disciplinario obligatorio para ese rol. Incluye autorización diferenciada, revalidación de estado, migración, contrato e interfaz mínima por rol.

## Decisiones de ejecución

- La cuenta administrativa conserva unicidad de correo dentro del club.
- Un delegado tiene `DisciplineId` nulo; un administrador de disciplina tiene `DisciplineId` obligatorio.
- Una restricción PostgreSQL impide combinaciones inválidas entre rol y ámbito.
- La relación con la disciplina incluye `ClubId` para impedir asociaciones cruzadas.
- La cookie firmada incluye `discipline_id`, pero cada solicitud revalida sesión, cuenta, club, disciplina, rol y `SecurityStamp` en PostgreSQL.
- Inactivar la disciplina invalida inmediatamente el acceso de sus administradores.
- Los endpoints del delegado exigen la política `Delegate`; un administrador de disciplina no hereda esas facultades.
- El administrador solo consulta su disciplina y las cuentas administrativas asignadas a ella.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release --no-restore`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 18 de integración correctas.
- La prueba crea administradores en dos disciplinas del mismo club, verifica ámbitos distintos, rechazo de rutas de delegado e invalidación selectiva al desactivar una disciplina.
- `npm run generate:client` y `npm run build`: correctos.

## Cobertura

- `AC-001-05`: ampliada con administración independiente por disciplina.
- `AC-001-12`: cubierta para sesión y autorización disciplinaria sin exposición cruzada.
- Rol de administrador de disciplina de `SPEC-001`: base autenticada y acotada a una disciplina.

No se declara completa `AC-001-09`: múltiples administradores, baja ordinaria, excepción del último y restauración quedan para el siguiente corte.

## Fuera de alcance

Administradores adicionales, protección del último administrador, recuperación, identidad visual, categorías, inscripciones, cuotas, pagos, Producción, datos reales y dinero real.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- CON-005–CON-007.
- ADR-0007, ADR-0009, ADR-0013 y ADR-0017.
- DEC-170 continúa bloqueando dinero real.
