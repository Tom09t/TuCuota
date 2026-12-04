import type { CSSProperties } from 'react';

/**
 * CON-028 — Identidad visual del club en el portal público.
 * Convierte los colores configurados por el club en variables CSS legibles en modo claro y oscuro:
 * si un color no alcanza 4,5:1 contra la superficie se aclara u oscurece conservando su tono.
 */
type Rgb = [number, number, number];

const LIGHT_SURFACE: Rgb = [255, 255, 255];
const DARK_SURFACE: Rgb = [23, 30, 27]; // --surface del tema oscuro (#171e1b)
const LIGHT_TEXT: Rgb = [255, 255, 255];
const DARK_TEXT: Rgb = [15, 20, 18]; // #0f1412
const MIN_CONTRAST = 4.5;

const parse = (hex: string): Rgb | null => {
  const match = /^#?([0-9a-f]{6})$/i.exec(hex.trim());
  if (!match) return null;
  const value = parseInt(match[1], 16);
  return [(value >> 16) & 255, (value >> 8) & 255, value & 255];
};
const toHex = (rgb: Rgb) => `#${rgb.map(channel => Math.round(Math.min(255, Math.max(0, channel))).toString(16).padStart(2, '0')).join('')}`;
const luminance = (rgb: Rgb) => {
  const [r, g, b] = rgb.map(channel => { const c = channel / 255; return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4; });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
export const contrast = (a: Rgb, b: Rgb) => { const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x); return (hi + 0.05) / (lo + 0.05); };
const mix = (a: Rgb, b: Rgb, weight: number): Rgb => [0, 1, 2].map(i => a[i] * (1 - weight) + b[i] * weight) as Rgb;

/** Acerca el color al blanco o al negro (sin cambiar su tono) hasta lograr contraste con la superficie. */
const legibleOn = (color: Rgb, surface: Rgb): Rgb => {
  if (contrast(color, surface) >= MIN_CONTRAST) return color;
  const target: Rgb = luminance(surface) > 0.5 ? [0, 0, 0] : [255, 255, 255];
  for (let step = 1; step <= 20; step++) { const candidate = mix(color, target, step / 20); if (contrast(candidate, surface) >= MIN_CONTRAST) return candidate; }
  return target;
};
/** Texto claro u oscuro sobre un fondo de color, el de mayor contraste. */
const textOn = (background: Rgb): Rgb => contrast(LIGHT_TEXT, background) >= contrast(DARK_TEXT, background) ? LIGHT_TEXT : DARK_TEXT;

const palette = (primary: Rgb, secondary: Rgb, surface: Rgb, dark: boolean) => {
  const accent = legibleOn(primary, surface);
  const band = dark ? mix(surface, secondary, 0.22) : secondary;
  return {
    accent: toHex(accent),
    accentHover: toHex(mix(accent, dark ? [255, 255, 255] : [0, 0, 0], 0.14)),
    onAccent: toHex(textOn(accent)),
    accentSoft: toHex(mix(surface, accent, dark ? 0.2 : 0.12)),
    focusRing: toHex(mix(surface, accent, 0.35)),
    band: toHex(band),
    onBand: toHex(textOn(band)),
    bandEdge: toHex(legibleOn(primary, band)),
  };
};

/** Variables CSS (claro y oscuro) para el contenedor del portal; `null` si los colores no son válidos. */
export function clubThemeStyle(primaryColor: string, secondaryColor: string): CSSProperties | null {
  const primary = parse(primaryColor); const secondary = parse(secondaryColor);
  if (!primary || !secondary) return null;
  const light = palette(primary, secondary, LIGHT_SURFACE, false);
  const dark = palette(primary, secondary, DARK_SURFACE, true);
  const kebab = (key: string) => key.replace(/[A-Z]/g, letter => `-${letter.toLowerCase()}`);
  const vars: Record<string, string> = {};
  for (const [key, value] of Object.entries(light)) vars[`--club-${kebab(key)}-l`] = value;
  for (const [key, value] of Object.entries(dark)) vars[`--club-${kebab(key)}-d`] = value;
  return vars as CSSProperties;
}
