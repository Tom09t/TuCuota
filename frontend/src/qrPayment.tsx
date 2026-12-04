import { FormEvent, useEffect, useMemo, useState } from 'react';
import qrcode from 'qrcode-generator';
import { useMutation, useQuery } from '@tanstack/react-query';
import type { ConfigureQrRequest, GatewayConnectionResponse, OnlineCheckoutResponse } from './api/generated';

/** Dibuja el contenido como QR en SVG, módulo por módulo (sin insertar HTML). Margen de 4 módulos, como pide el estándar. */
export function QrCode({ value, label }: { value: string; label: string }) {
  const { size, path } = useMemo(() => {
    const code = qrcode(0, 'M');
    code.addData(value, 'Byte');
    code.make();
    const count = code.getModuleCount();
    let d = '';
    for (let row = 0; row < count; row++)
      for (let col = 0; col < count; col++)
        if (code.isDark(row, col)) d += `M${col + 4} ${row + 4}h1v1h-1z`;
    return { size: count + 8, path: d };
  }, [value]);
  return <svg className="qr-code" role="img" aria-label={label} viewBox={`0 0 ${size} ${size}`} shapeRendering="crispEdges">
    <rect width={size} height={size} fill="#fff" /><path d={path} fill="#000" />
  </svg>;
}

const minutesLeft = (expiresAt: string) => Math.max(0, Math.ceil((new Date(expiresAt).getTime() - Date.now()) / 60_000));

/**
 * Pago con QR en el portal: muestra el código mientras el pago está en curso y consulta el estado cada 4 segundos.
 * Se paga con cualquier billetera compatible (Mercado Pago, MODO, apps bancarias). Cerrar la pantalla no cancela el pago.
 */
export function QrPaymentPanel({ checkoutId, load, money, onFinished, onClose }: {
  checkoutId: string; load: (id: string) => Promise<OnlineCheckoutResponse>; money: (value: number) => string;
  onFinished: () => void; onClose: () => void;
}) {
  const checkout = useQuery({ queryKey: ['portal-qr-checkout', checkoutId], queryFn: () => load(checkoutId),
    refetchInterval: query => query.state.data?.status === 'Pending' || query.state.data?.status === 'Created' ? 4000 : false });
  const [, tick] = useState(0);
  useEffect(() => { const timer = setInterval(() => tick(x => x + 1), 30_000); return () => clearInterval(timer); }, []);
  const data = checkout.data;
  const finished = !!data && data.status !== 'Pending' && data.status !== 'Created';
  // Sólo al pasar a un estado final: refresca cuotas e historial una vez.
  useEffect(() => { if (finished) onFinished(); }, [finished]); // eslint-disable-line react-hooks/exhaustive-deps
  return <section aria-labelledby="qr-title" className="result qr-panel"><h2 id="qr-title">Pagar con QR</h2>
    {checkout.isError && <p role="alert">No fue posible consultar el pago. Cerrar esta pantalla no lo cancela.</p>}
    {data?.status === 'Pending' && data.qrData && <>
      <p>Escaneá el código con la app de Mercado Pago, MODO o la de tu banco. Total <strong>{money(data.total)} ARS</strong> (incluye el cargo de servicio).</p>
      <QrCode value={data.qrData} label={`Código QR para pagar ${money(data.total)}`} />
      <p className="hint" role="status">Esperando el pago · vence en {minutesLeft(data.expiresAt)} minutos. Esta pantalla se actualiza sola.</p>
      {data.redirectUrl && <p className="hint">Entorno de prueba: <a href={data.redirectUrl}>abrir la billetera simulada</a> para pagar este QR.</p>}
    </>}
    {data?.status === 'Approved' && <p role="status">Pago aprobado. Las cuotas quedaron pagadas.</p>}
    {finished && data?.status !== 'Approved' && <p role="status">El pago con QR no se completó. Las cuotas siguen pendientes y podés intentar de nuevo.</p>}
    <button type="button" className="secondary" onClick={onClose}>{finished ? 'Cerrar' : 'Ocultar el QR'}</button>
  </section>;
}

const qrErrors: Record<string, string> = {
  qr_rejected_by_gateway: 'Mercado Pago rechazó el alta. Revisá que la cuenta vinculada siga autorizada.',
  gateway_unavailable: 'Mercado Pago no respondió. No se hizo ningún cambio; probá en unos minutos.',
};

/**
 * Alta de la caja para cobrar con QR en la cuenta vinculada. Mercado Pago pide el domicilio real del lugar donde se cobra.
 * Repetirla actualiza el domicilio sin crear otra caja.
 */
export function QrSetup({ active, defaultName, configure, onSaved }: {
  active: GatewayConnectionResponse; defaultName: string;
  configure: (body: ConfigureQrRequest) => Promise<Response>; onSaved: () => void;
}) {
  const [form, setForm] = useState({ name: defaultName, streetName: '', streetNumber: '', cityName: '', stateName: '' });
  const [open, setOpen] = useState(!active.qrEnabled);
  const save = useMutation({ mutationFn: async () => {
    const response = await configure(form);
    if (!response.ok) {
      const body = await response.json().catch(() => null) as { code?: string } | null;
      throw new Error(body?.code ?? `http_${response.status}`);
    }
  }, onSuccess: () => { setOpen(false); onSaved(); } });
  const field = (key: keyof typeof form, label: string, max: number, extra?: { inputMode?: 'numeric' }) =>
    <label>{label}<input required maxLength={max} value={form[key]} inputMode={extra?.inputMode} onChange={event => setForm({ ...form, [key]: event.target.value })} /></label>;
  const submit = (event: FormEvent) => { event.preventDefault(); save.mutate(); };
  return <><h3>Pago con QR</h3>
    {active.qrEnabled
      ? <p>Habilitado · {active.qrAddress}{active.qrConfiguredAt ? ` · desde ${new Date(active.qrConfiguredAt).toLocaleDateString('es-AR')}` : ''}. Los responsables ven la opción “Pagar con QR” en el portal.</p>
      : <p>Con QR, los responsables pagan escaneando un código con Mercado Pago, MODO o la app de su banco. Mismo cargo de servicio; cada QR sirve para un solo pago y vence en 60 minutos.</p>}
    {!open ? <button type="button" className="secondary" onClick={() => setOpen(true)}>Cambiar domicilio</button>
      : <form onSubmit={submit}><p className="hint">Mercado Pago pide el domicilio real donde cobra la disciplina, por ejemplo la sede del club.</p>
        {field('name', 'Nombre de la sucursal', 60)}{field('streetName', 'Calle', 100)}{field('streetNumber', 'Altura', 10, { inputMode: 'numeric' })}
        {field('cityName', 'Localidad', 60)}{field('stateName', 'Provincia', 60)}
        <div className="actions"><button disabled={save.isPending}>{active.qrEnabled ? 'Guardar domicilio' : 'Habilitar pago con QR'}</button>
          {active.qrEnabled && <button type="button" className="secondary" onClick={() => setOpen(false)}>Cancelar</button>}</div></form>}
    {save.isError && <p role="alert">{qrErrors[save.error.message] ?? 'No fue posible habilitar el QR. Revisá el domicilio.'}</p>}
  </>;
}
