# Corrección del gate R2 → R3

**Estado:** aprobada para implementación documental el 2026-12-01
**Documento afectado:** `ROADMAP-v1.md`

## Problema detectado

El roadmap original exigía `ACCEPTANCE-001` completamente aprobada para cerrar R2 y, al mismo tiempo, impedía comenzar R3 mientras R2 no hubiera pasado ese gate.

Esa condición formaba una dependencia circular porque cinco escenarios de `ACCEPTANCE-001` contienen efectos que no existen todavía al finalizar el alcance propio de R2:

- `AC-001-03`: bloqueo de cuotas nuevas y pago de deuda preexistente.
- `AC-001-04`: ausencia de retroactividad y generación prospectiva.
- `AC-001-05`: independencia de categorías, inscripciones y cuotas por disciplina.
- `AC-001-06`: bloqueo de inscripciones/cuotas y continuidad de pago de deuda.
- `AC-001-08`: denegación efectiva de modificaciones sobre jugadores y operaciones financieras.

Producir esas pruebas antes de R3 habría requerido implementar anticipadamente capacidades asignadas normativamente a R3–R6. Declararlas aprobadas sin esas capacidades habría creado evidencia ficticia.

## Corrección aprobada

Se separan dos conceptos:

1. **Gate propio de R2:** verifica clubes, disciplinas, cuentas, autenticación, recuperación, sesiones, roles, continuidad administrativa, identidad visual, auditoría y aislamiento API/EF/RLS.
2. **Aceptación acumulativa de SPEC-001:** mantiene abiertos únicamente los efectos que necesitan padrón, cuotas o pagos y los verifica en R3–R6.

R3 puede comenzar cuando el gate propio de R2 está satisfecho. Esta corrección no declara `ACCEPTANCE-001` completa, no reduce ningún escenario y no autoriza omitir evidencia posterior.

## Asignación de evidencia pendiente

| Evidencia pendiente | Incremento propietario |
|---|---|
| Categorías, jugadores e inscripciones aislados; bloqueo por estado | R3 |
| Generación de cuotas, períodos inactivos y reanudación prospectiva | R4 |
| Límites del delegado sobre padrón y operaciones financieras disponibles | R3–R5 |
| Pago de deuda preexistente con club o disciplina inactivos | R5–R6 |

## Restricciones preservadas

- `SPEC-001` y `ACCEPTANCE-001` no cambian.
- No se elimina, reduce ni presume satisfecho ningún criterio.
- Cada ruta nueva debe aplicar autorización backend, aislamiento EF/RLS y pruebas negativas.
- Producción, datos reales, credenciales financieras y dinero real continúan prohibidos.
- `DEC-170` permanece como gate independiente y obligatorio.
