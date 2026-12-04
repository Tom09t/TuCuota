# Sistema visual v1 — tema claro y oscuro

**Estado:** rediseño de la administración y de las páginas públicas existentes implementado (UI-1 a UI-4)
**Fecha:** 2026-12-04
**Propuesta aprobada:** lienzo de diseño "TuCuota — Rediseño UI" (sistema de diseño, administración y pago con DNI), aprobado por el responsable el 2026-12-03.

## Alcance de UI-1

- Tokens de diseño en `frontend/src/styles.css` (ADR-0014): fondo, superficies, bordes, texto, acento, foco y cuatro estados (éxito, advertencia, peligro, información). Cada token tiene valor claro y oscuro.
- Tema claro, oscuro o del sistema. "Sistema" sigue a `prefers-color-scheme`; claro u oscuro fijan `data-theme` en `<html>`. La elección se recuerda en el navegador (`localStorage`, clave `tucuota.theme`) y, si el almacenamiento no está disponible, vale sólo para la visita.
- Estructura de administración con barra lateral: cada rol ve sus secciones (`#tablero`, `#padron`, `#cuotas`, `#pagos`, etc.) y el selector de tema, la cuenta y el cierre de sesión. Las secciones existentes se reubicaron sin cambiar su lógica, permisos ni llamadas a la API.
- Ingreso con el mismo formulario, en una columna, con el selector de tema.
- Tipografía Inter (`@fontsource-variable/inter` 5.3.0, OFL-1.1) incluida en el bundle; no se cargan fuentes ni recursos de terceros en tiempo de ejecución.

## Alcance de UI-2

- Componentes compartidos en `frontend/src/ui.tsx`: pestañas accesibles (`Tabs`, patrón WAI-ARIA con flechas), estados (`Badge`, siempre con texto) e indicadores (`Kpi`).
- Tablero financiero: cuatro indicadores (emitido, cobrado, deuda vencida, neto) por disciplina o club, el detalle completo plegable con las mismas cifras de antes, filtros en una fila y la evolución mensual en tabla.
- Pagos (administración de disciplina y delegado): pestañas Movimientos, Registrar pago externo, En revisión, Conciliación y Cuenta de cobro. Cada rol ve sólo las pestañas de las secciones que ya veía. El historial muestra origen y estado (aplicado o revertido) con etiquetas.
- Pagos del superadministrador: pestañas En revisión y Conciliación.
- Al volver de vincular la cuenta de cobro (`/cobros-online?connection=…`) se abre Pagos › Cuenta de cobro para mostrar el resultado.
- Sin cambios de lógica, permisos ni llamadas a la API: el formulario de pago externo y el historial se separaron en dos componentes con el mismo estado y las mismas invalidaciones.

## Alcance de UI-3

- Cuotas en pestañas: Importes y calendario, Cuotas emitidas, Becas y beneficios, Mora y Generación. Las cuotas emitidas muestran su estado (pendiente, vencida, pagada) con etiqueta y se paginan de a 20 (`usePaged` y `Pager` en `frontend/src/ui.tsx`).
- Padrón en pestañas: Inscripciones, Categorías (sólo administración de disciplina, como antes), Participación ocasional e Importación Excel. Cada inscripción muestra su estado con etiqueta y sus acciones en una fila.
- Cada pestaña monta la parte correspondiente del mismo componente (`part`), con las mismas consultas, mutaciones, invalidaciones y permisos.

## Alcance de UI-4

- Club (delegado) en pestañas: Delegados, Disciplinas e Identidad visual.
- Superadministración: Clubes en pestañas (Clubes, Primer delegado, Primer administrador de disciplina) y Configuración en pestañas (Proveedor de pagos, Retención de evidencia).
- Estados activo/inactivo de clubes, delegados, disciplinas y administradores con etiqueta.
- Páginas públicas actuales (portal con código y simuladores de pasarela de Desarrollo): ancho de lectura, selector de tema y la misma tipografía y tokens. El pago simple con DNI reemplazará al portal cuando se cambie la SPEC y el backend.

## Pago de cuotas (página pública)

- Aclaración del responsable (2026-12-04): consultar cuotas por DNI exige el código de un solo uso enviado al correo que el club asoció al jugador, sin usuario ni contraseña. Es el flujo R5.3 vigente (D1–D3); no cambia la SPEC ni el backend. Se descarta mostrar datos con sólo el DNI.
- `/portal/<club>` se presenta como "Pago de cuotas": pasos DNI → Código → Pago, el club se toma de la URL (sólo se pide si falta), código con `autocomplete="one-time-code"` y opción de pedir otro.
- Cuotas agrupadas por jugador y disciplina con estado en etiqueta, deuda total destacada, aviso cuando la selección mezcla disciplinas (cada una cobra en su cuenta), resultado del pago con etiqueta y avisos por correo plegables.
- Mismas llamadas a la API, sesión, CSRF, idempotencia y mensajes de error que antes.

## Reglas visuales

- Contraste AA (4,5:1) para texto en ambos temas; el acento claro `#2F6B57` lleva texto blanco y el oscuro `#7CC4A6` texto `#0F1412`.
- Los estados nunca dependen sólo del color: mensajes de error y confirmación llevan texto, fondo y borde.
- Controles de al menos 44 px de alto; foco visible con anillo de 3 px.
- Importes con cifras tabulares en tablas.
- PAR-017 se mantiene: CSS propio, sin biblioteca de componentes.

## Fuera de alcance del rediseño

- Identidad del club en las páginas públicas.

## Evidencia local

- `npm run build`: correcto.
- Revisión visual con Playwright del ingreso y del panel de administración en tema claro y oscuro, con la API simulada.
- UI-2: capturas del tablero y de Pagos en ambos temas con datos simulados; la flecha derecha mueve la pestaña activa.
- UI-3: capturas de Cuotas (cuotas emitidas con paginado, mora) y Padrón (inscripciones) en ambos temas con datos simulados.
- UI-4: capturas de Clubes (superadministración), Club (delegado), Configuración y portal en ambos temas con datos simulados.
- Pago de cuotas: capturas de los pasos DNI, código y cuotas (con selección de dos disciplinas) en ambos temas con la API simulada.
- Cambio de tema: "Oscuro" fija `data-theme="dark"` y persiste al recargar; "Sistema" lo quita y borra la preferencia.

## Trazabilidad

- ADR-0014 (tokens, componentes accesibles, identidad por variables controladas).
- PAR-017 y `docs/r1/VISUAL_FOUNDATION_DECISION.md`.
- `docs/r0/LICENSE_REVIEW.md` (Inter, OFL-1.1).
- CON-011 y DEC-170: no habilita Producción, datos reales ni dinero real.

## Logo

El logo es el wordmark "tucuota" en minúsculas y todo junto: "tu" en el color principal de la marca (`--brand-primary`) y "cuota" en el secundario (`--brand-secondary`), con variantes para claro y oscuro. Estos tokens no los modifica la identidad visual de un club; en el portal del club el logo aparece como "Pagos con tucuota".
