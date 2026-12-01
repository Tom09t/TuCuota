# R2 — Endurecimiento de autorización y aislamiento

**Estado:** implementado, pendiente de CI y aceptación del PR
**Fecha:** 2026-12-01
**Incremento:** décimo corte vertical de R2

## Alcance

Este corte completa la evidencia negativa directa de PostgreSQL para las superficies tenant incorporadas durante R2. Demuestra que disciplinas, cuentas administrativas y sesiones sólo son visibles para el club configurado en la transacción y que una escritura destinada a otro club es rechazada por RLS.

## Decisiones de ejecución

- La prueba utiliza un rol de aplicación sin privilegios de superusuario ni bypass de RLS.
- Cada consulta configura `app.club_id` dentro de la transacción, igual que la API.
- Se crean datos equivalentes para dos clubes y se verifica una única fila visible por superficie y ámbito.
- Una inserción de disciplina con `ClubId` ajeno es rechazada por PostgreSQL con privilegio insuficiente.
- La evidencia complementa los filtros EF y las pruebas de manipulación de rutas de la API; no sustituye ninguno de esos controles.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release --no-restore`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 23 de integración correctas.

## Matriz de preparación de ACCEPTANCE-001

| Escenario | Estado después de este corte | Observación |
|---|---|---|
| AC-001-01 | Cubierto | Alta global, rol y persistencia. |
| AC-001-02 | Cubierto para superficies R2 | API, EF y RLS niegan cruces entre clubes. |
| AC-001-03 | Parcial | Baja lógica cubierta; bloqueo de cuotas nuevas y pago de deuda se demuestra en R4–R6. |
| AC-001-04 | Parcial | Reactivación y fecha cubiertas; generación prospectiva se demuestra en R4. |
| AC-001-05 | Parcial | Creación y aislamiento de disciplina cubiertos; categorías, inscripciones y cuotas corresponden a R3–R4. |
| AC-001-06 | Parcial | Estado y aislamiento cubiertos; inscripciones, cuotas y deuda corresponden a R3–R6. |
| AC-001-07 | Cubierto | Cuentas, credenciales, sesiones y recuperación independientes. |
| AC-001-08 | Parcial | El rol está limitado en backend; las denegaciones sobre jugadores y finanzas se incorporan al existir esas rutas. |
| AC-001-09 | Cubierto | Último administrador, excepción, restauración, revocación y auditoría. |
| AC-001-10 | Cubierto | Último delegado, excepción, restauración, revocación y auditoría. |
| AC-001-11 | Cubierto | Identidad, permisos, reflejo y auditoría. |
| AC-001-12 | Cubierto para superficies R2 | Negativas por rol, club, disciplina, EF y RLS. |

No se declara aceptada `ACCEPTANCE-001`: los subescenarios dependientes de padrón, cuotas y pagos se completarán en sus incrementos propietarios sin debilitar los controles de R2.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- AC-001-02 y AC-001-12.
- CON-005–CON-008, CON-012 y CON-014.
- ADR-0007, ADR-0009, ADR-0013 y ADR-0017.
- DEC-170 continúa bloqueando dinero real.
