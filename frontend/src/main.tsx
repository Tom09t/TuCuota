import { FormEvent, Fragment, StrictMode, useEffect, useMemo, useState } from 'react';
import { Badge, ConfirmHost, confirmAction, Kpi, Pager, Tabs, usePaged } from './ui';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider, useMutation, useQuery } from '@tanstack/react-query';
import { cancelCommercialContractVersion, ClubResponse, confirmCommercialContractVersion, createCommercialContract, listCommercialAlerts, listCommercialContracts, startCommercialContractRenewal } from './api/generated';
import { assignEnrollmentBenefit, BenefitResponse, createScholarshipType, listEnrollmentBenefits, listFeeAmountsDue, listLateChargePolicyVersions, listScholarshipTypes, replaceEnrollmentBenefit, updateLateChargePolicy } from './api/generated';
import { changePlayerEnrollmentCategory, confirmSportsImport, createAdministrativeSession, createClub, createDisciplineAdministratorAsAdministrator, createFirstDelegate, createFirstDisciplineAdministrator, createPlayerEnrollment, createSportsCategory, createTenantDelegate, createTenantDiscipline, deactivateClub, deactivateDisciplineAdministratorAsAdministrator, deactivateTenantDelegate, deleteAdministrativeSession, getAdministrativeSession, getAntiforgeryToken, getBillingConfiguration, getCurrentDiscipline, getSportsImportBatch, getTenantClubIdentity, uploadTenantClubLogo, removeTenantClubLogo, listCategoryPrices, listClubDisciplines, listClubs, listDisciplineAdministrators, listFeeGenerationRuns, listFees, listPlayerEnrollments, listSportsCategories, listSportsImportBatches, listTenantDelegates, listTenantDisciplines, previewSportsImport, reactivateClub, requestPasswordRecovery, resetPassword, SportsImportBatchResponse, updateBillingConfiguration, updateCategoryPrice, updatePlayerEnrollmentStatus, updatePlayerProfile, updateSportsCategoryStatus, updateSportsImportRowExclusion, updateTenantClubIdentity } from './api/generated';
import { confirmFeeRegularization, decideCommercialSettlement, FeeRegularizationResponse, listCommercialSettlements, listFeeRegularizations, listOwnCommercialSettlements, prepareFeeRegularization, reactivateCommercialResponsible, recordCommercialSettlementExternalPayment, reviewFeeRegularizationItem, SettlementResponse, suspendCommercialResponsible } from './api/generated';
import { FeeAmountDueResponse, FinancialDashboardResponse, listPayments, registerExternalPayment, reverseExternalPayment } from './api/generated';
import type { ClubIdentityResponse, ClubAdministratorResponse, PlayerEnrollmentResponse, CreateClubDisciplineRequest, DashboardTotalsResponse, LoginChoice } from './api/generated';
import { addClubAdministrator, deactivateClubAdministrator, listAllAdministrators, reactivateClubAdministrator, resetClubAdministratorPassword } from './api/generated';
import { deletePlayerEnrollment, updateGuardianLink } from './api/generated';
import { createGuardianLink, endGuardianPortalSession, listGuardianNotificationPreferences, updateGuardianNotificationPreference, getGuardianPortalAntiforgeryToken, getGuardianPortalSession, getPublicClubIdentity, listGuardianLinks, listGuardianPortalFees, previewGuardianPortalPayment, requestGuardianPortalCode, revokeGuardianLink, startGuardianPortalAccess, verifyGuardianPortalCode } from './api/generated';
import type { PortalAccessStartResponse, PortalCodeResponse, PortalPaymentPreviewResponse } from './api/generated';
import { createGuardianPortalCheckout, getGuardianPortalCheckout, listGuardianPortalCheckouts } from './api/generated';
import type { OnlineCheckoutResponse, OnlineNetEstimateResponse, PortalReceiptResponse } from './api/generated';
import { listGuardianPortalReceipts } from './api/generated';
import { getGatewayConnection, getGatewayProvider, revokeGatewayConnection, setGatewayProvider, startGatewayConnection, verifyGatewayConnection } from './api/generated';
import type { GatewayProviderSettingResponse } from './api/generated';
import { createEvidenceAccess, createEvidenceAccessAsSuperadministrator, getEvidenceRetention, listAllUncertainPayments, listUncertainPayments, resolveUncertainPaymentAsUnpaid, setEvidenceRetention } from './api/generated';
import type { FinancialEvidenceResponse, UncertainPaymentResponse } from './api/generated';
import type { GatewayConnectionResponse } from './api/generated';
import { createResolutionType, getReconciliationSettings, listActiveResolutionTypes, listClubReconciliationDifferences, listClubReconciliationRuns, listInternalNotifications, listReconciliationDifferences, listReconciliationRuns, listResolutionTypes, listSettlements, reopenDifference, resolveDifference, setReconciliationSettings, startDifferenceReview, startReconciliationRun, startReconciliationRunAsSuperadministrator, updateResolutionType } from './api/generated';
import type { InternalNotificationResponse, ReconciliationDifferenceResponse, ReconciliationRunResponse, StartReconciliationRunRequest } from './api/generated';
import '@fontsource-variable/inter/wght.css';
import './styles.css';
import { applyThemePreference, readThemePreference, ThemeSwitcher } from './theme';
import { clubThemeStyle } from './clubTheme';

applyThemePreference(readThemePreference());

const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
const credentials: RequestInit = { credentials: 'include' };
async function csrfHeaders() { const token = await getAntiforgeryToken('', credentials); return { [token.headerName]: token.token }; }

const registryTitles: Record<string, string> = { categorias: 'Categorías', importacion: 'Importación Excel' };

function SportsRegistry({ canWrite, part }: { canWrite: boolean; part: 'categorias' | 'importacion' }) {
  const [categoryName, setCategoryName] = useState('');
  const [importFile, setImportFile] = useState<File | null>(null); const [importPreview, setImportPreview] = useState<SportsImportBatchResponse | null>(null);
  const categories = useQuery({ queryKey: ['sports-categories'], queryFn: () => listSportsCategories('', credentials), enabled: part === 'categorias' });
  const importBatches = useQuery({ queryKey: ['sports-imports'], queryFn: () => listSportsImportBatches('', credentials), enabled: part === 'importacion' });
  const addCategory = useMutation({ mutationFn: async () => createSportsCategory({ name: categoryName }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setCategoryName(''); queryClient.invalidateQueries({ queryKey: ['sports-categories'] }); } });
  const changeCategoryStatus = useMutation({ mutationFn: async ({ id, isActive }: { id: string; isActive: boolean }) => updateSportsCategoryStatus(id, { isActive }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['sports-categories'] }) });
  const previewImport = useMutation({ mutationFn: async () => previewSportsImport(importFile!, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: data => { setImportPreview(data); queryClient.invalidateQueries({ queryKey: ['sports-imports'] }); } });
  const loadImport = useMutation({ mutationFn: (id: string) => getSportsImportBatch(id, '', credentials), onSuccess: setImportPreview });
  const changeImportExclusion = useMutation({ mutationFn: async ({ rowNumber, isExcluded }: { rowNumber: number; isExcluded: boolean }) => updateSportsImportRowExclusion(importPreview!.id, rowNumber, { isExcluded }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: data => { setImportPreview(data); queryClient.invalidateQueries({ queryKey: ['sports-imports'] }); } });
  const confirmImport = useMutation({ mutationFn: async () => confirmSportsImport(importPreview!.id, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: data => { setImportPreview(data); queryClient.invalidateQueries({ queryKey: ['sports-imports'] }); queryClient.invalidateQueries({ queryKey: ['player-enrollments'] }); } });
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };
  const show = (name: string) => part === name;
  return <section aria-labelledby="registry-title"><h2 id="registry-title">{registryTitles[part]}</h2>
    {canWrite && show('categorias') && <><h3>Nueva categoría</h3><form onSubmit={submit(() => addCategory.mutate())}><label>Nombre<input required maxLength={200} value={categoryName} onChange={event => setCategoryName(event.target.value)} /></label><button disabled={addCategory.isPending}>Crear categoría</button></form></>}
    {show('categorias') && <><h3>Categorías</h3><ul>{categories.data?.map(item => <li key={item.id}><div><strong>{item.name}</strong><span>{item.isActive ? 'Activa' : 'Inactiva'}</span></div>{canWrite && <button className="secondary" onClick={async () => { if (!item.isActive || await confirmAction({ title: `¿Inactivar la categoría ${item.name}?`, message: 'No se podrán inscribir jugadores nuevos en esta categoría. Los jugadores que ya están en ella no cambian.', confirmLabel: 'Inactivar' })) changeCategoryStatus.mutate({ id: item.id, isActive: !item.isActive }); }}>{item.isActive ? 'Inactivar' : 'Reactivar'}</button>}</li>)}</ul></>}
    {(addCategory.isError || changeCategoryStatus.isError) && <p role="alert">No fue posible guardar la categoría.</p>}
    {show('importacion') && <>{canWrite && <form onSubmit={submit(() => previewImport.mutate())}><h3>Previsualizar importación Excel</h3><label>Archivo .xlsx<input type="file" required accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" onChange={event => setImportFile(event.target.files?.[0] ?? null)} /></label><button disabled={!importFile || previewImport.isPending}>Validar archivo</button></form>}</>}
    {show('importacion') && <>{importPreview && <div><h3>Resultado de {importPreview.originalFileName}</h3><p>{importPreview.validRows} válidas · {importPreview.duplicateRows} duplicadas · {importPreview.errorRows} con error · {importPreview.status === 'confirmed' ? `${importPreview.importedRows} importadas` : 'pendiente de confirmación'}</p><ul>{importPreview.rows.map(row => <li key={row.rowNumber}><div><strong>Fila {row.rowNumber}: {row.classification}{row.isExcluded ? ' · excluida' : ''}</strong><span>{row.dni ?? 'DNI inválido'} · {row.categoryName ?? 'Sin categoría'}{row.errorCode ? ` · ${row.errorCode}` : ''}</span></div>{canWrite && importPreview.status !== 'confirmed' && row.classification !== 'duplicate' && <button className="secondary" onClick={() => changeImportExclusion.mutate({ rowNumber: row.rowNumber, isExcluded: !row.isExcluded })}>{row.isExcluded ? 'Restaurar' : 'Excluir'}</button>}</li>)}</ul>{canWrite && importPreview.status !== 'confirmed' && <button disabled={confirmImport.isPending || importPreview.rows.some(row => row.classification === 'error' && !row.isExcluded)} onClick={() => confirmImport.mutate()}>Confirmar importación</button>}</div>}</>}
    {show('importacion') && <><h3>Lotes revisables</h3><ul>{importBatches.data?.map(batch => <li key={batch.id}><div><strong>{batch.originalFileName}</strong><span>{batch.validRows} válidas · {batch.duplicateRows} duplicadas · {batch.errorRows} con error · {batch.status}</span></div><button className="secondary" onClick={() => loadImport.mutate(batch.id)}>Revisar</button></li>)}</ul></>}
    {(previewImport.isError || changeImportExclusion.isError || confirmImport.isError) && <p role="alert">No fue posible completar la importación. Excluí las filas con error y verificá que los datos sigan vigentes.</p>}
    {(categories.isError || importBatches.isError) && <p role="alert">No fue posible consultar el padrón.</p>}
  </section>;
}

type GuardianDraft = { key: number; fullName: string; email: string };
let guardianDraftKey = 0;
const newGuardianDraft = (): GuardianDraft => ({ key: ++guardianDraftKey, fullName: '', email: '' });

/** CON-026: alta de jugador en su propia pantalla, sin listado. Responsables opcionales; sin ellos, el correo del jugador es obligatorio. */
function EnrollmentScreen({ onBack }: { onBack: () => void }) {
  const [dni, setDni] = useState(''); const [firstName, setFirstName] = useState(''); const [lastName, setLastName] = useState('');
  const [categoryId, setCategoryId] = useState(''); const [email, setEmail] = useState(''); const [phone, setPhone] = useState(''); const [birthDate, setBirthDate] = useState('');
  const [hasGuardians, setHasGuardians] = useState(true); const [guardians, setGuardians] = useState<GuardianDraft[]>([newGuardianDraft()]);
  const [created, setCreated] = useState<string | null>(null);
  const categories = useQuery({ queryKey: ['sports-categories'], queryFn: () => listSportsCategories('', credentials) });
  const updateGuardian = (key: number, change: Partial<GuardianDraft>) => setGuardians(items => items.map(item => item.key === key ? { ...item, ...change } : item));
  const create = useMutation({
    mutationFn: async () => createPlayerEnrollment({ dni, firstName, lastName, categoryId, email: email || null, phone: phone || null, birthDate: birthDate || null,
      guardians: hasGuardians ? guardians.map(item => ({ fullName: item.fullName, email: item.email })) : [] }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: data => { setCreated(`${data.firstName} ${data.lastName}`); setDni(''); setFirstName(''); setLastName(''); setEmail(''); setPhone(''); setBirthDate(''); setGuardians([newGuardianDraft()]); queryClient.invalidateQueries({ queryKey: ['player-enrollments'] }); queryClient.invalidateQueries({ queryKey: ['guardian-links'] }); },
  });
  const submit = (event: FormEvent) => { event.preventDefault(); setCreated(null); create.mutate(); };
  return <section aria-labelledby="enroll-title">
    <div className="section-head"><h2 id="enroll-title">Inscribir jugador</h2><button type="button" className="secondary" onClick={onBack}>Volver al padrón</button></div>
    <form className="form-grid" onSubmit={submit}>
      <label>DNI<input required inputMode="numeric" value={dni} onChange={event => setDni(event.target.value)} /></label>
      <label>Nombre<input required maxLength={200} value={firstName} onChange={event => setFirstName(event.target.value)} /></label>
      <label>Apellido<input required maxLength={200} value={lastName} onChange={event => setLastName(event.target.value)} /></label>
      <label>Categoría<select required value={categoryId} onChange={event => setCategoryId(event.target.value)}><option value="">Seleccionar</option>{categories.data?.filter(item => item.isActive).map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>
      <label>Fecha de nacimiento<input type="date" value={birthDate} onChange={event => setBirthDate(event.target.value)} /></label>
      <label>Teléfono<input type="tel" maxLength={100} value={phone} onChange={event => setPhone(event.target.value)} /></label>
      <label>Correo del jugador{!hasGuardians && ' (obligatorio)'}<input type="email" maxLength={320} required={!hasGuardians} value={email} onChange={event => setEmail(event.target.value)} /></label>
      <fieldset className="guardians-fieldset"><legend>Responsables</legend>
        <label className="checkbox"><input type="checkbox" checked={hasGuardians} onChange={event => setHasGuardians(event.target.checked)} />Tiene responsables (madre, padre, tutor)</label>
        {hasGuardians ? <>{guardians.map((item, index) => <div key={item.key} className="guardian-row">
          <label>Nombre del responsable {index + 1}<input required maxLength={200} value={item.fullName} onChange={event => updateGuardian(item.key, { fullName: event.target.value })} /></label>
          <label>Correo<input type="email" required maxLength={320} value={item.email} onChange={event => updateGuardian(item.key, { email: event.target.value })} /></label>
          {guardians.length > 1 && <button type="button" className="secondary" onClick={() => setGuardians(items => items.filter(other => other.key !== item.key))}>Quitar</button>}
        </div>)}
          {guardians.length < 5 && <button type="button" className="link-button" onClick={() => setGuardians(items => [...items, newGuardianDraft()])}>+ Agregar otro responsable</button>}
          <p className="hint">Cada responsable entra al portal con el DNI del jugador y un código que le llega a su correo.</p></>
          : <p className="hint">Sin responsables, el jugador entra al portal con su DNI y un código que le llega a su propio correo.</p>}
      </fieldset>
      <button disabled={create.isPending}>Inscribir jugador</button>
    </form>
    {created && <p role="status">{created} quedó inscripto. Podés cargar otro jugador o volver al padrón.</p>}
    {create.isError && <p role="alert">No fue posible inscribir al jugador. Revisá los datos: si no tiene responsables, el correo del jugador es obligatorio, y el jugador no puede estar ya inscripto en esta disciplina.</p>}
    {categories.isError && <p role="alert">No fue posible consultar las categorías.</p>}
  </section>;
}

/** CON-027: responsables de un jugador. Agregar, editar (nombre o correo) y eliminar con advertencia. */
function GuardiansPanel({ enrollment, canWrite }: { enrollment: PlayerEnrollmentResponse; canWrite: boolean }) {
  const [guardianName, setGuardianName] = useState(''); const [guardianEmail, setGuardianEmail] = useState('');
  const [editing, setEditing] = useState<string | null>(null); const [editName, setEditName] = useState(''); const [editEmail, setEditEmail] = useState('');
  const allLinks = useQuery({ queryKey: ['guardian-links'], queryFn: () => listGuardianLinks('', credentials) });
  const active = (allLinks.data ?? []).filter(item => item.enrollmentId === enrollment.enrollmentId && !item.revokedAt);
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['guardian-links'] });
  const addLink = useMutation({ mutationFn: async () => createGuardianLink({ enrollmentId: enrollment.enrollmentId, guardianFullName: guardianName, guardianEmail }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setGuardianName(''); setGuardianEmail(''); refresh(); } });
  const edit = useMutation({ mutationFn: async (id: string) => updateGuardianLink(id, { guardianFullName: editName, guardianEmail: editEmail }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setEditing(null); refresh(); } });
  const remove = useMutation({ mutationFn: async (id: string) => revokeGuardianLink(id, { reason: 'Eliminado por el administrador' }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: refresh });
  const isSelf = (email: string) => !!enrollment.email && email.toLowerCase() === enrollment.email.toLowerCase();
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };
  const askRemove = async (id: string, name: string) => {
    const last = active.length === 1;
    if (await confirmAction({ title: `¿Eliminar a ${name}?`, message: `Vas a eliminar este responsable de ${enrollment.firstName} ${enrollment.lastName}. Deja de poder consultar y pagar sus cuotas.${last ? ' Es el último responsable: el jugador queda sin contacto para el portal hasta que agregues otro.' : ''}`, confirmLabel: 'Eliminar' })) remove.mutate(id);
  };
  return <div className="guardians-panel">
    {active.length > 0 ? <ul>{active.map(item => <li key={item.id}>{editing === item.id
      ? <form className="inline-edit" onSubmit={submit(() => edit.mutate(item.id))}><label>Nombre<input required maxLength={200} value={editName} onChange={event => setEditName(event.target.value)} /></label><label>Correo<input type="email" required maxLength={320} value={editEmail} onChange={event => setEditEmail(event.target.value)} /></label><button disabled={edit.isPending}>Guardar</button><button type="button" className="secondary" onClick={() => setEditing(null)}>Cancelar</button></form>
      : <><div><strong>{isSelf(item.guardianEmail) ? 'El propio jugador' : item.guardianFullName}</strong><span className="row-title">{item.guardianEmail} <Badge tone={item.guardianEmailVerified ? 'success' : 'warning'}>{item.guardianEmailVerified ? 'Correo verificado' : 'Sin verificar'}</Badge></span></div>
        {canWrite && <div className="row-actions"><button type="button" className="secondary" onClick={() => { setEditing(item.id); setEditName(item.guardianFullName); setEditEmail(item.guardianEmail); edit.reset(); }}>Editar</button><button type="button" className="danger" disabled={remove.isPending} onClick={() => askRemove(item.id, item.guardianFullName)}>Eliminar</button></div>}</>}</li>)}</ul>
      : <p className="hint">Sin responsables: el jugador no puede entrar al portal. {canWrite ? 'Agregá uno con su nombre y correo.' : ''}</p>}
    {canWrite && <form className="inline-edit" onSubmit={submit(() => addLink.mutate())}><label>Nombre del responsable<input required maxLength={200} value={guardianName} onChange={event => setGuardianName(event.target.value)} /></label><label>Correo<input type="email" required maxLength={320} value={guardianEmail} onChange={event => setGuardianEmail(event.target.value)} /></label><button disabled={addLink.isPending}>Agregar responsable</button></form>}
    {edit.isError && <p role="alert">No fue posible guardar el responsable. Revisá el correo o si ya está vinculado.</p>}
    {addLink.isError && <p role="alert">No fue posible agregar el responsable. Puede que ya esté vinculado.</p>}
    {remove.isError && <p role="alert">No fue posible eliminar el responsable.</p>}
    {allLinks.isError && <p role="alert">No fue posible consultar los responsables.</p>}
  </div>;
}

/** Ficha del jugador: disciplina arriba, datos y categoría (CON-027). */
function PlayerDetail({ enrollment, disciplineName, canWrite, onClose }: { enrollment: PlayerEnrollmentResponse; disciplineName?: string; canWrite: boolean; onClose: () => void }) {
  const [firstName, setFirstName] = useState(enrollment.firstName); const [lastName, setLastName] = useState(enrollment.lastName);
  const saveProfile = useMutation({ mutationFn: async () => updatePlayerProfile(enrollment.profileId, { firstName, lastName, email: enrollment.email, phone: enrollment.phone, birthDate: enrollment.birthDate }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['player-enrollments'] }) });
  const submit = (event: FormEvent) => { event.preventDefault(); saveProfile.mutate(); };
  return <section className="player-detail" aria-labelledby="player-detail-title">
    <div className="section-head"><div><p className="eyebrow">{disciplineName ?? 'Disciplina'}</p><h3 id="player-detail-title">{enrollment.lastName}, {enrollment.firstName}</h3></div><button type="button" className="secondary" onClick={onClose}>Cerrar ficha</button></div>
    <dl className="profile-facts"><div><dt>Disciplina</dt><dd>{disciplineName ?? '—'}</dd></div><div><dt>Categoría</dt><dd>{enrollment.categoryName}</dd></div><div><dt>DNI</dt><dd>{enrollment.dni}</dd></div><div><dt>Correo</dt><dd>{enrollment.email ?? '—'}</dd></div><div><dt>Estado</dt><dd><Badge tone={enrollment.isActive ? 'success' : 'neutral'}>{enrollment.isActive ? 'Activo' : 'Inactivo'}</Badge></dd></div></dl>
    {canWrite && <form className="form-grid" onSubmit={submit}><label>Nombre<input required maxLength={200} value={firstName} onChange={event => setFirstName(event.target.value)} /></label><label>Apellido<input required maxLength={200} value={lastName} onChange={event => setLastName(event.target.value)} /></label><button className="secondary" disabled={saveProfile.isPending}>Guardar ficha</button></form>}
    {saveProfile.isSuccess && <p role="status">Ficha actualizada.</p>}{saveProfile.isError && <p role="alert">No fue posible guardar la ficha.</p>}
  </section>;
}


/** CON-026/027: padrón como cuadro paginado y filtrable; responsables Activo/Inactivo desplegables; bajas con advertencia. */
function PlayerRoster({ canWrite, view = 'active' }: { canWrite: boolean; view?: 'active' | 'inactive' }) {
  const [screen, setScreen] = useState<'list' | 'new'>('list');
  const [search, setSearch] = useState(''); const [categoryFilter, setCategoryFilter] = useState(''); const status = view;
  const [selected, setSelected] = useState<string | null>(null); const [guardiansOpen, setGuardiansOpen] = useState<string | null>(null);
  const categories = useQuery({ queryKey: ['sports-categories'], queryFn: () => listSportsCategories('', credentials) });
  const enrollments = useQuery({ queryKey: ['player-enrollments'], queryFn: () => listPlayerEnrollments('', credentials), enabled: screen === 'list' });
  const links = useQuery({ queryKey: ['guardian-links'], queryFn: () => listGuardianLinks('', credentials), enabled: screen === 'list' });
  const currentDiscipline = useQuery({ queryKey: ['current-discipline'], queryFn: () => getCurrentDiscipline('', credentials), enabled: canWrite });
  const disciplines = useQuery({ queryKey: ['disciplines'], queryFn: () => listTenantDisciplines('', credentials), enabled: !canWrite });
  const disciplineName = (id: string) => canWrite ? currentDiscipline.data?.name : disciplines.data?.find(item => item.id === id)?.name;
  const invalidate = () => { queryClient.invalidateQueries({ queryKey: ['player-enrollments'] }); queryClient.invalidateQueries({ queryKey: ['guardian-links'] }); queryClient.invalidateQueries({ queryKey: ['fees'] }); };
  const changeEnrollmentStatus = useMutation({ mutationFn: async ({ id, isActive }: { id: string; isActive: boolean }) => updatePlayerEnrollmentStatus(id, { isActive }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: invalidate });
  const removeEnrollment = useMutation({ mutationFn: async (item: PlayerEnrollmentResponse) => deletePlayerEnrollment(item.enrollmentId, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setSelected(null); setGuardiansOpen(null); invalidate(); },
    onError: async (error, item) => {
      // CON-027: con cuotas no se elimina; se ofrece inactivar.
      if (!String(error).includes('HTTP 409')) return;
      removeEnrollment.reset();
      if (item.isActive && await confirmAction({ title: 'No se puede eliminar', message: `${item.firstName} ${item.lastName} ya tiene cuotas, por eso no se puede eliminar. ¿Querés inactivarlo? Deja de generar cuotas desde el próximo mes y lo vas a encontrar en Jugadores inactivos.`, confirmLabel: 'Inactivar' }))
        changeEnrollmentStatus.mutate({ id: item.enrollmentId, isActive: false });
      else if (!item.isActive) await confirmAction({ title: 'No se puede eliminar', message: `${item.firstName} ${item.lastName} ya tiene cuotas, por eso no se puede eliminar. Queda como inactivo.`, confirmLabel: 'Entendido' });
    } });
  const changeCategory = useMutation({ mutationFn: async ({ id, categoryId: next }: { id: string; categoryId: string }) => changePlayerEnrollmentCategory(id, { categoryId: next }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['player-enrollments'] }) });
  const needle = search.trim().toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, ''); const digits = search.replace(/\D/g, '');
  const filtered = (enrollments.data ?? []).filter(item => item.isActive === (status === 'active')
    && (!categoryFilter || item.categoryId === categoryFilter)
    && (!needle || `${item.firstName} ${item.lastName} ${item.lastName} ${item.firstName}`.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').includes(needle) || (digits.length > 0 && item.dni.includes(digits))));
  const paged = usePaged(filtered, 10);
  useEffect(() => { paged.setPage(0); }, [search, categoryFilter]); // eslint-disable-line react-hooks/exhaustive-deps
  const guardiansOf = (enrollmentId: string) => (links.data ?? []).filter(item => item.enrollmentId === enrollmentId && !item.revokedAt);
  const current = enrollments.data?.find(item => item.enrollmentId === selected);
  const toggleStatus = async (item: PlayerEnrollmentResponse) => {
    if (item.isActive && !await confirmAction({ title: `¿Inactivar a ${item.firstName} ${item.lastName}?`, message: 'Deja de generar cuotas desde el próximo mes. Si la cuota de este mes ya se generó, se mantiene. Podés reactivarlo cuando quieras y vuelve a generar cuotas desde el mes en que lo reactivás.', confirmLabel: 'Inactivar' })) return;
    changeEnrollmentStatus.mutate({ id: item.enrollmentId, isActive: !item.isActive });
  };
  const askDelete = async (item: PlayerEnrollmentResponse) => {
    if (await confirmAction({ title: `¿Eliminar a ${item.firstName} ${item.lastName}?`, message: 'Vas a hacer una eliminación: el jugador sale del padrón de esta disciplina y sus responsables pierden el acceso. Sólo se puede eliminar si nunca tuvo cuotas; si tiene, te vamos a ofrecer inactivarlo.', confirmLabel: 'Eliminar jugador' })) removeEnrollment.mutate(item);
  };
  if (screen === 'new') return <EnrollmentScreen onBack={() => setScreen('list')} />;
  return <section aria-labelledby="roster-title">
    <div className="section-head"><h2 id="roster-title">{view === 'inactive' ? 'Jugadores inactivos' : 'Jugadores'}</h2>{canWrite && view === 'active' && <button type="button" onClick={() => { setSelected(null); setScreen('new'); }}>Inscribir jugadores</button>}</div>
    {view === 'inactive' && <p className="hint">No generan cuotas. Al reactivarlos vuelven al padrón y se genera la cuota del mes en que los reactivás.</p>}
    <form className="filters" role="search" onSubmit={event => event.preventDefault()}>
      <label>Buscar<input type="search" placeholder="Nombre, apellido o DNI" value={search} onChange={event => setSearch(event.target.value)} /></label>
      <label>Categoría<select value={categoryFilter} onChange={event => setCategoryFilter(event.target.value)}><option value="">Todas</option>{categories.data?.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>
    </form>
    <div className="table-wrap"><table><caption className="visually-hidden">Padrón de jugadores</caption>
      <thead><tr><th>Jugador</th><th>DNI</th><th>Categoría</th><th>Responsables</th><th>Estado</th><th><span className="visually-hidden">Acciones</span></th></tr></thead>
      <tbody>{paged.items.map(item => { const guardians = guardiansOf(item.enrollmentId); const open = guardiansOpen === item.enrollmentId; return <Fragment key={item.enrollmentId}><tr aria-selected={item.enrollmentId === selected}>
        <td><strong>{item.lastName}, {item.firstName}</strong></td><td>{item.dni}</td>
        <td>{canWrite && item.isActive ? <select aria-label={`Categoría de ${item.firstName} ${item.lastName}`} value={item.categoryId} onChange={event => changeCategory.mutate({ id: item.enrollmentId, categoryId: event.target.value })}>{categories.data?.filter(category => category.isActive || category.id === item.categoryId).map(category => <option key={category.id} value={category.id}>{category.name}</option>)}</select> : item.categoryName}</td>
        <td><button type="button" className={`status-toggle ${guardians.length ? 'is-active' : 'is-inactive'}`} aria-expanded={open} aria-controls={`guardians-${item.enrollmentId}`} title={guardians.length ? guardians.map(link => link.guardianFullName).join(', ') : 'Sin responsables'} onClick={() => setGuardiansOpen(open ? null : item.enrollmentId)}>{guardians.length ? `Activo · ${guardians.length}` : 'Inactivo'} <span aria-hidden="true">{open ? '▴' : '▾'}</span></button></td>
        <td><Badge tone={item.isActive ? 'success' : 'neutral'}>{item.isActive ? 'Activo' : 'Inactivo'}</Badge></td>
        <td><div className="row-actions"><button type="button" className="secondary" onClick={() => setSelected(item.enrollmentId === selected ? null : item.enrollmentId)}>{item.enrollmentId === selected ? 'Cerrar' : 'Ver ficha'}</button>
          {canWrite && <button type="button" className="secondary" onClick={() => toggleStatus(item)}>{item.isActive ? 'Inactivar' : 'Reactivar'}</button>}
          {canWrite && <button type="button" className="danger" disabled={removeEnrollment.isPending} onClick={() => askDelete(item)}>Eliminar</button>}</div></td>
      </tr>{open && <tr className="expanded-row" id={`guardians-${item.enrollmentId}`}><td colSpan={6}><GuardiansPanel enrollment={item} canWrite={canWrite} /></td></tr>}</Fragment>; })}</tbody></table></div>
    {enrollments.isSuccess && filtered.length === 0 && <p className="hint">{view === 'inactive' && !search && !categoryFilter ? 'No hay jugadores inactivos.' : (enrollments.data?.length ?? 0) === 0 ? 'Todavía no hay jugadores inscriptos.' : 'Ningún jugador coincide con los filtros.'}</p>}
    <Pager {...paged} always />
    {current && <PlayerDetail key={current.enrollmentId} enrollment={current} disciplineName={disciplineName(current.disciplineId)} canWrite={canWrite} onClose={() => setSelected(null)} />}
    {(changeEnrollmentStatus.isError || changeCategory.isError || removeEnrollment.isError) && <p role="alert">No fue posible guardar el cambio. Verificá el estado de la inscripción y la categoría.</p>}
    {(enrollments.isError || categories.isError || links.isError) && <p role="alert">No fue posible consultar el padrón.</p>}
  </section>;
}

function BillingFoundation({ canWrite, part }: { canWrite: boolean; part?: 'importes' | 'cuotas' | 'generacion' }) {
  const [generationDay, setGenerationDay] = useState(1); const [dueDay, setDueDay] = useState(10);
  const [categoryId, setCategoryId] = useState(''); const [amount, setAmount] = useState('');
  const configuration = useQuery({ queryKey: ['billing-configuration'], queryFn: () => getBillingConfiguration('', credentials), enabled: canWrite, retry: false });
  const categories = useQuery({ queryKey: ['sports-categories'], queryFn: () => listSportsCategories('', credentials), enabled: canWrite });
  const prices = useQuery({ queryKey: ['category-prices'], queryFn: () => listCategoryPrices('', credentials) });
  const fees = useQuery({ queryKey: ['fees'], queryFn: () => listFees('', credentials) });
  const runs = useQuery({ queryKey: ['fee-generation-runs'], queryFn: () => listFeeGenerationRuns('', credentials) });
  const feePage = usePaged(fees.data ?? [], 20);
  useEffect(() => { if (configuration.data) { setGenerationDay(configuration.data.generationDay); setDueDay(configuration.data.dueDay); } }, [configuration.data]);
  const saveConfiguration = useMutation({ mutationFn: async () => updateBillingConfiguration({ generationDay, dueDay, expectedVersion: configuration.data?.version ?? 0 }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['billing-configuration'] }) });
  const estimate = useQuery({ queryKey: ['online-estimate', amount], enabled: canWrite && Number(amount) > 0, queryFn: async (): Promise<OnlineNetEstimateResponse> => {
    const response = await fetch(`/api/payments/online-estimate?amount=${encodeURIComponent(amount)}`, { ...credentials, headers: { Accept: 'application/json' } });
    if (!response.ok) throw new Error(`EstimateOnlineNet failed with HTTP ${response.status}.`);
    return response.json();
  } });
  const savePrice = useMutation({ mutationFn: async () => updateCategoryPrice(categoryId, { amount: Number(amount) }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setAmount(''); queryClient.invalidateQueries({ queryKey: ['category-prices'] }); } });
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };
  const show = (name: string) => !part || part === name;
  return <section aria-labelledby="billing-title"><h2 id="billing-title">{part === 'generacion' ? 'Generación' : part === 'cuotas' ? 'Cuotas emitidas' : part === 'importes' ? 'Importes y calendario' : 'Cuotas'}</h2><p>Obligaciones en ARS generadas automáticamente; no se realizan cobros.</p>
    {canWrite && show('importes') && <><h3>Calendario de la disciplina</h3><form onSubmit={submit(() => saveConfiguration.mutate())}><label>Día de generación<input type="number" min={1} max={31} required value={generationDay} onChange={event => setGenerationDay(Number(event.target.value))} /></label><label>Día de vencimiento<input type="number" min={generationDay} max={31} required value={dueDay} onChange={event => setDueDay(Number(event.target.value))} /></label><button disabled={saveConfiguration.isPending}>Guardar calendario</button></form><p className="hint">El vencimiento no puede ser anterior a la generación. Si el día no existe, se usa el último día del mes. Zona: America/Argentina/Buenos_Aires.</p>
      <h3>Importe por categoría</h3><form onSubmit={submit(() => savePrice.mutate())}><label>Categoría<select required value={categoryId} onChange={event => setCategoryId(event.target.value)}><option value="">Seleccionar</option>{categories.data?.filter(item => item.isActive).map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label><label>Importe ARS<input type="number" min={0} step="0.01" required value={amount} onChange={event => setAmount(event.target.value)} /></label><button disabled={savePrice.isPending}>Programar importe</button></form>{estimate.data && <NetEstimate estimate={estimate.data} />}<p className="hint">El primer importe rige en el mes actual; los cambios posteriores, desde el mes siguiente.</p></>}
    {(saveConfiguration.isError || savePrice.isError) && <p role="alert">No fue posible guardar. Actualizá la vista y verificá el ámbito y la versión.</p>}
    {show('importes') && <><h3>Versiones de importes</h3><ul>{prices.data?.map(item => <li key={item.id}><strong>{item.amount.toLocaleString('es-AR')} {item.currency}</strong><span>Categoría {item.categoryId} · desde {item.effectiveFrom}</span></li>)}</ul></>}
    {show('cuotas') && <><h3>Cuotas generadas</h3><ul>{feePage.items.map(item => <li key={item.id}><div><strong className="row-title">{item.amount.toLocaleString('es-AR')} {item.currency} <Badge tone={feeTone(item.status)}>{statusLabels[item.status] ?? item.status}</Badge></strong><span>Período {item.period} · vence {item.dueDate}</span></div></li>)}</ul><Pager {...feePage} /></>}
    {show('generacion') && <><h3>Ejecuciones automáticas</h3><ul>{runs.data?.map(item => <li key={item.id}><strong>{item.period} · {item.status}</strong><span>{item.generatedCount} cuotas{item.errorCode ? ` · error: ${item.errorCode}` : ''}</span></li>)}</ul></>}
    {(prices.isError || fees.isError || runs.isError) && <p role="alert">No fue posible consultar la información de cuotas.</p>}
  </section>;
}

/** E2: el responsable paga el importe más 5% de servicio; la disciplina absorbe el costo estimado de la pasarela. */
function NetEstimate({ estimate }: { estimate: OnlineNetEstimateResponse }) {
  return <div className="estimate" aria-live="polite"><h4>Si se paga online</h4><table><tbody>
    <tr><td>Importe de la cuota</td><td>{money(estimate.amount)}</td></tr>
    <tr><td>Cargo de servicio ({Math.round(estimate.serviceChargeRate * 100)}%, lo paga el responsable)</td><td>{money(estimate.serviceCharge)}</td></tr>
    <tr><td>Total que paga el responsable</td><td>{money(estimate.payerTotal)}</td></tr>
    <tr><td>Costo estimado de la pasarela{estimate.gatewayRate != null ? ` (${(estimate.gatewayRate * 100).toLocaleString('es-AR', { maximumFractionDigits: 2 })}% del total)` : ''}</td><td>{estimate.estimatedGatewayCost != null ? `− ${money(estimate.estimatedGatewayCost)}` : 'Sin tasa configurada'}</td></tr>
    <tr><td><strong>Neto estimado para la disciplina</strong></td><td><strong>{estimate.estimatedNet != null ? money(estimate.estimatedNet) : '—'}</strong></td></tr>
  </tbody></table><p className="hint">Estimación: el costo real lo informa la pasarela en cada pago. Los pagos en el club no tienen cargo de servicio.</p></div>;
}

function currentMonth() { const now = new Date(); return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-01`; }
function nextMonth() { const now = new Date(); const next = new Date(now.getFullYear(), now.getMonth() + 1, 1); return `${next.getFullYear()}-${String(next.getMonth() + 1).padStart(2, '0')}-01`; }
const kindLabels: Record<string, string> = { FixedAmount: 'Importe fijo', Percentage: 'Descuento %', Scholarship: 'Beca' };

function BillingBenefits({ canWrite, part }: { canWrite: boolean; part?: 'becas' | 'mora' }) {
  const [enabled, setEnabled] = useState(false); const [graceDays, setGraceDays] = useState(0); const [mode, setMode] = useState('Percentage');
  const [policyValue, setPolicyValue] = useState(''); const [tiers, setTiers] = useState('1:5, 11:10');
  const [scholarshipName, setScholarshipName] = useState(''); const [scholarshipKind, setScholarshipKind] = useState('Percentage'); const [scholarshipValue, setScholarshipValue] = useState('');
  const [enrollmentId, setEnrollmentId] = useState(''); const [kind, setKind] = useState('Percentage'); const [value, setValue] = useState(''); const [typeId, setTypeId] = useState('');
  const [start, setStart] = useState(currentMonth()); const [pendingReplacement, setPendingReplacement] = useState<BenefitResponse | null>(null);
  const policies = useQuery({ queryKey: ['late-charge-policies'], queryFn: () => listLateChargePolicyVersions('', credentials) });
  const scholarships = useQuery({ queryKey: ['scholarship-types'], queryFn: () => listScholarshipTypes('', credentials) });
  const benefits = useQuery({ queryKey: ['benefits'], queryFn: () => listEnrollmentBenefits('', credentials) });
  const amounts = useQuery({ queryKey: ['fee-amounts-due'], queryFn: () => listFeeAmountsDue('', credentials) });
  const enrollments = useQuery({ queryKey: ['enrollments'], queryFn: () => listPlayerEnrollments('', credentials), enabled: canWrite });
  const refresh = () => ['benefits', 'fee-amounts-due', 'fees', 'scholarship-types', 'late-charge-policies'].forEach(key => queryClient.invalidateQueries({ queryKey: [key] }));
  const benefitBody = () => ({ enrollmentId, kind, value: kind === 'Scholarship' ? null : Number(value), scholarshipTypeId: kind === 'Scholarship' ? typeId : null, startPeriod: start, endPeriod: null });
  const savePolicy = useMutation({ mutationFn: async () => updateLateChargePolicy({ enabled, graceDays, mode: enabled ? mode : null,
    fixedAmount: mode === 'Fixed' ? Number(policyValue) : null, percentage: mode === 'Percentage' ? Number(policyValue) : null,
    tiers: mode === 'Progressive' ? tiers.split(',').map(item => item.split(':')).map(([fromDay, percentage]) => ({ fromDay: Number(fromDay), percentage: Number(percentage) })) : null,
    expectedNumber: policies.data?.[0]?.number ?? 0 }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: refresh });
  const saveScholarship = useMutation({ mutationFn: async () => createScholarshipType({ name: scholarshipName, kind: scholarshipKind, value: Number(scholarshipValue) }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setScholarshipName(''); refresh(); } });
  const assign = useMutation({ mutationFn: async () => assignEnrollmentBenefit(benefitBody(), '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: refresh, onError: async (error: Error) => { if (error.message.includes('409')) { const all = await listEnrollmentBenefits('', credentials); setPendingReplacement(all.find(item => item.enrollmentId === enrollmentId && item.status === 'Active' && (!item.endPeriod || item.endPeriod >= start)) ?? null); } } });
  const replace = useMutation({ mutationFn: async (current: BenefitResponse) => replaceEnrollmentBenefit(current.id, { replacement: benefitBody(), confirmed: true, expectedVersion: current.version }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setPendingReplacement(null); refresh(); } });
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };
  const describe = (item: BenefitResponse) => `${kindLabels[item.kind] ?? item.kind}${item.value != null ? ` ${item.value}` : ''} · desde ${item.startPeriod}${item.endPeriod ? ` hasta ${item.endPeriod}` : ''}`;
  const show = (name: string) => !part || part === name;
  return <section aria-labelledby="benefits-title"><h2 id="benefits-title">{part === 'mora' ? 'Mora' : part === 'becas' ? 'Becas y beneficios' : 'Beneficios y mora'}</h2><p>Un beneficio por inscripción y período; el recargo se calcula al consultar y se muestra separado.</p>
    {canWrite && show('mora') && <><h3>Política de mora</h3><form onSubmit={submit(() => savePolicy.mutate())}><label><input type="checkbox" checked={enabled} onChange={event => setEnabled(event.target.checked)} />Mora activa</label><label>Días de gracia<input type="number" min={0} max={365} value={graceDays} onChange={event => setGraceDays(Number(event.target.value))} /></label>
      {enabled && <><label>Modalidad<select value={mode} onChange={event => setMode(event.target.value)}><option value="Fixed">Fija</option><option value="Percentage">Porcentual</option><option value="Progressive">Progresiva por tramos</option></select></label>
      {mode === 'Progressive' ? <label>Tramos (día desde vencimiento:%)<input required value={tiers} onChange={event => setTiers(event.target.value)} /></label> : <label>{mode === 'Fixed' ? 'Importe ARS' : 'Porcentaje'}<input type="number" min={0} step="0.01" required value={policyValue} onChange={event => setPolicyValue(event.target.value)} /></label>}</>}
      <button disabled={savePolicy.isPending}>Guardar nueva versión</button></form><p className="hint">Rige sólo para cuotas generadas después. Progresiva: se aplica el porcentaje del tramo alcanzado, después de la gracia.</p></>}
      {canWrite && show('becas') && <><h3>Tipos de beca</h3><form onSubmit={submit(() => saveScholarship.mutate())}><label>Nombre<input required minLength={2} maxLength={120} value={scholarshipName} onChange={event => setScholarshipName(event.target.value)} /></label><label>Regla<select value={scholarshipKind} onChange={event => setScholarshipKind(event.target.value)}><option value="Percentage">Descuento %</option><option value="FixedAmount">Importe fijo</option></select></label><label>Valor<input type="number" min={0} step="0.01" required value={scholarshipValue} onChange={event => setScholarshipValue(event.target.value)} /></label><button disabled={saveScholarship.isPending}>Crear beca</button></form>
      <h3>Asignar beneficio</h3><form onSubmit={submit(() => assign.mutate())}><label>Inscripción<select required value={enrollmentId} onChange={event => setEnrollmentId(event.target.value)}><option value="">Seleccionar</option>{enrollments.data?.filter(item => item.isActive).map(item => <option key={item.enrollmentId} value={item.enrollmentId}>{item.lastName}, {item.firstName} · {item.categoryName}</option>)}</select></label>
        <label>Modalidad<select value={kind} onChange={event => setKind(event.target.value)}><option value="Percentage">Descuento %</option><option value="FixedAmount">Importe fijo</option><option value="Scholarship">Beca</option></select></label>
        {kind === 'Scholarship' ? <label>Beca<select required value={typeId} onChange={event => setTypeId(event.target.value)}><option value="">Seleccionar</option>{scholarships.data?.filter(item => item.isActive).map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label> : <label>Valor<input type="number" min={0} step="0.01" required value={value} onChange={event => setValue(event.target.value)} /></label>}
        <label>Aplicar<select value={start} onChange={event => setStart(event.target.value)}><option value={currentMonth()}>A la cuota impaga del mes actual</option><option value={nextMonth()}>Desde el mes siguiente</option></select></label><button disabled={assign.isPending}>Asignar</button></form>
      {pendingReplacement && <div role="alert"><p>La inscripción ya tiene un beneficio: <strong>{describe(pendingReplacement)}</strong>. El nuevo ({kindLabels[kind]}, desde {start}) lo reemplazará sin superposición.</p><button onClick={() => replace.mutate(pendingReplacement)} disabled={replace.isPending}>Confirmar reemplazo</button><button className="secondary" onClick={() => setPendingReplacement(null)}>Cancelar</button></div>}</>}
    {(savePolicy.isError || saveScholarship.isError || (assign.isError && !pendingReplacement) || replace.isError) && <p role="alert">No fue posible guardar. Verificá los datos, el período y la versión.</p>}
    {show('becas') && <><h3>Becas</h3><ul>{scholarships.data?.map(item => <li key={item.id}><strong>{item.name}</strong><span>{kindLabels[item.currentRule.kind]} {item.currentRule.value} · versión {item.currentRule.number}{item.isActive ? '' : ' · inactiva'}</span></li>)}</ul></>}
    {show('becas') && <><h3>Beneficios asignados</h3><ul>{benefits.data?.map(item => <li key={item.id}><strong>{describe(item)}</strong><span>Inscripción {item.enrollmentId} · {item.status}</span></li>)}</ul></>}
    {show('mora') && <><h3>Importe a pagar hoy</h3><ul>{amounts.data?.map(item => <li key={item.id}><strong>{item.amount.toLocaleString('es-AR')} + recargo {item.lateCharge.toLocaleString('es-AR')} = {item.totalDue.toLocaleString('es-AR')} {item.currency}</strong><span>Período {item.period} · vence {item.dueDate}{item.inGracePeriod ? ' · en gracia' : item.isOverdue ? ` · ${item.daysOverdue} días de atraso` : ''}</span></li>)}</ul></>}
    {(benefits.isError || amounts.isError || scholarships.isError || policies.isError) && <p role="alert">No fue posible consultar beneficios o mora.</p>}
  </section>;
}


const settlementLabels: Record<string, string> = { PendingApproval: 'Pendiente de aprobación', Pending: 'Pendiente', Overdue: 'Vencida', Paid: 'Pagada', Forgiven: 'Condonada' };
const settlementLine = (item: SettlementResponse) => `${item.month.slice(0, 7)} · ${item.responsibleName} · ${settlementLabels[item.status] ?? item.status} · original ${item.originalAmount.toLocaleString('es-AR')}${item.finalAmount !== null ? ` · final ${item.finalAmount.toLocaleString('es-AR')}` : ''}${item.dueDate ? ` · vence ${item.dueDate}` : ''}`;

function CommercialSettlements({ clubId, contractIds }: { clubId: string; contractIds: string[] }) {
  const [justification, setJustification] = useState(''); const [finalAmount, setFinalAmount] = useState(''); const [paidOn, setPaidOn] = useState(''); const [method, setMethod] = useState('Transferencia');
  const [suspendReason, setSuspendReason] = useState('');
  const settlements = useQuery({ queryKey: ['commercial-settlements', clubId], queryFn: () => listCommercialSettlements(clubId, '', credentials) });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['commercial-settlements', clubId] });
  const headers = async () => ({ ...credentials, headers: await csrfHeaders() });
  const decide = useMutation({ mutationFn: async ({ item, decision }: { item: SettlementResponse; decision: string }) => decideCommercialSettlement(clubId, item.id, { decision,
    finalAmount: decision === 'Adjusted' ? Number(finalAmount) : null, justification: justification || null, expectedVersion: item.version }, '', await headers()), onSuccess: refresh });
  const pay = useMutation({ mutationFn: async (item: SettlementResponse) => recordCommercialSettlementExternalPayment(clubId, item.id, { method, paidOn, expectedVersion: item.version }, '', await headers()), onSuccess: refresh });
  const suspend = useMutation({ mutationFn: async (contractId: string) => suspendCommercialResponsible(clubId, contractId, { reason: suspendReason }, '', await headers()) });
  const reactivate = useMutation({ mutationFn: async ({ contractId, regularize }: { contractId: string; regularize: boolean }) => reactivateCommercialResponsible(clubId, contractId, { enableRegularization: regularize }, '', await headers()) });
  return <><h3>Liquidaciones</h3><p>Se generan al cierre mensual y requieren aprobación. El pago por pasarela llega en R6; acá se registra el pago externo.</p>
    <label>Justificación (ajuste o condonación)<input minLength={3} maxLength={500} value={justification} onChange={event => setJustification(event.target.value)} /></label>
    <label>Importe ajustado ARS<input type="number" min={0} step="0.01" value={finalAmount} onChange={event => setFinalAmount(event.target.value)} /></label>
    <label>Medio de pago externo<input value={method} onChange={event => setMethod(event.target.value)} /></label><label>Fecha de pago<input type="date" value={paidOn} onChange={event => setPaidOn(event.target.value)} /></label>
    <ul>{settlements.data?.map(item => <li key={item.id}><span>{settlementLine(item)}</span>
      {item.status === 'PendingApproval' && <><button onClick={() => decide.mutate({ item, decision: 'Approved' })}>Aprobar</button>
        <button className="secondary" disabled={justification.length < 3 || finalAmount === ''} onClick={() => decide.mutate({ item, decision: 'Adjusted' })}>Ajustar</button>
        <button className="secondary" disabled={justification.length < 3} onClick={() => decide.mutate({ item, decision: 'Forgiven' })}>Condonar</button></>}
      {(item.status === 'Pending' || item.status === 'Overdue') && <button disabled={paidOn === ''} onClick={() => pay.mutate(item)}>Registrar pago externo</button>}</li>)}</ul>
    <h3>Suspensión comercial</h3><p>Suspender bloquea altas, generación y modificaciones del responsable; las consultas siguen disponibles.</p>
    <label>Motivo de suspensión<input minLength={3} maxLength={500} value={suspendReason} onChange={event => setSuspendReason(event.target.value)} /></label>
    <ul>{contractIds.map(contractId => <li key={contractId}><span>Contrato {contractId.slice(0, 8)}</span>
      <button className="danger" disabled={suspendReason.length < 3} onClick={async () => { if (await confirmAction({ title: '¿Suspender al responsable comercial?', message: 'Se bloquea la operación del club y la generación de cuotas hasta que se regularice.', confirmLabel: 'Suspender' })) suspend.mutate(contractId); }}>Suspender</button>
      <button className="secondary" onClick={() => reactivate.mutate({ contractId, regularize: true })}>Reactivar con regularización</button>
      <button className="secondary" onClick={() => reactivate.mutate({ contractId, regularize: false })}>Reactivar sin regularización</button></li>)}</ul>
    {(decide.isError || pay.isError || suspend.isError || reactivate.isError) && <p role="alert">No fue posible completar la operación. Verificá estado, versión y justificación.</p>}
    {reactivate.data && <p role="status">Meses habilitados para regularizar: {reactivate.data.regularizableMonths.map(month => month.slice(0, 7)).join(', ') || 'ninguno'}.</p>}</>;
}

function TenantCommercial({ canWrite }: { canWrite: boolean }) {
  const settlements = useQuery({ queryKey: ['own-settlements'], queryFn: () => listOwnCommercialSettlements('', credentials) });
  const regularizations = useQuery({ queryKey: ['regularizations'], queryFn: () => listFeeRegularizations('', credentials) });
  const [reason, setReason] = useState('');
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['regularizations'] });
  const headers = async () => ({ ...credentials, headers: await csrfHeaders() });
  const prepare = useMutation({ mutationFn: async () => prepareFeeRegularization('', { ...(await headers()), body: '{}' }), onSuccess: refresh });
  const review = useMutation({ mutationFn: async ({ id, dueDate, excluded, version }: { id: string; dueDate: string; excluded: boolean; version: number }) =>
    reviewFeeRegularizationItem(id, { dueDate, excluded, reason: excluded ? reason : null, expectedVersion: version }, '', await headers()), onSuccess: refresh });
  const confirm = useMutation({ mutationFn: async (item: FeeRegularizationResponse) => confirmFeeRegularization(item.id, { expectedVersion: item.version }, '', await headers()), onSuccess: refresh });
  return <section aria-labelledby="tenant-commercial-title"><h2 id="tenant-commercial-title">Liquidaciones y regularización</h2>
    <h3>Mis liquidaciones comerciales</h3><ul>{settlements.data?.map(item => <li key={item.id}>{settlementLine(item)}</li>)}</ul>
    <h3>Regularización de meses suspendidos</h3><p>La propuesta no es cobrable hasta confirmarla. Excluí a quien ya pagó el período por otro medio.</p>
    {canWrite && <><button disabled={prepare.isPending} onClick={() => prepare.mutate()}>Preparar propuesta</button><label>Motivo de exclusión<input minLength={3} maxLength={500} value={reason} onChange={event => setReason(event.target.value)} /></label></>}
    <ul>{regularizations.data?.map(item => <li key={item.id}><div><strong>{item.status === 'Draft' ? 'Borrador' : 'Confirmada'}</strong><span> · {item.items.length} cuotas propuestas</span>
      <ul>{item.items.map(row => <li key={row.id}><span>{row.period.slice(0, 7)} · jugador {row.enrollmentId.slice(0, 8)} · {row.amount.toLocaleString('es-AR')} {row.currency} · vence {row.dueDate}{row.excluded ? ` · excluida (${row.exclusionReason})` : ''}</span>
        {canWrite && item.status === 'Draft' && <><input type="date" aria-label="Vencimiento" defaultValue={row.dueDate} onBlur={event => event.target.value !== row.dueDate && review.mutate({ id: row.id, dueDate: event.target.value, excluded: row.excluded, version: row.version })} />
          <button className="secondary" disabled={!row.excluded && reason.length < 3} onClick={() => review.mutate({ id: row.id, dueDate: row.dueDate, excluded: !row.excluded, version: row.version })}>{row.excluded ? 'Incluir' : 'Excluir'}</button></>}</li>)}</ul></div>
      {canWrite && item.status === 'Draft' && <button onClick={() => confirm.mutate(item)}>Confirmar y publicar</button>}</li>)}</ul>
    {(prepare.isError || review.isError || confirm.isError) && <p role="alert">No fue posible completar la operación. Verificá que la regularización esté habilitada y la versión vigente.</p>}
  </section>;
}

function CommercialCenter({ clubs }: { clubs: ClubResponse[] }) {
  const [clubId, setClubId] = useState(''); const [responsible, setResponsible] = useState(''); const [startMonth, setStartMonth] = useState(currentMonth());
  const [endDate, setEndDate] = useState(''); const [minimum, setMinimum] = useState(80); const [penaltyRate, setPenaltyRate] = useState(5); const [graceEnd, setGraceEnd] = useState(''); const [cancelReason, setCancelReason] = useState('');
  const contracts = useQuery({ queryKey: ['commercial-contracts', clubId], queryFn: () => listCommercialContracts(clubId, '', credentials), enabled: clubId !== '' });
  const alerts = useQuery({ queryKey: ['commercial-alerts', clubId], queryFn: () => listCommercialAlerts(clubId, '', credentials), enabled: clubId !== '' });
  const refresh = () => { queryClient.invalidateQueries({ queryKey: ['commercial-contracts', clubId] }); queryClient.invalidateQueries({ queryKey: ['commercial-alerts', clubId] }); };
  const headers = async () => ({ ...credentials, headers: await csrfHeaders() });
  const create = useMutation({ mutationFn: async () => createCommercialContract(clubId, { disciplineId: null, responsibleName: responsible, startMonth, endDate: endDate || null,
    conditions: { minimumPercentage: minimum, penaltyRate }, graceEndMonth: graceEnd ? `${graceEnd}-01` : null }, '', await headers()), onSuccess: refresh });
  const renew = useMutation({ mutationFn: async (contractId: string) => startCommercialContractRenewal(clubId, contractId, '', await headers()), onSuccess: refresh });
  const confirm = useMutation({ mutationFn: async ({ contractId, versionId, version }: { contractId: string; versionId: string; version: number }) => confirmCommercialContractVersion(clubId, contractId, versionId, { expectedVersion: version }, '', await headers()), onSuccess: refresh });
  const cancel = useMutation({ mutationFn: async ({ contractId, versionId, version }: { contractId: string; versionId: string; version: number }) => cancelCommercialContractVersion(clubId, contractId, versionId, { reason: cancelReason, expectedVersion: version }, '', await headers()), onSuccess: refresh });
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };
  return <section aria-labelledby="commercial-title"><h2 id="commercial-title">Centro comercial</h2><p>Contratos, renovaciones y alertas informativas. Ninguna alerta suspende ni modifica contratos.</p>
    <label>Club<select value={clubId} onChange={event => setClubId(event.target.value)}><option value="">Seleccionar</option>{clubs.map(club => <option key={club.id} value={club.id}>{club.name}</option>)}</select></label>
    {clubId && <><h3>Alertas activas</h3><ul>{alerts.data?.map(item => <li key={item.id}><strong>{item.responsibleName}</strong><span>{item.kind === 'ContinuityExpiry' ? 'Continuidad' : 'Contrato'} vence {item.targetDate} · {item.thresholdDays === 0 ? 'vencido' : `${item.thresholdDays} días`}</span></li>)}</ul>
      <h3>Contrato del club</h3><form onSubmit={submit(() => create.mutate())}><label>Responsable<input required minLength={2} maxLength={200} value={responsible} onChange={event => setResponsible(event.target.value)} /></label>
        <label>Inicio<input type="month" required value={startMonth.slice(0, 7)} onChange={event => setStartMonth(`${event.target.value}-01`)} /></label><label>Finalización<input type="date" value={endDate} onChange={event => setEndDate(event.target.value)} /></label>
        <label>Mínimo mensual por plataforma (%) <span className="hint">Sobre el total de cuotas pagadas del mes. Ej.: 100 pagadas con 80% ⇒ 80 por plataforma.</span><input type="number" min={0} max={100} step="0.01" required value={minimum} onChange={event => setMinimum(Number(event.target.value))} /></label>
        <label>Cargo por pago faltante (%) <span className="hint">Faltantes × cuota promedio pagada del mes × este porcentaje.</span><input type="number" min={0} max={100} step="0.01" required value={penaltyRate} onChange={event => setPenaltyRate(Number(event.target.value))} /></label><label>Último mes de gracia<input type="month" value={graceEnd} onChange={event => setGraceEnd(event.target.value)} /></label>
        <button disabled={create.isPending}>Crear contrato</button></form>
      <label>Justificación para cancelar una renovación<input minLength={3} maxLength={500} value={cancelReason} onChange={event => setCancelReason(event.target.value)} /></label>
      <h3>Contratos</h3><ul>{contracts.data?.map(contract => <li key={contract.id}><div><strong>{contract.responsibleName}</strong><span>{contract.expiryDate ? `Vence ${contract.expiryDate}` : 'Sin vencimiento pendiente'}{contract.continuityUntil ? ` · continuidad hasta ${contract.continuityUntil}` : ''}{contract.graceEndMonth ? ` · gracia hasta ${contract.graceEndMonth.slice(0, 7)}` : ''}</span>
        <ul>{contract.versions.map(version => <li key={version.id}><span>v{version.number} · {version.status}{version.id === contract.currentVersionId ? ' · vigente' : ''} · desde {version.startMonth.slice(0, 7)}{version.endDate ? ` hasta ${version.endDate}` : ''} · mínimo {version.minimumPercentage.toLocaleString('es-AR')}% por plataforma · cargo {version.penaltyRate.toLocaleString('es-AR')}% por faltante</span>
          {version.status === 'Draft' && <button onClick={() => confirm.mutate({ contractId: contract.id, versionId: version.id, version: version.version })}>Confirmar</button>}
          {version.number > 1 && version.status !== 'Cancelled' && version.id !== contract.currentVersionId && <button className="danger" disabled={cancelReason.length < 3} onClick={async () => { if (await confirmAction({ title: '¿Cancelar esta versión del contrato?', message: 'La versión queda cancelada y no se aplica. Esta acción no se puede deshacer.', confirmLabel: 'Cancelar versión' })) cancel.mutate({ contractId: contract.id, versionId: version.id, version: version.version }); }}>Cancelar renovación</button>}</li>)}</ul></div>
        <button className="secondary" onClick={() => renew.mutate(contract.id)}>Iniciar renovación</button></li>)}</ul>
      <CommercialSettlements clubId={clubId} contractIds={contracts.data?.map(contract => contract.id) ?? []} /></>}
    {(create.isError || renew.isError || confirm.isError || cancel.isError) && <p role="alert">No fue posible completar la operación. Verificá superposición, versión y justificación.</p>}
  </section>;
}

const paymentMethods: Record<string, string> = { Cash: 'Efectivo', BankTransfer: 'Transferencia bancaria', Other: 'Otro medio externo' };
const originLabels: Record<string, string> = { External: 'Pago externo', Gateway: 'Pasarela' };
const today = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Argentina/Buenos_Aires' }).format(new Date());

function ExternalPaymentForm() {
  const [selected, setSelected] = useState<string[]>([]); const [method, setMethod] = useState('Cash');
  const [methodDetail, setMethodDetail] = useState(''); const [paidOn, setPaidOn] = useState(today()); const [notes, setNotes] = useState('');
  const [idempotencyKey, setIdempotencyKey] = useState(() => crypto.randomUUID());
  // Importe exigible a la fecha de pago: cuota + recargo de su política histórica, igual que lo calcula el backend.
  const fees = useQuery({ queryKey: ['fee-amounts-due', paidOn], queryFn: async (): Promise<FeeAmountDueResponse[]> => {
    const response = await fetch(`/api/billing/fees/amount-due?asOf=${encodeURIComponent(paidOn)}`, { ...credentials, headers: { Accept: 'application/json' } });
    if (!response.ok) throw new Error(`ListFeeAmountsDue failed with HTTP ${response.status}.`);
    return response.json() as Promise<FeeAmountDueResponse[]>;
  }, enabled: paidOn !== '' });
  const pending = fees.data?.filter(item => item.status === 'Pending') ?? [];
  const total = pending.filter(item => selected.includes(item.id)).reduce((sum, item) => sum + item.totalDue, 0);
  const register = useMutation({
    mutationFn: async () => registerExternalPayment({ feeIds: selected, method, methodDetail: methodDetail || null, paidOn, amount: Math.round(total * 100) / 100, notes: notes || null }, '',
      { ...credentials, headers: { ...(await csrfHeaders()), 'Idempotency-Key': idempotencyKey } }),
    onSuccess: () => { setSelected([]); setMethodDetail(''); setNotes(''); setIdempotencyKey(crypto.randomUUID()); ['fees', 'fee-amounts-due', 'payments'].forEach(key => queryClient.invalidateQueries({ queryKey: [key] })); },
    // Sólo un error sin respuesta conserva la clave para reintentar la misma operación; una respuesta HTTP definitiva la renueva.
    onError: (error: Error) => { if (error.message.includes('HTTP')) setIdempotencyKey(crypto.randomUUID()); },
  });
  const toggle = (id: string) => { setSelected(current => current.includes(id) ? current.filter(item => item !== id) : [...current, id]); setIdempotencyKey(crypto.randomUUID()); };
  return <section aria-labelledby="payments-title"><h2 id="payments-title">Registrar pago externo</h2><p>Registro de cobros en efectivo, transferencia u otros medios. Cada cuota se cancela por su importe completo; no se procesa dinero.</p>
    <form onSubmit={event => { event.preventDefault(); register.mutate(); }}>
      <fieldset><legend>Cuotas pendientes</legend>{pending.length === 0 && <p className="hint">No hay cuotas pendientes.</p>}
        {pending.map(item => <label key={item.id}><input type="checkbox" checked={selected.includes(item.id)} onChange={() => toggle(item.id)} />Período {item.period} · vence {item.dueDate} · inscripción {item.enrollmentId.slice(0, 8)} · <strong>{item.totalDue.toLocaleString('es-AR')} {item.currency}</strong>{item.lateCharge > 0 ? ` (incluye recargo ${item.lateCharge.toLocaleString('es-AR')})` : ''}</label>)}</fieldset>
      <p><strong>Total a registrar: {total.toLocaleString('es-AR', { minimumFractionDigits: 2 })} ARS</strong></p>
      <label>Medio<select value={method} onChange={event => setMethod(event.target.value)}>{Object.entries(paymentMethods).map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label>
      <label>Detalle del medio (opcional)<input maxLength={200} value={methodDetail} onChange={event => setMethodDetail(event.target.value)} /></label>
      <label>Fecha de pago<input type="date" required max={today()} value={paidOn} onChange={event => setPaidOn(event.target.value)} /></label>
      <label>Observaciones (opcional)<input maxLength={500} value={notes} onChange={event => setNotes(event.target.value)} /></label>
      <button disabled={register.isPending || selected.length === 0}>Registrar pago externo</button>
    </form>
    {register.isError && <p role="alert">No fue posible registrar el pago. Verificá que las cuotas sigan pendientes y vuelvan a intentarlo.</p>}
  </section>;
}

function PaymentHistory({ canWrite }: { canWrite: boolean }) {
  const payments = useQuery({ queryKey: ['payments'], queryFn: () => listPayments('', credentials) });
  const [reversalReason, setReversalReason] = useState('');
  const reverse = useMutation({ mutationFn: async (id: string) => reverseExternalPayment(id, { reason: reversalReason }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: () => { setReversalReason(''); ['fees', 'fee-amounts-due', 'payments'].forEach(key => queryClient.invalidateQueries({ queryKey: [key] })); } });
  const thisMonth = new Date().toISOString().slice(0, 7);
  return <section aria-labelledby="history-title"><h2 id="history-title">Movimientos</h2><p>Pagos registrados en el club y cobrados online, con su estado. Los externos y los online se muestran por separado en el tablero.</p>
    {canWrite && <label>Motivo para revertir un pago mal registrado<input minLength={3} maxLength={500} value={reversalReason} onChange={event => setReversalReason(event.target.value)} /></label>}
    {payments.data?.length === 0 && <p className="hint">Todavía no hay pagos registrados.</p>}
    <ul>{payments.data?.map(item => <li key={item.id}><div><strong className="row-title">{item.amount.toLocaleString('es-AR')} {item.currency} <Badge tone={item.origin === 'Gateway' ? 'info' : 'neutral'}>{originLabels[item.origin] ?? item.origin}</Badge>{item.reversal ? <Badge tone="danger">Revertido</Badge> : <Badge tone="success">Aplicado</Badge>}</strong><span>{item.paidOn} · {paymentMethods[item.method] ?? item.method}{item.methodDetail ? ` (${item.methodDetail})` : ''} · {item.allocations.length} cuota(s): {item.allocations.map(allocation => allocation.period).join(', ')}{item.reversal ? ` · revertido el ${new Date(item.reversal.reversedAt).toLocaleDateString('es-AR')}: ${item.reversal.reason}` : ''}</span></div>
      {canWrite && !item.reversal && item.origin === 'External' && item.registeredAt.slice(0, 7) === thisMonth && <button className="danger" disabled={reverse.isPending || reversalReason.trim().length < 3} onClick={async () => { if (await confirmAction({ title: '¿Revertir este pago?', message: 'La cuota vuelve a quedar pendiente y el pago queda registrado como revertido.', confirmLabel: 'Revertir pago' })) reverse.mutate(item.id); }}>Revertir</button>}</li>)}</ul>
    <p className="hint">Sólo se revierten pagos registrados este mes. Las cuotas vuelven a quedar pendientes y el pago queda en el historial.</p>
    {reverse.isError && <p role="alert">No fue posible revertir el pago. Puede que ya esté revertido o que haya pasado el mes de registro.</p>}
    {payments.isError && <p role="alert">No fue posible consultar los pagos.</p>}
  </section>;
}

const money = (value: number) => value.toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const monthOffset = (months: number) => { const now = new Date(); const date = new Date(now.getFullYear(), now.getMonth() + months, 1); return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}`; };

function TotalsTable({ totals }: { totals: DashboardTotalsResponse }) {
  const rows: [string, string][] = [
    ['Jugadores activos', String(totals.activePlayers)], ['Cuotas emitidas', `${totals.feesIssued} · ${money(totals.nominalAmount)} ARS (sin beneficios ${money(totals.nominalBaseAmount)})`],
    ['Cuotas pagadas', String(totals.feesPaid)], ['Pendientes no vencidas', `${totals.feesPending - totals.feesOverdue} · ${money(totals.pendingNotDue)} ARS`],
    ['Deuda vencida', `${totals.feesOverdue} · ${money(totals.overdueAmount)} + recargo ${money(totals.overdueLateCharges)} = ${money(totals.overdueTotal)} ARS`],
    ['Cobrado por pagos externos', `${money(totals.collectedExternal)} ARS (recargos ${money(totals.collectedExternalLateCharges)})`],
    ['Cobrado online', `${money(totals.collectedOnline)} ARS`],
    ['Aprobado online (pagado por responsables)', `${money(totals.onlineApproved)} ARS`],
    ['Liquidado en la cuenta de la disciplina', `${money(totals.onlineSettled)} ARS`],
    ['Pendiente de liquidar', `${money(totals.onlinePendingSettlement)} ARS`],
    ['Cargo de servicio (lo paga el responsable)', totals.platformCommission == null ? 'Sin pagos online' : `${money(totals.platformCommission)} ARS`],
    ['Costo de pasarela', totals.gatewayCost == null ? 'Todavía no informado' : `${money(totals.gatewayCost)} ARS${totals.gatewayCostPendingPayments ? ` (faltan ${totals.gatewayCostPendingPayments} pagos por informar)` : ''}`],
    ['Neto (cobrado − costo de pasarela)', `${money(totals.net)} ARS`],
  ];
  return <>
    <div className="kpis">
      <Kpi label="Emitido" value={`${money(totals.nominalAmount)} ARS`} note={`${totals.feesIssued} cuotas · ${totals.activePlayers} jugadores activos`} />
      <Kpi label="Cobrado" value={`${money(totals.collectedExternal + totals.collectedOnline)} ARS`} note={`Externo ${money(totals.collectedExternal)} · online ${money(totals.collectedOnline)}`} />
      <Kpi label="Deuda vencida" value={`${money(totals.overdueTotal)} ARS`} note={totals.feesOverdue ? <Badge tone="danger">{totals.feesOverdue} vencidas</Badge> : <Badge tone="success">Sin vencidas</Badge>} />
      <Kpi label="Neto" value={`${money(totals.net)} ARS`} note="Cobrado − costo de pasarela" />
    </div>
    <details className="detail"><summary>Ver detalle completo</summary><dl>{rows.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl></details>
  </>;
}

/** CON-026: "Mes actual" sin filtros e "Histórico" con rango desde/hasta y categoría. */
function FinancialDashboard({ isDelegate, mode }: { isDelegate: boolean; mode: 'current' | 'history' }) {
  const history = mode === 'history';
  const [from, setFrom] = useState(monthOffset(-5)); const [to, setTo] = useState(monthOffset(0)); const [categoryId, setCategoryId] = useState('');
  const rangeFrom = history ? from : monthOffset(0); const rangeTo = history ? to : monthOffset(0); const category = history ? categoryId : '';
  const categories = useQuery({ queryKey: ['sports-categories'], queryFn: () => listSportsCategories('', credentials), enabled: history && !isDelegate });
  const dashboard = useQuery({ queryKey: ['financial-dashboard', rangeFrom, rangeTo, category], queryFn: async (): Promise<FinancialDashboardResponse> => {
    const query = new URLSearchParams({ from: `${rangeFrom}-01`, to: `${rangeTo}-01` }); if (category) query.set('categoryId', category);
    const response = await fetch(`/api/reporting/dashboard?${query}`, { ...credentials, headers: { Accept: 'application/json' } });
    if (!response.ok) throw new Error(`GetFinancialDashboard failed with HTTP ${response.status}.`);
    return response.json() as Promise<FinancialDashboardResponse>;
  } });
  const data = dashboard.data;
  const monthName = new Date(`${monthOffset(0)}-01T12:00:00`).toLocaleDateString('es-AR', { month: 'long', year: 'numeric' });
  return <section aria-labelledby={`dashboard-title-${mode}`}><h2 id={`dashboard-title-${mode}`}>{history ? 'Histórico' : `Mes actual · ${monthName}`}{isDelegate ? ' del club' : ''}</h2>
    <p>{history ? 'Elegí el rango de meses y, si querés, una categoría. ' : 'Lo emitido y cobrado en el mes en curso. '}Cuotas por período; cobros por fecha de pago. Pagos externos y online siempre separados.</p>
    {history && <form className="filters" onSubmit={event => event.preventDefault()}><label>Desde<input type="month" value={from} max={to} onChange={event => setFrom(event.target.value)} /></label>
      <label>Hasta<input type="month" value={to} min={from} onChange={event => setTo(event.target.value)} /></label>
      {!isDelegate && <label>Categoría<select value={categoryId} onChange={event => setCategoryId(event.target.value)}><option value="">Todas</option>{categories.data?.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>}</form>}
    {dashboard.isError && <p role="alert">{history ? 'No fue posible consultar el tablero. Verificá que el rango tenga entre 1 y 24 meses.' : 'No fue posible consultar el tablero del mes.'}</p>}
    {data && <>{isDelegate && <><h3>Total del club</h3><TotalsTable totals={data.totals} /></>}
      {data.disciplines.map(item => <div key={item.disciplineId} className="stack"><h3>{item.disciplineName}</h3><TotalsTable totals={item.totals} />
        {history && <table><caption>Evolución mensual (ARS)</caption><thead><tr><th>Mes</th><th>Emitido</th><th>Cobrado externo</th><th>Cobrado online</th><th>Pendiente</th></tr></thead>
          <tbody>{item.evolution.map(point => <tr key={point.month}><td>{point.month.slice(0, 7)}</td><td>{money(point.issued)}</td><td>{money(point.collectedExternal)}</td><td>{money(point.collectedOnline)}</td><td>{money(point.outstanding)}</td></tr>)}</tbody></table>}</div>)}
      <p className="hint">Generado {new Date(data.generatedAt).toLocaleString('es-AR')} · corte {data.asOf}.</p></>}
  </section>;
}

type MailboxMessage = { sentAt: string; type: string; to: string; clubName: string; subject: string; body: string; code: string | null };
function TestMailbox() {
  const mailbox = useQuery({ queryKey: ['guardian-mailbox'], refetchInterval: 10000, queryFn: async () => {
    const response = await fetch('/api/dev/guardian-mailbox', { ...credentials, headers: { Accept: 'application/json' } });
    if (response.status === 404) return null;
    if (!response.ok) throw new Error(`ListGuardianTestMailbox failed with HTTP ${response.status}.`);
    return response.json() as Promise<MailboxMessage[]>;
  } });
  if (!mailbox.data) return null;
  return <section aria-labelledby="mailbox-title"><h2 id="mailbox-title">Buzón de prueba del portal</h2>
    <p className="hint">Sólo para el piloto: todavía no se envían correos reales. Acá aparecen los códigos de acceso y los avisos de pago que recibiría cada responsable.</p>
    <ul>{mailbox.data.map(item => <li key={`${item.sentAt}-${item.to}-${item.type}`}><div><strong>{item.code ?? item.subject}</strong><span>{item.to} · {new Date(item.sentAt).toLocaleString('es-AR')}</span><span className="hint">{item.body}</span></div></li>)}</ul>
    {mailbox.data.length === 0 && <p>Todavía no hay correos.</p>}
  </section>;
}

const portalCredentials: RequestInit = { credentials: 'include' };
async function portalCsrfHeaders(authenticated: boolean) {
  const token = authenticated ? await getGuardianPortalAntiforgeryToken('', portalCredentials) : await getAntiforgeryToken('', portalCredentials);
  return { [token.headerName]: token.token };
}
const statusLabels: Record<string, string> = { Pending: 'Pendiente', Overdue: 'Vencida', Paid: 'Pagada' };
const feeTone = (status: string) => status === 'Paid' ? 'success' : status === 'Overdue' ? 'danger' : status === 'Pending' ? 'warning' : 'neutral';
const checkoutLabels: Record<string, string> = { Created: 'Iniciando', Pending: 'En curso', Approved: 'Aprobado', Rejected: 'Rechazado', Expired: 'Vencido', Cancelled: 'Cancelado', Failed: 'No iniciado', Uncertain: 'En revisión', Released: 'Sin cobro' };
const checkoutTone = (status: string) => status === 'Approved' ? 'success' : status === 'Pending' || status === 'Created' || status === 'Uncertain' ? 'warning' : status === 'Rejected' || status === 'Failed' ? 'danger' : 'neutral';
const checkoutMessages: Record<string, string> = {
  Pending: 'Estamos esperando la confirmación de la pasarela. Cerrar esta página no cancela el pago.',
  Approved: 'Pago aprobado. Las cuotas quedaron pagadas.',
  Rejected: 'La pasarela rechazó el pago. Las cuotas siguen pendientes y podés intentar de nuevo.',
  Expired: 'El pago venció sin completarse. Las cuotas siguen pendientes.',
  Cancelled: 'El pago se canceló. Las cuotas siguen pendientes.',
  Failed: 'No fue posible iniciar el pago. Las cuotas siguen pendientes.',
  Uncertain: 'No pudimos confirmar el resultado. Las cuotas quedan reservadas mientras el club lo revisa.',
  Released: 'Se verificó con el proveedor que este pago no se cobró. Las cuotas siguen pendientes y podés intentar de nuevo.',
};

/** Contrato del simulador: sólo existe en Desarrollo, por eso no forma parte del OpenAPI publicado. */
const connectionStatusLabels: Record<string, string> = { Active: 'Vigente', Replaced: 'Reemplazada', Revoked: 'Desvinculada', Expired: 'Vencida' };
const unavailableReasons: Record<string, string> = {
  gateway_connection_suspended: 'Los pagos online están pausados: la cuenta no respondió en las últimas verificaciones o no puede cobrar. Se reanudan solos cuando vuelva a funcionar.',
  gateway_connection_validating: 'El proveedor se reactivó y estamos verificando la cuenta. Los pagos online se reanudan en cuanto se confirme.',
  gateway_provider_blocked: 'Los pagos online con este proveedor están bloqueados temporalmente en toda la plataforma.',
};
const healthLabels: Record<string, string> = { Operational: 'Funcionando', Suspended: 'Suspendida', Blocked: 'Bloqueada' };
const providerBlockLabels: Record<string, string> = { None: 'Sin bloqueo', Commercial: 'Comercial (sin nuevas vinculaciones)', Operational: 'Operativo (sin nuevos cobros)' };
const connectionErrors: Record<string, string> = {
  provider_unavailable: 'El proveedor no admite nuevas vinculaciones en este momento.',
  authorization_denied: 'La autorización fue rechazada en Mercado Pago. La cuenta anterior, si había, sigue vigente.',
  invalid_state: 'El enlace de autorización venció o ya se usó. Volvé a pedir el código.',
  authorization_failed: 'Mercado Pago no confirmó la autorización. Probá de nuevo.',
  seller_mismatch: 'La cuenta autorizada no coincide con la verificada. No se hizo ningún cambio.',
  gateway_unavailable: 'Mercado Pago no respondió. No se hizo ningún cambio; probá en unos minutos.',
  concurrent_activation: 'Otra vinculación terminó al mismo tiempo. Revisá la cuenta vigente.',
};

/** R6.3 — Cuenta que recibe los pagos online de la disciplina: OTP al correo del administrador + autorización en la pasarela (E4–E6). */
function OnlineCollectionAccount() {
  const params = new URLSearchParams(location.search);
  const [challengeId, setChallengeId] = useState(''); const [maskedEmail, setMaskedEmail] = useState(''); const [code, setCode] = useState('');
  const [reason, setReason] = useState('');
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };
  const status = useQuery({ queryKey: ['gateway-connection'], queryFn: () => getGatewayConnection('', credentials) });
  const start = useMutation({ mutationFn: async () => startGatewayConnection('', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: data => { setChallengeId(data.challengeId); setMaskedEmail(data.maskedEmail); setCode(''); } });
  const verify = useMutation({ mutationFn: async () => verifyGatewayConnection({ challengeId, code }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: data => location.assign(data.authorizationUrl) });
  const revoke = useMutation({ mutationFn: async () => revokeGatewayConnection({ reason }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: () => { setReason(''); queryClient.invalidateQueries({ queryKey: ['gateway-connection'] }); } });
  const data = status.data;
  const error = params.get('connection_error');
  return <section aria-labelledby="collection-account-title"><h2 id="collection-account-title">Cuenta de cobro online</h2>
    {params.get('connection') === 'linked' && <p role="status">Cuenta vinculada. Desde ahora los pagos online de la disciplina se acreditan en ella.</p>}
    {error && <p role="alert">{connectionErrors[error] ?? 'No fue posible vincular la cuenta.'}</p>}
    {status.isError && <p role="alert">No fue posible consultar la cuenta de cobro.</p>}
    {data && !data.gatewayConfigured && <p>El cobro online no está habilitado en este entorno.</p>}
    {data?.gatewayConfigured && <>
      {data.active ? <><p><strong>{data.active.sellerLabel}</strong> · cuenta {data.active.sellerAccountId} · autorización vigente hasta {new Date(data.active.tokenExpiresAt).toLocaleDateString('es-AR')}</p>
        <p>Estado: <strong>{healthLabels[data.active.health] ?? data.active.health}</strong>{data.active.lastCheckedAt ? ` · última verificación ${new Date(data.active.lastCheckedAt).toLocaleString('es-AR')}` : ' · pendiente de verificación'}</p></>
        : <p>La disciplina todavía no tiene una cuenta para recibir pagos online. Los responsables pueden pagar en el club.</p>}
      {data.active && data.unavailableReason && <p role="alert">{unavailableReasons[data.unavailableReason] ?? 'Los pagos online no están disponibles.'} Mientras tanto se pueden registrar pagos en el club.</p>}
      {data.canManage && !data.linkingAllowed && <p>El proveedor no admite nuevas vinculaciones por ahora{data.active ? '; la cuenta actual sigue cobrando' : ''}.</p>}
      {data.canManage && data.linkingAllowed && <>
        <h3>{data.active ? 'Cambiar la cuenta' : 'Vincular una cuenta'}</h3>
        <p>Te enviamos un código a tu correo; después autorizás a TuCuota desde tu cuenta de Mercado Pago. Los pagos ya iniciados siguen con la cuenta anterior.</p>
        {!challengeId ? <button disabled={start.isPending} onClick={() => start.mutate()}>Enviar código</button>
          : <form onSubmit={submit(() => verify.mutate())}><p>Enviamos un código de 6 dígitos a {maskedEmail}.</p>
            <label>Código<input inputMode="numeric" pattern="[0-9]{6}" required value={code} onChange={event => setCode(event.target.value.trim())} /></label>
            <button disabled={verify.isPending}>Continuar a Mercado Pago</button></form>}
        {start.isError && <p role="alert">Pediste demasiados códigos. Esperá unos minutos.</p>}
        {verify.isError && <p role="alert">El código es incorrecto o venció.</p>}
        {data.active && <><h3>Desvincular</h3><label>Motivo<input minLength={3} maxLength={500} value={reason} onChange={event => setReason(event.target.value)} /></label>
          <button className="danger" disabled={revoke.isPending || reason.trim().length < 3} onClick={async () => { if (await confirmAction({ title: '¿Desvincular la cuenta de cobro?', message: 'La disciplina deja de poder cobrar online hasta que vincule una cuenta otra vez.', confirmLabel: 'Desvincular' })) revoke.mutate(); }}>Desvincular cuenta</button>
          {revoke.isError && <p role="alert">No fue posible desvincular la cuenta.</p>}</>}
      </>}
      {data.history.length > 0 && <><h3>Historial</h3><ul>{data.history.map((item: GatewayConnectionResponse) => <li key={item.id}><span>{item.sellerLabel} · desde {new Date(item.activatedAt).toLocaleDateString('es-AR')}{item.endedAt ? ` hasta ${new Date(item.endedAt).toLocaleDateString('es-AR')}` : ''}</span><strong>{connectionStatusLabels[item.status] ?? item.status}</strong></li>)}</ul></>}
    </>}
  </section>;
}

const evidenceKindLabels: Record<string, string> = { ProviderSupportResponse: 'Respuesta del soporte del proveedor', AccountActivityReport: 'Reporte de actividad de la cuenta' };
const uncertainStatusLabels: Record<string, string> = { Uncertain: 'Incierto', Released: 'Resuelto como impago' };

/** R6.6 — Un pago incierto con su evidencia (SPEC-019/020). El administrador aporta evidencia; sólo el superadministrador resuelve. */
function UncertainCase({ item, superadmin }: { item: UncertainPaymentResponse; superadmin: boolean }) {
  const [kind, setKind] = useState('ProviderSupportResponse'); const [file, setFile] = useState<File | null>(null);
  const [replaces, setReplaces] = useState(''); const [reason, setReason] = useState('');
  const [justification, setJustification] = useState(''); const [reference, setReference] = useState(''); const [chosen, setChosen] = useState<string[]>([]);
  const queryKey = [superadmin ? 'uncertain-all' : 'uncertain'];
  const base = superadmin ? `/api/admin/uncertain-payments/${item.clubId}/${item.disciplineId}` : '/api/payments/uncertain';
  const upload = useMutation({ mutationFn: async () => {
    const form = new FormData(); form.append('file', file!); form.append('kind', kind);
    if (replaces) { form.append('replacesEvidenceId', replaces); form.append('reason', reason); }
    const response = await fetch(`${base}/${item.checkoutId}/evidence`, { ...credentials, method: 'POST', body: form, headers: { Accept: 'application/json', ...await csrfHeaders() } });
    if (!response.ok) throw new Error(`Upload failed with HTTP ${response.status}.`);
  }, onSuccess: () => { setFile(null); setReplaces(''); setReason(''); queryClient.invalidateQueries({ queryKey }); } });
  const open = useMutation({ mutationFn: async (evidence: FinancialEvidenceResponse) => superadmin
    ? createEvidenceAccessAsSuperadministrator(item.clubId, item.disciplineId, evidence.id, '', { ...credentials, headers: await csrfHeaders() })
    : createEvidenceAccess(evidence.id, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: data => window.open(data.downloadUrl, '_blank', 'noopener') });
  const resolve = useMutation({ mutationFn: async () => resolveUncertainPaymentAsUnpaid(item.clubId, item.disciplineId, item.checkoutId,
    { justification, operationReference: reference, evidenceIds: chosen }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey }) });
  const current = item.evidence.filter(e => !e.replacedAt && !e.fileDeletedAt);
  return <li className="stacked"><div>
    <p><strong>{uncertainStatusLabels[item.status] ?? item.status}</strong> · {money(item.total)} {item.currency} · iniciado {new Date(item.createdAt).toLocaleString('es-AR')} · {item.items.length} cuota(s)</p>
    <p className="hint">Referencia {item.externalReference}{item.providerReference ? ` · pasarela ${item.providerReference}` : ''}{item.providerPaymentId ? ` · pago ${item.providerPaymentId}` : ''}{item.statusDetail ? ` · ${item.statusDetail}` : ''}</p>
    {item.status === 'Uncertain' && <p>Las cuotas siguen protegidas mientras se confirma el resultado con el proveedor.{item.uncertainAlertedAt ? ' Superó el plazo de alerta.' : ''}</p>}
    {item.resolution && <p>Resuelto el {new Date(item.resolution.resolvedAt).toLocaleString('es-AR')}: {item.resolution.justification}{item.resolution.flaggedAt ? ' · señalado para revisión' : ''}</p>}
    {item.discrepancies.map(d => <p role="alert" key={d.id}>Discrepancia: el proveedor informó un cobro posterior{d.amount != null ? ` de ${money(d.amount)}` : ''}. No se imputó nada.</p>)}
    {item.evidence.length > 0 && <ul>{item.evidence.map(e => <li key={e.id}><span>{evidenceKindLabels[e.kind] ?? e.kind} · v{e.version} · {e.fileName}{e.replacedAt ? ' · reemplazada' : ''}{e.fileDeletedAt ? ' · archivo eliminado por retención' : ''}{e.correctionReason ? ` · ${e.correctionReason}` : ''}</span>
      {!e.fileDeletedAt && <button className="secondary" disabled={open.isPending} onClick={() => open.mutate(e)}>Ver</button>}</li>)}</ul>}
    <form onSubmit={event => { event.preventDefault(); upload.mutate(); }}>
      <label>Tipo<select value={kind} onChange={event => setKind(event.target.value)}>{Object.entries(evidenceKindLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label>
      <label>Archivo (PDF, JPG o PNG, hasta 10 MB)<input type="file" accept="application/pdf,image/png,image/jpeg" required onChange={event => setFile(event.target.files?.[0] ?? null)} /></label>
      {current.length > 0 && <label>Corrige a<select value={replaces} onChange={event => setReplaces(event.target.value)}><option value="">Ninguna (evidencia nueva)</option>{current.map(e => <option key={e.id} value={e.id}>{e.fileName} (v{e.version})</option>)}</select></label>}
      {replaces && <label>Motivo de la corrección<input required minLength={3} maxLength={500} value={reason} onChange={event => setReason(event.target.value)} /></label>}
      <button disabled={upload.isPending || !file || (item.status !== 'Uncertain' && !replaces)}>Agregar evidencia</button></form>
    {upload.isError && <p role="alert">No fue posible cargar el archivo. Verificá tipo y tamaño.</p>}
    {superadmin && item.status === 'Uncertain' && <form onSubmit={async event => { event.preventDefault(); if (await confirmAction({ title: '¿Liberar las cuotas?', message: 'Las cuotas seleccionadas vuelven a quedar impagas y el pago se resuelve como no cobrado.', confirmLabel: 'Liberar cuotas' })) resolve.mutate(); }}>
      <h4>Resolver como impago</h4>
      <p>Sólo con evidencia del proveedor que identifique la operación. Si la pasarela confirma un cobro, no se puede resolver.</p>
      {current.map(e => <label key={e.id}><input type="checkbox" checked={chosen.includes(e.id)} onChange={event => setChosen(event.target.checked ? [...chosen, e.id] : chosen.filter(x => x !== e.id))} /> {e.fileName}</label>)}
      <label>Referencia que figura en la evidencia<input required value={reference} onChange={event => setReference(event.target.value.trim())} /></label>
      <label>Justificación<input required minLength={20} maxLength={2000} value={justification} onChange={event => setJustification(event.target.value)} /></label>
      <button className="danger" disabled={resolve.isPending || chosen.length === 0 || justification.trim().length < 20 || reference.length === 0}>Liberar cuotas</button>
      {resolve.isError && <p role="alert">No fue posible resolver: revisá evidencia y referencia, o la pasarela confirmó un cobro.</p>}
    </form>}
  </div></li>;
}

function UncertainPayments({ superadmin }: { superadmin: boolean }) {
  const cases = useQuery({ queryKey: [superadmin ? 'uncertain-all' : 'uncertain'],
    queryFn: () => superadmin ? listAllUncertainPayments('', credentials) : listUncertainPayments('', credentials) });
  if (!cases.data?.length && !cases.isError) return null;
  return <section aria-labelledby="uncertain-title"><h2 id="uncertain-title">Pagos online inciertos</h2>
    {cases.isError && <p role="alert">No fue posible consultar los pagos inciertos.</p>}
    <ul>{cases.data?.map(item => <UncertainCase key={item.checkoutId} item={item} superadmin={superadmin} />)}</ul>
  </section>;
}

/** R6.7 — Notificaciones internas de incidentes (SPEC-014; sin correo). */
const incidentTypeLabels: Record<string, string> = {
  'reconciliation.difference.overdue': 'Conciliación vencida', 'reconciliation.run.failed': 'Conciliación sin respuesta', 'payment.connection.unavailable': 'Cobro online no disponible',
};
function InternalNotifications() {
  const [history, setHistory] = useState(false);
  const notices = useQuery({ queryKey: ['internal-notifications'], queryFn: () => listInternalNotifications('', credentials) });
  const read = useMutation({ mutationFn: async (item: InternalNotificationResponse) => {
      const response = await fetch(`/api/notifications/internal/${item.id}/read?clubId=${item.clubId}`, { ...credentials, method: 'POST', headers: await csrfHeaders() });
      if (!response.ok) throw new Error(`HTTP ${response.status}`);
    }, onSuccess: () => queryClient.invalidateQueries({ queryKey: ['internal-notifications'] }) });
  const visible = (notices.data ?? []).filter(item => history || item.resolvedAt == null);
  if (!notices.data?.length && !notices.isError) return null;
  return <section aria-labelledby="notices-title"><h2 id="notices-title">Avisos internos</h2>
    <label><input type="checkbox" checked={history} onChange={event => setHistory(event.target.checked)} /> Ver también los resueltos</label>
    {notices.isError && <p role="alert">No fue posible consultar los avisos.</p>}
    {!visible.length && <p>No hay avisos activos.</p>}
    <ul>{visible.map(item => <li key={item.id}><div><strong>{incidentTypeLabels[item.type] ?? item.title}</strong>
      <span>{item.detail}</span>
      <small>{new Date(item.updatedAt).toLocaleString('es-AR')}{item.occurrences > 1 ? ` · ${item.occurrences} ocurrencias` : ''}{item.resolvedAt ? ` · resuelto ${new Date(item.resolvedAt).toLocaleString('es-AR')}` : ''}{item.readAt ? ' · leído' : ''}</small></div>
      {!item.readAt && <button className="secondary" disabled={read.isPending} onClick={() => read.mutate(item)}>Marcar leído</button>}</li>)}</ul>
  </section>;
}

const settlementStatusLabels: Record<string, string> = { Pending: 'Pendiente de liquidar', Settled: 'Liquidado', Missing: 'No informado por la pasarela', Reversed: 'Devuelto o contracargado' };
const differenceKindLabels: Record<string, string> = {
  AmountMismatch: 'Importe distinto', MissingOperation: 'Operación faltante', PendingSettlement: 'Liquidación demorada', Reversed: 'Devolución o contracargo', ApprovedAfterRelease: 'Cobro posterior a la liberación',
};
const differenceStatusLabels: Record<string, string> = { Detected: 'Detectada', InReview: 'En revisión', Resolved: 'Resuelta' };
const runResultLabels: Record<string, string> = { Running: 'En curso', Succeeded: 'Completa', PartiallyFailed: 'Con errores parciales', Failed: 'Sin respuesta de la pasarela', Skipped: 'Omitida (otra en curso)' };
const runLine = (run: ReconciliationRunResponse) => `${new Date(run.startedAt).toLocaleString('es-AR')} · ${run.trigger === 'Automatic' ? 'Automática' : 'Manual'} · ${runResultLabels[run.result] ?? run.result} · ${run.processed} operaciones (${run.settled} liquidadas, ${run.pending} pendientes, ${run.missing} faltantes, ${run.errors} con error) · ${run.differencesCreated} diferencias nuevas`;

function ReconciliationRunForm({ start, pending }: { start: (body: StartReconciliationRunRequest) => void; pending: boolean }) {
  const [mode, setMode] = useState('AllPending'); const [from, setFrom] = useState(''); const [to, setTo] = useState(''); const [operation, setOperation] = useState('');
  return <form onSubmit={event => { event.preventDefault(); start({ mode, from: mode === 'DateRange' ? from : null, to: mode === 'DateRange' ? to : null, operation: mode === 'Operation' ? operation : null }); }}>
    <label>Conciliar<select value={mode} onChange={event => setMode(event.target.value)}><option value="AllPending">Todas las pendientes</option><option value="DateRange">Un rango de fechas</option><option value="Operation">Una operación</option></select></label>
    {mode === 'DateRange' && <><label>Desde<input type="date" required value={from} onChange={event => setFrom(event.target.value)} /></label><label>Hasta<input type="date" required value={to} onChange={event => setTo(event.target.value)} /></label></>}
    {mode === 'Operation' && <label>Checkout, pago o referencia<input required maxLength={100} value={operation} onChange={event => setOperation(event.target.value)} /></label>}
    <button disabled={pending}>Ejecutar conciliación</button></form>;
}

function DifferenceItem({ item, canResolve, reopen }: { item: ReconciliationDifferenceResponse; canResolve: boolean; reopen?: (reason: string) => void }) {
  const types = useQuery({ queryKey: ['resolution-types-active'], queryFn: () => listActiveResolutionTypes('', credentials), enabled: canResolve && item.status === 'InReview' });
  const [typeId, setTypeId] = useState(''); const [reason, setReason] = useState('');
  const refresh = () => { queryClient.invalidateQueries({ queryKey: ['reconciliation'] }); queryClient.invalidateQueries({ queryKey: ['internal-notifications'] }); };
  const review = useMutation({ mutationFn: async () => startDifferenceReview(item.id, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: refresh });
  const resolve = useMutation({ mutationFn: async () => resolveDifference(item.id, { resolutionTypeId: typeId, reason }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: refresh });
  return <li><div><strong>{differenceKindLabels[item.kind] ?? item.kind} · {differenceStatusLabels[item.status] ?? item.status}</strong>
    <span>Operación {item.operationReference}{item.recipient ? ` · cuenta ${item.recipient}` : ''} · esperado {money(item.expectedAmount)} · liquidado {item.settledAmount == null ? '—' : money(item.settledAmount)} · diferencia {money(item.differenceAmount)} ARS</span>
    <small>Detectada {new Date(item.detectedAt).toLocaleString('es-AR')}{item.clearedAt ? ' · la última consulta ya no la observa' : ''}{item.alertedAt ? ' · fuera de plazo' : ''}{item.reopenedFromId ? ` · reabierta: ${item.reopenReason}` : ''}</small>
    {item.status === 'Resolved' && <small>{item.resolutionTypeName}: {item.resolutionReason}{item.reopenedById ? ' · reabierta en un registro nuevo' : ''}</small>}</div>
    {canResolve && item.status === 'Detected' && <button className="secondary" disabled={review.isPending} onClick={() => review.mutate()}>Tomar en revisión</button>}
    {canResolve && item.status === 'InReview' && <form onSubmit={event => { event.preventDefault(); resolve.mutate(); }}>
      <label>Tipo<select required value={typeId} onChange={event => setTypeId(event.target.value)}><option value="">Elegir</option>{types.data?.map(type => <option key={type.id} value={type.id} title={type.description}>{type.name}</option>)}</select></label>
      <label>Motivo<input required minLength={3} maxLength={2000} value={reason} onChange={event => setReason(event.target.value)} /></label>
      <button disabled={resolve.isPending || !typeId || reason.trim().length < 3}>Resolver</button></form>}
    {reopen && item.status === 'Resolved' && !item.reopenedById && <button className="secondary" onClick={() => { const why = window.prompt('Motivo de la reapertura (mínimo 10 caracteres)'); if (why && why.trim().length >= 10) reopen(why.trim()); }}>Reabrir</button>}
    {(review.isError || resolve.isError) && <p role="alert">No fue posible actualizar la diferencia.</p>}</li>;
}

/** R6.7 — Conciliación de pagos online de la disciplina (administrador) o del club en modo lectura (delegado). */
function Reconciliation({ canWrite }: { canWrite: boolean }) {
  const settlements = useQuery({ queryKey: ['reconciliation', 'settlements'], queryFn: () => listSettlements('', credentials) });
  const differences = useQuery({ queryKey: ['reconciliation', 'differences'], queryFn: () => listReconciliationDifferences('', credentials) });
  const runs = useQuery({ queryKey: ['reconciliation', 'runs'], queryFn: () => listReconciliationRuns('', credentials) });
  const start = useMutation({ mutationFn: async (body: StartReconciliationRunRequest) => startReconciliationRun(body, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: () => { queryClient.invalidateQueries({ queryKey: ['reconciliation'] }); queryClient.invalidateQueries({ queryKey: ['internal-notifications'] }); } });
  if (!settlements.data?.length && !differences.data?.length && !runs.data?.length && !canWrite) return null;
  return <section aria-labelledby="reconciliation-title"><h2 id="reconciliation-title">Conciliación de pagos online</h2>
    <p>Compara cada pago online aprobado con lo que liquidó la pasarela. Conciliar nunca modifica el pago ni las cuotas.</p>
    {canWrite && <ReconciliationRunForm start={body => start.mutate(body)} pending={start.isPending} />}
    {start.isError && <p role="alert">No fue posible ejecutar la conciliación (puede haber otra en curso o la operación no corresponde a tu disciplina).</p>}
    <h3>Diferencias</h3>{!differences.data?.length && <p>Sin diferencias.</p>}
    <ul>{differences.data?.map(item => <DifferenceItem key={item.id} item={item} canResolve={canWrite} />)}</ul>
    <h3>Liquidaciones</h3><ul>{settlements.data?.map(item => <li key={item.id}><div><strong>{settlementStatusLabels[item.status] ?? item.status} · {money(item.expectedGross)} ARS</strong>
      <span>Aprobado {new Date(item.approvedAt).toLocaleDateString('es-AR')} · costo de pasarela {item.gatewayFee == null ? 'sin informar' : money(item.gatewayFee)} · cargo de servicio {item.platformFee == null ? '—' : money(item.platformFee)} · neto {item.netAmount == null ? '—' : money(item.netAmount)}{item.expectedReleaseAt ? ` · liberación ${new Date(item.expectedReleaseAt).toLocaleDateString('es-AR')}` : ''}</span></div></li>)}</ul>
    <h3>Ejecuciones</h3><ul>{runs.data?.slice(0, 10).map(run => <li key={run.id}><div><span>{runLine(run)}</span>{run.errorSummary && <small>{run.errorSummary}</small>}</div></li>)}</ul>
  </section>;
}

/** R6.7 — Conciliación global, catálogo de resoluciones y configuración (superadministrador; E11, E12). */
function ReconciliationAdmin({ clubs }: { clubs: ClubResponse[] }) {
  const [clubId, setClubId] = useState('');
  const differences = useQuery({ queryKey: ['reconciliation', 'admin-differences', clubId], queryFn: () => listClubReconciliationDifferences(clubId, '', credentials), enabled: !!clubId });
  const runs = useQuery({ queryKey: ['reconciliation', 'admin-runs', clubId], queryFn: () => listClubReconciliationRuns(clubId, '', credentials), enabled: !!clubId });
  const types = useQuery({ queryKey: ['resolution-types'], queryFn: () => listResolutionTypes('', credentials) });
  const settings = useQuery({ queryKey: ['reconciliation-settings'], queryFn: () => getReconciliationSettings('', credentials) });
  const [intervalHours, setIntervalHours] = useState(24); const [alertDays, setAlertDays] = useState(3); const [reason, setReason] = useState('');
  const [typeName, setTypeName] = useState(''); const [typeDescription, setTypeDescription] = useState('');
  useEffect(() => { if (settings.data) { setIntervalHours(settings.data.current.intervalHours); setAlertDays(settings.data.current.alertDays); } }, [settings.data]);
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['reconciliation'] });
  const start = useMutation({ mutationFn: async (body: StartReconciliationRunRequest) => startReconciliationRunAsSuperadministrator(clubId, body, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: refresh });
  const reopen = useMutation({ mutationFn: async ({ id, why }: { id: string; why: string }) => reopenDifference(clubId, id, { reason: why }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: refresh });
  const saveSettings = useMutation({ mutationFn: async () => setReconciliationSettings({ intervalHours, alertDays, reason }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: () => { setReason(''); queryClient.invalidateQueries({ queryKey: ['reconciliation-settings'] }); } });
  const addType = useMutation({ mutationFn: async () => createResolutionType({ name: typeName, description: typeDescription, isActive: true }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: () => { setTypeName(''); setTypeDescription(''); queryClient.invalidateQueries({ queryKey: ['resolution-types'] }); } });
  const toggleType = useMutation({ mutationFn: async ({ id, name, description, isActive }: { id: string; name: string; description: string; isActive: boolean }) =>
    updateResolutionType(id, { name, description, isActive }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['resolution-types'] }) });
  return <section aria-labelledby="reconciliation-admin-title"><h2 id="reconciliation-admin-title">Conciliación (todos los clubes)</h2>
    <form onSubmit={event => { event.preventDefault(); saveSettings.mutate(); }}>
      <label>Frecuencia automática<select value={intervalHours} onChange={event => setIntervalHours(Number(event.target.value))}>{(settings.data?.allowedIntervals ?? [6, 12, 24]).map(hours => <option key={hours} value={hours}>Cada {hours} h desde las 06:00</option>)}</select></label>
      <label>Alerta a los días<input type="number" min={settings.data?.minAlertDays ?? 1} max={settings.data?.maxAlertDays ?? 30} value={alertDays} onChange={event => setAlertDays(Number(event.target.value))} /></label>
      <label>Motivo<input required minLength={3} maxLength={500} value={reason} onChange={event => setReason(event.target.value)} /></label>
      <button disabled={saveSettings.isPending || reason.trim().length < 3}>Guardar configuración</button></form>
    {settings.data && <p>Vigente: cada {settings.data.current.intervalHours} h desde las 06:00 de Buenos Aires; alerta a los {settings.data.current.alertDays} días calendario.</p>}
    <h3>Tipos de resolución</h3>
    <form onSubmit={event => { event.preventDefault(); addType.mutate(); }}><label>Nombre<input required minLength={3} maxLength={100} value={typeName} onChange={event => setTypeName(event.target.value)} /></label>
      <label>Descripción<input required minLength={3} maxLength={500} value={typeDescription} onChange={event => setTypeDescription(event.target.value)} /></label><button disabled={addType.isPending}>Agregar tipo</button></form>
    <ul>{types.data?.map(type => <li key={type.id}><div><strong>{type.name}</strong><span>{type.description}</span><small>{type.isActive ? 'Activo' : 'Inactivo'}</small></div>
      <button className="secondary" disabled={toggleType.isPending} onClick={() => toggleType.mutate({ ...type, isActive: !type.isActive })}>{type.isActive ? 'Desactivar' : 'Activar'}</button></li>)}</ul>
    <label>Club<select value={clubId} onChange={event => setClubId(event.target.value)}><option value="">Seleccionar</option>{clubs.map(club => <option key={club.id} value={club.id}>{club.name}</option>)}</select></label>
    {clubId && <>
      <ReconciliationRunForm start={body => start.mutate(body)} pending={start.isPending} />
      {start.isError && <p role="alert">No fue posible ejecutar la conciliación.</p>}
      <h3>Diferencias</h3>{!differences.data?.length && <p>Sin diferencias.</p>}
      <ul>{differences.data?.map(item => <DifferenceItem key={item.id} item={item} canResolve={false} reopen={why => reopen.mutate({ id: item.id, why })} />)}</ul>
      {reopen.isError && <p role="alert">No fue posible reabrir la diferencia.</p>}
      <h3>Ejecuciones</h3><ul>{runs.data?.slice(0, 20).map(run => <li key={run.id}><div><span>{runLine(run)}</span>{run.errorSummary && <small>{run.errorSummary}</small>}</div></li>)}</ul>
    </>}
  </section>;
}

/** R6.6 — Retención global de evidencia (E10; mínimo 10 años, a confirmar con asesoramiento legal). */
function EvidenceRetentionSettings() {
  const status = useQuery({ queryKey: ['evidence-retention'], queryFn: () => getEvidenceRetention('', credentials), retry: false });
  const [years, setYears] = useState(10); const [reason, setReason] = useState('');
  useEffect(() => { if (status.data) setYears(status.data.current.years); }, [status.data]);
  const save = useMutation({ mutationFn: async () => setEvidenceRetention({ years, reason }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: () => { setReason(''); queryClient.invalidateQueries({ queryKey: ['evidence-retention'] }); } });
  if (status.isError) return null;
  return <section aria-labelledby="retention-title"><h2 id="retention-title">Conservación de evidencia</h2>
    {status.data && <p>Los archivos se conservan {status.data.current.years} años y no se eliminan mientras haya un pago incierto, una revisión o una discrepancia abierta.</p>}
    <form onSubmit={event => { event.preventDefault(); save.mutate(); }}>
      <label>Años<input type="number" min={10} max={30} required value={years} onChange={event => setYears(Number(event.target.value))} /></label>
      <label>Motivo<input required minLength={3} maxLength={500} value={reason} onChange={event => setReason(event.target.value)} /></label>
      <button disabled={save.isPending || reason.trim().length < 3}>Guardar</button></form>
    {save.isError && <p role="alert">No fue posible guardar la retención.</p>}
  </section>;
}

/** R6.5 — Catálogo, bloqueo global y monitoreo del proveedor de pagos (sólo superadministrador; SPEC-018). */
function PaymentProviderSettings() {
  const status = useQuery({ queryKey: ['gateway-provider'], queryFn: () => getGatewayProvider('', credentials), retry: false });
  const [catalogEnabled, setCatalogEnabled] = useState(true); const [globalBlock, setGlobalBlock] = useState('None');
  const [interval, setMonitorInterval] = useState(15); const [threshold, setThreshold] = useState(3); const [reason, setReason] = useState('');
  const [alertHours, setAlertHours] = useState(48);
  useEffect(() => { const current = status.data?.current; if (current) { setCatalogEnabled(current.catalogEnabled); setGlobalBlock(current.globalBlock); setMonitorInterval(current.monitorIntervalMinutes); setThreshold(current.failureThreshold); setAlertHours(current.uncertainAlertHours); } }, [status.data]);
  const save = useMutation({ mutationFn: async () => setGatewayProvider({ catalogEnabled, globalBlock, monitorIntervalMinutes: interval, failureThreshold: threshold, reason, uncertainAlertHours: alertHours },
    '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setReason(''); queryClient.invalidateQueries({ queryKey: ['gateway-provider'] }); } });
  if (status.isError) return null;
  const current = status.data?.current;
  return <section aria-labelledby="provider-title"><h2 id="provider-title">Proveedor de pagos online</h2>
    {current && <p><strong>{current.provider}</strong> · {current.catalogEnabled ? 'habilitado' : 'deshabilitado en el catálogo'} · bloqueo: {providerBlockLabels[current.globalBlock] ?? current.globalBlock} · verificación cada {current.monitorIntervalMinutes} min · {current.failureThreshold} fallas suspenden</p>}
    {current?.globalBlock === 'Operational' && <p role="alert">Los cobros online de todas las disciplinas están detenidos. Al quitar el bloqueo, cada cuenta se verifica antes de volver a cobrar.</p>}
    <form onSubmit={event => { event.preventDefault(); save.mutate(); }}>
      <label><input type="checkbox" checked={catalogEnabled} onChange={event => setCatalogEnabled(event.target.checked)} /> Habilitado para nuevas vinculaciones</label>
      <label>Bloqueo global<select value={globalBlock} onChange={event => setGlobalBlock(event.target.value)}>{Object.entries(providerBlockLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label>
      <label>Verificar cada (minutos)<input type="number" min={5} max={1440} required value={interval} onChange={event => setMonitorInterval(Number(event.target.value))} /></label>
      <label>Fallas consecutivas para suspender<input type="number" min={1} max={10} required value={threshold} onChange={event => setThreshold(Number(event.target.value))} /></label>
      <label>Horas para alertar un pago incierto<input type="number" min={1} max={720} required value={alertHours} onChange={event => setAlertHours(Number(event.target.value))} /></label>
      <label>Motivo<input required minLength={3} maxLength={500} value={reason} onChange={event => setReason(event.target.value)} /></label>
      <button disabled={save.isPending || reason.trim().length < 3}>Guardar configuración</button></form>
    {save.isError && <p role="alert">No fue posible guardar la configuración.</p>}
    {(status.data?.history.length ?? 0) > 0 && <><h3>Historial</h3><ul>{status.data!.history.map((item: GatewayProviderSettingResponse) => <li key={item.id}><span>{new Date(item.setAt!).toLocaleString('es-AR')} · {item.reason}</span><strong>{providerBlockLabels[item.globalBlock] ?? item.globalBlock}{item.catalogEnabled ? '' : ' · fuera del catálogo'}</strong></li>)}</ul></>}
  </section>;
}

/** R6.3 — Pantalla simulada de autorización OAuth (sólo Desarrollo): reemplaza al inicio de sesión en Mercado Pago hasta R6.4. */
function GatewayAuthorizationSimulator() {
  const params = new URLSearchParams(location.search);
  const [seller, setSeller] = useState('cuenta-prueba'); const [label, setLabel] = useState('tesoreria@example.test');
  const authorize = useMutation({ mutationFn: async (deny: boolean) => {
    const response = await fetch('/api/dev/gateway-simulator/oauth/authorize', { ...credentials, method: 'POST',
      body: JSON.stringify({ state: params.get('state'), redirectUri: params.get('redirect_uri'), sellerAccountId: seller, sellerLabel: label, deny }),
      headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...await csrfHeaders() } });
    if (!response.ok) throw new Error(`Simulator failed with HTTP ${response.status}.`);
    return response.json() as Promise<{ redirectUrl: string }>;
  }, onSuccess: data => location.assign(data.redirectUrl) });
  return <main className="public"><ThemeSwitcher className="theme-corner" /><header><p className="eyebrow">Pasarela simulada · sin dinero real</p><h1>Autorizar a TuCuota</h1><p>Esta página reemplaza al inicio de sesión en Mercado Pago en Desarrollo.</p></header>
    <section aria-labelledby="authorize-title"><h2 id="authorize-title">Cuenta que recibe los cobros</h2>
      <label>Identificador de la cuenta<input required pattern="[A-Za-z0-9_-]+" value={seller} onChange={event => setSeller(event.target.value)} /></label>
      <label>Correo de la cuenta<input value={label} onChange={event => setLabel(event.target.value)} /></label>
      <button disabled={authorize.isPending || seller.length === 0} onClick={() => authorize.mutate(false)}>Autorizar</button>
      <button className="secondary" disabled={authorize.isPending} onClick={() => authorize.mutate(true)}>Rechazar</button>
      {authorize.isError && <p role="alert">No fue posible completar la autorización simulada.</p>}
    </section></main>;
}

type SimulatedCheckoutResponse = { providerReference: string; status: string; currency: string; total: number; marketplaceFee: number; expiresAt: string; returnUrl: string; items: { title: string; amount: number }[] };

/** R6.1 — Página de la pasarela simulada (sólo Desarrollo): reemplaza a Checkout Pro hasta R6.4. */
function GatewaySimulator() {
  const reference = location.pathname.split('/')[2] ?? '';
  const session = useQuery({ queryKey: ['gateway-simulator', reference], queryFn: async (): Promise<SimulatedCheckoutResponse> => {
    const response = await fetch(`/api/dev/gateway-simulator/${encodeURIComponent(reference)}`, { ...portalCredentials, headers: { Accept: 'application/json' } });
    if (!response.ok) throw new Error(`Simulator failed with HTTP ${response.status}.`);
    return response.json();
  } });
  const resolve = useMutation({ mutationFn: async (outcome: string) => {
    const response = await fetch(`/api/dev/gateway-simulator/${encodeURIComponent(reference)}`, { ...portalCredentials, method: 'POST', body: JSON.stringify({ outcome, paidAmount: null }), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...await portalCsrfHeaders(false) } });
    if (!response.ok) throw new Error(`Simulator failed with HTTP ${response.status}.`);
    return response.json() as Promise<SimulatedCheckoutResponse>;
  }, onSuccess: data => location.assign(data.returnUrl) });
  return <main className="public"><ThemeSwitcher className="theme-corner" /><header><p className="eyebrow">Pasarela simulada · sin dinero real</p><h1>Confirmá el pago</h1><p>Esta página reemplaza a Mercado Pago en Desarrollo.</p></header>
    <section aria-labelledby="simulator-title"><h2 id="simulator-title">Detalle</h2>
      {session.isError && <p role="alert">La sesión de pago no existe o venció.</p>}
      {session.data && <><ul>{session.data.items.map((item, index) => <li key={index}><span>{item.title}</span><strong>{money(item.amount)}</strong></li>)}</ul>
        <p><strong>Total: {money(session.data.total)}</strong> · comisión de la plataforma {money(session.data.marketplaceFee)} · vence {new Date(session.data.expiresAt).toLocaleTimeString('es-AR')}</p>
        {session.data.status === 'Open' ? <div><button disabled={resolve.isPending} onClick={() => resolve.mutate('approve')}>Aprobar pago</button>
          <button className="secondary" disabled={resolve.isPending} onClick={() => resolve.mutate('reject')}>Rechazar</button>
          <button className="secondary" disabled={resolve.isPending} onClick={() => resolve.mutate('cancel')}>Cancelar</button></div>
          : <p>Estado: {session.data.status}. <a href={session.data.returnUrl}>Volver al portal</a></p>}
        {resolve.isError && <p role="alert">La sesión ya no admite cambios.</p>}</>}
    </section></main>;
}

function GuardianPortal() {
  const initialSlug = location.pathname.split('/')[2] ?? '';
  const [clubSlug, setClubSlug] = useState(initialSlug); const [dni, setDni] = useState(''); const [code, setCode] = useState('');
  const [destinations, setDestinations] = useState<PortalAccessStartResponse | null>(null); const [challenge, setChallenge] = useState<PortalCodeResponse | null>(null);
  const [selected, setSelected] = useState<string[]>([]); const [preview, setPreview] = useState<PortalPaymentPreviewResponse | null>(null);
  const [checkoutKey, setCheckoutKey] = useState(() => crypto.randomUUID());
  const [returnedCheckout] = useState(() => new URLSearchParams(location.search).get('checkout'));
  const me = useQuery({ queryKey: ['portal-me'], queryFn: () => getGuardianPortalSession('', portalCredentials) });
  const brandSlug = me.data?.clubSlug ?? initialSlug;
  const identity = useQuery({ queryKey: ['portal-identity', brandSlug], queryFn: () => getPublicClubIdentity(brandSlug, '', portalCredentials), enabled: !!brandSlug && !me.isLoading, retry: false, staleTime: 5 * 60_000 });
  const brandStyle = identity.data ? clubThemeStyle(identity.data.primaryColor, identity.data.secondaryColor) : null;
  const shell = `public pay${brandStyle ? ' branded' : ''}`;
  const banner = identity.data && <ClubBanner name={identity.data.displayName} logoUrl={identity.data.logoUrl} />;
  const fees = useQuery({ queryKey: ['portal-fees'], queryFn: () => listGuardianPortalFees('', portalCredentials), enabled: me.isSuccess });
  const start = useMutation({ mutationFn: async () => startGuardianPortalAccess({ clubSlug, dni }, '', { ...portalCredentials, headers: await portalCsrfHeaders(false) }), onSuccess: data => { setDestinations(data); setChallenge(null); } });
  const sendCode = useMutation({ mutationFn: async (destinationId: string) => requestGuardianPortalCode({ clubSlug, dni, destinationId }, '', { ...portalCredentials, headers: await portalCsrfHeaders(false) }), onSuccess: setChallenge });
  const verify = useMutation({ mutationFn: async () => verifyGuardianPortalCode({ clubSlug, challengeId: challenge!.challengeId, code }, '', { ...portalCredentials, headers: await portalCsrfHeaders(false) }), onSuccess: () => { setCode(''); setDestinations(null); setChallenge(null); queryClient.invalidateQueries({ queryKey: ['portal-me'] }); } });
  const previewPayment = useMutation({ mutationFn: async () => previewGuardianPortalPayment({ feeIds: selected }, '', { ...portalCredentials, headers: await portalCsrfHeaders(true) }), onSuccess: data => { setPreview(data); setCheckoutKey(crypto.randomUUID()); } });
  const payOnline = useMutation({ mutationFn: async () => createGuardianPortalCheckout({ feeIds: selected }, '', { ...portalCredentials, headers: { ...await portalCsrfHeaders(true), 'Idempotency-Key': checkoutKey } }),
    onSuccess: checkout => { if (checkout.status === 'Pending' && checkout.redirectUrl) location.assign(checkout.redirectUrl); } });
  const checkout = useQuery({ queryKey: ['portal-checkout', returnedCheckout], enabled: me.isSuccess && !!returnedCheckout,
    queryFn: () => getGuardianPortalCheckout(returnedCheckout!, '', portalCredentials),
    refetchInterval: query => query.state.data?.status === 'Pending' ? 5000 : false });
  useEffect(() => { if (checkout.data && checkout.data.status !== 'Pending') { queryClient.invalidateQueries({ queryKey: ['portal-fees'] }); queryClient.invalidateQueries({ queryKey: ['portal-checkouts'] }); queryClient.invalidateQueries({ queryKey: ['portal-receipts'] }); } }, [checkout.data]);
  const checkouts = useQuery({ queryKey: ['portal-checkouts'], queryFn: () => listGuardianPortalCheckouts('', portalCredentials), enabled: me.isSuccess });
  const receipts = useQuery({ queryKey: ['portal-receipts'], queryFn: () => listGuardianPortalReceipts('', portalCredentials), enabled: me.isSuccess });
  const preferences = useQuery({ queryKey: ['portal-preferences'], queryFn: () => listGuardianNotificationPreferences('', portalCredentials), enabled: me.isSuccess });
  const savePreference = useMutation({ mutationFn: async ({ type, enabled }: { type: string; enabled: boolean }) => updateGuardianNotificationPreference({ type, enabled }, '', { ...portalCredentials, headers: await portalCsrfHeaders(true) }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['portal-preferences'] }) });
  const logout = useMutation({ mutationFn: async () => endGuardianPortalSession('', { ...portalCredentials, headers: await portalCsrfHeaders(true) }), onSuccess: () => { queryClient.clear(); location.reload(); } });
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };
  const toggle = (feeId: string) => { setPreview(null); setSelected(current => current.includes(feeId) ? current.filter(id => id !== feeId) : [...current, feeId]); };

  const step = challenge ? 2 : 1;
  const selectedDisciplines = new Set(fees.data?.players.filter(player => player.fees.some(fee => selected.includes(fee.feeId))).map(player => player.disciplineId) ?? []);

  if (!me.isSuccess) return <main className={shell} style={brandStyle ?? undefined}><ThemeSwitcher className="theme-corner" />
    {banner}<header><p className="eyebrow">Pago de cuotas{initialSlug && !identity.data ? ` · ${initialSlug}` : ''}</p><h1>Pagá la cuota</h1><p>Ingresá el DNI del jugador. Te enviamos un código al correo que el club tiene registrado; no necesitás usuario ni contraseña.</p></header>
    <ol className="steps" aria-label="Pasos"><li aria-current={step === 1 ? 'step' : undefined}>DNI</li><li aria-current={step === 2 ? 'step' : undefined}>Código</li><li>Pago</li></ol>
    <section aria-labelledby="portal-login-title"><h2 id="portal-login-title">{step === 1 ? 'Datos del jugador' : 'Código de verificación'}</h2>
      {!challenge && <form onSubmit={submit(() => start.mutate())}>{!initialSlug && <label>Club<input required value={clubSlug} onChange={event => setClubSlug(event.target.value.toLowerCase())} placeholder="slug-del-club" /></label>}
        <label>DNI del jugador<input required inputMode="numeric" autoComplete="off" value={dni} onChange={event => setDni(event.target.value)} placeholder="Sin puntos" /></label><button disabled={start.isPending}>Continuar</button></form>}
      {destinations && !challenge && <><h3>¿A qué correo te enviamos el código?</h3><ul>{destinations.destinations.map(item => <li key={item.id}><span>{item.maskedEmail}</span><button disabled={sendCode.isPending} onClick={() => sendCode.mutate(item.id)}>Enviar código</button></li>)}</ul>
        <p className="hint">Si tu correo no aparece, pedile al club que lo registre para este jugador.</p></>}
      {challenge && <form onSubmit={submit(() => verify.mutate())}><p role="status">Si el correo está registrado, te llegó un código de 6 dígitos. Vence en {Math.round(challenge.codeLifetimeSeconds / 60)} minutos.</p>
        <label>Código<input className="code-input" required inputMode="numeric" autoComplete="one-time-code" pattern="[0-9]{6}" maxLength={6} value={code} onChange={event => setCode(event.target.value)} /></label>
        <div className="actions"><button disabled={verify.isPending}>Ver cuotas</button><button type="button" className="secondary" onClick={() => { setChallenge(null); setCode(''); }}>Pedir otro código</button></div></form>}
      {(start.isError || sendCode.isError) && <p role="alert">No fue posible continuar. Revisá los datos o esperá un momento antes de volver a intentar.</p>}
      {verify.isError && <p role="alert">El código es incorrecto o venció. Podés pedir uno nuevo.</p>}
    </section><p className="powered-by">Pagos con <Wordmark /></p><p className="scope">Sin datos reales, Producción ni operaciones financieras.</p></main>;

  const data = fees.data;
  const pendingPlayers = (data?.players ?? []).map(player => ({ ...player, fees: player.fees.filter(fee => fee.status !== 'Paid') })).filter(player => player.fees.length > 0);
  const pendingCount = pendingPlayers.reduce((sum, player) => sum + player.fees.length, 0);
  // CON-030: si el pagador es el propio jugador, su DNI va en el encabezado; si no, se listan los jugadores a su cargo.
  const linked = [...new Map((data?.players ?? []).map(player => [player.dni, player])).values()];
  const self = linked.find(player => sameName(player.playerName, me.data.fullName));
  const others = linked.filter(player => player !== self);

  const feesPanel = <>
    {fees.isError && <p role="alert">No fue posible consultar tus cuotas.</p>}
    {fees.isLoading && <p className="hint">Cargando tus cuotas…</p>}
    {data && <section aria-labelledby="portal-fees-title"><h2 id="portal-fees-title">Total a pagar al {formatDate(data.asOf)}</h2><p className="amount">{money(data.totalDue)} ARS</p>
      {data.players.length === 0 && <p>No hay jugadores asociados a tu correo.</p>}
      {data.players.length > 0 && pendingPlayers.length === 0 && <p className="empty-state">Estás al día. No tenés cuotas pendientes; los pagos hechos están en <strong>Mis facturas</strong>.</p>}
      {pendingPlayers.map(player => <div key={player.enrollmentId} className="stack"><h3 className="row-title">{player.playerName} <Badge tone="info">{player.disciplineName}</Badge><span className="hint">{player.categoryName}</span></h3>
        <ul>{player.fees.map(fee => <li key={fee.feeId} className="fee-row"><label><input type="checkbox" checked={selected.includes(fee.feeId)} onChange={() => toggle(fee.feeId)} />
          <span className="row-title"><strong>Cuota {periodLabel(fee.period)}</strong> <Badge tone={feeTone(fee.status)}>{statusLabels[fee.status] ?? fee.status}</Badge></span></label>
          <span>{`${money(fee.amount)}${fee.lateCharge > 0 ? ` + recargo ${money(fee.lateCharge)}` : ''} = ${money(fee.totalDue)} · vence ${formatDate(fee.dueDate)}`}</span></li>)}</ul></div>)}
      {selectedDisciplines.size > 1 && <p className="notice">Para pagar online elegí cuotas de una sola disciplina: cada disciplina cobra en su propia cuenta.</p>}
      {pendingCount > 0 && <button disabled={selected.length === 0 || previewPayment.isPending} onClick={() => previewPayment.mutate()}>Ver detalle a pagar{selected.length ? ` (${selected.length})` : ''}</button>}
      {previewPayment.isError && <p role="alert">Alguna cuota elegida ya no está disponible. Actualizá la página.</p>}
      {preview && <div className="stack"><h3>Detalle previo</h3><div className="table-scroll"><table><thead><tr><th>Jugador</th><th>Disciplina</th><th>Período</th><th>Cuota</th><th>Recargo</th><th>Total</th></tr></thead>
        <tbody>{preview.items.map(item => <tr key={item.feeId}><td>{item.playerName}</td><td>{item.disciplineName}</td><td>{periodLabel(item.period)}</td><td>{money(item.amount)}</td><td>{money(item.lateCharge)}</td><td>{money(item.totalDue)}</td></tr>)}</tbody></table></div>
        <p><strong>Total: {money(preview.total)}</strong></p><p className="notice">{preview.notice}</p>
        {preview.onlinePaymentAvailable && preview.singleDiscipline && <div className="estimate"><p>Pago online: {money(preview.total)} + cargo de servicio {money(preview.serviceCharge)} = <strong>{money(preview.onlineTotal)}</strong></p>
          <button disabled={payOnline.isPending} onClick={() => payOnline.mutate()}>Pagar online {money(preview.onlineTotal)}</button>
          {payOnline.isError && <p role="alert">No fue posible iniciar el pago. Puede que alguna cuota ya tenga un pago en curso o que la pasarela no responda; probá de nuevo en unos minutos.</p>}</div>}</div>}
    </section>}
    {checkouts.data && checkouts.data.length > 0 && <section aria-labelledby="portal-checkouts-title"><h2 id="portal-checkouts-title">Pagos online recientes</h2>
      <ul>{checkouts.data.map((item: OnlineCheckoutResponse) => <li key={item.id}><span>{new Date(item.createdAt).toLocaleString('es-AR')} · {item.items.length} cuota(s) · {money(item.total)}</span><Badge tone={checkoutTone(item.status)}>{checkoutLabels[item.status] ?? item.status}</Badge></li>)}</ul></section>}
  </>;

  const receiptsPanel = <section aria-labelledby="portal-receipts-title"><h2 id="portal-receipts-title">Mis facturas</h2>
    <p className="hint">Comprobantes de los pagos que cancelaron cuotas de {others.length ? 'tus jugadores' : 'tu cuenta'}. No reemplazan la factura fiscal del club.</p>
    {receipts.isError && <p role="alert">No fue posible consultar tus comprobantes.</p>}
    {receipts.isLoading && <p className="hint">Cargando comprobantes…</p>}
    {receipts.data && receipts.data.length === 0 && <p className="empty-state">Todavía no hay pagos registrados.</p>}
    {receipts.data && receipts.data.length > 0 && <ul className="receipt-list">{receipts.data.map(receipt => <ReceiptCard key={receipt.paymentId} receipt={receipt} />)}</ul>}
  </section>;

  return <main className={shell} style={brandStyle ?? undefined}><ThemeSwitcher className="theme-corner" />
    {banner}
    <header className="profile" aria-labelledby="portal-profile-name">
      <span className="avatar" aria-hidden="true">{initials(me.data.fullName)}</span>
      <div className="profile-id"><p className="eyebrow">Mi perfil{identity.data ? '' : ` · ${me.data.clubName}`}</p>
        <h1 id="portal-profile-name">{me.data.fullName}</h1>
        <p className="profile-meta">{self && <span>DNI {formatDni(self.dni)}</span>}<span>{me.data.maskedEmail}</span></p></div>
      <button className="secondary" onClick={() => logout.mutate()}>Salir</button>
    </header>
    {others.length > 0 && <section aria-labelledby="portal-players-title" className="players-summary"><h2 id="portal-players-title" className="hint">{self ? 'También pagás por' : 'Jugadores a tu cargo'}</h2>
      <ul className="player-chips">{others.map(player => <li key={player.dni}><strong>{player.playerName}</strong> <span>DNI {formatDni(player.dni)}</span></li>)}</ul></section>}
    <p className="hint session-note">Sesión segura · se cierra tras 30 minutos sin actividad.</p>
    {checkout.data && <section aria-labelledby="portal-checkout-title" role="status" className="result"><h2 id="portal-checkout-title" className="row-title">Tu pago online <Badge tone={checkoutTone(checkout.data.status)}>{checkoutLabels[checkout.data.status] ?? checkout.data.status}</Badge></h2>
      <p>{checkoutMessages[checkout.data.status] ?? checkout.data.status}</p><p className="amount">{money(checkout.data.total)} ARS</p>
      {checkout.data.status === 'Pending' && checkout.data.redirectUrl && <a href={checkout.data.redirectUrl}>Volver a la pasarela de pago</a>}</section>}
    <Tabs label="Mi perfil" items={[
      { id: 'cuotas', label: 'Cuotas a pagar', count: pendingCount, content: feesPanel },
      { id: 'facturas', label: 'Mis facturas', count: receipts.data?.length, content: receiptsPanel },
    ]} />
    {preferences.data && <section aria-labelledby="portal-preferences-title"><details className="detail"><summary id="portal-preferences-title">Avisos por correo</summary>
      <ul>{preferences.data.map(item => <li key={item.type}><label><input type="checkbox" checked={item.enabled} disabled={item.critical || savePreference.isPending} onChange={event => savePreference.mutate({ type: item.type, enabled: event.target.checked })} />{item.label}</label>{item.critical && <span className="hint">Obligatorio para ingresar</span>}</li>)}</ul>
      {savePreference.isError && <p role="alert">No fue posible guardar la preferencia.</p>}</details></section>}
    <p className="powered-by">Pagos con <Wordmark /></p><p className="scope">Sin datos reales, Producción ni operaciones financieras.</p>
  </main>;
}

const receiptMethods: Record<string, string> = { ...paymentMethods, MercadoPago: 'Mercado Pago', Simulator: 'Pago online (simulado)' };
const normalizeName = (value: string) => value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/\s+/g, ' ').trim();
const sameName = (a: string, b: string) => normalizeName(a) === normalizeName(b);
const initials = (name: string) => name.split(/\s+/).filter(Boolean).slice(0, 2).map(part => part[0]!.toUpperCase()).join('');
const formatDni = (dni: string) => /^\d+$/.test(dni) ? Number(dni).toLocaleString('es-AR') : dni;
const formatDate = (iso: string) => { const [y, m, d] = iso.slice(0, 10).split('-'); return `${d}/${m}/${y}`; };
const periodLabel = (iso: string) => { const label = new Date(`${iso.slice(0, 7)}-15T12:00:00`).toLocaleDateString('es-AR', { month: 'long', year: 'numeric' }); return label.charAt(0).toUpperCase() + label.slice(1); };

/** CON-030 — Comprobante de un pago en "Mis facturas": resumen visible y detalle por cuota desplegable, imprimible. */
function ReceiptCard({ receipt }: { receipt: PortalReceiptResponse }) {
  const [printing, setPrinting] = useState(false);
  useEffect(() => {
    if (!printing) return;
    const done = () => setPrinting(false);
    window.addEventListener('afterprint', done, { once: true });
    window.print();
    return () => window.removeEventListener('afterprint', done);
  }, [printing]);
  const online = receipt.origin === 'Gateway';
  return <li className={`receipt${printing ? ' printing' : ''}`}>
    <details open={printing || undefined}>
      <summary><span className="receipt-head"><strong>Comprobante N° {receipt.number}</strong><span className="hint">{formatDate(receipt.paidOn)} · {online ? 'Online' : 'En el club'} · {receiptMethods[receipt.method] ?? receipt.method}</span></span>
        <span className="receipt-total">{money(receipt.total)} {receipt.currency}</span></summary>
      <div className="table-scroll"><table className="receipt-items"><thead><tr><th>Jugador</th><th>Disciplina</th><th>Período</th><th>Cuota</th><th>Recargo</th><th>Total</th></tr></thead>
        <tbody>{receipt.items.map(item => <tr key={item.feeId}><td data-label="Jugador">{item.playerName}</td><td data-label="Disciplina">{item.disciplineName}</td><td data-label="Período">{periodLabel(item.period)}</td><td data-label="Cuota">{money(item.feeAmount)}</td><td data-label="Recargo">{money(item.lateCharge)}</td><td data-label="Total">{money(item.amount)}</td></tr>)}</tbody></table></div>
      <dl className="receipt-sum"><div><dt>Cuotas</dt><dd>{money(receipt.feesTotal)}</dd></div>
        {receipt.serviceCharge > 0 && <div><dt>Cargo de servicio online</dt><dd>{money(receipt.serviceCharge)}</dd></div>}
        <div className="receipt-grand"><dt>Total pagado</dt><dd>{money(receipt.total)} {receipt.currency}</dd></div></dl>
      <button type="button" className="secondary no-print" onClick={() => setPrinting(true)}>Imprimir o guardar PDF</button>
    </details>
  </li>;
}

/** Logo de TuCuota: "tu" en el color principal y "cuota" en el secundario de la marca. */
function Wordmark() { return <span className="wordmark" role="img" aria-label="tucuota"><span className="wm-tu">tu</span><span className="wm-cuota">cuota</span></span>; }

/** CON-029 — Escudo del club: se sube como archivo (PNG, JPG o SVG, hasta 512 KB) y lo guarda TuCuota. */
function LogoUploader({ identity, headers }: { identity: ClubIdentityResponse; headers: typeof csrfHeaders }) {
  const [file, setFile] = useState<File | null>(null); const [inputKey, setInputKey] = useState(0);
  const preview = useMemo(() => file ? URL.createObjectURL(file) : null, [file]);
  useEffect(() => () => { if (preview) URL.revokeObjectURL(preview); }, [preview]);
  const tooBig = !!file && file.size > 512 * 1024;
  const done = () => { setFile(null); setInputKey(key => key + 1); queryClient.invalidateQueries({ queryKey: ['club-identity'] }); };
  const upload = useMutation({ mutationFn: async () => uploadTenantClubLogo(file!, '', { ...credentials, headers: await headers() }), onSuccess: done });
  const remove = useMutation({ mutationFn: async () => removeTenantClubLogo('', { ...credentials, headers: await headers() }), onSuccess: done });
  const current = preview ?? identity.logoUrl;
  return <div className="logo-uploader"><div className="logo-preview" aria-live="polite">{current ? <img src={current} alt={preview ? 'Vista previa del escudo' : `Escudo de ${identity.displayName}`} /> : <span>Sin escudo</span>}</div>
    <form onSubmit={event => { event.preventDefault(); upload.mutate(); }}>
      <label>Escudo del club<input key={inputKey} type="file" accept="image/png,image/jpeg,image/svg+xml,.png,.jpg,.jpeg,.svg" onChange={event => { upload.reset(); setFile(event.target.files?.[0] ?? null); }} /></label>
      <p className="hint">PNG, JPG o SVG de hasta 512 KB. Se recomienda fondo transparente y forma cuadrada.</p>
      <div className="actions"><button disabled={!file || tooBig || upload.isPending}>Subir escudo</button>
        {identity.logoUrl && !file && <button type="button" className="danger" disabled={remove.isPending} onClick={async () => { if (await confirmAction({ title: 'Quitar escudo', message: 'El portal del club va a mostrar sólo el nombre hasta que subas otro escudo.', confirmLabel: 'Quitar escudo' })) remove.mutate(); }}>Quitar escudo</button>}</div>
      {tooBig && <p role="alert">El archivo pesa más de 512 KB.</p>}
      {upload.isError && <p role="alert">No se pudo subir. Usá un PNG, JPG o SVG válido de hasta 512 KB; los SVG con scripts o enlaces externos no se aceptan.</p>}
      {upload.isSuccess && <p role="status">Escudo actualizado.</p>}{remove.isError && <p role="alert">No fue posible quitar el escudo.</p>}
    </form></div>;
}

/** CON-028 — Encabezado del portal con escudo y nombre visible del club; sin escudo (o si no carga) muestra sólo el nombre. */
function ClubBanner({ name, logoUrl }: { name: string; logoUrl?: string | null }) {
  const [logoFailed, setLogoFailed] = useState(false);
  return <div className="club-banner">{logoUrl && !logoFailed && <img src={logoUrl} alt={`Escudo de ${name}`} referrerPolicy="no-referrer" onError={() => setLogoFailed(true)} />}
    <div><p className="club-tag">Portal de pagos</p><p className="club-name">{name}</p></div></div>;
}

const roleLabels: Record<string, string> = { Superadministrator: 'Superadministración', Delegate: 'Administración del club', DisciplineAdministrator: 'Administración de disciplina' };

/** Sección activa del panel según `#hash`, para que atrás y adelante del navegador funcionen. */
// La pasarela vuelve a /cobros-online con ?connection=… o ?connection_error=…: se abre Pagos › Cuenta de cobro para mostrar el resultado.
const returnedFromGatewayConnection = () => { const params = new URLSearchParams(location.search); return params.has('connection') || params.has('connection_error'); };

function useHashView() {
  const [hash, setHash] = useState(() => location.hash.slice(1) || (returnedFromGatewayConnection() ? 'pagos' : ''));
  useEffect(() => { const update = () => setHash(location.hash.slice(1)); window.addEventListener('hashchange', update); return () => window.removeEventListener('hashchange', update); }, []);
  return hash;
}

/** Slug sugerido a partir del nombre: minúsculas, sin tildes y con guiones. */
const slugify = (value: string) => value.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 100);

type DisciplineDraft = { key: number; name: string; email: string; password: string };

/** Alta completa: club, administrador del club y cada disciplina con su administrador (opcional), en una sola operación. */
function ClubCreationForm() {
  const [name, setName] = useState(''); const [slug, setSlug] = useState(''); const [slugEdited, setSlugEdited] = useState(false);
  const [adminEmail, setAdminEmail] = useState(''); const [adminPassword, setAdminPassword] = useState('');
  const [rows, setRows] = useState<DisciplineDraft[]>([{ key: 1, name: '', email: '', password: '' }]);
  const [created, setCreated] = useState<string | null>(null);
  const update = (key: number, patch: Partial<DisciplineDraft>) => setRows(current => current.map(row => row.key === key ? { ...row, ...patch } : row));
  const reset = () => { setName(''); setSlug(''); setSlugEdited(false); setAdminEmail(''); setAdminPassword(''); setRows([{ key: Date.now(), name: '', email: '', password: '' }]); };
  const create = useMutation({
    mutationFn: async () => {
      const disciplines: CreateClubDisciplineRequest[] = rows.filter(row => row.name.trim() !== '').map(row => ({ name: row.name.trim(),
        administrator: row.email.trim() ? { email: row.email.trim(), password: row.password } : null }));
      return createClub({ name: name.trim(), slug, clubAdministrator: adminEmail.trim() ? { email: adminEmail.trim(), password: adminPassword } : null, disciplines },
        '', { ...credentials, headers: await csrfHeaders() });
    },
    onSuccess: club => { setCreated(club.name); reset(); queryClient.invalidateQueries({ queryKey: ['clubs'] }); },
  });
  const submit = (event: FormEvent) => { event.preventDefault(); setCreated(null); create.mutate(); };
  return <section aria-labelledby="club-create-title"><h2 id="club-create-title">Crear club</h2><p>Cargá el club con sus disciplinas. El administrador del club ve todo el club; cada administrador de disciplina opera sólo la suya.</p>
    <form className="club-create" onSubmit={submit}>
      <fieldset><legend>Club</legend>
        <label>Nombre<input required minLength={2} maxLength={200} value={name} onChange={event => { setName(event.target.value); if (!slugEdited) setSlug(slugify(event.target.value)); }} /></label>
        <label>Dirección del portal <span className="hint">Se usa en el enlace público de pagos.</span><input required pattern="[a-z0-9-]+" minLength={2} maxLength={100} value={slug} onChange={event => { setSlug(event.target.value.toLowerCase()); setSlugEdited(true); }} /></label>
      </fieldset>
      <fieldset><legend>Administrador del club</legend>
        <label>Correo<input type="email" value={adminEmail} onChange={event => setAdminEmail(event.target.value)} /></label>
        <label>Contraseña temporal<input type="password" minLength={12} required={adminEmail.trim() !== ''} value={adminPassword} onChange={event => setAdminPassword(event.target.value)} /></label>
      </fieldset>
      <fieldset><legend>Disciplinas</legend>
        {rows.map((row, index) => <div className="discipline-row" key={row.key}>
          <label>Disciplina {index + 1}<input minLength={2} maxLength={200} placeholder="Ej.: Fútbol" value={row.name} onChange={event => update(row.key, { name: event.target.value })} /></label>
          
          <label>Administrador de la disciplina (correo)<input type="email" value={row.email} onChange={event => update(row.key, { email: event.target.value })} /></label>
          <label>Contraseña temporal<input type="password" minLength={12} required={row.email.trim() !== ''} value={row.password} onChange={event => update(row.key, { password: event.target.value })} /></label>
          {rows.length > 1 && <button type="button" className="secondary" onClick={() => setRows(current => current.filter(item => item.key !== row.key))}>Quitar</button>}
        </div>)}
        <button type="button" className="secondary" onClick={() => setRows(current => [...current, { key: Date.now(), name: '', email: '', password: '' }])}>Agregar disciplina</button>
      </fieldset>
      <button disabled={create.isPending}>Crear club</button>
    </form>
    {created && <p role="status">Club {created} creado con sus disciplinas.</p>}
    {create.isError && <p role="alert">No fue posible crear el club. Revisá que la dirección no exista, que los correos no se repitan dentro del club y que las contraseñas tengan al menos 12 caracteres.</p>}
  </section>;
}

const roleOptions: Record<string, string> = { Delegate: 'Administrador del club', DisciplineAdministrator: 'Administrador de disciplina' };

/** Todos los administradores de club y de disciplina: alta en cualquier momento, contraseña temporal, baja y reactivación con motivo. */
function AdministratorsPanel({ clubs }: { clubs: ClubResponse[] }) {
  const [filterClub, setFilterClub] = useState(''); const [filterRole, setFilterRole] = useState(''); const [search, setSearch] = useState('');
  const [clubId, setClubId] = useState(''); const [kind, setKind] = useState<'club' | 'discipline'>('club'); const [disciplineId, setDisciplineId] = useState('');
  const [email, setEmail] = useState(''); const [password, setPassword] = useState('');
  const [action, setAction] = useState<{ id: string; type: 'deactivate' | 'reactivate' | 'password' } | null>(null);
  const [reason, setReason] = useState(''); const [newPassword, setNewPassword] = useState('');
  const administrators = useQuery({ queryKey: ['all-administrators'], queryFn: () => listAllAdministrators('', credentials) });
  const disciplines = useQuery({ queryKey: ['club-disciplines', clubId], queryFn: () => listClubDisciplines(clubId, '', credentials), enabled: clubId !== '' && kind === 'discipline' });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['all-administrators'] });
  const add = useMutation({ mutationFn: async () => addClubAdministrator(clubId, { email: email.trim(), password, disciplineId: kind === 'discipline' ? disciplineId : null }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: () => { setEmail(''); setPassword(''); refresh(); } });
  const change = useMutation({
    mutationFn: async (item: ClubAdministratorResponse) => {
      const init = { ...credentials, headers: await csrfHeaders() };
      if (action?.type === 'deactivate') return deactivateClubAdministrator(item.clubId, item.id, { reason }, '', init);
      if (action?.type === 'reactivate') return reactivateClubAdministrator(item.clubId, item.id, { reason }, '', init);
      return resetClubAdministratorPassword(item.clubId, item.id, { reason, newPassword }, '', init);
    },
    onSuccess: () => { setAction(null); setReason(''); setNewPassword(''); refresh(); },
  });
  const start = (id: string, type: 'deactivate' | 'reactivate' | 'password') => { setAction({ id, type }); setReason(''); setNewPassword(''); change.reset(); };
  const term = search.trim().toLowerCase();
  const rows = (administrators.data ?? []).filter(item => (!filterClub || item.clubId === filterClub) && (!filterRole || item.role === filterRole)
    && (!term || item.email.toLowerCase().includes(term) || (item.disciplineName ?? '').toLowerCase().includes(term)));
  const submit = (event: FormEvent) => { event.preventDefault(); add.mutate(); };
  return <>
    <section aria-labelledby="admin-add-title"><h2 id="admin-add-title">Agregar administrador</h2><p>Podés sumar administradores en cualquier momento, también cuando el club o la disciplina ya tienen uno.</p>
      <form className="form-grid" onSubmit={submit}>
        <label>Club<select required value={clubId} onChange={event => { setClubId(event.target.value); setDisciplineId(''); }}><option value="">Seleccionar</option>{clubs.filter(club => club.isActive).map(club => <option key={club.id} value={club.id}>{club.name}</option>)}</select></label>
        <label>Tipo<select value={kind} onChange={event => setKind(event.target.value as 'club' | 'discipline')}><option value="club">Administrador del club</option><option value="discipline">Administrador de disciplina</option></select></label>
        {kind === 'discipline' && <label>Disciplina<select required value={disciplineId} onChange={event => setDisciplineId(event.target.value)}><option value="">{clubId ? 'Seleccionar' : 'Elegí un club primero'}</option>{disciplines.data?.filter(item => item.isActive).map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>}
        <label>Correo<input type="email" required value={email} onChange={event => setEmail(event.target.value)} /></label>
        <label>Contraseña temporal<input type="password" required minLength={12} value={password} onChange={event => setPassword(event.target.value)} /></label>
        <button disabled={add.isPending}>Agregar administrador</button>
      </form>
      {add.isSuccess && <p role="status">Administrador agregado.</p>}
      {add.isError && <p role="alert">No fue posible agregarlo. Revisá que el correo no exista ya en ese club.</p>}
    </section>
    <section aria-labelledby="admin-list-title"><h2 id="admin-list-title">Administradores</h2>
      <form className="filters" onSubmit={event => event.preventDefault()}>
        <label>Club<select value={filterClub} onChange={event => setFilterClub(event.target.value)}><option value="">Todos</option>{clubs.map(club => <option key={club.id} value={club.id}>{club.name}</option>)}</select></label>
        <label>Tipo<select value={filterRole} onChange={event => setFilterRole(event.target.value)}><option value="">Todos</option>{Object.entries(roleOptions).map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label>
        <label>Buscar<input value={search} placeholder="Correo o disciplina" onChange={event => setSearch(event.target.value)} /></label>
      </form>
      {administrators.isSuccess && rows.length === 0 && <p>No hay administradores con ese filtro.</p>}
      <ul>{rows.map(item => <li key={item.id} className={action?.id === item.id ? 'stacked' : undefined}><div><strong>{item.email}</strong>
        <span className="row-title">{item.clubName} · {roleOptions[item.role] ?? item.role}{item.disciplineName ? ` · ${item.disciplineName}` : ''} <Badge tone={item.isActive ? 'success' : 'neutral'}>{item.isActive ? 'Activo' : 'Inactivo'}</Badge>{item.lockedUntil && <Badge tone="warning">Bloqueado</Badge>}</span></div>
        {action?.id === item.id
          ? <form className="inline-confirm" onSubmit={async event => { event.preventDefault(); if (action.type !== 'deactivate' || await confirmAction({ title: `¿Dar de baja a ${item.email}?`, message: 'La cuenta no podrá ingresar y se cierran sus sesiones abiertas. Podés reactivarla después.', confirmLabel: 'Dar de baja' })) change.mutate(item); }}>
              {action.type === 'password' && <label>Nueva contraseña temporal<input type="password" required minLength={12} value={newPassword} onChange={event => setNewPassword(event.target.value)} /></label>}
              <label>Motivo<input autoFocus required minLength={3} maxLength={500} value={reason} onChange={event => setReason(event.target.value)} /></label>
              <button className={action.type === 'deactivate' ? 'danger' : undefined} disabled={change.isPending || reason.trim().length < 3}>{action.type === 'deactivate' ? 'Confirmar baja' : action.type === 'reactivate' ? 'Confirmar reactivación' : 'Guardar contraseña'}</button>
              <button type="button" className="secondary" onClick={() => setAction(null)}>Cancelar</button>
              {change.isError && <p role="alert">No fue posible completar el cambio.</p>}</form>
          : <div className="row-actions"><button className="secondary" onClick={() => start(item.id, 'password')}>Restablecer contraseña</button>
              {item.isActive ? <button className="danger" onClick={() => start(item.id, 'deactivate')}>Dar de baja</button> : <button className="secondary" onClick={() => start(item.id, 'reactivate')}>Reactivar</button>}</div>}
      </li>)}</ul>
      {administrators.isError && <p role="alert">No fue posible consultar los administradores.</p>}
    </section>
  </>;
}

/** Lista de clubes con inactivación y reactivación; el motivo se pide en la misma fila. */
function ClubList({ clubs }: { clubs: ClubResponse[] }) {
  const [target, setTarget] = useState<string | null>(null); const [reason, setReason] = useState('');
  const change = useMutation({
    mutationFn: async ({ id, active }: { id: string; active: boolean }) => {
      const init = { ...credentials, headers: await csrfHeaders() };
      return active ? deactivateClub(id, { reason }, '', init) : reactivateClub(id, { reason }, '', init);
    },
    onSuccess: () => { setTarget(null); setReason(''); queryClient.invalidateQueries({ queryKey: ['clubs'] }); },
  });
  return <section aria-labelledby="club-title"><h2 id="club-title">Clubes</h2>
    {clubs.length === 0 && <p>Todavía no hay clubes. Creá uno desde la pestaña Crear club.</p>}
    <ul>{clubs.map(club => <li key={club.id}><div><strong>{club.name}</strong><span className="row-title">/{club.slug} <Badge tone={club.isActive ? 'success' : 'neutral'}>{club.isActive ? 'Activo' : 'Inactivo'}</Badge></span></div>
      {target === club.id
        ? <form className="inline-confirm" onSubmit={async event => { event.preventDefault(); if (!club.isActive || await confirmAction({ title: `¿Inactivar ${club.name}?`, message: 'Sus administradores no podrán operar y no se generarán cuotas mientras esté inactivo.', confirmLabel: 'Inactivar club' })) change.mutate({ id: club.id, active: club.isActive }); }}>
            <label>Motivo para {club.isActive ? 'inactivar' : 'reactivar'}<input autoFocus required minLength={3} maxLength={500} value={reason} onChange={event => setReason(event.target.value)} /></label>
            <button className={club.isActive ? 'danger' : undefined} disabled={change.isPending || reason.trim().length < 3}>{club.isActive ? 'Confirmar inactivación' : 'Confirmar reactivación'}</button>
            <button type="button" className="secondary" onClick={() => { setTarget(null); setReason(''); change.reset(); }}>Cancelar</button></form>
        : <button className={club.isActive ? 'danger' : 'secondary'} onClick={() => { setTarget(club.id); setReason(''); change.reset(); }}>{club.isActive ? 'Inactivar' : 'Reactivar'}</button>}
    </li>)}</ul>
    {change.isError && <p role="alert">No fue posible cambiar el estado del club.</p>}
  </section>;
}

function App() {
  const [email, setEmail] = useState(''); const [password, setPassword] = useState(''); const [loginChoices, setLoginChoices] = useState<LoginChoice[] | null>(null);
  const [recoveryEmail, setRecoveryEmail] = useState(''); const [authView, setAuthView] = useState<'login' | 'recovery'>('login');
  const [recoveryToken, setRecoveryToken] = useState(''); const [newPassword, setNewPassword] = useState('');
  const [newDelegateEmail, setNewDelegateEmail] = useState(''); const [newDelegatePassword, setNewDelegatePassword] = useState(''); const [deactivationReason, setDeactivationReason] = useState('');
  const [disciplineName, setDisciplineName] = useState('');
  const [disciplineAdminEmail, setDisciplineAdminEmail] = useState(''); const [disciplineAdminPassword, setDisciplineAdminPassword] = useState(''); const [disciplineAdminReason, setDisciplineAdminReason] = useState('');
  const [displayName, setDisplayName] = useState(''); const [primaryColor, setPrimaryColor] = useState('#28734F'); const [secondaryColor, setSecondaryColor] = useState('#F4F7F5'); const [coverImageUrl, setCoverImageUrl] = useState('');
  const session = useQuery({ queryKey: ['session'], queryFn: () => getAdministrativeSession('', credentials) });
  const isSuperadministrator = session.data?.role === 'Superadministrator';
  const isDelegate = session.data?.role === 'Delegate';
  const clubs = useQuery({ queryKey: ['clubs'], queryFn: () => listClubs('', credentials), enabled: session.isSuccess && isSuperadministrator });
  const delegates = useQuery({ queryKey: ['delegates'], queryFn: () => listTenantDelegates('', credentials), enabled: session.isSuccess && isDelegate });
  const disciplines = useQuery({ queryKey: ['disciplines'], queryFn: () => listTenantDisciplines('', credentials), enabled: session.isSuccess && isDelegate });
  const clubIdentity = useQuery({ queryKey: ['club-identity'], queryFn: () => getTenantClubIdentity('', credentials), enabled: session.isSuccess && isDelegate });
  const currentDiscipline = useQuery({ queryKey: ['current-discipline'], queryFn: () => getCurrentDiscipline('', credentials), enabled: session.data?.role === 'DisciplineAdministrator' });
  const disciplineAdministrators = useQuery({ queryKey: ['discipline-administrators'], queryFn: () => listDisciplineAdministrators('', credentials), enabled: session.data?.role === 'DisciplineAdministrator' });
  // Ingreso sin club: el correo identifica la cuenta. Si administra varios clubes, el servidor devuelve las opciones tras validar la contraseña.
  const login = useMutation({ mutationFn: async (choice?: LoginChoice) => createAdministrativeSession({ email, password, clubId: choice?.clubId ?? null, superadministrator: choice?.superadministrator ? true : null }, '', { ...credentials, headers: await csrfHeaders() }),
    onSuccess: data => { if (data.authenticated) { setLoginChoices(null); queryClient.invalidateQueries({ queryKey: ['session'] }); } else setLoginChoices(data.choices ?? []); } });
  const requestRecovery = useMutation({ mutationFn: async () => requestPasswordRecovery({ email: recoveryEmail }, '', { ...credentials, headers: await csrfHeaders() }) });
  const completeRecovery = useMutation({ mutationFn: async () => resetPassword({ token: recoveryToken, newPassword }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setRecoveryToken(''); setNewPassword(''); } });
  const logout = useMutation({ mutationFn: async () => deleteAdministrativeSession('', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { queryClient.clear(); location.reload(); } });
  const addTenantDelegate = useMutation({ mutationFn: async () => createTenantDelegate({ email: newDelegateEmail, password: newDelegatePassword }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setNewDelegateEmail(''); setNewDelegatePassword(''); queryClient.invalidateQueries({ queryKey: ['delegates'] }); } });
  const deactivateDelegate = useMutation({ mutationFn: async (accountId: string) => deactivateTenantDelegate(accountId, { reason: deactivationReason }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setDeactivationReason(''); queryClient.invalidateQueries({ queryKey: ['delegates'] }); } });
  const addDiscipline = useMutation({ mutationFn: async () => createTenantDiscipline({ name: disciplineName }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setDisciplineName(''); queryClient.invalidateQueries({ queryKey: ['disciplines'] }); } });
  const addDisciplineAdministrator = useMutation({ mutationFn: async () => createDisciplineAdministratorAsAdministrator({ email: disciplineAdminEmail, password: disciplineAdminPassword }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setDisciplineAdminEmail(''); setDisciplineAdminPassword(''); queryClient.invalidateQueries({ queryKey: ['discipline-administrators'] }); } });
  const deactivateDisciplineAdministrator = useMutation({ mutationFn: async (accountId: string) => deactivateDisciplineAdministratorAsAdministrator(accountId, { reason: disciplineAdminReason }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => { setDisciplineAdminReason(''); queryClient.invalidateQueries({ queryKey: ['discipline-administrators'] }); } });
  const updateIdentity = useMutation({ mutationFn: async () => updateTenantClubIdentity({ displayName, primaryColor, secondaryColor, coverImageUrl: coverImageUrl || null }, '', { ...credentials, headers: await csrfHeaders() }), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['club-identity'] }) });
  useEffect(() => { if (clubIdentity.data) { setDisplayName(clubIdentity.data.displayName); setPrimaryColor(clubIdentity.data.primaryColor); setSecondaryColor(clubIdentity.data.secondaryColor); setCoverImageUrl(clubIdentity.data.coverImageUrl ?? ''); } }, [clubIdentity.data]);
  const submit = (action: () => void) => (event: FormEvent) => { event.preventDefault(); action(); };
  const hashView = useHashView();

  const role = session.data?.role;
  const isDisciplineAdministrator = role === 'DisciplineAdministrator';
  const isTenant = isDelegate || isDisciplineAdministrator;
  const views: { id: string; label: string }[] = isSuperadministrator
    ? [{ id: 'clubes', label: 'Clubes' }, { id: 'comercial', label: 'Centro comercial' }, { id: 'pagos', label: 'Pagos y conciliación' }, { id: 'configuracion', label: 'Configuración' }, { id: 'buzon', label: 'Buzón de prueba' }]
    : isTenant ? [{ id: 'tablero', label: 'Tablero financiero' }, { id: 'padron', label: 'Padrón deportivo' }, { id: 'cuotas', label: 'Cuotas' }, { id: 'pagos', label: 'Pagos' },
      { id: 'comercial', label: 'Centro comercial' }, isDelegate ? { id: 'club', label: 'Club' } : { id: 'disciplina', label: 'Disciplina' }, { id: 'buzon', label: 'Buzón de prueba' }]
    : [];
  const view = views.find(item => item.id === hashView) ?? views[0];

  if (!session.isSuccess) return <main className="auth"><header><Wordmark /><h1>Ingresar</h1><p>Administración de cuotas por club.</p></header>
    <ThemeSwitcher className="theme-corner" />
{authView === 'login' ? <><section aria-labelledby="login-title"><h2 id="login-title">Iniciar sesión</h2><form onSubmit={submit(() => login.mutate())}>
      <label>Correo<input type="email" autoComplete="username" required value={email} onChange={event => { setEmail(event.target.value); setLoginChoices(null); }} /></label>
      <label>Contraseña<input type="password" autoComplete="current-password" required value={password} onChange={event => { setPassword(event.target.value); setLoginChoices(null); }} /></label>
      <button disabled={login.isPending}>Ingresar</button></form>
      {loginChoices && loginChoices.length > 0 && <div className="login-choices" role="group" aria-labelledby="login-choices-title"><h3 id="login-choices-title">¿Con qué cuenta querés entrar?</h3><p>Este correo administra más de un club.</p>
        <ul>{loginChoices.map(choice => <li key={`${choice.clubId ?? 'super'}`}><div><strong>{choice.clubName}</strong><span>{roleLabels[choice.role] ?? choice.role}{choice.disciplineName ? ` · ${choice.disciplineName}` : ''}</span></div><button disabled={login.isPending} onClick={() => login.mutate(choice)}>Entrar</button></li>)}</ul></div>}
      {login.isError && <p role="alert">Correo o contraseña incorrectos.</p>}
      <button type="button" className="link-button" onClick={() => setAuthView('recovery')}>¿Olvidaste tu contraseña?</button></section></> : <><section aria-labelledby="recovery-title"><h2 id="recovery-title">Recuperar contraseña</h2>
        <form onSubmit={submit(() => requestRecovery.mutate())}><label>Correo<input type="email" required value={recoveryEmail} onChange={event => setRecoveryEmail(event.target.value)} /></label><button disabled={requestRecovery.isPending}>Solicitar enlace</button></form>
        {requestRecovery.isSuccess && <p role="status">Si la cuenta existe, enviamos las instrucciones de recuperación.</p>}
        <h3>Usar enlace de recuperación</h3><form onSubmit={submit(() => completeRecovery.mutate())}><label>Token<input required value={recoveryToken} onChange={event => setRecoveryToken(event.target.value)} /></label><label>Nueva contraseña<input type="password" required minLength={12} value={newPassword} onChange={event => setNewPassword(event.target.value)} /></label><button disabled={completeRecovery.isPending}>Cambiar contraseña</button></form>
        {completeRecovery.isSuccess && <p role="status">Contraseña actualizada. Ya podés iniciar sesión.</p>}{completeRecovery.isError && <p role="alert">El enlace es inválido o venció.</p>}
        <button type="button" className="link-button" onClick={() => setAuthView('login')}>Volver a iniciar sesión</button>
      </section></>}
    <p className="scope">Sin datos reales, Producción ni operaciones financieras.</p></main>;

  const at = (id: string) => view?.id === id;
  return <div className="shell">
    <aside className="sidebar">
      <div className="brand"><span className="brand-text"><Wordmark />{session.data.clubSlug && <strong>{session.data.clubSlug}</strong>}<span>{roleLabels[session.data.role ?? ''] ?? session.data.role}</span>{currentDiscipline.data && <span className="brand-discipline">{currentDiscipline.data.name}</span>}</span></div>
      <nav className="nav" aria-label="Secciones">{views.map(item => <a key={item.id} href={`#${item.id}`} aria-current={item.id === view?.id ? 'page' : undefined}>{item.label}</a>)}</nav>
      <div className="sidebar-footer"><ThemeSwitcher /><span className="account">{session.data.email}</span><button className="secondary" onClick={() => logout.mutate()}>Cerrar sesión</button></div>
    </aside>
    <main className="content">
      <header className="page-header"><p className="eyebrow">{roleLabels[session.data.role ?? ''] ?? 'tucuota'}{currentDiscipline.data ? ` · ${currentDiscipline.data.name}` : ''}</p><h1>{view?.label ?? 'tucuota'}</h1></header>
      <InternalNotifications />
      {isTenant && at('tablero') && <Tabs label="Tablero financiero" items={[
        { id: 'mes', label: 'Mes actual', content: <FinancialDashboard isDelegate={isDelegate} mode="current" /> },
        { id: 'historico', label: 'Histórico', content: <FinancialDashboard isDelegate={isDelegate} mode="history" /> },
      ]} />}
      {isTenant && at('padron') && <Tabs label="Padrón deportivo" items={[
        { id: 'jugadores', label: 'Jugadores', content: <PlayerRoster key="activos" canWrite={isDisciplineAdministrator} /> },
        { id: 'inactivos', label: 'Jugadores inactivos', content: <PlayerRoster key="inactivos" canWrite={isDisciplineAdministrator} view="inactive" /> },
        { id: 'categorias', label: 'Categorías', content: isDisciplineAdministrator && <SportsRegistry part="categorias" canWrite /> },
        { id: 'importacion', label: 'Importación Excel', content: <SportsRegistry part="importacion" canWrite={isDisciplineAdministrator} /> },
      ]} />}
      {isTenant && at('cuotas') && <Tabs label="Cuotas" items={[
        { id: 'importes', label: 'Importes y calendario', content: <BillingFoundation part="importes" canWrite={isDisciplineAdministrator} /> },
        { id: 'cuotas', label: 'Cuotas emitidas', content: <BillingFoundation part="cuotas" canWrite={isDisciplineAdministrator} /> },
        { id: 'becas', label: 'Becas y beneficios', content: <BillingBenefits part="becas" canWrite={isDisciplineAdministrator} /> },
        { id: 'mora', label: 'Mora', content: <BillingBenefits part="mora" canWrite={isDisciplineAdministrator} /> },
        { id: 'generacion', label: 'Generación', content: <BillingFoundation part="generacion" canWrite={isDisciplineAdministrator} /> },
      ]} />}
      {isTenant && at('pagos') && <Tabs label="Pagos" initial={returnedFromGatewayConnection() ? 'cuenta' : undefined} items={[
        { id: 'movimientos', label: 'Movimientos', content: <PaymentHistory canWrite={isDisciplineAdministrator} /> },
        { id: 'registrar', label: 'Registrar pago externo', content: isDisciplineAdministrator && <ExternalPaymentForm /> },
        { id: 'revision', label: 'En revisión', content: isDisciplineAdministrator && <UncertainPayments superadmin={false} /> },
        { id: 'conciliacion', label: 'Conciliación', content: <Reconciliation canWrite={isDisciplineAdministrator} /> },
        { id: 'cuenta', label: 'Cuenta de cobro', content: isDisciplineAdministrator && <OnlineCollectionAccount /> },
      ]} />}
      {isTenant && at('comercial') && <TenantCommercial canWrite={isDisciplineAdministrator} />}
      {at('buzon') && <TestMailbox />}
      {isSuperadministrator && at('clubes') && <Tabs label="Clubes" items={[
        { id: 'clubes', label: 'Clubes', content: <ClubList clubs={clubs.data ?? []} /> },
        { id: 'alta', label: 'Crear club', content: <ClubCreationForm /> },
        { id: 'administradores', label: 'Administradores', content: <AdministratorsPanel clubs={clubs.data ?? []} /> },
      ]} />}
      {isSuperadministrator && at('comercial') && <CommercialCenter clubs={clubs.data ?? []} />}
      {isSuperadministrator && at('pagos') && <Tabs label="Pagos y conciliación" items={[
        { id: 'revision', label: 'En revisión', content: <UncertainPayments superadmin /> },
        { id: 'conciliacion', label: 'Conciliación', content: <ReconciliationAdmin clubs={clubs.data ?? []} /> },
      ]} />}
      {isSuperadministrator && at('configuracion') && <Tabs label="Configuración" items={[
        { id: 'proveedor', label: 'Proveedor de pagos', content: <PaymentProviderSettings /> },
        { id: 'evidencia', label: 'Retención de evidencia', content: <EvidenceRetentionSettings /> },
      ]} />}
      {isDelegate && at('club') && <Tabs label="Club" items={[
        { id: 'delegados', label: 'Delegados', content: <><section aria-labelledby="tenant-create-title"><h2 id="tenant-create-title">Agregar delegado</h2><form onSubmit={submit(() => addTenantDelegate.mutate())}>
          <label>Correo<input type="email" required value={newDelegateEmail} onChange={event => setNewDelegateEmail(event.target.value)} /></label><label>Contraseña temporal<input type="password" required minLength={12} value={newDelegatePassword} onChange={event => setNewDelegatePassword(event.target.value)} /></label><button disabled={addTenantDelegate.isPending}>Agregar delegado</button>
        </form>{addTenantDelegate.isError && <p role="alert">No fue posible agregar el delegado.</p>}</section>
        <section aria-labelledby="tenant-title"><h2 id="tenant-title">Delegados de {session.data.clubSlug}</h2><label>Motivo para la baja<input required minLength={3} maxLength={500} value={deactivationReason} onChange={event => setDeactivationReason(event.target.value)} /></label><ul>{delegates.data?.map(delegate => <li key={delegate.id}><div><strong>{delegate.email}</strong><span className="row-title"><Badge tone={delegate.isActive ? 'success' : 'neutral'}>{delegate.isActive ? 'Activo' : 'Inactivo'}</Badge></span></div>{delegate.isActive && <button className="danger" disabled={deactivateDelegate.isPending || deactivationReason.length < 3} onClick={async () => { if (await confirmAction({ title: `¿Desactivar a ${delegate.email}?`, message: 'La cuenta no podrá ingresar al club.', confirmLabel: 'Desactivar' })) deactivateDelegate.mutate(delegate.id); }}>Desactivar</button>}</li>)}</ul>{deactivateDelegate.isError && <p role="alert">No se puede desactivar al último delegado activo.</p>}{delegates.isError && <p role="alert">No fue posible consultar los delegados del club.</p>}</section></> },
        { id: 'disciplinas', label: 'Disciplinas', content: <><section aria-labelledby="disciplines-title"><h2 id="disciplines-title">Disciplinas</h2><form onSubmit={submit(() => addDiscipline.mutate())} className="club-form"><label>Nombre<input required minLength={2} maxLength={200} value={disciplineName} onChange={event => setDisciplineName(event.target.value)} /></label><button disabled={addDiscipline.isPending}>Crear disciplina</button></form><ul>{disciplines.data?.map(discipline => <li key={discipline.id}><strong>{discipline.name}</strong><span className="row-title"><Badge tone={discipline.isActive ? 'success' : 'neutral'}>{discipline.isActive ? 'Activa' : 'Inactiva'}</Badge></span></li>)}</ul>{addDiscipline.isError && <p role="alert">No fue posible crear la disciplina.</p>}{disciplines.isError && <p role="alert">No fue posible consultar las disciplinas.</p>}</section></> },
        { id: 'identidad', label: 'Identidad visual', content: <><section aria-labelledby="identity-title"><h2 id="identity-title">Identidad visual</h2>{clubIdentity.data && <LogoUploader identity={clubIdentity.data} headers={csrfHeaders} />}<form onSubmit={submit(() => updateIdentity.mutate())}><label>Nombre visible<input required minLength={2} maxLength={200} value={displayName} onChange={event => setDisplayName(event.target.value)} /></label><label>Color principal<input type="color" value={primaryColor} onChange={event => setPrimaryColor(event.target.value.toUpperCase())} /></label><label>Color secundario<input type="color" value={secondaryColor} onChange={event => setSecondaryColor(event.target.value.toUpperCase())} /></label><label>URL HTTPS de portada<input type="url" value={coverImageUrl} onChange={event => setCoverImageUrl(event.target.value)} /></label><button disabled={updateIdentity.isPending}>Guardar identidad</button></form>{updateIdentity.isSuccess && <p role="status">Identidad actualizada.</p>}{updateIdentity.isError && <p role="alert">No fue posible actualizar la identidad.</p>}</section></> },
      ]} />}
      {isDisciplineAdministrator && at('disciplina') && <>
        <section aria-labelledby="discipline-scope-title"><h2 id="discipline-scope-title">Ámbito de disciplina</h2>{currentDiscipline.data && <p><strong>{currentDiscipline.data.name}</strong> · /{currentDiscipline.data.slug}</p>}<h3>Agregar administrador</h3><form onSubmit={submit(() => addDisciplineAdministrator.mutate())}><label>Correo<input type="email" required value={disciplineAdminEmail} onChange={event => setDisciplineAdminEmail(event.target.value)} /></label><label>Contraseña temporal<input type="password" required minLength={12} value={disciplineAdminPassword} onChange={event => setDisciplineAdminPassword(event.target.value)} /></label><button disabled={addDisciplineAdministrator.isPending}>Agregar administrador</button></form><h3>Administradores</h3><label>Motivo para la baja<input minLength={3} maxLength={500} value={disciplineAdminReason} onChange={event => setDisciplineAdminReason(event.target.value)} /></label><ul>{disciplineAdministrators.data?.map(item => <li key={item.id}><div><strong>{item.email}</strong><span className="row-title"><Badge tone={item.isActive ? 'success' : 'neutral'}>{item.isActive ? 'Activo' : 'Inactivo'}</Badge></span></div>{item.isActive && <button className="danger" disabled={deactivateDisciplineAdministrator.isPending || disciplineAdminReason.length < 3} onClick={async () => { if (await confirmAction({ title: `¿Desactivar a ${item.email}?`, message: 'La cuenta no podrá ingresar a la disciplina.', confirmLabel: 'Desactivar' })) deactivateDisciplineAdministrator.mutate(item.id); }}>Desactivar</button>}</li>)}</ul>{deactivateDisciplineAdministrator.isError && <p role="alert">No se puede desactivar al último administrador activo.</p>}{addDisciplineAdministrator.isError && <p role="alert">No fue posible agregar el administrador.</p>}{(currentDiscipline.isError || disciplineAdministrators.isError) && <p role="alert">No fue posible consultar el ámbito asignado.</p>}</section></>}
      <p className="scope">Sin datos reales, Producción ni operaciones financieras.</p>
    </main>
  </div>;
}
createRoot(document.getElementById('root')!).render(<StrictMode><ConfirmHost /><QueryClientProvider client={queryClient}>{location.pathname.startsWith('/portal') ? <GuardianPortal /> : location.pathname.startsWith('/simulador-pago/autorizar') ? <GatewayAuthorizationSimulator /> : location.pathname.startsWith('/simulador-pago/') ? <GatewaySimulator /> : <App />}</QueryClientProvider></StrictMode>);
