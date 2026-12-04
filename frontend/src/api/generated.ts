// Generated from src/TuCuota.Api/openapi/TuCuota.Api.json.
// Do not edit manually; run npm run generate:client.

export interface AddClubAdministratorRequest {
  email: string;
  password: string;
  disciplineId?: string | null;
}

export interface AdministrativeAccountResponse {
  id: string;
  clubId: string;
  disciplineId: string | null;
  email: string;
  role: string;
  isActive: boolean;
  createdAt: string;
}

export interface AdministratorChangeRequest {
  reason: string;
  newPassword?: string | null;
}

export interface AntiforgeryTokenResponse {
  token: string;
  headerName: string;
}

export interface AssignBenefitRequest {
  enrollmentId: string;
  kind: string;
  value: number | null;
  scholarshipTypeId: string | null;
  startPeriod: string;
  endPeriod: string | null;
}

export interface AuthorizeContinuityRequest {
  until: string;
  expectedVersion: number;
}

export interface BenefitConflictResponse {
  code: string;
  message: string;
  conflicting: null | BenefitResponse;
  currentVersion: number | null;
}

export interface BenefitMutationResponse {
  benefit: BenefitResponse;
  replaced: null | BenefitResponse;
  currentFeeAdjustment: null | FeeAdjustmentResponse;
}

export interface BenefitResponse {
  id: string;
  enrollmentId: string;
  kind: string;
  value: number | null;
  scholarshipTypeId: string | null;
  scholarshipRuleVersionId: string | null;
  startPeriod: string;
  endPeriod: string | null;
  status: string;
  replacesBenefitId: string | null;
  replacedByBenefitId: string | null;
  createdBy: string;
  createdAt: string;
  version: number;
}

export interface BillingConfigurationResponse {
  id: string;
  clubId: string;
  disciplineId: string;
  generationDay: number;
  dueDay: number;
  timeZoneId: string;
  version: number;
  updatedAt: string;
}

export interface CancelContractVersionRequest {
  reason: string;
  expectedVersion: number;
}

export interface CategoryPriceResponse {
  id: string;
  categoryId: string;
  amount: number;
  currency: string;
  effectiveFrom: string;
  createdAt: string;
}

export interface ChangeContractConditionsRequest {
  conditions: ContractConditionsDto;
  expectedVersion: number;
}

export interface ChangeContractGraceRequest {
  graceEndMonth: string | null;
  expectedVersion: number;
}

export interface ChangeEnrollmentCategoryRequest {
  categoryId: string;
}

export interface ChangeScholarshipRulesRequest {
  kind: string;
  value: number;
  scope: string;
  expectedVersion: number;
}

export interface ChangeScholarshipStatusRequest {
  isActive: boolean;
  expectedVersion: number;
}

export interface ClubAdministratorResponse {
  id: string;
  clubId: string;
  clubName: string;
  disciplineId: string | null;
  disciplineName: string | null;
  email: string;
  role: string;
  isActive: boolean;
  createdAt: string;
  lockedUntil: string | null;
}

export interface ClubIdentityResponse {
  clubId: string;
  slug: string;
  displayName: string;
  logoUrl: string | null;
  primaryColor: string;
  secondaryColor: string;
  coverImageUrl: string | null;
  updatedAt: string;
}

export interface ClubResponse {
  id: string;
  name: string;
  slug: string;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
  inactivatedAt: string | null;
  reactivatedAt: string | null;
}

export interface ClubStatusRequest {
  reason: string;
}

export interface CommercialAlertResponse {
  id: string;
  clubId: string;
  disciplineId: string | null;
  contractId: string;
  kind: string;
  targetDate: string;
  thresholdDays: number;
  responsibleName: string;
  createdAt: string;
}

export interface CommercialContractResponse {
  id: string;
  clubId: string;
  disciplineId: string | null;
  responsibleName: string;
  graceEndMonth: string | null;
  continuityUntil: string | null;
  expiryDate: string | null;
  currentVersionId: string | null;
  version: number;
  versions: ContractVersionResponse[];
}

export interface ConfigureQrRequest {
  name: string | null;
  streetName: string | null;
  streetNumber: string | null;
  cityName: string | null;
  stateName: string | null;
  latitude?: number | null;
  longitude?: number | null;
}

export interface ConfirmContractVersionRequest {
  expectedVersion: number;
}

export interface ConfirmRegularizationRequest {
  expectedVersion: number;
}

export interface ContractChangeResponse {
  id: string;
  contractVersionId: string | null;
  kind: string;
  previousValues: string | null;
  newValues: string;
  reason: string | null;
  changedBy: string;
  changedAt: string;
}

export interface ContractConditionsDto {
  minimumPercentage: number;
  penaltyRate?: number;
}

export interface ContractVersionResponse {
  id: string;
  number: number;
  status: string;
  startMonth: string;
  endDate: string | null;
  minimumPercentage: number;
  penaltyRate: number;
  copiedFromVersionId: string | null;
  cancellationReason: string | null;
  confirmedBy: string | null;
  confirmedAt: string | null;
  cancelledBy: string | null;
  cancelledAt: string | null;
  version: number;
}

export interface CreateClubDisciplineRequest {
  name: string;
  slug?: string | null;
  administrator?: null | CreateFirstDisciplineAdministratorRequest;
}

export interface CreateClubRequest {
  name: string;
  slug: string;
  clubAdministrator?: null | CreateFirstDelegateRequest;
  disciplines?: CreateClubDisciplineRequest[] | null;
}

export interface CreateCommercialContractRequest {
  disciplineId: string | null;
  responsibleName: string;
  startMonth: string;
  endDate: string | null;
  conditions: ContractConditionsDto;
  graceEndMonth: string | null;
}

export interface CreateDisciplineRequest {
  name: string;
  slug?: string | null;
}

export interface CreateFirstDelegateRequest {
  email: string;
  password: string;
}

export interface CreateFirstDisciplineAdministratorRequest {
  email: string;
  password: string;
}

export interface CreateGuardianLinkRequest {
  enrollmentId: string;
  guardianFullName: string;
  guardianEmail: string;
}

export interface CreatePlayerEnrollmentRequest {
  dni: string;
  firstName: string;
  lastName: string;
  categoryId: string;
  birthDate?: string | null;
  phone?: string | null;
  email?: string | null;
  guardianName?: string | null;
  guardians?: EnrollmentGuardianRequest[] | null;
}

export interface CreatePortalCheckoutRequest {
  feeIds: string[];
  channel?: string | null;
}

export interface CreateScholarshipTypeRequest {
  name: string;
  kind: string;
  value: number;
}

export interface CreateSportsCategoryRequest {
  name: string;
}

export interface CurrentSessionResponse {
  authenticated: boolean;
  email: string | null;
  role?: string | null;
  clubId?: string | null;
  clubSlug?: string | null;
  disciplineId?: string | null;
  choices?: LoginChoice[] | null;
}

export interface DashboardTotalsResponse {
  activePlayers: number;
  feesIssued: number;
  nominalBaseAmount: number;
  nominalAmount: number;
  feesPaid: number;
  feesPending: number;
  feesOverdue: number;
  pendingNotDue: number;
  overdueAmount: number;
  overdueLateCharges: number;
  overdueTotal: number;
  payments: number;
  collectedExternal: number;
  collectedExternalLateCharges: number;
  collectedOnline: number;
  collectedOnlineLateCharges: number;
  platformCommission: number | null;
  gatewayCost: number | null;
  net: number;
  onlineApproved: number;
  onlineSettled: number;
  onlinePendingSettlement: number;
  gatewayCostPendingPayments: number;
}

export interface DecideSettlementRequest {
  decision: string;
  finalAmount: number | null;
  justification: string | null;
  expectedVersion: number;
}

export interface DelegateStatusRequest {
  reason: string;
}

export interface DisciplineDashboardResponse {
  disciplineId: string;
  disciplineName: string;
  totals: DashboardTotalsResponse;
  evolution: MonthlyPointResponse[];
}

export interface DisciplineResponse {
  id: string;
  clubId: string;
  name: string;
  slug: string;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
  inactivatedAt: string | null;
  reactivatedAt: string | null;
}

export interface DisciplineStatusRequest {
  reason: string;
}

export interface EditContractVersionRequest {
  startMonth: string;
  endDate: string | null;
  conditions: ContractConditionsDto;
  expectedVersion: number;
}

export interface EndBenefitRequest {
  endPeriod: string;
  expectedVersion: number;
}

export interface EnrollmentGuardianRequest {
  fullName: string;
  email: string;
}

export interface EvidenceAccessResponse {
  downloadUrl: string;
  expiresAt: string;
}

export interface EvidenceRetentionResponse {
  years: number;
  reason: string;
  setBy: string;
  setAt: string | null;
}

export interface EvidenceRetentionStatusResponse {
  current: EvidenceRetentionResponse;
  history: EvidenceRetentionResponse[];
}

export interface FeeAdjustmentResponse {
  id: string;
  feeId: string;
  previousBenefitId: string | null;
  benefitId: string | null;
  previousAmount: number;
  newAmount: number;
  previousLateCharge: number;
  newLateCharge: number;
  reason: string;
  changedBy: string;
  changedAt: string;
}

export interface FeeAmountDueResponse {
  id: string;
  enrollmentId: string;
  categoryId: string;
  period: string;
  dueDate: string;
  baseAmount: number;
  amount: number;
  currency: string;
  status: string;
  benefitId: string | null;
  benefitKind: string | null;
  benefitValue: number | null;
  asOf: string;
  isOverdue: boolean;
  inGracePeriod: boolean;
  daysOverdue: number;
  lateCharge: number;
  totalDue: number;
  lateChargePolicy: LateChargePolicySnapshotResponse;
  version: number;
}

export interface FeeGenerationRunResponse {
  id: string;
  period: string;
  status: string;
  scheduledAt: string;
  startedAt: string;
  completedAt: string | null;
  generatedCount: number;
  errorCode: string | null;
}

export interface FeeRegularizationItemResponse {
  id: string;
  enrollmentId: string;
  categoryId: string;
  period: string;
  dueDate: string;
  baseAmount: number;
  amount: number;
  currency: string;
  benefitId: string | null;
  benefitKind: string | null;
  excluded: boolean;
  exclusionReason: string | null;
  feeId: string | null;
  version: number;
}

export interface FeeRegularizationResponse {
  id: string;
  status: string;
  createdBy: string;
  createdAt: string;
  confirmedBy: string | null;
  confirmedAt: string | null;
  version: number;
  items: FeeRegularizationItemResponse[];
}

export interface FeeResponse {
  id: string;
  enrollmentId: string;
  categoryId: string;
  period: string;
  dueDate: string;
  baseAmount: number;
  amount: number;
  currency: string;
  status: string;
  createdAt: string;
  settledAt: string | null;
  settlementOrigin: string | null;
}

export interface FinancialDashboardResponse {
  from: string;
  to: string;
  categoryId: string | null;
  asOf: string;
  generatedAt: string;
  currency: string;
  totals: DashboardTotalsResponse;
  evolution: MonthlyPointResponse[];
  disciplines: DisciplineDashboardResponse[];
}

export interface FinancialEvidenceResponse {
  id: string;
  checkoutId: string;
  rootId: string;
  previousVersionId: string | null;
  version: number;
  kind: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  sha256: string;
  correctionReason: string | null;
  uploadedBy: string;
  uploadedByRole: string;
  uploadedAt: string;
  replacedAt: string | null;
  replacedById: string | null;
  fileDeletedAt: string | null;
}

export interface GatewayConnectionResponse {
  id: string;
  provider: string;
  status: string;
  sellerAccountId: string;
  sellerLabel: string;
  tokenExpiresAt: string;
  lastRefreshedAt: string | null;
  activatedAt: string;
  activatedBy: string;
  endedAt: string | null;
  endReason: string | null;
  health: string;
  consecutiveFailures: number;
  lastCheckedAt: string | null;
  lastCheckError: string | null;
  healthChangedAt: string | null;
  qrEnabled?: boolean;
  qrAddress?: string | null;
  qrConfiguredAt?: string | null;
}

export interface GatewayConnectionStatusResponse {
  gatewayConfigured: boolean;
  provider: string | null;
  operational: boolean;
  canManage: boolean;
  active: null | GatewayConnectionResponse;
  history: GatewayConnectionResponse[];
  unavailableReason?: string | null;
  linkingAllowed?: boolean;
  providerBlock?: string;
}

export interface GatewayCostRateResponse {
  id: string;
  provider: string;
  rate: number;
  effectiveFrom: string;
  setBy: string;
  notes: string | null;
}

export interface GatewayProviderSettingResponse {
  id: string | null;
  provider: string;
  catalogEnabled: boolean;
  globalBlock: string;
  monitorIntervalMinutes: number;
  failureThreshold: number;
  revalidateSince: string | null;
  reason: string;
  setBy: string;
  setAt: string | null;
  uncertainAlertHours: number;
}

export interface GatewayProviderStatusResponse {
  current: GatewayProviderSettingResponse;
  history: GatewayProviderSettingResponse[];
}

export interface GuardianLinkResponse {
  id: string;
  disciplineId: string;
  enrollmentId: string;
  playerName: string;
  guardianId: string;
  guardianFullName: string;
  guardianEmail: string;
  guardianEmailVerified: boolean;
  createdAt: string;
  revokedAt: string | null;
  revocationReason: string | null;
}

export interface HttpValidationProblemDetails {
  type?: string | null;
  title?: string | null;
  status?: number | null;
  detail?: string | null;
  instance?: string | null;
  errors?: string;
}

export interface IFormFile {
}

export interface InternalNotificationResponse {
  id: string;
  clubId: string;
  disciplineId: string;
  incidentId: string;
  type: string;
  title: string;
  detail: string;
  createdAt: string;
  updatedAt: string;
  readAt: string | null;
  resolvedAt: string | null;
  incidentStatus: string;
  occurrences: number;
  resolutionSource: string | null;
}

export interface LateChargePolicyResponse {
  id: string;
  number: number;
  enabled: boolean;
  graceDays: number;
  mode: string | null;
  fixedAmount: number | null;
  percentage: number | null;
  tiers: LateChargeTierDto[];
  createdAt: string;
}

export interface LateChargePolicySnapshotResponse {
  enabled: boolean;
  graceDays: number;
  mode: string | null;
  fixedAmount: number | null;
  percentage: number | null;
  tiers: LateChargeTierDto[];
}

export interface LateChargeTierDto {
  fromDay: number;
  percentage: number;
}

export interface LoginChoice {
  clubId: string | null;
  clubName: string;
  role: string;
  disciplineName: string | null;
  superadministrator: boolean;
}

export interface LoginRequest {
  email: string;
  password: string;
  clubId?: string | null;
  superadministrator?: boolean | null;
}

export interface MonthlyClosureResponse {
  id: string;
  contractId: string;
  contractVersionId: string;
  month: string;
  countedPayments: number;
  totalPaidFees: number;
  minimumPercentage: number;
  minimumPayments: number;
  missingPayments: number;
  averageFeeAmount: number;
  penaltyRate: number;
  graceExempt: boolean;
  charge: number;
  settlementId: string | null;
  closedAt: string;
}

export interface MonthlyPointResponse {
  month: string;
  issued: number;
  collectedExternal: number;
  collectedOnline: number;
  outstanding: number;
}

export interface OnlineCheckoutItemResponse {
  feeId: string;
  enrollmentId: string;
  period: string;
  feeAmount: number;
  lateCharge: number;
  amount: number;
  serviceCharge: number;
}

export interface OnlineCheckoutResponse {
  id: string;
  disciplineId: string;
  provider: string;
  status: string;
  statusDetail: string | null;
  currency: string;
  feesTotal: number;
  serviceCharge: number;
  serviceChargeRate: number;
  total: number;
  pricedOn: string;
  createdAt: string;
  expiresAt: string;
  redirectUrl: string | null;
  paymentId: string | null;
  resolvedAt: string | null;
  lastSyncedAt: string | null;
  items: OnlineCheckoutItemResponse[];
  channel?: string;
  qrData?: string | null;
}

export interface OnlineNetEstimateResponse {
  provider: string;
  onlinePaymentAvailable: boolean;
  amount: number;
  serviceChargeRate: number;
  serviceCharge: number;
  payerTotal: number;
  gatewayRate: number | null;
  estimatedGatewayCost: number | null;
  estimatedNet: number | null;
}

export interface OnlineSettlementResponse {
  id: string;
  disciplineId: string;
  checkoutId: string;
  paymentId: string;
  provider: string;
  externalReference: string;
  providerPaymentId: string | null;
  recipient: string | null;
  approvedAt: string;
  paidOn: string;
  expectedGross: number;
  expectedPlatformFee: number;
  feesAmount: number;
  currency: string;
  status: string;
  settledGross: number | null;
  gatewayFee: number | null;
  platformFee: number | null;
  netAmount: number | null;
  expectedReleaseAt: string | null;
  settledAt: string | null;
  lastCheckedAt: string | null;
  lastError: string | null;
}

export interface PaymentAllocationResponse {
  feeId: string;
  enrollmentId: string;
  period: string;
  feeAmount: number;
  lateCharge: number;
  amount: number;
  currency: string;
}

export interface PaymentDiscrepancyResponse {
  id: string;
  kind: string;
  providerPaymentId: string | null;
  amount: number | null;
  detail: string;
  detectedAt: string;
  status: string;
}

export interface PaymentResponse {
  id: string;
  clubId: string;
  disciplineId: string;
  origin: string;
  method: string;
  methodDetail: string | null;
  paidOn: string;
  amount: number;
  currency: string;
  status: string;
  registeredBy: string;
  registeredByRole: string;
  registeredAt: string;
  notes: string | null;
  allocations: PaymentAllocationResponse[];
  reversal?: null | PaymentReversalResponse;
}

export interface PaymentReversalResponse {
  id: string;
  reason: string;
  reversedBy: string;
  reversedByRole: string;
  reversedAt: string;
}

export interface PersistenceStatusResponse {
  provider: string;
  schema: string;
  configured: boolean;
  canConnect: boolean | null;
}

export interface PlayerEnrollmentResponse {
  enrollmentId: string;
  playerId: string;
  profileId: string;
  clubId: string;
  disciplineId: string;
  categoryId: string;
  categoryName: string;
  dni: string;
  firstName: string;
  lastName: string;
  birthDate: string | null;
  phone: string | null;
  email: string | null;
  guardianName: string | null;
  isActive: boolean;
  createdAt: string;
}

export interface PortalAccessStartRequest {
  clubSlug: string;
  dni: string;
}

export interface PortalAccessStartResponse {
  destinations: PortalDestinationResponse[];
}

export interface PortalCodeRequest {
  clubSlug: string;
  dni: string;
  destinationId: string;
}

export interface PortalCodeResponse {
  challengeId: string;
  codeLifetimeSeconds: number;
  resendAfterSeconds: number;
}

export interface PortalDestinationResponse {
  id: string;
  maskedEmail: string;
}

export interface PortalFeeResponse {
  feeId: string;
  period: string;
  dueDate: string;
  amount: number;
  lateCharge: number;
  totalDue: number;
  status: string;
  paidAt: string | null;
}

export interface PortalFeesResponse {
  asOf: string;
  currency: string;
  totalDue: number;
  players: PortalPlayerResponse[];
}

export interface PortalMeResponse {
  guardianId: string;
  fullName: string;
  maskedEmail: string;
  clubId: string;
  clubName: string;
  clubSlug: string;
  sessionExpiresAt: string;
}

export interface PortalNotificationPreferenceResponse {
  type: string;
  label: string;
  critical: boolean;
  enabled: boolean;
}

export interface PortalPaymentPreviewItemResponse {
  feeId: string;
  enrollmentId: string;
  playerName: string;
  disciplineName: string;
  period: string;
  dueDate: string;
  amount: number;
  lateCharge: number;
  totalDue: number;
  serviceCharge: number;
  onlineTotal: number;
}

export interface PortalPaymentPreviewRequest {
  feeIds: string[];
}

export interface PortalPaymentPreviewResponse {
  asOf: string;
  currency: string;
  items: PortalPaymentPreviewItemResponse[];
  total: number;
  onlinePaymentAvailable: boolean;
  notice: string;
  serviceChargeRate: number;
  serviceCharge: number;
  onlineTotal: number;
  singleDiscipline: boolean;
  qrPaymentAvailable?: boolean;
}

export interface PortalPlayerResponse {
  enrollmentId: string;
  playerName: string;
  disciplineId: string;
  disciplineName: string;
  categoryName: string;
  totalDue: number;
  fees: PortalFeeResponse[];
}

export interface PortalVerifyRequest {
  clubSlug: string;
  challengeId: string;
  code: string;
}

export interface ReactivateResponsibleRequest {
  enableRegularization: boolean;
}

export interface ReconciliationDifferenceResponse {
  id: string;
  clubId: string;
  disciplineId: string;
  provider: string;
  kind: string;
  checkoutId: string;
  paymentId: string | null;
  operationReference: string;
  recipient: string | null;
  expectedAmount: number;
  settledAmount: number | null;
  differenceAmount: number;
  detail: string | null;
  status: string;
  detectedAt: string;
  lastSeenAt: string;
  clearedAt: string | null;
  alertedAt: string | null;
  reviewStartedBy: string | null;
  reviewStartedAt: string | null;
  resolutionTypeId: string | null;
  resolutionTypeName: string | null;
  resolutionTypeDescription: string | null;
  resolutionReason: string | null;
  resolvedBy: string | null;
  resolvedAt: string | null;
  reopenedFromId: string | null;
  reopenReason: string | null;
  reopenedById: string | null;
}

export interface ReconciliationRunItemResponse {
  checkoutId: string;
  outcome: string;
  detail: string | null;
  checkedAt: string;
}

export interface ReconciliationRunResponse {
  id: string;
  disciplineId: string;
  provider: string;
  trigger: string;
  scheduledFor: string | null;
  mode: string;
  from: string | null;
  to: string | null;
  operation: string | null;
  requestedBy: string | null;
  requestedRole: string | null;
  startedAt: string;
  finishedAt: string | null;
  result: string;
  processed: number;
  settled: number;
  pending: number;
  missing: number;
  reversed: number;
  errors: number;
  differencesCreated: number;
  differencesUpdated: number;
  errorSummary: string | null;
}

export interface ReconciliationSettingResponse {
  intervalHours: number;
  alertDays: number;
  changedBy: string;
  changedAt: string;
  reason: string | null;
}

export interface ReconciliationSettingsStatusResponse {
  current: ReconciliationSettingResponse;
  history: ReconciliationSettingResponse[];
  allowedIntervals: number[];
  minAlertDays: number;
  maxAlertDays: number;
}

export interface RecordSettlementPaymentRequest {
  method: string;
  paidOn: string;
  expectedVersion: number;
}

export interface RegisterExternalPaymentRequest {
  feeIds: string[];
  method: string;
  methodDetail: string | null;
  paidOn: string;
  amount: number;
  notes: string | null;
}

export interface ReopenDifferenceRequest {
  reason: string | null;
}

export interface ReplaceBenefitRequest {
  replacement: AssignBenefitRequest;
  confirmed: boolean;
  expectedVersion: number;
}

export interface RequestPasswordRecoveryRequest {
  email: string;
}

export interface ResetPasswordRequest {
  token: string;
  newPassword: string;
}

export interface ResolutionTypeChangeResponse {
  resolutionTypeId: string;
  changedBy: string;
  changedAt: string;
  before: string | null;
  after: string;
}

export interface ResolutionTypeResponse {
  id: string;
  name: string;
  description: string;
  isActive: boolean;
  updatedAt: string;
}

export interface ResolveDifferenceRequest {
  resolutionTypeId: string | null;
  reason: string | null;
}

export interface ResolveIncidentRequest {
  note: string | null;
}

export interface ResolveUncertainPaymentRequest {
  justification: string | null;
  operationReference: string | null;
  evidenceIds: string[] | null;
}

export interface ReversePaymentRequest {
  reason: string;
}

export interface ReviewRegularizationItemRequest {
  dueDate: string;
  excluded: boolean;
  reason: string | null;
  expectedVersion: number;
}

export interface RevokeGatewayConnectionRequest {
  reason: string | null;
}

export interface RevokeGuardianLinkRequest {
  reason: string;
}

export interface SaveResolutionTypeRequest {
  name: string;
  description: string;
  isActive?: boolean;
}

export interface ScholarshipRuleResponse {
  id: string;
  number: number;
  kind: string;
  value: number;
  changeScope: string;
  createdAt: string;
}

export interface ScholarshipTypeResponse {
  id: string;
  name: string;
  isActive: boolean;
  version: number;
  currentRule: ScholarshipRuleResponse;
  history: ScholarshipRuleResponse[];
}

export interface SetEvidenceRetentionRequest {
  years: number;
  reason: string | null;
}

export interface SetGatewayCostRateRequest {
  provider: string;
  rate: number;
  notes: string | null;
}

export interface SetGatewayProviderSettingRequest {
  catalogEnabled: boolean;
  globalBlock: string | null;
  monitorIntervalMinutes: number;
  failureThreshold: number;
  reason: string | null;
  uncertainAlertHours?: number | null;
}

export interface SetReconciliationSettingRequest {
  intervalHours: number;
  alertDays: number;
  reason: string | null;
}

export interface SettlementResponse {
  id: string;
  contractId: string;
  disciplineId: string | null;
  month: string;
  responsibleName: string;
  originalAmount: number;
  finalAmount: number | null;
  status: string;
  decision: string | null;
  justification: string | null;
  decidedBy: string | null;
  decidedAt: string | null;
  dueDate: string | null;
  paymentMethod: string | null;
  paidOn: string | null;
  paymentRecordedBy: string | null;
  version: number;
}

export interface SportsCategoryResponse {
  id: string;
  clubId: string;
  disciplineId: string;
  name: string;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface SportsImportBatchResponse {
  id: string;
  originalFileName: string;
  fileHash: string;
  totalRows: number;
  validRows: number;
  duplicateRows: number;
  errorRows: number;
  status: string;
  importedRows: number;
  uploadedBy: string;
  createdAt: string;
  confirmedBy: string | null;
  confirmedAt: string | null;
  rows: SportsImportRowResponse[];
}

export interface SportsImportRowResponse {
  rowNumber: number;
  classification: string;
  errorCode: string | null;
  dni: string | null;
  firstName: string | null;
  lastName: string | null;
  categoryName: string | null;
  categoryId: string | null;
  birthDate: string | null;
  phone: string | null;
  email: string | null;
  guardianName: string | null;
  isExcluded: boolean;
  excludedBy: string | null;
  excludedAt: string | null;
}

export interface StartGatewayConnectionResponse {
  challengeId: string;
  expiresInSeconds: number;
  resendAfterSeconds: number;
  maskedEmail: string;
}

export interface StartReconciliationRunRequest {
  mode: string;
  from?: string | null;
  to?: string | null;
  operation?: string | null;
  disciplineId?: string | null;
}

export interface SuspendResponsibleRequest {
  reason: string;
}

export interface SuspensionResponse {
  id: string;
  contractId: string;
  disciplineId: string | null;
  suspendedOn: string;
  reason: string;
  suspendedBy: string;
  reactivatedOn: string | null;
  reactivatedBy: string | null;
  regularizationEnabled: boolean | null;
  regularizableMonths: string[];
}

export interface SystemStatusResponse {
  service: string;
  status: string;
  persistence: string;
}

export interface UncertainPaymentItemResponse {
  feeId: string;
  period: string;
  amount: number;
}

export interface UncertainPaymentResponse {
  checkoutId: string;
  clubId: string;
  disciplineId: string;
  provider: string;
  status: string;
  statusDetail: string | null;
  externalReference: string;
  providerReference: string | null;
  providerPaymentId: string | null;
  total: number;
  currency: string;
  createdAt: string;
  uncertainSince: string | null;
  uncertainAlertedAt: string | null;
  items: UncertainPaymentItemResponse[];
  evidence: FinancialEvidenceResponse[];
  resolution: null | UncertainResolutionResponse;
  discrepancies: PaymentDiscrepancyResponse[];
}

export interface UncertainResolutionResponse {
  id: string;
  operationReference: string;
  justification: string;
  evidenceIds: string[];
  feeIds: string[];
  providerStateAtResolution: string;
  resolvedBy: string;
  resolvedAt: string;
  flaggedAt: string | null;
  flagReason: string | null;
}

export interface UpdateBillingConfigurationRequest {
  generationDay: number;
  dueDay: number;
  expectedVersion: number;
}

export interface UpdateCategoryPriceRequest {
  amount: number;
}

export interface UpdateClubIdentityRequest {
  displayName: string;
  primaryColor: string;
  secondaryColor: string;
  coverImageUrl: string | null;
}

export interface UpdateEnrollmentStatusRequest {
  isActive: boolean;
}

export interface UpdateGuardianLinkRequest {
  guardianFullName: string;
  guardianEmail: string;
}

export interface UpdateLateChargePolicyRequest {
  enabled: boolean;
  graceDays: number;
  mode: string | null;
  fixedAmount: number | null;
  percentage: number | null;
  tiers: LateChargeTierDto[] | null;
  expectedNumber: number;
}

export interface UpdatePlayerProfileRequest {
  firstName: string;
  lastName: string;
  birthDate?: string | null;
  phone?: string | null;
  email?: string | null;
  guardianName?: string | null;
}

export interface UpdatePortalNotificationPreferenceRequest {
  type: string;
  enabled: boolean;
}

export interface UpdateSportsCategoryRequest {
  name: string;
}

export interface UpdateSportsCategoryStatusRequest {
  isActive: boolean;
}

export interface UpdateSportsImportRowExclusionRequest {
  isExcluded: boolean;
}

export interface VerifyGatewayConnectionRequest {
  challengeId: string;
  code: string | null;
}

export interface VerifyGatewayConnectionResponse {
  authorizationUrl: string;
}

export async function updateSportsCategory(categoryId: string, body: UpdateSportsCategoryRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/sports/categories/${categoryId}`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateSportsCategory failed with HTTP ${response.status}.`);
  return;
}

export async function updateSportsCategoryStatus(categoryId: string, body: UpdateSportsCategoryStatusRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/sports/categories/${categoryId}/status`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateSportsCategoryStatus failed with HTTP ${response.status}.`);
  return;
}

export async function updatePlayerProfile(profileId: string, body: UpdatePlayerProfileRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/sports/profiles/${profileId}`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdatePlayerProfile failed with HTTP ${response.status}.`);
  return;
}

export async function updatePlayerEnrollmentStatus(enrollmentId: string, body: UpdateEnrollmentStatusRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/sports/enrollments/${enrollmentId}/status`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdatePlayerEnrollmentStatus failed with HTTP ${response.status}.`);
  return;
}

export async function deletePlayerEnrollment(enrollmentId: string, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/sports/enrollments/${enrollmentId}`, { ...init, method: 'DELETE', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DeletePlayerEnrollment failed with HTTP ${response.status}.`);
  return;
}

export async function changePlayerEnrollmentCategory(enrollmentId: string, body: ChangeEnrollmentCategoryRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/sports/enrollments/${enrollmentId}/category`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ChangePlayerEnrollmentCategory failed with HTTP ${response.status}.`);
  return;
}

export async function listPlayerEnrollmentCategoryHistory(enrollmentId: string, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/sports/enrollments/${enrollmentId}/category-history`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListPlayerEnrollmentCategoryHistory failed with HTTP ${response.status}.`);
  return;
}

export async function listSportsImportBatches(baseUrl = '', init?: RequestInit): Promise<SportsImportBatchResponse[]> {
  const response = await fetch(`${baseUrl}/api/sports/imports`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListSportsImportBatches failed with HTTP ${response.status}.`);
  return response.json() as Promise<SportsImportBatchResponse[]>;
}

export async function getSportsImportBatch(batchId: string, baseUrl = '', init?: RequestInit): Promise<SportsImportBatchResponse> {
  const response = await fetch(`${baseUrl}/api/sports/imports/${batchId}`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetSportsImportBatch failed with HTTP ${response.status}.`);
  return response.json() as Promise<SportsImportBatchResponse>;
}

export async function previewSportsImport(file: File, baseUrl = '', init?: RequestInit): Promise<SportsImportBatchResponse> {
  const form = new FormData();
  form.append('file', file);
  const response = await fetch(`${baseUrl}/api/sports/imports/preview`, { ...init, method: 'POST', body: form, headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`PreviewSportsImport failed with HTTP ${response.status}.`);
  return response.json() as Promise<SportsImportBatchResponse>;
}

export async function updateSportsImportRowExclusion(batchId: string, rowNumber: number, body: UpdateSportsImportRowExclusionRequest, baseUrl = '', init?: RequestInit): Promise<SportsImportBatchResponse> {
  const response = await fetch(`${baseUrl}/api/sports/imports/${batchId}/rows/${rowNumber}/exclusion`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateSportsImportRowExclusion failed with HTTP ${response.status}.`);
  return response.json() as Promise<SportsImportBatchResponse>;
}

export async function confirmSportsImport(batchId: string, baseUrl = '', init?: RequestInit): Promise<SportsImportBatchResponse> {
  const response = await fetch(`${baseUrl}/api/sports/imports/${batchId}/confirm`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ConfirmSportsImport failed with HTTP ${response.status}.`);
  return response.json() as Promise<SportsImportBatchResponse>;
}

export async function listSportsCategories(baseUrl = '', init?: RequestInit): Promise<SportsCategoryResponse[]> {
  const response = await fetch(`${baseUrl}/api/sports/categories`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListSportsCategories failed with HTTP ${response.status}.`);
  return response.json() as Promise<SportsCategoryResponse[]>;
}

export async function createSportsCategory(body: CreateSportsCategoryRequest, baseUrl = '', init?: RequestInit): Promise<SportsCategoryResponse> {
  const response = await fetch(`${baseUrl}/api/sports/categories`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateSportsCategory failed with HTTP ${response.status}.`);
  return response.json() as Promise<SportsCategoryResponse>;
}

export async function listPlayerEnrollments(baseUrl = '', init?: RequestInit): Promise<PlayerEnrollmentResponse[]> {
  const response = await fetch(`${baseUrl}/api/sports/enrollments`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListPlayerEnrollments failed with HTTP ${response.status}.`);
  return response.json() as Promise<PlayerEnrollmentResponse[]>;
}

export async function createPlayerEnrollment(body: CreatePlayerEnrollmentRequest, baseUrl = '', init?: RequestInit): Promise<PlayerEnrollmentResponse> {
  const response = await fetch(`${baseUrl}/api/sports/enrollments`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreatePlayerEnrollment failed with HTTP ${response.status}.`);
  return response.json() as Promise<PlayerEnrollmentResponse>;
}

export async function listSportsCategoriesAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<SportsCategoryResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/sports/categories`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListSportsCategoriesAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<SportsCategoryResponse[]>;
}

export async function createSportsCategoryAsSuperadministrator(clubId: string, disciplineId: string, body: CreateSportsCategoryRequest, baseUrl = '', init?: RequestInit): Promise<SportsCategoryResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/sports/categories`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateSportsCategoryAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<SportsCategoryResponse>;
}

export async function listPlayerEnrollmentsAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<PlayerEnrollmentResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/sports/enrollments`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListPlayerEnrollmentsAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<PlayerEnrollmentResponse[]>;
}

export async function createPlayerEnrollmentAsSuperadministrator(clubId: string, disciplineId: string, body: CreatePlayerEnrollmentRequest, baseUrl = '', init?: RequestInit): Promise<PlayerEnrollmentResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/sports/enrollments`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreatePlayerEnrollmentAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<PlayerEnrollmentResponse>;
}

export async function listOwnCommercialSettlements(baseUrl = '', init?: RequestInit): Promise<SettlementResponse[]> {
  const response = await fetch(`${baseUrl}/api/commercial/settlements`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListOwnCommercialSettlements failed with HTTP ${response.status}.`);
  return response.json() as Promise<SettlementResponse[]>;
}

export async function reverseExternalPaymentAsSuperadministrator(clubId: string, disciplineId: string, paymentId: string, body: ReversePaymentRequest, baseUrl = '', init?: RequestInit): Promise<PaymentResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/payments/${paymentId}/reverse`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReverseExternalPaymentAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<PaymentResponse>;
}

export async function estimateOnlineNet(baseUrl = '', init?: RequestInit): Promise<OnlineNetEstimateResponse> {
  const response = await fetch(`${baseUrl}/api/payments/online-estimate`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`EstimateOnlineNet failed with HTTP ${response.status}.`);
  return response.json() as Promise<OnlineNetEstimateResponse>;
}

export async function downloadEvidence(token: string, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/payments/evidence/downloads/${token}`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DownloadEvidence failed with HTTP ${response.status}.`);
  return;
}

export async function receiveGatewayNotification(provider: string, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/payments/webhooks/${provider}`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReceiveGatewayNotification failed with HTTP ${response.status}.`);
  return;
}

export async function getSystemStatus(baseUrl = '', init?: RequestInit): Promise<SystemStatusResponse> {
  const response = await fetch(`${baseUrl}/api/system`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetSystemStatus failed with HTTP ${response.status}.`);
  return response.json() as Promise<SystemStatusResponse>;
}

export async function getPersistenceStatus(baseUrl = '', init?: RequestInit): Promise<PersistenceStatusResponse> {
  const response = await fetch(`${baseUrl}/api/system/persistence`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetPersistenceStatus failed with HTTP ${response.status}.`);
  return response.json() as Promise<PersistenceStatusResponse>;
}

export async function getAntiforgeryToken(baseUrl = '', init?: RequestInit): Promise<AntiforgeryTokenResponse> {
  const response = await fetch(`${baseUrl}/api/auth/antiforgery`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetAntiforgeryToken failed with HTTP ${response.status}.`);
  return response.json() as Promise<AntiforgeryTokenResponse>;
}

export async function requestPasswordRecovery(body: RequestPasswordRecoveryRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/auth/password-recovery/request`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RequestPasswordRecovery failed with HTTP ${response.status}.`);
  return;
}

export async function resetPassword(body: ResetPasswordRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/auth/password-recovery/reset`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ResetPassword failed with HTTP ${response.status}.`);
  return;
}

export async function getAdministrativeSession(baseUrl = '', init?: RequestInit): Promise<CurrentSessionResponse> {
  const response = await fetch(`${baseUrl}/api/auth/session`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetAdministrativeSession failed with HTTP ${response.status}.`);
  return response.json() as Promise<CurrentSessionResponse>;
}

export async function createAdministrativeSession(body: LoginRequest, baseUrl = '', init?: RequestInit): Promise<CurrentSessionResponse> {
  const response = await fetch(`${baseUrl}/api/auth/session`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateAdministrativeSession failed with HTTP ${response.status}.`);
  return response.json() as Promise<CurrentSessionResponse>;
}

export async function deleteAdministrativeSession(baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/auth/session`, { ...init, method: 'DELETE', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DeleteAdministrativeSession failed with HTTP ${response.status}.`);
  return;
}

export async function getPublicClubIdentity(slug: string, baseUrl = '', init?: RequestInit): Promise<ClubIdentityResponse> {
  const response = await fetch(`${baseUrl}/api/public/clubs/${slug}/identity`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetPublicClubIdentity failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubIdentityResponse>;
}

export async function getPublicClubLogo(slug: string, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/public/clubs/${slug}/logo`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetPublicClubLogo failed with HTTP ${response.status}.`);
  return;
}

export async function getBillingConfiguration(baseUrl = '', init?: RequestInit): Promise<BillingConfigurationResponse> {
  const response = await fetch(`${baseUrl}/api/billing/configuration`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetBillingConfiguration failed with HTTP ${response.status}.`);
  return response.json() as Promise<BillingConfigurationResponse>;
}

export async function updateBillingConfiguration(body: UpdateBillingConfigurationRequest, baseUrl = '', init?: RequestInit): Promise<BillingConfigurationResponse> {
  const response = await fetch(`${baseUrl}/api/billing/configuration`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateBillingConfiguration failed with HTTP ${response.status}.`);
  return response.json() as Promise<BillingConfigurationResponse>;
}

export async function listBillingConfigurations(baseUrl = '', init?: RequestInit): Promise<BillingConfigurationResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/configurations`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListBillingConfigurations failed with HTTP ${response.status}.`);
  return response.json() as Promise<BillingConfigurationResponse[]>;
}

export async function listCategoryPrices(baseUrl = '', init?: RequestInit): Promise<CategoryPriceResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/category-prices`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListCategoryPrices failed with HTTP ${response.status}.`);
  return response.json() as Promise<CategoryPriceResponse[]>;
}

export async function updateCategoryPrice(categoryId: string, body: UpdateCategoryPriceRequest, baseUrl = '', init?: RequestInit): Promise<CategoryPriceResponse> {
  const response = await fetch(`${baseUrl}/api/billing/categories/${categoryId}/price`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateCategoryPrice failed with HTTP ${response.status}.`);
  return response.json() as Promise<CategoryPriceResponse>;
}

export async function listFees(baseUrl = '', init?: RequestInit): Promise<FeeResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/fees`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListFees failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeResponse[]>;
}

export async function listFeeGenerationRuns(baseUrl = '', init?: RequestInit): Promise<FeeGenerationRunResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/generation-runs`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListFeeGenerationRuns failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeGenerationRunResponse[]>;
}

export async function getBillingConfigurationAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<BillingConfigurationResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/configuration`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetBillingConfigurationAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<BillingConfigurationResponse>;
}

export async function updateBillingConfigurationAsSuperadministrator(clubId: string, disciplineId: string, body: UpdateBillingConfigurationRequest, baseUrl = '', init?: RequestInit): Promise<BillingConfigurationResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/configuration`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateBillingConfigurationAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<BillingConfigurationResponse>;
}

export async function listCategoryPricesAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<CategoryPriceResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/category-prices`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListCategoryPricesAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<CategoryPriceResponse[]>;
}

export async function updateCategoryPriceAsSuperadministrator(clubId: string, disciplineId: string, categoryId: string, body: UpdateCategoryPriceRequest, baseUrl = '', init?: RequestInit): Promise<CategoryPriceResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/categories/${categoryId}/price`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateCategoryPriceAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<CategoryPriceResponse>;
}

export async function listFeesAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<FeeResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/fees`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListFeesAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeResponse[]>;
}

export async function listFeeGenerationRunsAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<FeeGenerationRunResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/generation-runs`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListFeeGenerationRunsAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeGenerationRunResponse[]>;
}

export async function listFeeAmountsDue(baseUrl = '', init?: RequestInit): Promise<FeeAmountDueResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/fees/amount-due`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListFeeAmountsDue failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeAmountDueResponse[]>;
}

export async function listFeeAdjustments(feeId: string, baseUrl = '', init?: RequestInit): Promise<FeeAdjustmentResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/fees/${feeId}/adjustments`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListFeeAdjustments failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeAdjustmentResponse[]>;
}

export async function listLateChargePolicyVersions(baseUrl = '', init?: RequestInit): Promise<LateChargePolicyResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/late-charge-policy`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListLateChargePolicyVersions failed with HTTP ${response.status}.`);
  return response.json() as Promise<LateChargePolicyResponse[]>;
}

export async function updateLateChargePolicy(body: UpdateLateChargePolicyRequest, baseUrl = '', init?: RequestInit): Promise<LateChargePolicyResponse> {
  const response = await fetch(`${baseUrl}/api/billing/late-charge-policy`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateLateChargePolicy failed with HTTP ${response.status}.`);
  return response.json() as Promise<LateChargePolicyResponse>;
}

export async function listScholarshipTypes(baseUrl = '', init?: RequestInit): Promise<ScholarshipTypeResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/scholarship-types`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListScholarshipTypes failed with HTTP ${response.status}.`);
  return response.json() as Promise<ScholarshipTypeResponse[]>;
}

export async function createScholarshipType(body: CreateScholarshipTypeRequest, baseUrl = '', init?: RequestInit): Promise<ScholarshipTypeResponse> {
  const response = await fetch(`${baseUrl}/api/billing/scholarship-types`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateScholarshipType failed with HTTP ${response.status}.`);
  return response.json() as Promise<ScholarshipTypeResponse>;
}

export async function changeScholarshipRules(typeId: string, body: ChangeScholarshipRulesRequest, baseUrl = '', init?: RequestInit): Promise<ScholarshipTypeResponse> {
  const response = await fetch(`${baseUrl}/api/billing/scholarship-types/${typeId}/rules`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ChangeScholarshipRules failed with HTTP ${response.status}.`);
  return response.json() as Promise<ScholarshipTypeResponse>;
}

export async function changeScholarshipTypeStatus(typeId: string, body: ChangeScholarshipStatusRequest, baseUrl = '', init?: RequestInit): Promise<ScholarshipTypeResponse> {
  const response = await fetch(`${baseUrl}/api/billing/scholarship-types/${typeId}/status`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ChangeScholarshipTypeStatus failed with HTTP ${response.status}.`);
  return response.json() as Promise<ScholarshipTypeResponse>;
}

export async function listEnrollmentBenefits(baseUrl = '', init?: RequestInit): Promise<BenefitResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/benefits`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListEnrollmentBenefits failed with HTTP ${response.status}.`);
  return response.json() as Promise<BenefitResponse[]>;
}

export async function assignEnrollmentBenefit(body: AssignBenefitRequest, baseUrl = '', init?: RequestInit): Promise<BenefitMutationResponse> {
  const response = await fetch(`${baseUrl}/api/billing/benefits`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`AssignEnrollmentBenefit failed with HTTP ${response.status}.`);
  return response.json() as Promise<BenefitMutationResponse>;
}

export async function replaceEnrollmentBenefit(benefitId: string, body: ReplaceBenefitRequest, baseUrl = '', init?: RequestInit): Promise<BenefitMutationResponse> {
  const response = await fetch(`${baseUrl}/api/billing/benefits/${benefitId}/replace`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReplaceEnrollmentBenefit failed with HTTP ${response.status}.`);
  return response.json() as Promise<BenefitMutationResponse>;
}

export async function endEnrollmentBenefit(benefitId: string, body: EndBenefitRequest, baseUrl = '', init?: RequestInit): Promise<BenefitResponse> {
  const response = await fetch(`${baseUrl}/api/billing/benefits/${benefitId}/end`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`EndEnrollmentBenefit failed with HTTP ${response.status}.`);
  return response.json() as Promise<BenefitResponse>;
}

export async function listFeeAmountsDueAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<FeeAmountDueResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/fees/amount-due`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListFeeAmountsDueAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeAmountDueResponse[]>;
}

export async function listFeeAdjustmentsAsSuperadministrator(clubId: string, disciplineId: string, feeId: string, baseUrl = '', init?: RequestInit): Promise<FeeAdjustmentResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/fees/${feeId}/adjustments`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListFeeAdjustmentsAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeAdjustmentResponse[]>;
}

export async function listLateChargePolicyVersionsAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<LateChargePolicyResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/late-charge-policy`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListLateChargePolicyVersionsAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<LateChargePolicyResponse[]>;
}

export async function updateLateChargePolicyAsSuperadministrator(clubId: string, disciplineId: string, body: UpdateLateChargePolicyRequest, baseUrl = '', init?: RequestInit): Promise<LateChargePolicyResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/late-charge-policy`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateLateChargePolicyAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<LateChargePolicyResponse>;
}

export async function listScholarshipTypesAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<ScholarshipTypeResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/scholarship-types`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListScholarshipTypesAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<ScholarshipTypeResponse[]>;
}

export async function createScholarshipTypeAsSuperadministrator(clubId: string, disciplineId: string, body: CreateScholarshipTypeRequest, baseUrl = '', init?: RequestInit): Promise<ScholarshipTypeResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/scholarship-types`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateScholarshipTypeAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<ScholarshipTypeResponse>;
}

export async function changeScholarshipRulesAsSuperadministrator(clubId: string, disciplineId: string, typeId: string, body: ChangeScholarshipRulesRequest, baseUrl = '', init?: RequestInit): Promise<ScholarshipTypeResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/scholarship-types/${typeId}/rules`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ChangeScholarshipRulesAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<ScholarshipTypeResponse>;
}

export async function changeScholarshipTypeStatusAsSuperadministrator(clubId: string, disciplineId: string, typeId: string, body: ChangeScholarshipStatusRequest, baseUrl = '', init?: RequestInit): Promise<ScholarshipTypeResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/scholarship-types/${typeId}/status`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ChangeScholarshipTypeStatusAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<ScholarshipTypeResponse>;
}

export async function listEnrollmentBenefitsAsSuperadministrator(clubId: string, disciplineId: string, baseUrl = '', init?: RequestInit): Promise<BenefitResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/benefits`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListEnrollmentBenefitsAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<BenefitResponse[]>;
}

export async function assignEnrollmentBenefitAsSuperadministrator(clubId: string, disciplineId: string, body: AssignBenefitRequest, baseUrl = '', init?: RequestInit): Promise<BenefitMutationResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/benefits`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`AssignEnrollmentBenefitAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<BenefitMutationResponse>;
}

export async function replaceEnrollmentBenefitAsSuperadministrator(clubId: string, disciplineId: string, benefitId: string, body: ReplaceBenefitRequest, baseUrl = '', init?: RequestInit): Promise<BenefitMutationResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/benefits/${benefitId}/replace`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReplaceEnrollmentBenefitAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<BenefitMutationResponse>;
}

export async function endEnrollmentBenefitAsSuperadministrator(clubId: string, disciplineId: string, benefitId: string, body: EndBenefitRequest, baseUrl = '', init?: RequestInit): Promise<BenefitResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/billing/benefits/${benefitId}/end`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`EndEnrollmentBenefitAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<BenefitResponse>;
}

export async function listCommercialContracts(clubId: string, baseUrl = '', init?: RequestInit): Promise<CommercialContractResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListCommercialContracts failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialContractResponse[]>;
}

export async function createCommercialContract(clubId: string, body: CreateCommercialContractRequest, baseUrl = '', init?: RequestInit): Promise<CommercialContractResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateCommercialContract failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialContractResponse>;
}

export async function changeCommercialContractConditions(clubId: string, contractId: string, body: ChangeContractConditionsRequest, baseUrl = '', init?: RequestInit): Promise<CommercialContractResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/conditions`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ChangeCommercialContractConditions failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialContractResponse>;
}

export async function changeCommercialContractGrace(clubId: string, contractId: string, body: ChangeContractGraceRequest, baseUrl = '', init?: RequestInit): Promise<CommercialContractResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/grace`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ChangeCommercialContractGrace failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialContractResponse>;
}

export async function authorizeCommercialContractContinuity(clubId: string, contractId: string, body: AuthorizeContinuityRequest, baseUrl = '', init?: RequestInit): Promise<CommercialContractResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/continuity`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`AuthorizeCommercialContractContinuity failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialContractResponse>;
}

export async function startCommercialContractRenewal(clubId: string, contractId: string, baseUrl = '', init?: RequestInit): Promise<CommercialContractResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/renewals`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`StartCommercialContractRenewal failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialContractResponse>;
}

export async function editCommercialContractVersion(clubId: string, contractId: string, versionId: string, body: EditContractVersionRequest, baseUrl = '', init?: RequestInit): Promise<CommercialContractResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/versions/${versionId}`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`EditCommercialContractVersion failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialContractResponse>;
}

export async function confirmCommercialContractVersion(clubId: string, contractId: string, versionId: string, body: ConfirmContractVersionRequest, baseUrl = '', init?: RequestInit): Promise<CommercialContractResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/versions/${versionId}/confirm`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ConfirmCommercialContractVersion failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialContractResponse>;
}

export async function cancelCommercialContractVersion(clubId: string, contractId: string, versionId: string, body: CancelContractVersionRequest, baseUrl = '', init?: RequestInit): Promise<CommercialContractResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/versions/${versionId}/cancel`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CancelCommercialContractVersion failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialContractResponse>;
}

export async function listCommercialContractChanges(clubId: string, contractId: string, baseUrl = '', init?: RequestInit): Promise<ContractChangeResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/changes`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListCommercialContractChanges failed with HTTP ${response.status}.`);
  return response.json() as Promise<ContractChangeResponse[]>;
}

export async function listCommercialAlerts(clubId: string, baseUrl = '', init?: RequestInit): Promise<CommercialAlertResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/alerts`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListCommercialAlerts failed with HTTP ${response.status}.`);
  return response.json() as Promise<CommercialAlertResponse[]>;
}

export async function listCommercialSettlements(clubId: string, baseUrl = '', init?: RequestInit): Promise<SettlementResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/settlements`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListCommercialSettlements failed with HTTP ${response.status}.`);
  return response.json() as Promise<SettlementResponse[]>;
}

export async function decideCommercialSettlement(clubId: string, settlementId: string, body: DecideSettlementRequest, baseUrl = '', init?: RequestInit): Promise<SettlementResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/settlements/${settlementId}/decision`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DecideCommercialSettlement failed with HTTP ${response.status}.`);
  return response.json() as Promise<SettlementResponse>;
}

export async function recordCommercialSettlementExternalPayment(clubId: string, settlementId: string, body: RecordSettlementPaymentRequest, baseUrl = '', init?: RequestInit): Promise<SettlementResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/settlements/${settlementId}/external-payment`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RecordCommercialSettlementExternalPayment failed with HTTP ${response.status}.`);
  return response.json() as Promise<SettlementResponse>;
}

export async function listCommercialMonthlyClosures(clubId: string, contractId: string, baseUrl = '', init?: RequestInit): Promise<MonthlyClosureResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/closures`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListCommercialMonthlyClosures failed with HTTP ${response.status}.`);
  return response.json() as Promise<MonthlyClosureResponse[]>;
}

export async function listCommercialSuspensions(clubId: string, contractId: string, baseUrl = '', init?: RequestInit): Promise<SuspensionResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/suspensions`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListCommercialSuspensions failed with HTTP ${response.status}.`);
  return response.json() as Promise<SuspensionResponse[]>;
}

export async function suspendCommercialResponsible(clubId: string, contractId: string, body: SuspendResponsibleRequest, baseUrl = '', init?: RequestInit): Promise<SuspensionResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/suspension`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`SuspendCommercialResponsible failed with HTTP ${response.status}.`);
  return response.json() as Promise<SuspensionResponse>;
}

export async function reactivateCommercialResponsible(clubId: string, contractId: string, body: ReactivateResponsibleRequest, baseUrl = '', init?: RequestInit): Promise<SuspensionResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/commercial/contracts/${contractId}/reactivation`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReactivateCommercialResponsible failed with HTTP ${response.status}.`);
  return response.json() as Promise<SuspensionResponse>;
}

export async function listFeeRegularizations(baseUrl = '', init?: RequestInit): Promise<FeeRegularizationResponse[]> {
  const response = await fetch(`${baseUrl}/api/billing/regularizations`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListFeeRegularizations failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeRegularizationResponse[]>;
}

export async function prepareFeeRegularization(baseUrl = '', init?: RequestInit): Promise<FeeRegularizationResponse> {
  const response = await fetch(`${baseUrl}/api/billing/regularizations`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`PrepareFeeRegularization failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeRegularizationResponse>;
}

export async function reviewFeeRegularizationItem(itemId: string, body: ReviewRegularizationItemRequest, baseUrl = '', init?: RequestInit): Promise<FeeRegularizationResponse> {
  const response = await fetch(`${baseUrl}/api/billing/regularizations/items/${itemId}`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReviewFeeRegularizationItem failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeRegularizationResponse>;
}

export async function confirmFeeRegularization(regularizationId: string, body: ConfirmRegularizationRequest, baseUrl = '', init?: RequestInit): Promise<FeeRegularizationResponse> {
  const response = await fetch(`${baseUrl}/api/billing/regularizations/${regularizationId}/confirm`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ConfirmFeeRegularization failed with HTTP ${response.status}.`);
  return response.json() as Promise<FeeRegularizationResponse>;
}

export async function listPayments(baseUrl = '', init?: RequestInit): Promise<PaymentResponse[]> {
  const response = await fetch(`${baseUrl}/api/payments`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListPayments failed with HTTP ${response.status}.`);
  return response.json() as Promise<PaymentResponse[]>;
}

export async function registerExternalPayment(body: RegisterExternalPaymentRequest, baseUrl = '', init?: RequestInit): Promise<PaymentResponse> {
  const response = await fetch(`${baseUrl}/api/payments/external`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RegisterExternalPayment failed with HTTP ${response.status}.`);
  return response.json() as Promise<PaymentResponse>;
}

export async function reverseExternalPayment(paymentId: string, body: ReversePaymentRequest, baseUrl = '', init?: RequestInit): Promise<PaymentResponse> {
  const response = await fetch(`${baseUrl}/api/payments/${paymentId}/reverse`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReverseExternalPayment failed with HTTP ${response.status}.`);
  return response.json() as Promise<PaymentResponse>;
}

export async function listGuardianPortalCheckouts(baseUrl = '', init?: RequestInit): Promise<OnlineCheckoutResponse[]> {
  const response = await fetch(`${baseUrl}/api/portal/checkouts`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListGuardianPortalCheckouts failed with HTTP ${response.status}.`);
  return response.json() as Promise<OnlineCheckoutResponse[]>;
}

export async function createGuardianPortalCheckout(body: CreatePortalCheckoutRequest, baseUrl = '', init?: RequestInit): Promise<OnlineCheckoutResponse> {
  const response = await fetch(`${baseUrl}/api/portal/checkouts`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateGuardianPortalCheckout failed with HTTP ${response.status}.`);
  return response.json() as Promise<OnlineCheckoutResponse>;
}

export async function getGuardianPortalCheckout(checkoutId: string, baseUrl = '', init?: RequestInit): Promise<OnlineCheckoutResponse> {
  const response = await fetch(`${baseUrl}/api/portal/checkouts/${checkoutId}`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetGuardianPortalCheckout failed with HTTP ${response.status}.`);
  return response.json() as Promise<OnlineCheckoutResponse>;
}

export async function listGatewayCostRates(baseUrl = '', init?: RequestInit): Promise<GatewayCostRateResponse[]> {
  const response = await fetch(`${baseUrl}/api/payments/gateway-cost-rates`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListGatewayCostRates failed with HTTP ${response.status}.`);
  return response.json() as Promise<GatewayCostRateResponse[]>;
}

export async function setGatewayCostRate(body: SetGatewayCostRateRequest, baseUrl = '', init?: RequestInit): Promise<GatewayCostRateResponse> {
  const response = await fetch(`${baseUrl}/api/payments/gateway-cost-rates`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`SetGatewayCostRate failed with HTTP ${response.status}.`);
  return response.json() as Promise<GatewayCostRateResponse>;
}

export async function getGatewayConnection(baseUrl = '', init?: RequestInit): Promise<GatewayConnectionStatusResponse> {
  const response = await fetch(`${baseUrl}/api/payments/connection`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetGatewayConnection failed with HTTP ${response.status}.`);
  return response.json() as Promise<GatewayConnectionStatusResponse>;
}

export async function startGatewayConnection(baseUrl = '', init?: RequestInit): Promise<StartGatewayConnectionResponse> {
  const response = await fetch(`${baseUrl}/api/payments/connection/challenges`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`StartGatewayConnection failed with HTTP ${response.status}.`);
  return response.json() as Promise<StartGatewayConnectionResponse>;
}

export async function verifyGatewayConnection(body: VerifyGatewayConnectionRequest, baseUrl = '', init?: RequestInit): Promise<VerifyGatewayConnectionResponse> {
  const response = await fetch(`${baseUrl}/api/payments/connection/verify`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`VerifyGatewayConnection failed with HTTP ${response.status}.`);
  return response.json() as Promise<VerifyGatewayConnectionResponse>;
}

export async function completeGatewayConnection(baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/payments/connection/callback`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CompleteGatewayConnection failed with HTTP ${response.status}.`);
  return;
}

export async function configureGatewayQr(body: ConfigureQrRequest, baseUrl = '', init?: RequestInit): Promise<GatewayConnectionStatusResponse> {
  const response = await fetch(`${baseUrl}/api/payments/connection/qr`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ConfigureGatewayQr failed with HTTP ${response.status}.`);
  return response.json() as Promise<GatewayConnectionStatusResponse>;
}

export async function revokeGatewayConnection(body: RevokeGatewayConnectionRequest, baseUrl = '', init?: RequestInit): Promise<GatewayConnectionStatusResponse> {
  const response = await fetch(`${baseUrl}/api/payments/connection/revoke`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RevokeGatewayConnection failed with HTTP ${response.status}.`);
  return response.json() as Promise<GatewayConnectionStatusResponse>;
}

export async function getGatewayProvider(baseUrl = '', init?: RequestInit): Promise<GatewayProviderStatusResponse> {
  const response = await fetch(`${baseUrl}/api/payments/providers/current`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetGatewayProvider failed with HTTP ${response.status}.`);
  return response.json() as Promise<GatewayProviderStatusResponse>;
}

export async function setGatewayProvider(body: SetGatewayProviderSettingRequest, baseUrl = '', init?: RequestInit): Promise<GatewayProviderStatusResponse> {
  const response = await fetch(`${baseUrl}/api/payments/providers/current`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`SetGatewayProvider failed with HTTP ${response.status}.`);
  return response.json() as Promise<GatewayProviderStatusResponse>;
}

export async function listUncertainPayments(baseUrl = '', init?: RequestInit): Promise<UncertainPaymentResponse[]> {
  const response = await fetch(`${baseUrl}/api/payments/uncertain`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListUncertainPayments failed with HTTP ${response.status}.`);
  return response.json() as Promise<UncertainPaymentResponse[]>;
}

export async function uploadUncertainPaymentEvidence(checkoutId: string, baseUrl = '', init?: RequestInit): Promise<FinancialEvidenceResponse> {
  const response = await fetch(`${baseUrl}/api/payments/uncertain/${checkoutId}/evidence`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UploadUncertainPaymentEvidence failed with HTTP ${response.status}.`);
  return response.json() as Promise<FinancialEvidenceResponse>;
}

export async function createEvidenceAccess(evidenceId: string, baseUrl = '', init?: RequestInit): Promise<EvidenceAccessResponse> {
  const response = await fetch(`${baseUrl}/api/payments/uncertain/evidence/${evidenceId}/access`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateEvidenceAccess failed with HTTP ${response.status}.`);
  return response.json() as Promise<EvidenceAccessResponse>;
}

export async function listAllUncertainPayments(baseUrl = '', init?: RequestInit): Promise<UncertainPaymentResponse[]> {
  const response = await fetch(`${baseUrl}/api/admin/uncertain-payments`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListAllUncertainPayments failed with HTTP ${response.status}.`);
  return response.json() as Promise<UncertainPaymentResponse[]>;
}

export async function uploadUncertainPaymentEvidenceAsSuperadministrator(clubId: string, disciplineId: string, checkoutId: string, baseUrl = '', init?: RequestInit): Promise<FinancialEvidenceResponse> {
  const response = await fetch(`${baseUrl}/api/admin/uncertain-payments/${clubId}/${disciplineId}/${checkoutId}/evidence`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UploadUncertainPaymentEvidenceAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<FinancialEvidenceResponse>;
}

export async function createEvidenceAccessAsSuperadministrator(clubId: string, disciplineId: string, evidenceId: string, baseUrl = '', init?: RequestInit): Promise<EvidenceAccessResponse> {
  const response = await fetch(`${baseUrl}/api/admin/uncertain-payments/${clubId}/${disciplineId}/evidence/${evidenceId}/access`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateEvidenceAccessAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<EvidenceAccessResponse>;
}

export async function resolveUncertainPaymentAsUnpaid(clubId: string, disciplineId: string, checkoutId: string, body: ResolveUncertainPaymentRequest, baseUrl = '', init?: RequestInit): Promise<UncertainPaymentResponse> {
  const response = await fetch(`${baseUrl}/api/admin/uncertain-payments/${clubId}/${disciplineId}/${checkoutId}/resolve`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ResolveUncertainPaymentAsUnpaid failed with HTTP ${response.status}.`);
  return response.json() as Promise<UncertainPaymentResponse>;
}

export async function getEvidenceRetention(baseUrl = '', init?: RequestInit): Promise<EvidenceRetentionStatusResponse> {
  const response = await fetch(`${baseUrl}/api/payments/evidence-retention`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetEvidenceRetention failed with HTTP ${response.status}.`);
  return response.json() as Promise<EvidenceRetentionStatusResponse>;
}

export async function setEvidenceRetention(body: SetEvidenceRetentionRequest, baseUrl = '', init?: RequestInit): Promise<EvidenceRetentionStatusResponse> {
  const response = await fetch(`${baseUrl}/api/payments/evidence-retention`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`SetEvidenceRetention failed with HTTP ${response.status}.`);
  return response.json() as Promise<EvidenceRetentionStatusResponse>;
}

export async function getFinancialDashboard(baseUrl = '', init?: RequestInit): Promise<FinancialDashboardResponse> {
  const response = await fetch(`${baseUrl}/api/reporting/dashboard`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetFinancialDashboard failed with HTTP ${response.status}.`);
  return response.json() as Promise<FinancialDashboardResponse>;
}

export async function listSettlements(baseUrl = '', init?: RequestInit): Promise<OnlineSettlementResponse[]> {
  const response = await fetch(`${baseUrl}/api/reconciliation/settlements`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListSettlements failed with HTTP ${response.status}.`);
  return response.json() as Promise<OnlineSettlementResponse[]>;
}

export async function listReconciliationDifferences(baseUrl = '', init?: RequestInit): Promise<ReconciliationDifferenceResponse[]> {
  const response = await fetch(`${baseUrl}/api/reconciliation/differences`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListReconciliationDifferences failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationDifferenceResponse[]>;
}

export async function listReconciliationRuns(baseUrl = '', init?: RequestInit): Promise<ReconciliationRunResponse[]> {
  const response = await fetch(`${baseUrl}/api/reconciliation/runs`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListReconciliationRuns failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationRunResponse[]>;
}

export async function startReconciliationRun(body: StartReconciliationRunRequest, baseUrl = '', init?: RequestInit): Promise<ReconciliationRunResponse[]> {
  const response = await fetch(`${baseUrl}/api/reconciliation/runs`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`StartReconciliationRun failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationRunResponse[]>;
}

export async function listReconciliationRunItems(runId: string, baseUrl = '', init?: RequestInit): Promise<ReconciliationRunItemResponse[]> {
  const response = await fetch(`${baseUrl}/api/reconciliation/runs/${runId}/items`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListReconciliationRunItems failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationRunItemResponse[]>;
}

export async function listActiveResolutionTypes(baseUrl = '', init?: RequestInit): Promise<ResolutionTypeResponse[]> {
  const response = await fetch(`${baseUrl}/api/reconciliation/resolution-types`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListActiveResolutionTypes failed with HTTP ${response.status}.`);
  return response.json() as Promise<ResolutionTypeResponse[]>;
}

export async function startDifferenceReview(id: string, baseUrl = '', init?: RequestInit): Promise<ReconciliationDifferenceResponse> {
  const response = await fetch(`${baseUrl}/api/reconciliation/differences/${id}/review`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`StartDifferenceReview failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationDifferenceResponse>;
}

export async function resolveDifference(id: string, body: ResolveDifferenceRequest, baseUrl = '', init?: RequestInit): Promise<ReconciliationDifferenceResponse> {
  const response = await fetch(`${baseUrl}/api/reconciliation/differences/${id}/resolve`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ResolveDifference failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationDifferenceResponse>;
}

export async function listClubSettlements(clubId: string, baseUrl = '', init?: RequestInit): Promise<OnlineSettlementResponse[]> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/${clubId}/settlements`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListClubSettlements failed with HTTP ${response.status}.`);
  return response.json() as Promise<OnlineSettlementResponse[]>;
}

export async function listClubReconciliationDifferences(clubId: string, baseUrl = '', init?: RequestInit): Promise<ReconciliationDifferenceResponse[]> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/${clubId}/differences`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListClubReconciliationDifferences failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationDifferenceResponse[]>;
}

export async function listClubReconciliationRuns(clubId: string, baseUrl = '', init?: RequestInit): Promise<ReconciliationRunResponse[]> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/${clubId}/runs`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListClubReconciliationRuns failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationRunResponse[]>;
}

export async function startReconciliationRunAsSuperadministrator(clubId: string, body: StartReconciliationRunRequest, baseUrl = '', init?: RequestInit): Promise<ReconciliationRunResponse[]> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/${clubId}/runs`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`StartReconciliationRunAsSuperadministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationRunResponse[]>;
}

export async function reopenDifference(clubId: string, id: string, body: ReopenDifferenceRequest, baseUrl = '', init?: RequestInit): Promise<ReconciliationDifferenceResponse> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/${clubId}/differences/${id}/reopen`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReopenDifference failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationDifferenceResponse>;
}

export async function listResolutionTypes(baseUrl = '', init?: RequestInit): Promise<ResolutionTypeResponse[]> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/resolution-types`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListResolutionTypes failed with HTTP ${response.status}.`);
  return response.json() as Promise<ResolutionTypeResponse[]>;
}

export async function createResolutionType(body: SaveResolutionTypeRequest, baseUrl = '', init?: RequestInit): Promise<ResolutionTypeResponse> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/resolution-types`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateResolutionType failed with HTTP ${response.status}.`);
  return response.json() as Promise<ResolutionTypeResponse>;
}

export async function listResolutionTypeChanges(baseUrl = '', init?: RequestInit): Promise<ResolutionTypeChangeResponse[]> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/resolution-types/changes`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListResolutionTypeChanges failed with HTTP ${response.status}.`);
  return response.json() as Promise<ResolutionTypeChangeResponse[]>;
}

export async function updateResolutionType(id: string, body: SaveResolutionTypeRequest, baseUrl = '', init?: RequestInit): Promise<ResolutionTypeResponse> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/resolution-types/${id}`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateResolutionType failed with HTTP ${response.status}.`);
  return response.json() as Promise<ResolutionTypeResponse>;
}

export async function getReconciliationSettings(baseUrl = '', init?: RequestInit): Promise<ReconciliationSettingsStatusResponse> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/settings`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetReconciliationSettings failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationSettingsStatusResponse>;
}

export async function setReconciliationSettings(body: SetReconciliationSettingRequest, baseUrl = '', init?: RequestInit): Promise<ReconciliationSettingsStatusResponse> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/settings`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`SetReconciliationSettings failed with HTTP ${response.status}.`);
  return response.json() as Promise<ReconciliationSettingsStatusResponse>;
}

export async function resolveIncident(clubId: string, incidentId: string, body: ResolveIncidentRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/admin/reconciliation/${clubId}/incidents/${incidentId}/resolve`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ResolveIncident failed with HTTP ${response.status}.`);
  return;
}

export async function listInternalNotifications(baseUrl = '', init?: RequestInit): Promise<InternalNotificationResponse[]> {
  const response = await fetch(`${baseUrl}/api/notifications/internal`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListInternalNotifications failed with HTTP ${response.status}.`);
  return response.json() as Promise<InternalNotificationResponse[]>;
}

export async function markInternalNotificationRead(id: string, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/notifications/internal/${id}/read`, { ...init, method: 'POST', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`MarkInternalNotificationRead failed with HTTP ${response.status}.`);
  return;
}

export async function listGuardianLinks(baseUrl = '', init?: RequestInit): Promise<GuardianLinkResponse[]> {
  const response = await fetch(`${baseUrl}/api/sports/guardian-links`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListGuardianLinks failed with HTTP ${response.status}.`);
  return response.json() as Promise<GuardianLinkResponse[]>;
}

export async function createGuardianLink(body: CreateGuardianLinkRequest, baseUrl = '', init?: RequestInit): Promise<GuardianLinkResponse> {
  const response = await fetch(`${baseUrl}/api/sports/guardian-links`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateGuardianLink failed with HTTP ${response.status}.`);
  return response.json() as Promise<GuardianLinkResponse>;
}

export async function updateGuardianLink(linkId: string, body: UpdateGuardianLinkRequest, baseUrl = '', init?: RequestInit): Promise<GuardianLinkResponse> {
  const response = await fetch(`${baseUrl}/api/sports/guardian-links/${linkId}`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateGuardianLink failed with HTTP ${response.status}.`);
  return response.json() as Promise<GuardianLinkResponse>;
}

export async function revokeGuardianLink(linkId: string, body: RevokeGuardianLinkRequest, baseUrl = '', init?: RequestInit): Promise<GuardianLinkResponse> {
  const response = await fetch(`${baseUrl}/api/sports/guardian-links/${linkId}/revoke`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RevokeGuardianLink failed with HTTP ${response.status}.`);
  return response.json() as Promise<GuardianLinkResponse>;
}

export async function startGuardianPortalAccess(body: PortalAccessStartRequest, baseUrl = '', init?: RequestInit): Promise<PortalAccessStartResponse> {
  const response = await fetch(`${baseUrl}/api/portal/access/start`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`StartGuardianPortalAccess failed with HTTP ${response.status}.`);
  return response.json() as Promise<PortalAccessStartResponse>;
}

export async function requestGuardianPortalCode(body: PortalCodeRequest, baseUrl = '', init?: RequestInit): Promise<PortalCodeResponse> {
  const response = await fetch(`${baseUrl}/api/portal/access/code`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RequestGuardianPortalCode failed with HTTP ${response.status}.`);
  return response.json() as Promise<PortalCodeResponse>;
}

export async function verifyGuardianPortalCode(body: PortalVerifyRequest, baseUrl = '', init?: RequestInit): Promise<PortalMeResponse> {
  const response = await fetch(`${baseUrl}/api/portal/access/verify`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`VerifyGuardianPortalCode failed with HTTP ${response.status}.`);
  return response.json() as Promise<PortalMeResponse>;
}

export async function getGuardianPortalAntiforgeryToken(baseUrl = '', init?: RequestInit): Promise<AntiforgeryTokenResponse> {
  const response = await fetch(`${baseUrl}/api/portal/antiforgery`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetGuardianPortalAntiforgeryToken failed with HTTP ${response.status}.`);
  return response.json() as Promise<AntiforgeryTokenResponse>;
}

export async function getGuardianPortalSession(baseUrl = '', init?: RequestInit): Promise<PortalMeResponse> {
  const response = await fetch(`${baseUrl}/api/portal/me`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetGuardianPortalSession failed with HTTP ${response.status}.`);
  return response.json() as Promise<PortalMeResponse>;
}

export async function listGuardianPortalFees(baseUrl = '', init?: RequestInit): Promise<PortalFeesResponse> {
  const response = await fetch(`${baseUrl}/api/portal/fees`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListGuardianPortalFees failed with HTTP ${response.status}.`);
  return response.json() as Promise<PortalFeesResponse>;
}

export async function previewGuardianPortalPayment(body: PortalPaymentPreviewRequest, baseUrl = '', init?: RequestInit): Promise<PortalPaymentPreviewResponse> {
  const response = await fetch(`${baseUrl}/api/portal/payment-preview`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`PreviewGuardianPortalPayment failed with HTTP ${response.status}.`);
  return response.json() as Promise<PortalPaymentPreviewResponse>;
}

export async function listGuardianNotificationPreferences(baseUrl = '', init?: RequestInit): Promise<PortalNotificationPreferenceResponse[]> {
  const response = await fetch(`${baseUrl}/api/portal/notification-preferences`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListGuardianNotificationPreferences failed with HTTP ${response.status}.`);
  return response.json() as Promise<PortalNotificationPreferenceResponse[]>;
}

export async function updateGuardianNotificationPreference(body: UpdatePortalNotificationPreferenceRequest, baseUrl = '', init?: RequestInit): Promise<PortalNotificationPreferenceResponse[]> {
  const response = await fetch(`${baseUrl}/api/portal/notification-preferences`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateGuardianNotificationPreference failed with HTTP ${response.status}.`);
  return response.json() as Promise<PortalNotificationPreferenceResponse[]>;
}

export async function endGuardianPortalSession(baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/portal/session`, { ...init, method: 'DELETE', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`EndGuardianPortalSession failed with HTTP ${response.status}.`);
  return;
}

export async function listClubs(baseUrl = '', init?: RequestInit): Promise<ClubResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListClubs failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubResponse[]>;
}

export async function createClub(body: CreateClubRequest, baseUrl = '', init?: RequestInit): Promise<ClubResponse> {
  const response = await fetch(`${baseUrl}/api/clubs`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateClub failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubResponse>;
}

export async function deactivateClub(clubId: string, body: ClubStatusRequest, baseUrl = '', init?: RequestInit): Promise<ClubResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/deactivate`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DeactivateClub failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubResponse>;
}

export async function reactivateClub(clubId: string, body: ClubStatusRequest, baseUrl = '', init?: RequestInit): Promise<ClubResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/reactivate`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReactivateClub failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubResponse>;
}

export async function createFirstDelegate(clubId: string, body: CreateFirstDelegateRequest, baseUrl = '', init?: RequestInit): Promise<AdministrativeAccountResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/delegates/first`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateFirstDelegate failed with HTTP ${response.status}.`);
  return response.json() as Promise<AdministrativeAccountResponse>;
}

export async function exceptionallyDeactivateDelegate(clubId: string, accountId: string, body: DelegateStatusRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/delegates/${accountId}/deactivate-exception`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ExceptionallyDeactivateDelegate failed with HTTP ${response.status}.`);
  return;
}

export async function restoreDelegate(clubId: string, accountId: string, body: DelegateStatusRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/delegates/${accountId}/restore`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RestoreDelegate failed with HTTP ${response.status}.`);
  return;
}

export async function listClubDisciplines(clubId: string, baseUrl = '', init?: RequestInit): Promise<DisciplineResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListClubDisciplines failed with HTTP ${response.status}.`);
  return response.json() as Promise<DisciplineResponse[]>;
}

export async function createClubDiscipline(clubId: string, body: CreateDisciplineRequest, baseUrl = '', init?: RequestInit): Promise<DisciplineResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateClubDiscipline failed with HTTP ${response.status}.`);
  return response.json() as Promise<DisciplineResponse>;
}

export async function deactivateDiscipline(clubId: string, disciplineId: string, body: DisciplineStatusRequest, baseUrl = '', init?: RequestInit): Promise<DisciplineResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/deactivate`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DeactivateDiscipline failed with HTTP ${response.status}.`);
  return response.json() as Promise<DisciplineResponse>;
}

export async function reactivateDiscipline(clubId: string, disciplineId: string, body: DisciplineStatusRequest, baseUrl = '', init?: RequestInit): Promise<DisciplineResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/reactivate`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReactivateDiscipline failed with HTTP ${response.status}.`);
  return response.json() as Promise<DisciplineResponse>;
}

export async function createFirstDisciplineAdministrator(clubId: string, disciplineId: string, body: CreateFirstDisciplineAdministratorRequest, baseUrl = '', init?: RequestInit): Promise<AdministrativeAccountResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/administrators/first`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateFirstDisciplineAdministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<AdministrativeAccountResponse>;
}

export async function exceptionallyDeactivateDisciplineAdministrator(clubId: string, disciplineId: string, accountId: string, body: DelegateStatusRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/administrators/${accountId}/deactivate-exception`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ExceptionallyDeactivateDisciplineAdministrator failed with HTTP ${response.status}.`);
  return;
}

export async function restoreDisciplineAdministrator(clubId: string, disciplineId: string, accountId: string, body: DelegateStatusRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/disciplines/${disciplineId}/administrators/${accountId}/restore`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RestoreDisciplineAdministrator failed with HTTP ${response.status}.`);
  return;
}

export async function listAllAdministrators(baseUrl = '', init?: RequestInit): Promise<ClubAdministratorResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/administrators`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListAllAdministrators failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubAdministratorResponse[]>;
}

export async function listClubAdministrators(clubId: string, baseUrl = '', init?: RequestInit): Promise<ClubAdministratorResponse[]> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/administrators`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListClubAdministrators failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubAdministratorResponse[]>;
}

export async function addClubAdministrator(clubId: string, body: AddClubAdministratorRequest, baseUrl = '', init?: RequestInit): Promise<ClubAdministratorResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/administrators`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`AddClubAdministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubAdministratorResponse>;
}

export async function deactivateClubAdministrator(clubId: string, accountId: string, body: AdministratorChangeRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/administrators/${accountId}/deactivate`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DeactivateClubAdministrator failed with HTTP ${response.status}.`);
  return;
}

export async function reactivateClubAdministrator(clubId: string, accountId: string, body: AdministratorChangeRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/administrators/${accountId}/reactivate`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ReactivateClubAdministrator failed with HTTP ${response.status}.`);
  return;
}

export async function resetClubAdministratorPassword(clubId: string, accountId: string, body: AdministratorChangeRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/administrators/${accountId}/password`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ResetClubAdministratorPassword failed with HTTP ${response.status}.`);
  return;
}

export async function updateGlobalClubIdentity(clubId: string, body: UpdateClubIdentityRequest, baseUrl = '', init?: RequestInit): Promise<ClubIdentityResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/identity`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateGlobalClubIdentity failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubIdentityResponse>;
}

export async function uploadGlobalClubLogo(clubId: string, file: File, baseUrl = '', init?: RequestInit): Promise<ClubIdentityResponse> {
  const form = new FormData();
  form.append('file', file);
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/identity/logo`, { ...init, method: 'PUT', body: form, headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UploadGlobalClubLogo failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubIdentityResponse>;
}

export async function removeGlobalClubLogo(clubId: string, baseUrl = '', init?: RequestInit): Promise<ClubIdentityResponse> {
  const response = await fetch(`${baseUrl}/api/clubs/${clubId}/identity/logo`, { ...init, method: 'DELETE', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RemoveGlobalClubLogo failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubIdentityResponse>;
}

export async function listTenantDelegates(baseUrl = '', init?: RequestInit): Promise<AdministrativeAccountResponse[]> {
  const response = await fetch(`${baseUrl}/api/tenant/delegates`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListTenantDelegates failed with HTTP ${response.status}.`);
  return response.json() as Promise<AdministrativeAccountResponse[]>;
}

export async function createTenantDelegate(body: CreateFirstDelegateRequest, baseUrl = '', init?: RequestInit): Promise<AdministrativeAccountResponse> {
  const response = await fetch(`${baseUrl}/api/tenant/delegates`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateTenantDelegate failed with HTTP ${response.status}.`);
  return response.json() as Promise<AdministrativeAccountResponse>;
}

export async function deactivateTenantDelegate(accountId: string, body: DelegateStatusRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/tenant/delegates/${accountId}/deactivate`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DeactivateTenantDelegate failed with HTTP ${response.status}.`);
  return;
}

export async function listTenantDisciplines(baseUrl = '', init?: RequestInit): Promise<DisciplineResponse[]> {
  const response = await fetch(`${baseUrl}/api/tenant/disciplines`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListTenantDisciplines failed with HTTP ${response.status}.`);
  return response.json() as Promise<DisciplineResponse[]>;
}

export async function createTenantDiscipline(body: CreateDisciplineRequest, baseUrl = '', init?: RequestInit): Promise<DisciplineResponse> {
  const response = await fetch(`${baseUrl}/api/tenant/disciplines`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateTenantDiscipline failed with HTTP ${response.status}.`);
  return response.json() as Promise<DisciplineResponse>;
}

export async function listDisciplineAdministratorsAsDelegate(disciplineId: string, baseUrl = '', init?: RequestInit): Promise<AdministrativeAccountResponse[]> {
  const response = await fetch(`${baseUrl}/api/tenant/disciplines/${disciplineId}/administrators`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListDisciplineAdministratorsAsDelegate failed with HTTP ${response.status}.`);
  return response.json() as Promise<AdministrativeAccountResponse[]>;
}

export async function createDisciplineAdministratorAsDelegate(disciplineId: string, body: CreateFirstDisciplineAdministratorRequest, baseUrl = '', init?: RequestInit): Promise<AdministrativeAccountResponse> {
  const response = await fetch(`${baseUrl}/api/tenant/disciplines/${disciplineId}/administrators`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateDisciplineAdministratorAsDelegate failed with HTTP ${response.status}.`);
  return response.json() as Promise<AdministrativeAccountResponse>;
}

export async function deactivateDisciplineAdministratorAsDelegate(disciplineId: string, accountId: string, body: DelegateStatusRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/tenant/disciplines/${disciplineId}/administrators/${accountId}/deactivate`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DeactivateDisciplineAdministratorAsDelegate failed with HTTP ${response.status}.`);
  return;
}

export async function getTenantClubIdentity(baseUrl = '', init?: RequestInit): Promise<ClubIdentityResponse> {
  const response = await fetch(`${baseUrl}/api/tenant/identity`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetTenantClubIdentity failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubIdentityResponse>;
}

export async function updateTenantClubIdentity(body: UpdateClubIdentityRequest, baseUrl = '', init?: RequestInit): Promise<ClubIdentityResponse> {
  const response = await fetch(`${baseUrl}/api/tenant/identity`, { ...init, method: 'PUT', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UpdateTenantClubIdentity failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubIdentityResponse>;
}

export async function uploadTenantClubLogo(file: File, baseUrl = '', init?: RequestInit): Promise<ClubIdentityResponse> {
  const form = new FormData();
  form.append('file', file);
  const response = await fetch(`${baseUrl}/api/tenant/identity/logo`, { ...init, method: 'PUT', body: form, headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`UploadTenantClubLogo failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubIdentityResponse>;
}

export async function removeTenantClubLogo(baseUrl = '', init?: RequestInit): Promise<ClubIdentityResponse> {
  const response = await fetch(`${baseUrl}/api/tenant/identity/logo`, { ...init, method: 'DELETE', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`RemoveTenantClubLogo failed with HTTP ${response.status}.`);
  return response.json() as Promise<ClubIdentityResponse>;
}

export async function getCurrentDiscipline(baseUrl = '', init?: RequestInit): Promise<DisciplineResponse> {
  const response = await fetch(`${baseUrl}/api/discipline/current`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`GetCurrentDiscipline failed with HTTP ${response.status}.`);
  return response.json() as Promise<DisciplineResponse>;
}

export async function listDisciplineAdministrators(baseUrl = '', init?: RequestInit): Promise<AdministrativeAccountResponse[]> {
  const response = await fetch(`${baseUrl}/api/discipline/administrators`, { ...init, method: 'GET', headers: { Accept: 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`ListDisciplineAdministrators failed with HTTP ${response.status}.`);
  return response.json() as Promise<AdministrativeAccountResponse[]>;
}

export async function createDisciplineAdministratorAsAdministrator(body: CreateFirstDisciplineAdministratorRequest, baseUrl = '', init?: RequestInit): Promise<AdministrativeAccountResponse> {
  const response = await fetch(`${baseUrl}/api/discipline/administrators`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`CreateDisciplineAdministratorAsAdministrator failed with HTTP ${response.status}.`);
  return response.json() as Promise<AdministrativeAccountResponse>;
}

export async function deactivateDisciplineAdministratorAsAdministrator(accountId: string, body: DelegateStatusRequest, baseUrl = '', init?: RequestInit): Promise<void> {
  const response = await fetch(`${baseUrl}/api/discipline/administrators/${accountId}/deactivate`, { ...init, method: 'POST', body: JSON.stringify(body), headers: { Accept: 'application/json', 'Content-Type': 'application/json', ...init?.headers } });
  if (!response.ok) throw new Error(`DeactivateDisciplineAdministratorAsAdministrator failed with HTTP ${response.status}.`);
  return;
}

