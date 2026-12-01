# R2 — Cierre del alcance propio y traspaso a R3

**Estado técnico:** verificado
**Formalización:** pendiente de CI y fusión del PR de corrección del gate
**Fecha:** 2026-12-01

## Resultado

R2 completó su alcance propio de tenancy, identidad y autorización mediante diez cortes verticales. La solución dispone de clubes, disciplinas, cuentas administrativas, autenticación, recuperación de contraseña, sesiones revocables, antiforgery, roles por ámbito, continuidad del último delegado/administrador, identidad visual, auditoría y aislamiento negativo en API, EF y PostgreSQL RLS.

La verificación acumulada más reciente pasa con:

- 5 pruebas de arquitectura.
- 23 pruebas de integración con PostgreSQL real.
- Compilación .NET sin errores ni advertencias.
- Cliente OpenAPI y frontend compilables.

## Problema vigente al momento del cierre

El texto original del roadmap exigía aprobar toda `ACCEPTANCE-001` antes de comenzar R3. Esa aceptación incluye comportamientos sobre jugadores, categorías, inscripciones, cuotas y pagos que todavía no pueden existir al finalizar R2. A la vez, el mismo roadmap prohibía iniciar R3 sin cerrar R2.

No se resolvió esta circularidad fingiendo cobertura. La corrección aprobada está documentada en `docs/roadmap/R2_GATE_CORRECTION.md`: R2 cierra por su gate técnico propio y `ACCEPTANCE-001` continúa acumulando evidencia en R3–R6.

## Estado de aceptación

- Cubiertos en R2: `AC-001-01`, `02` para superficies R2, `07`, `09`, `10`, `11` y `12` para superficies R2.
- Parciales por dependencia futura: `AC-001-03`, `04`, `05`, `06` y `08`.
- `ACCEPTANCE-001` no se declara completamente aprobada.

## Instrucción para iniciar R3 en un chat nuevo

El nuevo chat debe comenzar desde `main` después de fusionar el PR de esta corrección. Debe leer, en este orden:

1. `AGENTS.md` y `README.md`.
2. `docs/r2/R2_CLOSURE.md`.
3. `docs/roadmap/R2_GATE_CORRECTION.md`.
4. `docs/roadmap/ROADMAP-v1.md`.
5. `SPEC-002`, `ACCEPTANCE-002`, el alcance estructural de `SPEC/ACCEPTANCE-033`, `CON-013` y los ADR aplicables.

Luego debe auditar el primer corte vertical de R3, presentar alcance y trazabilidad, y esperar aprobación explícita antes de modificar archivos o implementar ese corte. No debe reabrir R2 salvo que encuentre una regresión o una contradicción normativa nueva.

## Restricciones de traspaso

- R3 no completa automáticamente los criterios financieros de `ACCEPTANCE-001`.
- R3 no habilita cuotas, pagos, Producción ni dinero real.
- Toda entidad de padrón debe respetar club, disciplina, autorización backend, EF/RLS, auditoría e importación idempotente cuando corresponda.
- `DEC-170` continúa bloqueando dinero real.
