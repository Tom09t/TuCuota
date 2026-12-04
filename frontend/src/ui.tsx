import { ReactNode, useEffect, useId, useRef, useState } from 'react';

export type Tone = 'success' | 'warning' | 'danger' | 'info' | 'neutral';

/** Estado con texto siempre visible: el color sólo acompaña (ADR-0014). */
export function Badge({ tone = 'neutral', children }: { tone?: Tone; children: ReactNode }) {
  return <span className={`badge badge-${tone}`}>{children}</span>;
}

export type TabItem = { id: string; label: string; count?: number; content: ReactNode };

/** Pestañas accesibles (patrón WAI-ARIA): flechas para moverse, sólo la pestaña activa en el orden de tabulación. */
export function Tabs({ label, items, initial }: { label: string; items: TabItem[]; initial?: string }) {
  const visible = items.filter(item => item.content !== null && item.content !== false);
  const [selected, setSelected] = useState(initial ?? visible[0]?.id ?? '');
  const baseId = useId();
  const active = visible.find(item => item.id === selected) ?? visible[0];
  if (!active) return null;
  const move = (offset: number) => {
    const index = visible.indexOf(active);
    const next = visible[(index + offset + visible.length) % visible.length];
    setSelected(next.id);
    document.getElementById(`${baseId}-tab-${next.id}`)?.focus();
  };
  return <div className="tabs">
    <div role="tablist" aria-label={label} className="tablist" onKeyDown={event => {
      if (event.key === 'ArrowRight') { event.preventDefault(); move(1); }
      if (event.key === 'ArrowLeft') { event.preventDefault(); move(-1); }
    }}>
      {visible.map(item => <button key={item.id} type="button" role="tab" id={`${baseId}-tab-${item.id}`} aria-controls={`${baseId}-panel`}
        aria-selected={item.id === active.id} tabIndex={item.id === active.id ? 0 : -1} onClick={() => setSelected(item.id)}>
        {item.label}{item.count ? <span className="tab-count">{item.count}</span> : null}</button>)}
    </div>
    <div role="tabpanel" id={`${baseId}-panel`} aria-labelledby={`${baseId}-tab-${active.id}`} className="tabpanel">{active.content}</div>
  </div>;
}

/** Indicador numérico del tablero. */
export function Kpi({ label, value, note }: { label: string; value: ReactNode; note?: ReactNode }) {
  return <div className="kpi"><span className="kpi-label">{label}</span><span className="kpi-value">{value}</span>{note && <span className="kpi-note">{note}</span>}</div>;
}

/** Paginado en el cliente para listas largas (p. ej. cuotas emitidas). */
export function usePaged<T>(items: T[], size = 20) {
  const [page, setPage] = useState(0);
  const pages = Math.max(1, Math.ceil(items.length / size));
  const current = Math.min(page, pages - 1);
  return { items: items.slice(current * size, current * size + size), page: current, pages, total: items.length, size, setPage };
}

export function Pager({ page, pages, total, size, setPage, always }: { page: number; pages: number; total: number; size: number; setPage: (page: number) => void; always?: boolean }) {
  if (total <= size && !always) return null;
  if (total === 0) return null;
  return <nav className="pager" aria-label="Paginado">
    <span>{page * size + 1}–{Math.min(total, (page + 1) * size)} de {total}</span>
    <button type="button" className="secondary" disabled={page === 0} onClick={() => setPage(page - 1)}>Anterior</button>
    <span aria-live="polite">Página {page + 1} de {pages}</span>
    <button type="button" className="secondary" disabled={page >= pages - 1} onClick={() => setPage(page + 1)}>Siguiente</button>
  </nav>;
}

/** CON-027: advertencia antes de toda acción destructiva. Diálogo modal accesible (no usa window.confirm). */
export type ConfirmOptions = { title: string; message: string; confirmLabel?: string };
type PendingConfirm = ConfirmOptions & { resolve: (accepted: boolean) => void };
let showConfirm: ((pending: PendingConfirm) => void) | null = null;

export function confirmAction(options: ConfirmOptions): Promise<boolean> {
  return new Promise(resolve => { if (showConfirm) showConfirm({ ...options, resolve }); else resolve(false); });
}

export function ConfirmHost() {
  const [pending, setPending] = useState<PendingConfirm | null>(null);
  const dialog = useRef<HTMLDialogElement>(null); const titleId = useId(); const messageId = useId();
  useEffect(() => { showConfirm = setPending; return () => { showConfirm = null; }; }, []);
  useEffect(() => { if (pending && dialog.current && !dialog.current.open) dialog.current.showModal(); }, [pending]);
  const close = (accepted: boolean) => { pending?.resolve(accepted); dialog.current?.close(); setPending(null); };
  return <dialog ref={dialog} className="confirm-dialog" aria-labelledby={titleId} aria-describedby={messageId} onCancel={event => { event.preventDefault(); close(false); }}>
    {pending && <><h2 id={titleId}><span aria-hidden="true">⚠ </span>{pending.title}</h2><p id={messageId}>{pending.message}</p>
      <div className="dialog-actions"><button type="button" className="secondary" autoFocus onClick={() => close(false)}>Cancelar</button><button type="button" className="danger-solid" onClick={() => close(true)}>{pending.confirmLabel ?? 'Confirmar'}</button></div></>}
  </dialog>;
}
