import { FormEvent, StrictMode, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider, useMutation, useQuery } from '@tanstack/react-query';
import { createAdministrativeSession, createClub, deleteAdministrativeSession, getAdministrativeSession, getAntiforgeryToken, listClubs } from './api/generated';
import './styles.css';

const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
const credentials: RequestInit = { credentials: 'include' };
async function csrfHeaders() { const token = await getAntiforgeryToken('', credentials); return { [token.headerName]: token.token }; }

function App() {
  const [email, setEmail] = useState(''); const [password, setPassword] = useState('');
  const [name, setName] = useState(''); const [slug, setSlug] = useState('');
  const session = useQuery({ queryKey: ['session'], queryFn: () => getAdministrativeSession('', credentials) });
  const clubs = useQuery({ queryKey: ['clubs'], queryFn: () => listClubs('', credentials), enabled: session.isSuccess });
  const login = useMutation({ mutationFn: async () => createAdministrativeSession({ email, password }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['session'] }) });
  const logout = useMutation({ mutationFn: async () => deleteAdministrativeSession('', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { queryClient.clear(); location.reload(); } });
  const addClub = useMutation({ mutationFn: async () => createClub({ name, slug }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setName(''); setSlug(''); queryClient.invalidateQueries({ queryKey: ['clubs'] }); } });
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };

  return <main><header><p className="eyebrow">R2 · Acceso y clubes</p><h1>Sistema Tu Cuota</h1><p>Administración global no productiva.</p></header>
    {!session.isSuccess ? <section aria-labelledby="login-title"><h2 id="login-title">Iniciar sesión</h2>
      <form onSubmit={submit(() => login.mutate())}>
        <label>Correo<input type="email" autoComplete="username" required value={email} onChange={event => setEmail(event.target.value)} /></label>
        <label>Contraseña<input type="password" autoComplete="current-password" required value={password} onChange={event => setPassword(event.target.value)} /></label>
        <button disabled={login.isPending}>Ingresar</button>
      </form>{(login.isError || session.isError) && <p role="alert">No fue posible autenticar la cuenta.</p>}</section> : <>
      <div className="session"><span>{session.data.email}</span><button className="secondary" onClick={() => logout.mutate()}>Cerrar sesión</button></div>
      <section aria-labelledby="club-title"><h2 id="club-title">Clubes</h2><form onSubmit={submit(() => addClub.mutate())} className="club-form">
        <label>Nombre<input required minLength={2} maxLength={200} value={name} onChange={event => setName(event.target.value)} /></label>
        <label>Slug<input required pattern="[a-z0-9-]+" minLength={2} maxLength={100} value={slug} onChange={event => setSlug(event.target.value.toLowerCase())} /></label>
        <button disabled={addClub.isPending}>Crear club</button></form>
        {addClub.isError && <p role="alert">No fue posible crear el club. Verificá el slug.</p>}{clubs.isError && <p role="alert">No fue posible consultar los clubes.</p>}
        <ul>{clubs.data?.map(club => <li key={club.id}><strong>{club.name}</strong><span>/{club.slug}</span></li>)}</ul>
      </section></>}
    <p className="scope">Sin datos reales, Producción ni operaciones financieras.</p></main>;
}
createRoot(document.getElementById('root')!).render(<StrictMode><QueryClientProvider client={queryClient}><App /></QueryClientProvider></StrictMode>);
