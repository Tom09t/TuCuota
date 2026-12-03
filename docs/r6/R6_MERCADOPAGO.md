# R6.4 — Adaptador de Mercado Pago (Checkout Pro, API de Orders)

**Estado:** implementado y verificado contra el sandbox; pendiente de revisión y aprobación
**Plan:** `R6_PLAN.md`; continúa `R6_ACCOUNTS.md`
**Decisión:** Tomi eligió el 2026-12-03 Checkout Pro con la **API de Orders** (no Preferences).

## Alcance

`MercadoPagoGateway` implementa el puerto `IPaymentGateway` con Mercado Pago. No cambia ninguna regla de negocio de R6.1–R6.3: crear, consultar, imputar, webhooks y cuentas receptoras siguen igual, ahora contra el proveedor real en modo prueba. Sin dinero real (DEC-170).

## Verificado en el sandbox (2026-12-03)

Con la credencial de prueba de la aplicación (cuenta `test_user`, sitio MLA):

| Comprobación | Resultado |
|---|---|
| `POST /v1/orders` con `type=online`, `processing_mode=manual`, ítems, `marketplace_fee`, `expiration_time=PT60M` y URL de retorno | `201`, `status=created`, `checkout_url` de Checkout Pro; conserva `marketplace_fee` y el vencimiento |
| Misma `X-Idempotency-Key` dos veces | Devuelve la misma orden, sin duplicado |
| `external_reference` con puntos (`tc1.…`) | `400 does not match pattern`. Se cambió el formato (ver abajo) |
| `external_reference` con letras, números, `-` y `_` | Aceptado |
| `notification_url` en el cuerpo | `400 not allowed`: los avisos se configuran en el panel de la aplicación |
| `GET /v1/orders/{id}` y búsqueda por `external_reference` | Devuelven la orden |
| `POST /v1/orders/{id}/cancel` | `status=canceled`, `status_detail=canceled` |
| Orden sin pagar con `expiration_time=PT5M` | A los ~8 minutos pasa sola a `status=canceled`, `status_detail=expired` |
| Pago aprobado (tarjeta de prueba `APRO`, modo automático, sólo para conocer la forma) | `status=processed`, `status_detail=accredited`, `total_paid_amount`, `transactions.payments[].id` |
| Pago rechazado (tarjeta `OTHE`) | `status=failed`, pago con `status_detail=rejected_by_issuer` |

Todas las órdenes de prueba quedaron canceladas o fueron pagos de prueba sin dinero real.

## Comportamiento implementado

### Creación

- La orden se crea con el **token de la cuenta receptora** de la disciplina (R6.3), `marketplace_fee` = cargo de servicio del 5% (E2), vencimiento como duración ISO (`PT60M`, E3), un ítem por cuota con su cargo, y retorno a `{PublicBaseUrl}/portal?checkout={id}` con `auto_return=approved`.
- `X-Idempotency-Key` = la clave del checkout: reintentar la creación no genera otra orden.

### Referencia externa

Nuevo formato `tc2-` + club y checkout en base64url (48 caracteres), porque la API de Orders admite como máximo 64 caracteres sin puntos. La disciplina se obtiene del checkout dentro del club. El formato anterior (`tc1.…`) sólo existió con el simulador.

### Estado (consulta autoritativa)

| Orden | Resultado en TuCuota |
|---|---|
| `created` | Abierto |
| `processing`, `action_required` | En proceso |
| `processed` + `accredited` con pago | Aprobado: se imputa si el importe pagado coincide exactamente |
| `processed` con otro detalle, `refunded`, `charged_back` | Aprobado **sin importe** → el checkout queda `Uncertain` y no imputa (SPEC-019) |
| `failed` | Rechazado (se liberan las cuotas) |
| `canceled` + `expired` | Vencido (se liberan las cuotas) |
| `canceled` (otro detalle) | Cancelado |
| `expired` | Vencido |
| Cualquier otro estado, `429`, `5xx`, tiempo agotado | No concluyente: se reintenta |
| `401`/`403` | Autorización rechazada: bloquea la cuenta receptora (R6.3) |

### Webhooks

- Tópico `order`: el procesador de R6.2 consulta la orden y lee su `external_reference`. El cuerpo del aviso nunca cambia un estado.
- Firma `x-signature` con el manifiesto de R6.2. El `data.id` de las órdenes es alfanumérico y va en minúsculas en el manifiesto, como indica Mercado Pago.

### OAuth (R6.3)

- Autorización en `auth.mercadopago.com/authorization` (`client_id`, `response_type=code`, `platform_id=mp`, `state`, `redirect_uri`).
- Canje y renovación en `POST /oauth/token` (`authorization_code` y `refresh_token`). Un `400` se toma como autorización rechazada.
- Titularidad: `GET /users/me` con el token de la cuenta (E5).

### Guarda de dinero real (DEC-170)

Mientras `AllowLiveAccounts` sea falso (valor por defecto), el adaptador verifica antes de operar que la cuenta de la aplicación sea de prueba (`test_user`), y rechaza vincular cuentas receptoras que no lo sean. Habilitarlo requiere el gate de Producción.

## Configuración

```
TuCuota:Payments:Gateway = MercadoPago
TuCuota:Payments:PublicBaseUrl = https://<origen público>
TuCuota:Payments:WebhookSecret = <secreto de webhooks del panel>     (obligatorio)
TuCuota:Payments:MercadoPago:ClientId = <número de la aplicación>
TuCuota:Payments:MercadoPago:ClientSecret = <secreto OAuth>
TuCuota:Payments:MercadoPago:AccessToken = <token de la aplicación>   (opcional si el entorno lo agrega en la salida)
TuCuota:Payments:MercadoPago:AllowLiveAccounts = false
```

Ningún valor secreto va al repositorio. En el entorno de desarrollo en la nube, el token de prueba lo agrega un secreto de red para `api.mercadopago.com`.

En el panel de Mercado Pago (aplicación de TuCuota):
- **Webhooks:** URL `https://<origen público>/api/payments/webhooks/mercadopago`, evento **Order**.
- **OAuth:** URL de redirección `https://<origen público>/api/payments/connection/callback`.

## Evidencia

`MercadoPagoGatewayTests` (respuestas con la forma real del sandbox):

- Cuerpo y encabezados de la orden: token de la cuenta receptora, idempotencia, importes, `marketplace_fee`, vencimiento, retorno absoluto, referencia válida para Orders.
- Traducción de cada estado, con devoluciones y estados desconocidos que nunca imputan.
- `429`, `5xx` y estados nuevos no concluyentes; `401` como autorización rechazada; orden inexistente ignorada.
- DEC-170: con una cuenta real no se consulta ni se crea nada, y no se vincula la cuenta.
- OAuth: URL de autorización, canje, titularidad, renovación y `invalid_grant`.
- `SandboxOrderLifecycle` (sólo con `TUCUOTA_MP_SANDBOX=1`): crea una orden real de prueba, verifica la idempotencia, la consulta, la encuentra por referencia y la cancela. Pasó el 2026-12-03.

## Pendiente

- **Pago completo por Checkout Pro y reparto con una cuenta vinculada por OAuth.** Requiere iniciar sesión en Mercado Pago con las cuentas de prueba (vendedor y comprador) en un navegador, y que TuCuota esté publicado en una URL accesible para el retorno y los webhooks. Desde este contenedor no se puede. Queda para una demostración en un entorno de prueba publicado (R6.8), con estas verificaciones: el cobro llega a la cuenta de la disciplina, el 5% a la de TuCuota, y el webhook `order` llega firmado.
- Confirmar con esa demostración si la consulta de una orden notificada requiere el token de la cuenta receptora (hoy se usa el de la aplicación).
