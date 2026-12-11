// Etapa 07.2A — tipos e formatação da gestão comercial da plataforma.
// REGRA: o frontend NÃO calcula valores monetários. A API devolve valores e percentuais como CADEIAS decimais canônicas ("2075.00", "-640.00", "12.5000"),
// e esta camada só as FORMATA em pt-BR operando sobre o texto (nunca converte para Number: sem perda de precisão nos limites de H20).

export interface ReasonGroup {
  operation: string;
  reasons: Array<{ code: string; description: string }>;
}

export interface Band {
  index: number;
  from: number;
  to: number | null;
  unitPrice: string;
}

export interface PriceVersion {
  id: string;
  tableId: string;
  versionNumber: number;
  status: 'Draft' | 'Published';
  effectiveFrom: string;
  minimumQuantity: number;
  compositionHash: string | null;
  publishedAt: string | null;
  publishedByUserId: string | null;
  revision: number;
  bands: Band[];
  isCurrent: boolean;
}

export interface PriceTableSummary {
  id: string;
  name: string;
  description: string | null;
  currency: string;
  isDefault: boolean;
  status: 'Active' | 'Archived';
  revision: number;
  versionCount: number;
  currentVersionId: string | null;
  currentVersionNumber: number | null;
  updatedAt: string;
}

export interface PriceTableDetail {
  table: PriceTableSummary;
  versions: PriceVersion[];
  commercialToday: string;
  commercialTimeZone: string;
}

export interface CommercialIssue {
  code: string;
  message: string;
  index: number | null;
}

export interface BandPortion {
  index: number;
  from: number;
  to: number | null;
  unitPrice: string;
  quantity: number;
  subtotal: string;
}

export type Composition =
  | { variant: 'TableOnly'; reference: string; monthly: string }
  | { variant: 'PercentDiscount'; gross: string; percent: string; monthlyExact: string; discount: string; monthly: string }
  | { variant: 'FixedDiscount'; gross: string; fixedAmount: string; discount: string; monthly: string; reviewRequired: boolean }
  | { variant: 'NegotiatedFee'; reference: string; negotiated: string; variation: string; direction: 'above' | 'below' | 'equal'; monthly: string };

export interface Calculation {
  quantity: number;
  currency: string;
  portions: BandPortion[];
  tableReference: string;
  composition: Composition;
  calculationRuleVersion: string;
}

export interface CommercialSignal {
  code: string;
  message: string;
}

export interface BandValidation {
  valid: boolean;
  issues: CommercialIssue[];
  preview: Calculation | null;
}

export interface ConditionView {
  id: string;
  kind: 'PercentDiscount' | 'FixedDiscount' | 'NegotiatedFee';
  percent: string | null;
  amount: string | null;
  validFrom: string;
  validUntil: string | null;
  status: 'Registered' | 'Cancelled';
  phase: 'Future' | 'Active' | 'Ended' | 'Cancelled';
  recordedOn: string;
  cancelledOn: string | null;
  endScheduledOn: string | null;
  revision: number;
}

export interface ContractView {
  id: string;
  status: string;
  currency: string;
  priceTableId: string;
  priceTableName: string;
  priceTableVersionId: string;
  priceTableVersionNumber: number;
  versionCompositionHash: string | null;
  versionMinimumQuantity: number;
  licensedQuantity: number;
  plannedStartDate: string;
  plannedEndDate: string | null;
  revision: number;
  referenceDate: string;
  calculation: Calculation;
  signals: CommercialSignal[];
  conditions: ConditionView[];
}

export interface SeatSummary {
  limitKind: 'Limited' | 'Unlimited' | 'LegacyUnlimited';
  limit: number | null;
  occupied: number;
  available: number | null;
  exceededBy: number;
}

export interface CompanyCommercial {
  commercial: {
    slug: string;
    customerTenantId: string;
    contract: ContractView | null;
    previous: Array<{ id: string; status: string; licensedQuantity: number; createdAt: string; discardedAt: string | null }>;
    commercialToday: string;
    commercialTimeZone: string;
    notice: string;
  };
  seatSummary: SeatSummary;
}

export interface HistoryEntry {
  id: string;
  sequence: number;
  kind: string;
  recordedOn: string;
  commercialTimeZone: string;
  calculationRuleVersion: string;
  compositionHash: string | null;
  actorUserId: string | null;
  reasonCode: string | null;
  reasonDescription: string | null;
  occurredAt: string;
  snapshot: { calculation?: Calculation; licensedQuantity?: number };
}

export interface ContractHistory {
  contractId: string;
  asOf: string | null;
  effective: { date: string; licensedQuantity: number; priceTableVersionId: string; condition: ConditionView | null; calculation: Calculation } | null;
  recorded: HistoryEntry[];
  futureKnownAtDate: ConditionView[];
}

export interface VersionRef {
  tableId: string;
  tableName: string;
  versionId: string;
  versionNumber: number;
  effectiveFrom: string;
  minimumQuantity: number;
  compositionHash: string | null;
  currency: string;
}

export interface QuoteResult {
  version: VersionRef;
  calculation: Calculation;
  signals: CommercialSignal[];
  hypotheticalCondition: boolean;
  fingerprint: string;
}

export interface ExpansionEvent {
  order: number;
  availabilityDate: string;
  previousQuantity: number;
  newQuantity: number;
  previousMonthly: string;
  newMonthly: string;
  delta: string;
  remainingDays: number;
  periodDays: number;
  proratedExact: string;
  prorated: string;
  noIncrease: boolean;
}

export interface ExpansionResult {
  version: VersionRef;
  initialQuantity: number;
  initial: Calculation;
  months: Array<{ periodStart: string; periodEnd: string; periodDays: number; events: ExpansionEvent[]; total: string }>;
  grandTotal: string;
  signals: CommercialSignal[];
  hypotheticalNegotiatedFee: boolean;
  fingerprint: string;
}

export interface ReductionResult {
  version: VersionRef;
  currentQuantity: number;
  newQuantity: number;
  effectiveFrom: string;
  current: Calculation;
  reduced: Calculation;
  signals: CommercialSignal[];
  fingerprint: string;
}

export interface ReadjustmentResult {
  mode: 'individual' | 'collective';
  source: VersionRef;
  target: VersionRef;
  effectiveFrom: string;
  items: Array<{ companySlug: string | null; contractId: string | null; quantity: number; conditionKind: string | null; current: Calculation; readjusted: Calculation; difference: string; signals: CommercialSignal[] }>;
  fingerprint: string;
}

export interface CommercialAuditItem {
  id: string;
  occurredAt: string;
  actorUserId: string | null;
  actorOrigin: string;
  operation: string;
  resourceType: string;
  resourceId: string | null;
  outcome: string;
  reason: string | null;
  reasonDescription: string | null;
}

const DECIMAL = /^(-?)(\d+)(?:\.(\d+))?$/;

/** Agrupa os inteiros com ponto (pt-BR), sobre o TEXTO. */
function agrupar(inteiros: string): string {
  const semZeros = inteiros.replace(/^0+(?=\d)/, '');
  return semZeros.replace(/\B(?=(\d{3})+(?!\d))/g, '.');
}

/**
 * "2075.00" → "R$ 2.075,00"; "-640.00" → "-R$ 640,00". Opera só sobre a cadeia (sem Number, sem arredondar): o valor exibido é exatamente o que o backend calculou.
 * Entrada fora do formato é exibida como veio (nunca inventa um valor).
 */
export function formatarMoeda(valor: string | null | undefined): string {
  if (valor === null || valor === undefined) {
    return '-';
  }
  const m = DECIMAL.exec(valor);
  if (!m) {
    return valor;
  }
  const [, sinal, inteiros, casas] = m;
  return `${sinal}R$ ${agrupar(inteiros ?? '0')},${(casas ?? '').padEnd(2, '0')}`;
}

/** "12.5000" → "12,5000 %". */
export function formatarPercentual(valor: string | null | undefined): string {
  if (valor === null || valor === undefined) {
    return '-';
  }
  const m = DECIMAL.exec(valor);
  if (!m) {
    return valor;
  }
  const [, sinal, inteiros, casas] = m;
  return `${sinal}${agrupar(inteiros ?? '0')}${casas ? `,${casas}` : ''} %`;
}

/** Intermediário exato (até 10 casas) com vírgula, sem prefixo de moeda. */
export function formatarExato(valor: string): string {
  const m = DECIMAL.exec(valor);
  if (!m) {
    return valor;
  }
  const [, sinal, inteiros, casas] = m;
  return `${sinal}${agrupar(inteiros ?? '0')}${casas ? `,${casas}` : ''}`;
}

/** "2027-01-15" → "15/01/2027" (data comercial, sem fuso: é uma data civil). */
export function formatarDataComercial(valor: string | null | undefined): string {
  if (!valor) {
    return '-';
  }
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(valor);
  return m ? `${m[3]}/${m[2]}/${m[1]}` : valor;
}

export const ROTULO_CONDICAO: Record<string, string> = {
  PercentDiscount: 'Desconto percentual',
  FixedDiscount: 'Desconto fixo',
  NegotiatedFee: 'Mensalidade negociada',
};

export const ROTULO_FASE: Record<string, string> = {
  Future: 'Futura',
  Active: 'Vigente',
  Ended: 'Encerrada',
  Cancelled: 'Cancelada',
};

export const ROTULO_HISTORICO: Record<string, string> = {
  'contract.prepared': 'Contrato preparado',
  'contract.changed': 'Contrato alterado',
  'contract.discarded': 'Contrato descartado',
  'condition.registered': 'Condição registrada',
  'condition.end-scheduled': 'Encerramento programado',
  'condition.cancelled': 'Condição cancelada',
};

/** Ocupação AGREGADA (H18): ilimitado é exibido como texto, NUNCA como zero. */
export function descreverLimite(v: SeatSummary): string {
  if (v.limitKind === 'Limited') {
    return String(v.limit);
  }
  return v.limitKind === 'LegacyUnlimited' ? 'Ilimitado (empresa legada)' : 'Ilimitado';
}

export function descreverDisponiveis(v: SeatSummary): string {
  return v.available === null ? 'Ilimitado' : String(v.available);
}

/** O primeiro dia do mês seguinte a uma data comercial "AAAA-MM-DD" (só para sugerir datas nos formulários; nenhum valor monetário). */
export function primeiroDoMesSeguinte(dataComercial: string, meses = 1): string {
  const [a, m] = dataComercial.split('-').map(Number);
  const total = (a ?? 2000) * 12 + ((m ?? 1) - 1) + meses;
  const ano = Math.floor(total / 12);
  const mes = (total % 12) + 1;
  return `${ano}-${String(mes).padStart(2, '0')}-01`;
}
