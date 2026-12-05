import { ApiError, descreverErro } from './api/client';
import type { CurrentUser, DepartmentCoverage, MappedStructureKind, UnitKind } from './api/types';
import { pode, podeNoTenant } from './usuarios';

// Configurações → Estrutura. O servidor aplica cada permissão (403 sem ela, 404 fora do alcance): a interface só decide o que mostrar.

export const TIPOS_DE_UNIDADE: UnitKind[] = ['Unspecified', 'Headquarters', 'Branch', 'Store', 'Office', 'DistributionCenter', 'Factory', 'Other'];

export const ROTULO_TIPO_DE_UNIDADE: Record<UnitKind, string> = {
  Unspecified: 'Sem classificação',
  Headquarters: 'Matriz',
  Branch: 'Filial',
  Store: 'Loja',
  Office: 'Escritório',
  DistributionCenter: 'Centro de distribuição',
  Factory: 'Fábrica',
  Other: 'Outros',
};

export const ABRANGENCIAS: DepartmentCoverage[] = ['Own', 'Selected', 'AllOrganization', 'AllTenant'];

export const ROTULO_ABRANGENCIA: Record<DepartmentCoverage, string> = {
  Own: 'Somente a própria unidade ou organização',
  Selected: 'Unidades ou organizações selecionadas',
  AllOrganization: 'Todas as unidades da organização (atuais e futuras)',
  AllTenant: 'Todas as organizações do tenant',
};

export const ROTULO_TIPO_MAPEADO: Record<MappedStructureKind, string> = {
  Organization: 'Organização',
  BusinessUnit: 'Unidade',
  Department: 'Setor',
};

export const TEXTO_DE_AJUDA_DO_COMPARTILHAMENTO =
  'Participar de um setor compartilhado não concede acesso às organizações atendidas: o acesso continua sendo definido pelo perfil e pelas permissões de cada usuário.';

export const LIMITE_DO_MOTIVO = 400;

export function podeVerEstrutura(me: CurrentUser): boolean {
  return pode(me, 'StructureRead') || pode(me, 'OrganizationRead');
}

export function podeCriarOrganizacao(me: CurrentUser): boolean {
  return podeNoTenant(me, 'OrganizationCreate');
}

/** Criar e editar unidades e setores de uma organização (e editar a própria organização). */
export function podeGerirEstrutura(me: CurrentUser, organizationId: string): boolean {
  return pode(me, 'StructureManage', organizationId);
}

/** Ativar e desativar (com motivo e confirmação). */
export function podeMudarSituacao(me: CurrentUser, organizationId: string): boolean {
  return pode(me, 'StructureStatusManage', organizationId);
}

/** O compartilhamento com todas as organizações da empresa exige permissão no escopo do tenant. */
export function podeAbrangerTodaAEmpresa(me: CurrentUser): boolean {
  return podeNoTenant(me, 'StructureManage');
}

export function podeGerirMapeamentos(me: CurrentUser): boolean {
  return podeNoTenant(me, 'EmbedManage');
}

export interface SituacaoDaEstrutura {
  rotulo: string;
  /** Ativa no cadastro, porém impedida de operar por uma estrutura superior inativa. */
  bloqueada: boolean;
  ativa: boolean;
}

/** A situação cadastral (Ativa/Inativa) e a operacional (Bloqueada por estrutura superior inativa). Campos ausentes (servidor antigo) valem como ativa e operacional. */
export function situacaoDaEstrutura(e: { isActive?: boolean; isOperational?: boolean }): SituacaoDaEstrutura {
  const ativa = e.isActive !== false;
  const operacional = e.isOperational !== false;
  return { ativa, bloqueada: ativa && !operacional, rotulo: ativa ? 'Ativa' : 'Inativa' };
}

/** O motivo da mudança de situação: 1 a 400 caracteres depois de aparado. */
export function motivoValido(texto: string): boolean {
  const aparado = texto.trim();
  return aparado.length >= 1 && aparado.length <= LIMITE_DO_MOTIVO;
}

/** Campo opcional de texto: vazio vira nulo; o resto vai aparado. (Só para dados cadastrais: o código externo NUNCA passa por aqui.) */
export function opcional(texto: string): string | null {
  const aparado = texto.trim();
  return aparado === '' ? null : aparado;
}

/** A mensagem de um erro das operações de estrutura: o `detail` do servidor, com os 409 e 403 conhecidos explicados. */
export function mensagemDeErroDeEstrutura(erro: unknown): string {
  if (erro instanceof ApiError) {
    if (erro.status === 409 && erro.code === 'last-active-organization') {
      return 'Esta é a última organização ativa da empresa: não é possível desativá-la.';
    }
    if (erro.status === 409 && erro.code === 'structure-mapping-conflict') {
      return erro.detail ?? 'Mapeamento ambíguo: já existe outro mapeamento para este código nesta conexão.';
    }
    if (erro.status === 403) {
      return erro.detail ?? 'Você não tem permissão para esta operação.';
    }
    if (erro.detail) {
      return erro.detail;
    }
  }
  return descreverErro(erro);
}
