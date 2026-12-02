# Corrección del gate R4 → R5

**Estado:** propuesta; pendiente de aprobación de Tomi

**Documento afectado:** `ROADMAP-v1.md` (gate de salida R4)

## Problema detectado

El gate de salida R4 exige `ACCEPTANCE-003`, `005`, `006` y `007` completamente aprobadas. Algunos escenarios combinan obligaciones financieras, propiedad de R4, con pagos que recién existen en R5 (pagos externos de cuotas) o R6 (confirmaciones de pasarela). Es la misma situación corregida en `R3_GATE_CORRECTION.md`: exigirlos para cerrar R4 crea una dependencia circular, porque R5 y R6 dependen de R4. Simularlos produciría evidencia ficticia.

## Corrección propuesta

1. **Gate propio de R4:** cuotas, beneficios, mora, contratos, cierre, liquidaciones, suspensión y regularización verificados con autorización backend, aislamiento API/EF/RLS, auditoría, idempotencia y reconstrucción histórica de importes.
2. **Aceptación acumulativa:** los criterios listados abajo quedan abiertos únicamente en su parte dependiente de pagos y se demuestran en el incremento propietario. No se declaran aprobados hasta contar con esa evidencia.

Esta corrección no modifica SPEC ni ACCEPTANCE, no reduce escenarios y no presume evidencia.

## Criterios con evidencia pendiente

| Criterio | Demostrado en R4 | Evidencia pendiente | Incremento |
|---|---|---|---|
| `AC-002-11` | preservación de cuotas al inactivar | preservación de pagos | R5 |
| `AC-003-06` | cuotas de meses anteriores no cambian | cuota *pagada* no se modifica | R5 |
| `AC-003-13`–`17` | cálculo, gracia, desglose, política histórica | auditoría de recargos efectivamente cobrados | R5 |
| `AC-005-06`, `07`, `09` | puerto interno idempotente, mes de confirmación en hora BA, conteo por cuota | confirmaciones reales de pasarela y checkout agrupado | R6 |
| `AC-005-08` | los pagos externos no alimentan el contador | verificación de punta a punta con pagos externos, rechazados y cancelados | R5–R6 |
| `AC-005-15` | consultas permitidas, escrituras bloqueadas, historial intacto | pago de cuotas anteriores con recargos durante la suspensión | R5 |
| `AC-005-17`, `18` | borrador no cobrable, exclusión con motivo, confirmación sin duplicar cuotas | revisión contra pagos externos registrados y no duplicación de pagos | R5 |
| Pago de liquidaciones por pasarela | pago externo registrado por superadministrador (parámetro aprobado 2) | flujo de pasarela | R6 |

## Restricciones preservadas

- No se elimina, reduce ni presume satisfecho ningún criterio.
- R4 no habilita pagos online, Producción, datos reales ni dinero real.
- `DEC-170` permanece como gate independiente para cualquier operación con dinero real.
