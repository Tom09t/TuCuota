# Sistema visual v1 — tema claro y oscuro

**Estado:** primer corte implementado (UI-1); cortes siguientes pendientes
**Fecha:** 2026-12-04
**Propuesta aprobada:** lienzo de diseño "TuCuota — Rediseño UI" (sistema de diseño, administración y pago con DNI), aprobado por el responsable el 2026-12-03.

## Alcance de UI-1

- Tokens de diseño en `frontend/src/styles.css` (ADR-0014): fondo, superficies, bordes, texto, acento, foco y cuatro estados (éxito, advertencia, peligro, información). Cada token tiene valor claro y oscuro.
- Tema claro, oscuro o del sistema. "Sistema" sigue a `prefers-color-scheme`; claro u oscuro fijan `data-theme` en `<html>`. La elección se recuerda en el navegador (`localStorage`, clave `tucuota.theme`) y, si el almacenamiento no está disponible, vale sólo para la visita.
- Estructura de administración con barra lateral: cada rol ve sus secciones (`#tablero`, `#padron`, `#cuotas`, `#pagos`, etc.) y el selector de tema, la cuenta y el cierre de sesión. Las secciones existentes se reubicaron sin cambiar su lógica, permisos ni llamadas a la API.
- Ingreso con el mismo formulario, en una columna, con el selector de tema.
- Tipografía Inter (`@fontsource-variable/inter` 5.3.0, OFL-1.1) incluida en el bundle; no se cargan fuentes ni recursos de terceros en tiempo de ejecución.

## Reglas visuales

- Contraste AA (4,5:1) para texto en ambos temas; el acento claro `#2F6B57` lleva texto blanco y el oscuro `#7CC4A6` texto `#0F1412`.
- Los estados nunca dependen sólo del color: mensajes de error y confirmación llevan texto, fondo y borde.
- Controles de al menos 44 px de alto; foco visible con anillo de 3 px.
- Importes con cifras tabulares en tablas.
- PAR-017 se mantiene: CSS propio, sin biblioteca de componentes.

## Fuera de alcance de UI-1

- Rediseño interno de cada pantalla (tablas, pestañas y tarjetas de la propuesta): cortes UI-2 en adelante, por sección.
- Pago con DNI sin cuenta que reemplaza al portal del responsable con código (R5.3): decisión de producto tomada el 2026-12-03; requiere cambio de SPEC y backend antes de tocar la interfaz. Con sólo el DNI se mostrará nombre e inicial del jugador, disciplina, meses e importes, con límite de consultas por IP.
- Identidad del club en las páginas públicas.

## Evidencia local

- `npm run build`: correcto.
- Revisión visual con Playwright del ingreso y del panel de administración en tema claro y oscuro, con la API simulada.
- Cambio de tema: "Oscuro" fija `data-theme="dark"` y persiste al recargar; "Sistema" lo quita y borra la preferencia.

## Trazabilidad

- ADR-0014 (tokens, componentes accesibles, identidad por variables controladas).
- PAR-017 y `docs/r1/VISUAL_FOUNDATION_DECISION.md`.
- `docs/r0/LICENSE_REVIEW.md` (Inter, OFL-1.1).
- CON-011 y DEC-170: no habilita Producción, datos reales ni dinero real.
