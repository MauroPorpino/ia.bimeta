import { ApiError, descreverErro } from './api/client';
import type { CurrentUser, OrganizationSummary, PermissionCatalog, StructureLink, UserListItem, UserStatus } from './api/types';

// Configurações → Usuários. O servidor aplica cada permissão (403 sem ela, 404 fora do alcance): a interface só decide o que mostrar.

export type Permissao =
  | 'UserRead'
  | 'UserManage'
  | 'UserStatusManage'
  | 'UserPermissionManage'
  | 'OrganizationRead'
  | 'OrganizationCreate'
  | 'StructureRead'
  | 'StructureManage'
  | 'StructureStatusManage'
  | 'EmbedManage';

/** Rótulos de reserva das permissões de estrutura: usados só quando o catálogo do servidor (servidor antigo) ainda não as traz. O servidor continua sendo a fonte do catálogo. */
const PERMISSOES_DE_RESERVA: PermissionCatalog['permissions'] = [
  { permission: 'StructureStatusManage', group: 'Organizações', label: 'Ativar e desativar organizações, unidades e setores', tenantOnly: false },
];

/** Completa o catálogo do servidor com os rótulos de reserva que faltam (sem sobrescrever nenhum). */
export function completarCatalogo(catalogo: PermissionCatalog): PermissionCatalog {
  const conhecidas = new Set(catalogo.permissions.map((p) => p.permission));
  const faltantes = PERMISSOES_DE_RESERVA.filter((p) => !conhecidas.has(p.permission));
  return faltantes.length === 0 ? catalogo : { ...catalogo, permissions: [...catalogo.permissions, ...faltantes] };
}

/** O usuário logado tem a permissão na organização (ou no tenant inteiro, quando `organizationId` é nulo na permissão efetiva). Sem `organizacao`, vale em qualquer escopo. */
export function pode(me: CurrentUser, permissao: Permissao | string, organizacao?: string | null): boolean {
  return (me.permissions ?? []).some(
    (p) => p.permission === permissao && (organizacao === undefined || p.organizationId === null || p.organizationId === organizacao),
  );
}

/** Tem a permissão no escopo do tenant (vale para qualquer organização). */
export function podeNoTenant(me: CurrentUser, permissao: Permissao | string): boolean {
  return (me.permissions ?? []).some((p) => p.permission === permissao && p.organizationId === null);
}

/** O usuário logado tem a permissão sobre o usuário alvo: no tenant inteiro, ou numa das organizações em que o alvo tem vínculo. */
export function podeSobre(me: CurrentUser, permissao: Permissao, alvo: Pick<UserListItem, 'grants'>): boolean {
  return podeNoTenant(me, permissao) || alvo.grants.some((g) => g.organizationId !== null && pode(me, permissao, g.organizationId));
}

export function podeVerUsuarios(me: CurrentUser): boolean {
  return pode(me, 'UserRead');
}

/** As organizações em que o usuário logado tem a permissão. */
export function organizacoesCom(me: CurrentUser, permissao: Permissao, organizacoes: OrganizationSummary[]): OrganizationSummary[] {
  return organizacoes.filter((o) => pode(me, permissao, o.id));
}

export const PERFIS = ['OrganizationAdmin', 'Manager', 'Attendant', 'User'] as const;

export const ROTULO_PERFIL: Record<string, string> = {
  OrganizationAdmin: 'Administrador',
  Manager: 'Supervisor',
  Attendant: 'Atendente',
  User: 'Usuário',
};

export function rotuloDoPerfil(perfil: string): string {
  return ROTULO_PERFIL[perfil] ?? perfil;
}

/** Perfis acima de Atendente exigem UserPermissionManage. */
export function perfilExigePermissaoDePerfil(perfil: string): boolean {
  return perfil === 'OrganizationAdmin' || perfil === 'Manager';
}

export const ROTULO_SITUACAO: Record<UserStatus, string> = {
  Active: 'Ativo',
  Inactive: 'Inativo',
  Pending: 'Pendente',
  Expired: 'Expirado',
  Cancelled: 'Cancelado',
};

export const SITUACOES_DO_FILTRO: Array<{ valor: string; rotulo: string }> = [
  { valor: 'active', rotulo: 'Ativo' },
  { valor: 'inactive', rotulo: 'Inativo' },
  { valor: 'pending', rotulo: 'Pendente' },
  { valor: 'expired', rotulo: 'Expirado' },
  { valor: 'cancelled', rotulo: 'Cancelado' },
];

export const ORDEM_DOS_GRUPOS = ['Usuários', 'Organizações', 'Atendimento', 'Filas', 'Canais', 'Integrações', 'Fluxos', 'Configurações'];

/** Agrupa itens do catálogo pelo grupo funcional, na ordem fixa da tela (grupos desconhecidos vão ao fim). */
export function agruparPorGrupo<T extends { group: string }>(itens: T[]): Array<{ grupo: string; itens: T[] }> {
  const mapa = new Map<string, T[]>();
  for (const item of itens) {
    mapa.set(item.group, [...(mapa.get(item.group) ?? []), item]);
  }
  const posicao = (g: string) => {
    const i = ORDEM_DOS_GRUPOS.indexOf(g);
    return i === -1 ? ORDEM_DOS_GRUPOS.length : i;
  };
  return [...mapa.entries()].sort((a, b) => posicao(a[0]) - posicao(b[0])).map(([grupo, lista]) => ({ grupo, itens: lista }));
}

const plural = (n: number, um: string, varios: string) => `${n} ${n === 1 ? um : varios}`;

/**
 * HOM-071-03: a abrangência por organização. Os vínculos com unidades e setores vêm da leitura oficial `GET /users/{id}/structure-links` (o contrato da lista não os traz);
 * o servidor devolve TODOS os vínculos das organizações em que quem consulta tem `UserRead`. Por isso "organização inteira" só aparece com a leitura feita e a organização legível:
 * sem a leitura (carregando, falha ou organização não legível) o texto diz que a abrangência está no detalhe, nunca que é integral.
 * `vinculos`: indefinido ou nulo = informação indisponível. `podeLerVinculos`: a organização está entre as legíveis para quem consulta (só apresentação; o servidor decide).
 */
export function abrangenciaDoUsuario(
  usuario: Pick<UserListItem, 'grants'>,
  organizacoes: OrganizationSummary[],
  vinculos?: readonly StructureLink[] | null,
  podeLerVinculos: (organizacao: string) => boolean = () => false,
): string {
  if (usuario.grants.length === 0) {
    return 'Sem vínculo';
  }
  const orgs = [...new Set(usuario.grants.map((g) => g.organizationId))];
  return orgs
    .map((org) => {
      if (org === null) {
        return 'Empresa inteira';
      }
      const nome = nomeDaOrganizacao(org, organizacoes);
      if (!vinculos || !podeLerVinculos(org)) {
        return `${nome} (abrangência no detalhe)`;
      }
      const daOrg = vinculos.filter((v) => v.organizationId === org);
      if (daOrg.length === 0) {
        return `${nome} (organização inteira)`;
      }
      const unidades = daOrg.filter((v) => v.departmentId === null).length;
      const setores = daOrg.length - unidades;
      const partes = [unidades > 0 ? plural(unidades, 'unidade', 'unidades') : null, setores > 0 ? plural(setores, 'setor', 'setores') : null].filter(Boolean).join(', ');
      return daOrg.length === 1 ? `${nome}: ${partes}` : `${nome}: ${daOrg.length} vínculos (${partes})`;
    })
    .join('; ');
}

/** As permissões padrão de um perfil (no escopo de organização ou do tenant), só as que existem no catálogo. */
export function permissoesPadraoDoPerfil(catalogo: PermissionCatalog, perfil: string, escopoDoTenant = false): PermissionCatalog['permissions'] {
  const papel = catalogo.roles.find((r) => r.role === perfil);
  if (!papel) {
    return [];
  }
  const nomes = new Set(escopoDoTenant ? papel.tenantPermissions : papel.organizationPermissions);
  return catalogo.permissions.filter((p) => nomes.has(p.permission));
}

export function nomeDaOrganizacao(id: string | null, organizacoes: OrganizationSummary[]): string {
  if (id === null) {
    return 'Empresa inteira';
  }
  // Sem permissão para ler o nome, a apresentação é neutra (nunca um fragmento do identificador); nenhuma rota alternativa é consultada.
  return organizacoes.find((o) => o.id === id)?.name ?? 'Outra organização';
}

/** Os perfis do usuário, um texto por vínculo: "Atendente (Matriz); Usuário (Empresa inteira)". */
export function perfisDoUsuario(usuario: Pick<UserListItem, 'grants'>, organizacoes: OrganizationSummary[]): string {
  if (usuario.grants.length === 0) {
    return 'Sem vínculo';
  }
  return usuario.grants.map((g) => `${rotuloDoPerfil(g.role)} (${nomeDaOrganizacao(g.organizationId, organizacoes)})`).join('; ');
}

/**
 * A organização usada nas rotas que a levam na URL (redefinição, sessões): uma em que o usuário alvo tem vínculo e em que quem opera tem `UserManage`;
 * senão, qualquer organização em que quem opera tem `UserManage`. Nula quando não há nenhuma.
 */
export function organizacaoParaAcao(alvo: Pick<UserListItem, 'grants'>, me: CurrentUser, organizacoes: OrganizationSummary[]): string | null {
  const gerenciaveis = organizacoesCom(me, 'UserManage', organizacoes).map((o) => o.id);
  const vinculada = alvo.grants.map((g) => g.organizationId).find((o): o is string => o !== null && gerenciaveis.includes(o));
  return vinculada ?? gerenciaveis[0] ?? null;
}

/** A mensagem de um erro das operações de usuário: 409 específicos, 403 e 404 explicados; o resto cai na descrição geral. */
export function mensagemDeErroDeUsuario(erro: unknown): string {
  if (erro instanceof ApiError) {
    if (erro.status === 409) {
      if (erro.code === 'registration-disabled') {
        return 'O cadastro de novos usuários está desabilitado para esta empresa; solicite a habilitação à BImeta.';
      }
      if (erro.code === 'user-limit-reached') {
        const { limit, used } = erro.numeros;
        return `Limite de usuários atingido${limit !== undefined && used !== undefined ? ` (${used} de ${limit} vagas em uso)` : ''}. Solicite a ampliação do limite à BImeta.`;
      }
      if (erro.code === 'last-administrator') {
        return 'Esta operação deixaria a empresa sem administrador ativo.';
      }
    }
    if (erro.status === 409 && erro.code === 'association-confirmation-invalid') {
      return MENSAGEM_DE_IDENTIFICACAO_INVALIDADA;
    }
    if (erro.status === 409 && erro.code === 'association-already-member') {
      return 'Esta pessoa já tem acesso a esta organização. Para alterar o perfil, abra-a na lista de usuários.';
    }
    if (erro.status === 409 && erro.code === 'association-not-eligible') {
      return 'Esta pessoa não pode ser associada por este caminho.';
    }
    if (erro.status === 429) {
      return 'Muitas consultas de pessoas em pouco tempo. Aguarde um instante e tente de novo.';
    }
    if (erro.status === 403) {
      return 'Você não tem permissão para esta operação.';
    }
    if (erro.status === 404) {
      return 'Não encontrado: o usuário ou a organização não existe ou está fora do seu alcance.';
    }
  }
  return descreverErro(erro);
}

/** A validade de um token, para exibir. */
export function validadeDoToken(expiresAt: string): string {
  const data = new Date(expiresAt);
  return Number.isNaN(data.getTime()) ? expiresAt : data.toLocaleString('pt-BR');
}

/**
 * A resposta não permite saber se a operação foi gravada (falha de rede, proxy sem corpo de problema, 5xx diferente de 503): a interface não repete a operação
 * sozinha nem afirma que falhou ou que concluiu; orienta a conferir a lista. 503 com problema é a recusa por contenção ANTES da gravação.
 */
export function resultadoAmbiguo(erro: unknown): boolean {
  if (!(erro instanceof ApiError)) {
    return true;
  }
  return erro.semCorpo || erro.status === 0 || (erro.status >= 500 && erro.status !== 503);
}

export const MENSAGEM_DE_RESULTADO_AMBIGUO =
  'Não foi possível confirmar se o cadastro foi concluído. Não repita agora: confira na lista de usuários (busque pelo e-mail) e só tente de novo se o usuário não aparecer.';

/** E071-18-01: a identificação confirmada deixou de valer (vencida, adulterada, de outro contexto ou a pessoa mudou de e-mail). Sem dados pessoais: orienta a identificar e confirmar de novo. */
export const MENSAGEM_DE_IDENTIFICACAO_INVALIDADA = 'A identificação da pessoa não vale mais. Consulte o e-mail de novo e confirme.';

export function identificacaoInvalidada(erro: unknown): boolean {
  return erro instanceof ApiError && erro.status === 409 && erro.code === 'association-confirmation-invalid';
}

export const MENSAGEM_DE_ASSOCIACAO_AMBIGUA =
  'Não foi possível confirmar se a associação foi concluída. Não repita agora: confira na lista de usuários e só tente de novo se a pessoa não aparecer com acesso a esta organização.';

/** Descrição objetiva de cada perfil, para a escolha no cadastro (as permissões vêm do catálogo do servidor, não daqui). */
export const DESCRICAO_DO_PERFIL: Record<string, string> = {
  OrganizationAdmin: 'Administra usuários e a estrutura da organização.',
  Manager: 'Supervisiona filas e atendimentos da equipe.',
  Attendant: 'Atende clientes nas filas autorizadas.',
  User: 'Acesso básico, sem funções de atendimento ou administração.',
};

/** Operações de administração de usuário na trilha de auditoria (prefixos exibidos) e o rótulo de cada uma. Operação desconhecida aparece com o código original. */
export const ROTULO_DA_OPERACAO_DE_USUARIO: Record<string, string> = {
  'identity.user.admit': 'Cadastro de usuário',
  'identity.user.lookup': 'Localização de pessoa por e-mail',
  'identity.user.associate': 'Associação de pessoa existente',
  'identity.user.create': 'Cadastro de usuário (legado)',
  'identity.user.update': 'Alteração de dados',
  'identity.user.deactivate': 'Desativação',
  'identity.user.reactivate': 'Reativação',
  'identity.user.readmit': 'Nova admissão',
  'identity.user.admission.cancel': 'Cancelamento de admissão',
  'identity.first-access.issue': 'Token de primeiro acesso',
  'identity.token.cancel': 'Cancelamento de token',
  'identity.password.reset.issue': 'Redefinição de acesso emitida',
  'identity.session.revoke-all': 'Revogação de sessões',
  'identity.grant.set': 'Perfil definido',
  'identity.grant.revoke': 'Acesso à organização revogado',
  'identity.permission.override.set': 'Permissão individual definida',
  'identity.permission.override.remove': 'Permissão individual removida',
  'identity.permission.override.reset': 'Permissões restauradas ao perfil',
  'identity.structure-link.add': 'Vínculo adicionado',
  'identity.structure-link.remove': 'Vínculo removido',
  'identity.structure-link.remove-last': 'Último vínculo removido (amplia o acesso)',
  'identity.user.sessions.revoke': 'Revogação de sessões',
  'identity.user.permission.set': 'Permissão individual definida',
  'identity.user.permission.remove': 'Permissão individual removida',
  'identity.user.role.change': 'Perfil alterado',
  // HOM-071-02: operações sensíveis da 07.1 registradas só como `.confirmed`, que apareciam com o código técnico.
  'identity.user.permission.reset': 'Permissões restauradas ao perfil',
  'identity.user.role.revoke': 'Acesso à organização revogado',
  'identity.permission.override.set.grant': 'Permissão individual concedida',
  'identity.permission.override.set.deny': 'Permissão individual restringida',
};

export function ehOperacaoDeUsuario(operacao: string): boolean {
  return (
    operacao in ROTULO_DA_OPERACAO_DE_USUARIO ||
    ['identity.user.', 'identity.grant.', 'identity.permission.override.', 'identity.structure-link.', 'identity.first-access.', 'identity.token.'].some((p) => operacao.startsWith(p))
  );
}

/** O rótulo da operação. O registro `.confirmed` é a confirmação (com o motivo) da operação sensível: aparece como "(confirmação)". Código desconhecido volta como está. */
export function rotuloDaOperacao(operacao: string): string {
  const confirmacao = operacao.endsWith('.confirmed');
  const base = operacao.replace(/\.confirmed$/, '').replace(/\.$/, '');
  const rotulo = ROTULO_DA_OPERACAO_DE_USUARIO[base];
  if (!rotulo) {
    return operacao;
  }
  return confirmacao ? `${rotulo} (confirmação)` : rotulo;
}
