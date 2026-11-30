# R1 — Decisión de fundación visual

**Estado:** aprobada para R1  
**Fecha:** 2026-11-30

## Decisión

R1 no incorpora una biblioteca externa de componentes visuales. El shell técnico utiliza HTML semántico, CSS propio y los componentes mínimos de React ya aprobados.

La decisión evita fijar prematuramente un sistema visual antes de los flujos funcionales de R2. No autoriza componentes definitivos de negocio ni reduce las verificaciones de accesibilidad, responsive design o consistencia exigibles en incrementos posteriores.

## Evidencia

- El bundle frontend depende en runtime solamente de React, React DOM y TanStack Query.
- El shell usa elementos semánticos y un mensaje con `role="alert"` para fallas del recorrido técnico.
- No se incorporan fuentes, iconos, temas o assets de terceros.
- La compilación TypeScript/Vite y el escaneo transitivo de licencias permanecen bloqueantes en CI.

## Resultado sobre PAR-017

PAR-017 queda resuelto para el alcance de R1 mediante la decisión explícita de no adoptar una biblioteca visual externa. La selección de componentes definitivos deberá evaluarse antes del primer corte de R2 que los necesite y requerirá revisión de accesibilidad, mantenimiento y licencia.

## Trazabilidad

- ADR-0014.
- Gate de salida R1 de `ROADMAP-v1`.
- PAR-017.
- CON-011 y DEC-170; esta decisión no habilita Producción ni dinero real.
