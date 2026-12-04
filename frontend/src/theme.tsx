import { useEffect, useState } from 'react';

export type ThemePreference = 'light' | 'dark' | 'system';

const storageKey = 'tucuota.theme';
const labels: Record<ThemePreference, string> = { light: 'Claro', dark: 'Oscuro', system: 'Sistema' };

/** Lee la preferencia guardada en este navegador. Sin almacenamiento disponible, sigue al sistema. */
export function readThemePreference(): ThemePreference {
  try {
    const stored = localStorage.getItem(storageKey);
    return stored === 'light' || stored === 'dark' ? stored : 'system';
  } catch {
    return 'system';
  }
}

/** Aplica la preferencia: claro u oscuro fijan `data-theme`; "sistema" lo quita y manda `prefers-color-scheme`. */
export function applyThemePreference(preference: ThemePreference) {
  const root = document.documentElement;
  if (preference === 'system') root.removeAttribute('data-theme');
  else root.setAttribute('data-theme', preference);
}

function storeThemePreference(preference: ThemePreference) {
  try {
    if (preference === 'system') localStorage.removeItem(storageKey);
    else localStorage.setItem(storageKey, preference);
  } catch {
    // Navegación privada o almacenamiento bloqueado: el tema vale sólo para esta visita.
  }
}

export function ThemeSwitcher({ className = '' }: { className?: string }) {
  const [preference, setPreference] = useState<ThemePreference>(readThemePreference);
  useEffect(() => { applyThemePreference(preference); storeThemePreference(preference); }, [preference]);
  return <div className={`theme-block ${className}`.trim()}>
    <span id="theme-label">Tema</span>
    <div className="theme-switcher" role="group" aria-labelledby="theme-label">
      {(Object.keys(labels) as ThemePreference[]).map(option =>
        <button key={option} type="button" aria-pressed={preference === option} onClick={() => setPreference(option)}>{labels[option]}</button>)}
    </div>
  </div>;
}
