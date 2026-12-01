import { FormEvent, StrictMode, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider, useMutation, useQuery } from '@tanstack/react-query';
import { createAdministrativeSession, createClub, createFirstDelegate, createTenantDelegate, deactivateClub, deactivateTenantDelegate, deleteAdministrativeSession, getAdministrativeSession, getAntiforgeryToken, listClubs, listTenantDelegates, reactivateClub } from './api/generated';
import './styles.css';

const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
const credentials: RequestInit = { credentials: 'include' };
async function csrfHeaders() { const token = await getAntiforgeryToken('', credentials); return { [token.headerName]: token.token }; }

function App() {
  const [email, setEmail] = useState(''); const [password, setPassword] = useState(''); const [clubSlug, setClubSlug] = useState('');
  const [name, setName] = useState(''); const [slug, setSlug] = useState('');
  const [clubStatusReason, setClubStatusReason] = useState('');
  const [delegateClub, setDelegateClub] = useState(''); const [delegateEmail, setDelegateEmail] = useState(''); const [delegatePassword, setDelegatePassword] = useState('');
  const [newDelegateEmail, setNewDelegateEmail] = useState(''); const [newDelegatePassword, setNewDelegatePassword] = useState(''); const [deactivationReason, setDeactivationReason] = useState('');
  const session = useQuery({ queryKey: ['session'], queryFn: () => getAdministrativeSession('', credentials) });
  const isSuperadministrator = session.data?.role === 'Superadministrator';
  const clubs = useQuery({ queryKey: ['clubs'], queryFn: () => listClubs('', credentials), enabled: session.isSuccess && isSuperadministrator });
  const delegates = useQuery({ queryKey: ['delegates'], queryFn: () => listTenantDelegates('', credentials), enabled: session.isSuccess && !isSuperadministrator });
  const login = useMutation({ mutationFn: async () => createAdministrativeSession({ email, password, clubSlug: clubSlug || null }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['session'] }) });
  const logout = useMutation({ mutationFn: async () => deleteAdministrativeSession('', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { queryClient.clear(); location.reload(); } });
  const addClub = useMutation({ mutationFn: async () => createClub({ name, slug }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setName(''); setSlug(''); queryClient.invalidateQueries({ queryKey: ['clubs'] }); } });
  const changeClubStatus = useMutation({ mutationFn: async ({ id, active }: { id: string; active: boolean }) => active ? deactivateClub(id, { reason: clubStatusReason }, '', { ...credentials, headers: await csrfHeaders() }) : reactivateClub(id, { reason: clubStatusReason }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setClubStatusReason(''); queryClient.invalidateQueries({ queryKey: ['clubs'] }); } });
  const addDelegate = useMutation({ mutationFn: async () => createFirstDelegate(delegateClub, { email: delegateEmail, password: delegatePassword }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setDelegateEmail(''); setDelegatePassword(''); } });
  const addTenantDelegate = useMutation({ mutationFn: async () => createTenantDelegate({ email: newDelegateEmail, password: newDelegatePassword }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setNewDelegateEmail(''); setNewDelegatePassword(''); queryClient.invalidateQueries({ queryKey: ['delegates'] }); } });
  const deactivateDelegate = useMutation({ mutationFn: async (accountId: string) => deactivateTenantDelegate(accountId, { reason: deactivationReason }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setDeactivationReason(''); queryClient.invalidateQueries({ queryKey: ['delegates'] }); } });
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };

  return <main><header><p className="eyebrow">R2 · Acceso tenant-aware</p><h1>Sistema Tu Cuota</h1><p>Administración segura por club.</p></header>
    {!session.isSuccess ? <section aria-labelledby="login-title"><h2 id="login-title">Iniciar sesión</h2><form onSubmit={submit(() => login.mutate())}>
      <label>Club <span className="hint">Dejar vacío para superadministración</span><input autoComplete="organization" value={clubSlug} onChange={event => setClubSlug(event.target.value.toLowerCase())} placeholder="slug-del-club" /></label>
      <label>Correo<input type="email" autoComplete="username" required value={email} onChange={event => setEmail(event.target.value)} /></label>
      <label>Contraseña<input type="password" autoComplete="current-password" required value={password} onChange={event => setPassword(event.target.value)} /></label>
      <button disabled={login.isPending}>Ingresar</button></form>{(login.isError || session.isError) && <p role="alert">No fue posible autenticar la cuenta.</p>}</section> : <>
      <div className="session"><span>{session.data.email} · {session.data.role}{session.data.clubSlug ? ` · /${session.data.clubSlug}` : ''}</span><button className="secondary" onClick={() => logout.mutate()}>Cerrar sesión</button></div>
      {isSuperadministrator ? <><section aria-labelledby="club-title"><h2 id="club-title">Clubes</h2><form onSubmit={submit(() => addClub.mutate())} className="club-form">
        <label>Nombre<input required minLength={2} maxLength={200} value={name} onChange={event => setName(event.target.value)} /></label><label>Slug<input required pattern="[a-z0-9-]+" minLength={2} maxLength={100} value={slug} onChange={event => setSlug(event.target.value.toLowerCase())} /></label><button disabled={addClub.isPending}>Crear club</button></form>
        {addClub.isError && <p role="alert">No fue posible crear el club. Verificá el slug.</p>}<label>Motivo para cambiar el estado<input minLength={3} maxLength={500} value={clubStatusReason} onChange={event => setClubStatusReason(event.target.value)} /></label><ul>{clubs.data?.map(club => <li key={club.id}><div><strong>{club.name}</strong><span>/{club.slug} · {club.isActive ? 'Activo' : 'Inactivo'}</span></div><button className={club.isActive ? 'danger' : 'secondary'} disabled={changeClubStatus.isPending || clubStatusReason.length < 3} onClick={() => changeClubStatus.mutate({ id: club.id, active: club.isActive })}>{club.isActive ? 'Inactivar' : 'Reactivar'}</button></li>)}</ul>{changeClubStatus.isError && <p role="alert">No fue posible cambiar el estado del club.</p>}</section>
        <section aria-labelledby="delegate-title"><h2 id="delegate-title">Primer delegado</h2><form onSubmit={submit(() => addDelegate.mutate())}>
          <label>Club<select required value={delegateClub} onChange={event => setDelegateClub(event.target.value)}><option value="">Seleccionar</option>{clubs.data?.map(club => <option value={club.id} key={club.id}>{club.name}</option>)}</select></label>
          <label>Correo<input type="email" required value={delegateEmail} onChange={event => setDelegateEmail(event.target.value)} /></label><label>Contraseña temporal<input type="password" required minLength={12} value={delegatePassword} onChange={event => setDelegatePassword(event.target.value)} /></label><button disabled={addDelegate.isPending}>Crear primer delegado</button>
        </form>{addDelegate.isSuccess && <p role="status">Delegado creado.</p>}{addDelegate.isError && <p role="alert">No fue posible crear el delegado; el club puede ya tener uno.</p>}</section></>
        : <><section aria-labelledby="tenant-create-title"><h2 id="tenant-create-title">Agregar delegado</h2><form onSubmit={submit(() => addTenantDelegate.mutate())}>
          <label>Correo<input type="email" required value={newDelegateEmail} onChange={event => setNewDelegateEmail(event.target.value)} /></label><label>Contraseña temporal<input type="password" required minLength={12} value={newDelegatePassword} onChange={event => setNewDelegatePassword(event.target.value)} /></label><button disabled={addTenantDelegate.isPending}>Agregar delegado</button>
        </form>{addTenantDelegate.isError && <p role="alert">No fue posible agregar el delegado.</p>}</section>
        <section aria-labelledby="tenant-title"><h2 id="tenant-title">Delegados de {session.data.clubSlug}</h2><label>Motivo para la baja<input required minLength={3} maxLength={500} value={deactivationReason} onChange={event => setDeactivationReason(event.target.value)} /></label><ul>{delegates.data?.map(delegate => <li key={delegate.id}><div><strong>{delegate.email}</strong><span>{delegate.isActive ? 'Activo' : 'Inactivo'}</span></div>{delegate.isActive && <button className="danger" disabled={deactivateDelegate.isPending || deactivationReason.length < 3} onClick={() => deactivateDelegate.mutate(delegate.id)}>Desactivar</button>}</li>)}</ul>{deactivateDelegate.isError && <p role="alert">No se puede desactivar al último delegado activo.</p>}{delegates.isError && <p role="alert">No fue posible consultar los delegados del club.</p>}</section></>}
    </>}<p className="scope">Sin datos reales, Producción ni operaciones financieras.</p></main>;
}
createRoot(document.getElementById('root')!).render(<StrictMode><QueryClientProvider client={queryClient}><App /></QueryClientProvider></StrictMode>);
