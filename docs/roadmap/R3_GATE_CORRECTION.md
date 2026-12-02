# Corrección del gate R3 → R4

**Estado:** aprobada para implementación documental el 2026-12-02

**Documento afectado:** `ROADMAP-v1.md`

## Problema detectado

El roadmap original exigía `ACCEPTANCE-002` completamente aprobada para cerrar R3. Sin embargo, dos escenarios combinan comportamiento deportivo, propiedad de R3, con efectos sobre cuotas y pagos que sólo pueden demostrarse después de implementar R4:

- `AC-002-09`: R3 conserva el historial del cambio de categoría; R4 debe demostrar que las cuotas existentes no cambian y que el nuevo importe rige desde el mes siguiente.
- `AC-002-11`: R3 inactiva exclusivamente la inscripción seleccionada y preserva su historial; R4 debe demostrar la preservación efectiva de cuotas y pagos.

Exigir esos efectos para cerrar R3 crea una dependencia circular porque R4 depende del gate de R3. Implementarlos anticipadamente mezclaría incrementos; declararlos aprobados sin entidades financieras produciría evidencia ficticia.

## Corrección aprobada

Se separan dos conceptos:

1. **Gate propio de R3:** verifica el padrón deportivo, su ciclo de vida, aislamiento y la importación estructural controlada.
2. **Aceptación acumulativa de SPEC-002:** conserva abiertos únicamente los efectos económicos de `AC-002-09` y `AC-002-11`, que deben demostrarse en R4.

R4 puede comenzar cuando el gate propio de R3 está satisfecho. Esta corrección no modifica `SPEC-002` ni `ACCEPTANCE-002`, no reduce escenarios y no presume evidencia financiera.

## Evidencia de ACCEPTANCE-002

| Criterio | Estado al cerrar R3 | Evidencia pendiente |
|---|---|---|
| `AC-002-01`–`08` | demostrado | ninguna dentro de su alcance aprobado |
| `AC-002-09` | estructura e historial demostrados | efecto económico desde el mes siguiente y cuotas previas inmutables en R4 |
| `AC-002-10` | demostrado | ninguna |
| `AC-002-11` | baja disciplinaria e historial demostrados | preservación efectiva de cuotas y pagos en R4 |
| `AC-002-12`–`13` | demostrado | ninguna |

## Evidencia estructural de ACCEPTANCE-033

R3 demuestra `AC-033-01` y `AC-033-08`–`14` para jugadores, fichas, categorías e inscripciones. Los siguientes criterios permanecen en sus incrementos propietarios:

| Evidencia pendiente | Incremento propietario |
|---|---|
| Beneficios vigentes y cuotas históricas pendientes (`AC-033-02`–`03`) | R4 y cierre de migración en R7 |
| Pagos históricos, confiabilidad, ausencia de simulación y comisión retroactiva (`AC-033-04`–`07`) | R5–R7 |
| Consistencia posterior de saldos (`AC-033-15`) | R7 |
| Protección de operaciones financieras reales (`AC-033-16`) | R6–R7 |

## Restricciones preservadas

- `SPEC-002`, `ACCEPTANCE-002`, `SPEC-033` y `ACCEPTANCE-033` no cambian.
- No se elimina, reduce ni presume satisfecho ningún criterio.
- R4 no habilita pagos online, Producción, datos reales ni dinero real.
- Autorización backend, aislamiento EF/RLS, auditoría y pruebas negativas continúan siendo obligatorios.
- `DEC-170` permanece como gate independiente para cualquier operación con dinero real.
