# R5 — Plan del portal del responsable, pagos externos y lectura financiera básica

**Estado:** propuesta; pendiente de aprobación  
**Roadmap:** `ROADMAP-v1`, sección R5  
**Trazabilidad:** SPEC/ACCEPTANCE-004, 008, 013, 016 y 028

## Objetivo

Completar el circuito operativo padrón → cuota → consulta → pago externo → reporte sin pasarela real, para que el club piloto vea valor antes de R6. Nada de este plan habilita dinero real, Producción ni datos reales (DEC-170, SPEC-028).

## Dependencia con R4

`ROADMAP-v1` exige el gate de R4 antes de integrar R5. R4 completo (R4.1–R4.3b) está en el PR #31, todavía sin fusionar, junto con la propuesta `R4_GATE_CORRECTION.md`, que traslada a R5 la parte dependiente de pagos de AC-002-11, AC-003-06, AC-003-13–17, AC-005-08, AC-005-15 y AC-005-17/18. En consecuencia:

- Los cortes de R5 se construyen apilados sobre la rama de R4 y no se fusionan antes que R4.
- El importe exigible de una cuota incluye el recargo de su política histórica a la fecha de pago (`LateChargeCalculator`).
- Ningún AC de R5 se declara aprobado mientras dependa de una capacidad de R4 no cerrada.

## Cortes propuestos

Cada corte se presenta para aprobación explícita, en su propio PR, con migraciones, OpenAPI, cliente, auditoría, pruebas y evidencia sincronizados.

| Corte | Módulos | Alcance | AC objetivo | Bloqueos |
|---|---|---|---|---|
| **R5.1 Pagos externos** | Payments, Billing | Registro auditado e idempotente de pagos externos completos, imputación a cuotas, historial por origen, delegado en lectura | AC-004-04, 07, 08, 09, 10, 11, 12; parte de 01–02 | Ninguno funcional. Comprobante adjunto requiere storage (ver decisiones) |
| **R5.2 Vínculos responsable–jugador** | Access (identidad del responsable), Sports (vínculo) | Alta, modificación y revocación administrativa de vínculos, sin autogestión ni presunción; auditoría con valores anterior y nuevo | AC-016-06, 07, 08, 10, 11, 12, 13, 15 | Procedimiento de primer contacto verificado (D2) |
| **R5.3 Portal del responsable** | Access (OTP y sesión), Billing (consulta) | Ingreso por DNI + OTP sin enumeración, sesión temporal revocable, vista unificada de deuda y estados, selección y detalle previo sin pagar | AC-016-01–05, 09, 14, 16; AC-004-01, 02, 03 | Parámetros OTP/sesión (D1), canal inicial (D3) |
| **R5.4 Lectura financiera básica** | Reporting | Dashboard de disciplina y consolidado del delegado: jugadores, cuotas, deuda, recaudación por origen, evolución; filtros por período y categoría | AC-008-03–06, 08 (online = 0 hasta R6), 10 | Regla de corte temporal (D5); exportaciones (D6) |
| **R5.5 Notificaciones mínimas** | Notifications, Access | Entrega de OTP por el canal aprobado y avisos internos mínimos de los flujos anteriores | Parte de SPEC-013 y SPEC-016 | Catálogo inicial (D7) |
| **R5.6 Reversión controlada** | Payments, Billing | Anulación auditada de un pago externo mal registrado, con autorización y motivo, sin reescribir historia | Ninguna AC aprobada todavía | Requiere definición funcional (D4) |
| **R5.7 Cierre** | — | Demostración integral padrón → cuota → consulta → pago externo → reporte; `R5_CLOSURE.md` | Gate R5 | Cortes anteriores aprobados |

Estado al 2026-12-03: R5.1 y R5.4 fusionados (PR #32); R5.2 y R5.3 fusionados (PR #34); R5.5, R5.6 y R5.7 implementados (`R5_REVERSAL_AND_NOTIFICATIONS.md`, `R5_CLOSURE.md`), pendientes de revisión.

Orden recomendado: R5.1 → R5.4 → R5.2 → R5.3/R5.5 → R5.6 → R5.7. R5.1 y R5.4 no tienen pendientes funcionales que bloqueen y ya muestran valor al club piloto con datos ficticios; el portal depende de definiciones de seguridad todavía abiertas en SPEC-016.

## Decisiones pendientes

Ninguna se resuelve por presunción (AGENTS.md). Se listan con una propuesta para facilitar la aprobación.

| ID | Pregunta | Fuente | Propuesta |
|---|---|---|---|
| D1 | Vigencia del OTP y de la sesión, intentos y reenvíos | SPEC-016 pendientes | **Aprobada 2026-12-03:** OTP de 6 dígitos, 10 min, 5 intentos; reenvío cada 60 s, máx. 5/h; sesión 30 min deslizante, máx. 8 h |
| D2 | Registro y verificación del primer contacto | SPEC-016 pendientes | **Aprobada 2026-12-03:** el administrador carga el contacto y el responsable lo verifica con un OTP inicial antes de habilitar el vínculo para el portal |
| D3 | Canal inicial y contactos múltiples | SPEC-016 pendientes | **Aprobada 2026-12-03:** sólo correo en el piloto; si hay varios contactos, el responsable elige uno enmascarado; buzón de prueba hasta integrar el envío real antes de Producción |
| D4 | Reglas de reversión de un pago externo | ROADMAP R5, no cubierta por SPEC-004 | **Aprobada 2026-12-03:** sólo administrador de la disciplina o superadministrador, con motivo obligatorio, dentro del mismo mes; vuelve las cuotas a pendientes y conserva ambos registros |
| D5 | Frecuencia y corte temporal de indicadores | SPEC-008 pendientes | **Aprobada 2026-12-03:** cálculo en línea sobre datos confirmados; período = mes civil de Buenos Aires por fecha de pago |
| D6 | Exportaciones Excel/PDF en R5 | SPEC-008, SPEC-028 (diferibles) | Diferir a un corte posterior; R5 entrega sólo consulta en pantalla |
| D7 | Catálogo inicial de notificaciones | SPEC-013 pendientes | **Aprobada 2026-12-03:** OTP (crítica, no desactivable) y "pago externo registrado" (informativa) |
| D8 | Comprobante adjunto de pago externo | SPEC-004; sin storage privado todavía | Diferir el archivo hasta disponer de storage privado (ADR-0016); R5.1 registra sin archivo, lo que AC-004-08 permite |
| D9 | Registro de pagos externos por el superadministrador | RN-0329 (DEC-052), no recogida en SPEC-004 | Agregar ruta global explícita, como en Billing, si se confirma que sigue vigente |

## Criterios transversales

- Autorización siempre en backend; delegado en lectura; superadministrador por rutas globales explícitas.
- Aislamiento por filtros EF y RLS forzada en cada esquema nuevo.
- Historia financiera append-only; auditoría en la misma transacción.
- Comandos financieros con clave idempotente (ADR-0011) y bloqueo de cuotas (ADR-0010).
- Pagos externos y online siempre diferenciados por `Origin`.
