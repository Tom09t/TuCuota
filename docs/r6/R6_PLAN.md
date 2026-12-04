# R6 — Plan de pasarela, pagos online y conciliación esencial

**Estado:** propuesta; pendiente de aprobación
**Roadmap:** `ROADMAP-v1`, sección R6
**Trazabilidad:** SPEC/ACCEPTANCE-004 (parte online), 005 (AC-005-06–09), 009, 010, 014, 017, 018, 019 y 020; alcance obligatorio de SPEC/ACCEPTANCE-028 y 034; ADR-0002, ADR-0010–ADR-0013

## Objetivo

Implementar y validar **en sandbox** la frontera financiera con Mercado Pago sin habilitar cobros reales: checkout agrupado por disciplina, Split Payment 1:1, webhooks autenticados, máquina de estados del pago online, pagos inciertos, disponibilidad de la conexión, evidencia y conciliación esencial.

El gate de salida exige demostrar que timeout, webhook duplicado, reintento y concurrencia no producen doble cobro lógico. Nada de este plan habilita dinero real, Producción, credenciales productivas ni datos reales (DEC-170, AGENTS.md).

## Punto de partida (R5 cerrado en `main`)

- `FeeSettlementService.LockPendingAsync`/`SettleAsync`/`ReverseAsync` imputan y revierten cuotas con bloqueo; el origen `Gateway` ya está admitido en `ck_payment_origin`.
- `Commercial.SettlementService.RecordGatewayPaymentAsync` ya cuenta cuotas por `GatewayOperationId` para el mínimo mensual (AC-005-06/07/09).
- Reporting separa recaudación online y externa y deja `PlatformCommission` y `GatewayCost` en `null` hasta R6.
- El portal del responsable ya muestra deuda y detalle previo (AC-004-01–03) pero no inicia pagos.
- Notificaciones se procesan en la API después del commit; no existe outbox ni storage privado.

## Principio de diseño

Mercado Pago queda detrás de un puerto propio (`IPaymentGateway`) en el módulo Payments. Los cortes R6.1–R6.2 se construyen y prueban contra un **simulador determinístico** del puerto (sin red), que permite reproducir aprobaciones, rechazos, timeouts, webhooks duplicados, fuera de orden y tardíos. El adaptador real de Mercado Pago (R6.4) se valida después contra el sandbox con cuentas de prueba. Así ninguna regla de negocio depende de la disponibilidad del proveedor ni de credenciales.

## Cortes propuestos

Cada corte se presenta para aprobación explícita en su propio PR, con migraciones, OpenAPI, cliente, auditoría, pruebas y evidencia sincronizados.

| Corte | Módulos | Alcance | AC objetivo | Bloqueos |
|---|---|---|---|---|
| **R6.1 Checkout online, máquina de estados e imputación por consulta** | Payments, Billing, Commercial, Access (portal) | Puerto `IPaymentGateway` + simulador; desglose estimado de neto al configurar importes (E2); el responsable selecciona cuotas de **una** disciplina e inicia un checkout; importe congelado con cuota y recargo (E3) más el cargo de servicio del 5% (E2); cuotas protegidas mientras el checkout está abierto; estados `Created → Pending → Approved / Rejected / Expired / Cancelled / Failed / Uncertain`; consulta autoritativa del estado e imputación vía `SettleAsync` con origen `Gateway` y conteo comercial por cuota. Implementado: `R6_ONLINE_CHECKOUT.md` | AC-004 (online), AC-005-06/07/09, AC-017 (agrupamiento por disciplina), parte de AC-019 | Ninguno (E1–E3 aprobadas) |
| **R6.2 Webhooks, inbox/outbox y barrido** | Payments, Notifications, Worker | Endpoint público de notificaciones con firma verificada; inbox idempotente que dispara la misma consulta autoritativa de R6.1; barrido periódico de checkouts abiertos en el Worker; outbox con reintentos; aviso al responsable del pago aprobado. Implementado: `R6_WEBHOOKS.md` (las notificaciones de R5 pasan al outbox con el proveedor real de correo) | AC-004 (online), parte de AC-019 | Ninguno funcional |
| **R6.3 Cuenta receptora por disciplina** | Payments (conexiones), Access (OTP) | Vinculación OAuth por disciplina con OTP del administrador; tokens cifrados fuera del frontend; renovación y revocación; historia de cuentas; un pago iniciado conserva la conexión con la que se creó. Implementado: `R6_ACCOUNTS.md` | AC-017 | Ninguno (E4–E6 aprobadas) |
| **R6.4 Adaptador Mercado Pago (sandbox)** | Payments | Checkout Pro con la **API de Orders** (decisión de Tomi, 2026-12-03): `marketplace_fee`, `external_reference`, vencimiento; avisos `order` configurados en el panel; consulta de órdenes; OAuth real; guarda DEC-170 de cuentas de prueba. Implementado: `R6_MERCADOPAGO.md`. El costo real de pasarela pasa a R6.7 | AC-017, parte de AC-018/019 | Ninguno (credencial de prueba cargada) |
| **R6.5 Disponibilidad y bloqueos** | Payments, Notifications | Monitoreo periódico de cada conexión sin cobros de prueba; clasificación de fallas; bloqueo y recuperación por disciplina; catálogo de proveedores y deshabilitación global (comercial/operativa) por el superadministrador. Implementado: `R6_AVAILABILITY.md` | AC-018 | Ninguno (E7 aprobada) |
| **R6.6 Pagos inciertos y evidencia** | Payments, storage privado | Estado incierto con cuotas protegidas; plazo de alerta por proveedor; resolución excepcional del superadministrador con evidencia; storage privado cifrado, versionado inmutable y accesos temporales auditados. Implementado: `R6_UNCERTAIN_EVIDENCE.md` | AC-019, AC-020 | Ninguno (E8–E10 aprobadas) |
| **R6.7 Conciliación esencial y alertas** | Reconciliation, Reporting, Notifications | Estados de liquidación separados del pago; ejecución automática y manual sin duplicados; diferencias con catálogo de resoluciones; alertas por plazo; incidentes agrupados; tablero con comisión, costo de pasarela, aprobado vs. liquidado. Implementado: `R6_RECONCILIATION.md` | AC-009, AC-010, AC-014, AC-008 (online) | Ninguno (E11–E13 aprobadas) |
| **R6.8 Runbooks y cierre** | — | Entorno de prueba publicado en Railway (elegido por Tomi el 2026-12-04; `R6_TEST_ENVIRONMENT.md`); runbooks de incidente financiero, devolución y contracargo exigidos desde el lanzamiento (SPEC-028/034); demostración integral en sandbox; `R6_CLOSURE.md` | Gate R6 | Cortes anteriores aprobados |

Orden recomendado: R6.1 → R6.2 → R6.3 → R6.4 → R6.5 → R6.6 → R6.7 → R6.8. R6.1 y R6.2 cubren el núcleo antiduplicación con el simulador y no necesitan credenciales. Las credenciales de prueba se piden recién al llegar a R6.4.

## Decisiones pendientes

Ninguna se resuelve por presunción (AGENTS.md). Se listan con una propuesta. E1 a E13 aprobadas; no hay bloqueos hasta R6.8. Las demás se presentan al llegar a su corte.

| ID | Pregunta | Fuente | Propuesta |
|---|---|---|---|
| **E1** | Modalidad de checkout | ADR-0002, SPEC-017 pendientes | **Aprobada por Tomi el 2026-12-03: Checkout Pro** (redirección a Mercado Pago). Es compatible con Split 1:1 vía `marketplace_fee`, admite varios ítems por pago, y TuCuota nunca toca datos de tarjeta. Checkout API/Bricks quedan descartados para el piloto |
| **E2** | Quién paga la comisión del 5% y el costo de pasarela | DEC pregunta 81 (ajustada), RN-1126, ADR-0002 | **Aprobada por Tomi el 2026-12-03 (opción B):** el responsable paga la cuota (con su recargo por mora, si corresponde) **más un cargo de servicio del 5%** sobre ese importe, mostrado por separado en el detalle previo; `marketplace_fee` = ese 5%. La disciplina absorbe el costo de Mercado Pago, que se descuenta primero sobre el total cobrado. Los pagos externos no llevan el 5%. Al configurar el importe de una categoría, el administrador de la disciplina ve un **desglose estimado**: importe, costo estimado de pasarela y neto. El costo se estima con una tasa por proveedor configurada por el superadministrador (global, prospectiva, auditada); el costo real se toma del pago y la diferencia se ve en conciliación. Tomi confirmó el 2026-12-03 mantener el cargo de servicio del 5% al responsable; su admisibilidad frente a la Ley 25.065 se revisa en R8 |
| **E3** | Vigencia del checkout y congelamiento del importe | SPEC-019 pendientes, SPEC-004 | **Aprobada por Tomi el 2026-12-03 y confirmada el mismo día: 60 minutos**, configurable. Checkout válido **60 minutos** (`expiration_date_to`). El importe se congela al crear el checkout; si se aprueba dentro de la vigencia, la cuota se cancela por ese importe aunque el recargo haya cambiado de tramo. La cuota se libera sólo cuando el proveedor confirma vencimiento/rechazo y la consulta no muestra pago aprobado |
| **E4** | OTP administrativo para activar la cuenta receptora | SPEC-017 pendientes | **Aprobada por Tomi el 2026-12-03.** Mismos parámetros que D1: 6 dígitos, 10 min, uso único, 5 intentos, reenvío ≥ 60 s y máx. 5/h, al correo verificado del administrador |
| **E5** | Evidencia de titularidad para activar una cuenta | SPEC-017 pendientes | **Aprobada por Tomi el 2026-12-03.** OAuth exitoso + `user_id` (collector) devuelto por Mercado Pago + verificación de que la cuenta puede operar (consulta con su token). Se guarda `user_id`, alias y fecha; nunca tokens en auditoría |
| **E6** | Renovación y revocación de tokens | SPEC-017 pendientes | **Aprobada por Tomi el 2026-12-03.** Tokens cifrados con clave de aplicación (secreto fuera del repo). Renovación automática con `refresh_token` 30 días antes del vencimiento (validez 180 días). Desvinculación (`mp-connect`) o error de autorización bloquean nuevos cobros de la disciplina y avisan |
| **E7** | Estados de conexión, frecuencia de monitoreo y umbral de fallas | SPEC-018 pendientes | **Aprobada por Tomi el 2026-12-03.** Estados `Pending → Active ↔ Suspended (temporal) → Blocked (autorización/configuración)`, `Disabled`. Verificación cada 15 min; 3 fallas temporales consecutivas suspenden; la primera verificación exitosa reactiva. Catálogo inicial: solo Mercado Pago |
| **E8** | Plazo de alerta de pagos inciertos | SPEC-019 pendientes | **Aprobada por Tomi el 2026-12-03.** 48 h para Mercado Pago, configurable por el superadministrador |
| **E9** | Evidencia externa aceptable para resolución excepcional | SPEC-019 pendientes | **Aprobada por Tomi el 2026-12-03.** Respuesta escrita del soporte de Mercado Pago o reporte de actividad de la cuenta que identifique la operación (`external_reference` o ID de pago) y muestre que no hubo cobro; siempre con justificación del superadministrador |
| **E10** | Retención, formatos y accesos temporales de evidencia | SPEC-020 pendientes | **Aprobada por Tomi el 2026-12-03.** Retención 10 años (art. 328 CCyCN; **confirmada por Tomi el 2026-12-03**); PDF, JPG y PNG hasta 10 MB con validación de tipo real; enlaces de descarga de 5 minutos. Storage local compatible S3 para desarrollo (MinIO ya no publica imágenes en Docker Hub: se usa VersityGW, Apache-2.0) |
| **E11** | Estados de una diferencia de conciliación y reapertura | SPEC-009 pendientes | **Aprobada por Tomi el 2026-12-03.** `Detectada → En revisión → Resuelta`; sólo el superadministrador reabre una resuelta, con motivo; la reapertura crea un nuevo registro y conserva el anterior |
| **E12** | Frecuencia de conciliación, plazo de alerta y concurrencia | SPEC-010 pendientes | **Aprobada por Tomi el 2026-12-03.** Automática diaria a las 06:00 de Buenos Aires; alerta a los 3 días calendario (evaluada a las 00:00 BA); incompatibles = dos ejecuciones sobre la misma disciplina con rangos solapados (bloqueo asesor en PostgreSQL) |
| **E13** | Agrupamiento de incidentes | SPEC-014 pendientes | **Aprobada por Tomi el 2026-12-03.** Mismo tipo + disciplina + proveedor mientras haya un incidente abierto; lo resuelven el superadministrador o la recuperación automática verificada (para disponibilidad) |
| E14 | Credenciales de prueba | ADR-0002, DEC-170 | Al llegar a R6.4: una aplicación Marketplace de prueba en Mercado Pago (client id/secret de test y secreto de webhooks) y dos usuarios de prueba (vendedor y comprador). Se cargan como secretos del entorno, nunca en el repo |
| E15 | Pago de liquidaciones comerciales por pasarela | SPEC-005 pendientes, R4_GATE_CORRECTION | **Diferir** a un corte posterior: no es Split (el cobro es de la plataforma) y el superadministrador ya registra el pago externo. Queda abierta la evidencia correspondiente |
| **E16** | Medios de pago del responsable | Pedido de Tomi, 2026-12-04 | **Aprobada por Tomi el 2026-12-04.** Tarjetas de débito y crédito: se cargan en la página de Mercado Pago como invitado, sin cuenta MP (no requiere desarrollo). QR: un QR dinámico de un solo uso por pago en el portal, vence en 60 minutos, mismo cargo del 5% (`marketplace_fee`); el administrador de la disciplina carga el domicilio y TuCuota da de alta sucursal y caja en su cuenta. Implementado con el simulador: `R6_QR.md`. Falta validarlo en el sandbox |

## Criterios transversales

- Pagos online y externos siempre diferenciados por `Origin`; un checkout nunca mezcla disciplinas.
- Una cuota sólo se cancela con confirmación autoritativa del proveedor (consulta del pago, no sólo el webhook).
- Clave idempotente por intento de checkout (`X-Idempotency-Key`) y por evento recibido; imputación única por `GatewayOperationId`; los eventos tardíos o contradictorios crean discrepancias, nunca una segunda imputación.
- Ningún tiempo interno equivale a cancelación del proveedor.
- Tokens, secretos y firmas nunca en logs, auditoría ni frontend.
- Autorización en backend; aislamiento EF y RLS forzada en cada esquema nuevo; auditoría en la misma transacción.
- El endpoint de webhooks es el único público sin sesión: valida firma y responde 200 rápido; el procesamiento ocurre en el Worker.

## Referencias de Mercado Pago (consultadas 2026-12-03)

- [Integrar checkout en Split Payments](https://www.mercadopago.com.ar/developers/en/docs/split-payments/split-1-1/integration-configuration/integrate-marketplace): `marketplace_fee` en Checkout Pro, `application_fee` en Checkout API; la comisión de Mercado Pago se descuenta primero.
- [Crear configuración / OAuth](https://www.mercadopago.com.ar/developers/en/docs/split-payments/split-1-1/integration-configuration/create-configuration): código de autorización de 10 min, tokens válidos 180 días con `refresh_token`.
- [Webhooks](https://www.mercadopago.com.ar/developers/es/docs/your-integrations/notifications/webhooks): `x-signature` (`ts`, `v1`), respuesta 200/201 en 22 s, reintentos cada 15 min, tópicos `payment`, `topic_merchant_order_wh`, `mp-connect`, `topic_chargebacks_wh`.

Los detalles de firma (manifiesto exacto), campos de vencimiento de la preferencia y cuentas de prueba de marketplace se verifican contra el sandbox en R6.4 antes de declararlos.
