# R6 — Pago con QR

**Estado:** implementado contra el simulador. Falta validarlo en el sandbox de Mercado Pago.
**Decisión:** E16, aprobada por Tomi el 2026-12-04 (`R6_PLAN.md`).
**Límites (DEC-170):** sin Producción, sin dinero real, sin datos reales. El adaptador real sólo opera con cuentas de prueba (`AllowLiveAccounts=false`).

## Qué ve cada persona

**Administrador de la disciplina.** En *Cuenta de cobro online*, con una cuenta vinculada, aparece *Pago con QR*:
- Carga el nombre de la sucursal y el domicilio real (calle, altura, localidad, provincia). Mercado Pago lo exige.
- TuCuota da de alta una sucursal y una caja en la cuenta vinculada.
- Volver a guardarlo actualiza el domicilio y no crea otra caja.
- Si se vincula otra cuenta, el QR hay que habilitarlo de nuevo.

**Responsable (portal).** En el detalle previo, junto a *Pagar online*, aparece *Pagar con QR* sólo si la disciplina habilitó el QR:
- Se genera un QR para ese pago, con el mismo total (cuotas más el 5% de servicio).
- Se paga escaneándolo con Mercado Pago, MODO o la app del banco, porque los QR son interoperables (BCRA, Com. A 8032).
- La pantalla consulta el estado cada 4 segundos y muestra cuándo vence.
- Cerrar la pantalla no cancela el pago.
- En el entorno de prueba hay un enlace a la *billetera simulada* para pagarlo.

## Cómo funciona

| Paso | Detalle |
|---|---|
| Alta de caja | `POST /api/payments/connection/qr`, sólo administrador de disciplina, con antiforgery y auditoría `payment.connection.qr_configured`. Los ids externos salen del id de la conexión (`TCS…` sucursal, `TCP…` caja), así el alta es idempotente. |
| Cobro | `POST /api/portal/checkouts` con `channel: "Qr"`. Usa la misma máquina de estados, el importe congelado, la protección de cuotas y la imputación de R6.1. El canal se guarda en el checkout y entra en el hash de idempotencia: reusar una clave con otro canal da 409. |
| Sin caja | `422 qr_not_configured`. No se bloquea ninguna cuota. |
| Mercado Pago | Orden `type: "qr"` con `config.qr.mode: "dynamic"`, `external_pos_id`, `expiration_time` (60 min), `marketplace_fee` y `X-Idempotency-Key`. El QR sale de `type_response.qr_data`. Las notificaciones `order` y la consulta autoritativa son las mismas que para Checkout Pro. |
| Simulador | El QR contiene `TUCUOTA-SIMQR:<referencia>`. La página del simulador hace de billetera. |

## Pendiente para validar en el sandbox

- Alta de sucursal: si `latitude` y `longitude` son obligatorias (hoy son opcionales) y la búsqueda por `external_id`.
- Que la orden QR acepte `marketplace_fee` con el token OAuth del vendedor.
- Pagar el QR con el comprador de prueba y recibir la notificación `order`.
- Que un QR vencido quede `Expired` y libere las cuotas.

## Decisiones abiertas

- **Efectivo (Rapipago, Pago Fácil).** Pendiente de definir si se excluye.
- **Crédito en cuotas.** Pendiente de definir si sólo se permite un pago.
