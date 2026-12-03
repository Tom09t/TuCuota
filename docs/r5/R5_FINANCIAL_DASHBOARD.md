# R5.4 — Lectura financiera básica

**Estado:** implementado; pendiente de revisión y aprobación  
**Depende de:** R5.1 (PR #32)

## Alcance

Tablero financiero en pantalla para el administrador de disciplina y consolidado de solo lectura para el delegado general (SPEC-008). No incluye el dashboard global del superadministrador, exportaciones Excel/PDF ni métricas comerciales.

## Comportamiento implementado

- `GET /api/reporting/dashboard?from=&to=&categoryId=&disciplineId=` (administrador de disciplina y delegado).
- Rango de 1 a 24 meses; por defecto, los últimos seis meses hasta el actual.
- Por disciplina: jugadores activos, cuotas emitidas (con y sin beneficios), pagadas, pendientes no vencidas, deuda vencida con recargo a la fecha de corte, recaudación por pagos externos (con recargos cobrados) y online, comisión de plataforma, costo de pasarela, neto y evolución mensual.
- El delegado recibe el total del club y el detalle de cada disciplina; puede acotar a una disciplina de su club.
- El filtro de categoría usa la categoría económica de cada cuota (snapshot de Billing) y la categoría vigente de cada inscripción activa.
- Pantalla con selector de meses y categoría, tabla de totales y evolución.

## Reglas de cálculo propuestas (D5, pendiente de aprobación)

- Cálculo en línea sobre datos confirmados, en una sola instantánea `REPEATABLE READ` de Billing, Payments y Sports.
- Cuotas emitidas, pendientes y deuda: por período de la cuota. Una cuota está vencida si su vencimiento es anterior a la fecha de corte (hoy, Buenos Aires).
- Recaudación: por fecha de pago (`PaidOn`), separada por origen `External` / `Gateway`.
- Comisión y costo de pasarela se informan como *no disponibles* (`null`) hasta R6; el neto descuenta sólo valores disponibles.
- Cada cuota y cada imputación se cuentan una vez; el consolidado es la suma de las disciplinas.

## Consistencia y seguridad

- Reporting no es dueño de datos: la API proyecta hechos de Billing, Payments y Sports y `DisciplineDashboardCalculator` (módulo Reporting) calcula sin acceso a base (ADR-0006).
- El ámbito sale del `TenantContext` y de RLS; un administrador que pide otra disciplina recibe `403` (AC-008-06).
- El superadministrador no usa este endpoint; el dashboard global queda fuera de R5.
- Lectura sin escrituras ni auditoría funcional, igual que el resto de consultas.

## Evidencia

- `FinancialDashboardTests`: AC-008-03, 04, 05, 06, 07 (no se exponen métricas comerciales), 08 (externo/online separados, comisión no disponible), 10 (consolidado = suma sin duplicar).

## Pendiente

- Aprobación de D5 (corte temporal) y D6 (exportaciones).
- AC-008-09 (total del jugador distinto del importe deportivo): sin componentes adicionales hasta R6.
- AC-008-11–13: exportaciones.
