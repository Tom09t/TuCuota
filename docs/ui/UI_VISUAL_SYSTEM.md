# Sistema visual v1 — tema claro y oscuro

**Estado:** UI-1 a UI-3 implementados; cortes siguientes pendientes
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

## Reglas visuales

- Contraste AA (4,5:1) para texto en ambos temas; el acento claro `#2F6B57` lleva texto blanco y el oscuro `#7CC4A6` texto `#0F1412`.
- Los estados nunca dependen sólo del color: mensajes de error y confirmación llevan texto, fondo y borde.
- Controles de al menos 44 px de alto; foco visible con anillo de 3 px.
- Importes con cifras tabulares en tablas.
- PAR-017 se mantiene: CSS propio, sin biblioteca de componentes.

## Fuera de alcance de UI-1

- Rediseño interno de Club, Disciplina, superadministración y páginas públicas: cortes UI-4 en adelante.
- Pago con DNI sin cuenta que reemplaza al portal del responsable con código (R5.3): decisión de producto tomada el 2026-12-03; requiere cambio de SPEC y backend antes de tocar la interfaz. Con sólo el DNI se mostrará nombre e inicial del jugador, disciplina, meses e importes, con límite de consultas por IP.
- Identidad del club en las páginas públicas.

## Evidencia local

- `npm run build`: correcto.
- Revisión visual con Playwright del ingreso y del panel de administración en tema claro y oscuro, con la API simulada.
- UI-2: capturas del tablero y de Pagos en ambos temas con datos simulados; la flecha derecha mueve la pestaña activa.
- UI-3: capturas de Cuotas (cuotas emitidas con paginado, mora) y Padrón (inscripciones) en ambos temas con datos simulados.
- Cambio de tema: "Oscuro" fija `data-theme="dark"` y persiste al recargar; "Sistema" lo quita y borra la preferencia.

## Trazabilidad

- ADR-0014 (tokens, componentes accesibles, identidad por variables controladas).
- PAR-017 y `docs/r1/VISUAL_FOUNDATION_DECISION.md`.
- `docs/r0/LICENSE_REVIEW.md` (Inter, OFL-1.1).
- CON-011 y DEC-170: no habilita Producción, datos reales ni dinero real.
