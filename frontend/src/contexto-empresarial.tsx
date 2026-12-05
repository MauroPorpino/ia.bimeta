import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import type { ApiClient } from './api/client';
import { obterTenant } from './api/session';
import type { BusinessUnitResponse, DepartmentResponse, OrganizationResponse } from './api/types';

// Contexto empresarial: a organização, unidade ou setor em que a pessoa está trabalhando agora, ou a visão consolidada (tudo o que ela está autorizada a ver).
// É só PREFERÊNCIA DE INTERFACE: o servidor valida tenant, escopo e permissões em cada chamada, e trocar de contexto não transfere nem encerra atendimentos.

export type ModoDeContexto = 'consolidada' | 'organizacao' | 'unidade' | 'setor';

export interface ContextoEmpresarial {
  modo: ModoDeContexto;
  organizationId: string | null;
  businessUnitId: string | null;
  departmentId: string | null;
}

export const VISAO_CONSOLIDADA: ContextoEmpresarial = { modo: 'consolidada', organizationId: null, businessUnitId: null, departmentId: null };

/** A estrutura que a pessoa pode usar como contexto: só ativas e operacionais (o que a API devolveu a ela). */
export interface EstruturaDoContexto {
  organizacoes: OrganizationResponse[];
  unidades: BusinessUnitResponse[];
  setores: DepartmentResponse[];
}

export const ESTRUTURA_VAZIA: EstruturaDoContexto = { organizacoes: [], unidades: [], setores: [] };

/** Uma chave estável para comparar contextos e reiniciar carregamentos. */
export function chaveDoContexto(c: ContextoEmpresarial): string {
  return `${c.modo}|${c.organizationId ?? ''}|${c.businessUnitId ?? ''}|${c.departmentId ?? ''}`;
}

function texto(valor: unknown): string | null {
  return typeof valor === 'string' && valor !== '' ? valor : null;
}

/**
 * Confere um contexto (por exemplo, o guardado no navegador) contra a estrutura carregada AGORA. Contexto inexistente, desativado, de outra empresa ou sem
 * autorização (não está nas listas devolvidas ao usuário) nunca é restaurado: cai na visão consolidada. Os ids da organização e da unidade são recalculados
 * a partir da lista, nunca confiados ao que estava guardado.
 */
export function validarContexto(candidato: unknown, estrutura: EstruturaDoContexto): ContextoEmpresarial {
  if (!candidato || typeof candidato !== 'object') {
    return VISAO_CONSOLIDADA;
  }
  const c = candidato as Record<string, unknown>;
  const organizacaoExiste = (id: string) => estrutura.organizacoes.some((o) => o.id === id);

  if (c.modo === 'organizacao') {
    const org = texto(c.organizationId);
    return org && organizacaoExiste(org) ? { modo: 'organizacao', organizationId: org, businessUnitId: null, departmentId: null } : VISAO_CONSOLIDADA;
  }
  if (c.modo === 'unidade') {
    const unidade = estrutura.unidades.find((u) => u.id === texto(c.businessUnitId));
    return unidade && organizacaoExiste(unidade.organizationId)
      ? { modo: 'unidade', organizationId: unidade.organizationId, businessUnitId: unidade.id, departmentId: null }
      : VISAO_CONSOLIDADA;
  }
  if (c.modo === 'setor') {
    const setor = estrutura.setores.find((s) => s.id === texto(c.departmentId));
    if (!setor || !organizacaoExiste(setor.organizationId)) {
      return VISAO_CONSOLIDADA;
    }
    if (setor.businessUnitId !== null && !estrutura.unidades.some((u) => u.id === setor.businessUnitId)) {
      return VISAO_CONSOLIDADA;
    }
    return { modo: 'setor', organizationId: setor.organizationId, businessUnitId: setor.businessUnitId, departmentId: setor.id };
  }
  return VISAO_CONSOLIDADA;
}

/** O seletor só faz sentido com mais de uma organização, ou quando alguma tem unidades ou setores visíveis. */
export function seletorNecessario(estrutura: EstruturaDoContexto): boolean {
  return estrutura.organizacoes.length > 1 || estrutura.unidades.length > 0 || estrutura.setores.length > 0;
}

/** O item (ou a fila) está dentro do contexto? A visão consolidada não filtra nada. */
export function pertenceAoContexto(alvo: { organizationId: string; businessUnitId: string | null; departmentId: string | null }, c: ContextoEmpresarial): boolean {
  switch (c.modo) {
    case 'organizacao':
      return alvo.organizationId === c.organizationId;
    case 'unidade':
      return alvo.businessUnitId === c.businessUnitId;
    case 'setor':
      return alvo.departmentId === c.departmentId;
    default:
      return true;
  }
}

// ---------------------------------------------------------------- Valor escolhido no seletor (`o:`, `u:`, `d:` + id)

export function valorDoContexto(c: ContextoEmpresarial): string {
  switch (c.modo) {
    case 'organizacao':
      return `o:${c.organizationId}`;
    case 'unidade':
      return `u:${c.businessUnitId}`;
    case 'setor':
      return `d:${c.departmentId}`;
    default:
      return '';
  }
}

export function contextoDoValor(valor: string): ContextoEmpresarial {
  const id = valor.slice(2);
  if (valor.startsWith('o:')) {
    return { modo: 'organizacao', organizationId: id, businessUnitId: null, departmentId: null };
  }
  if (valor.startsWith('u:')) {
    return { modo: 'unidade', organizationId: null, businessUnitId: id, departmentId: null };
  }
  if (valor.startsWith('d:')) {
    return { modo: 'setor', organizationId: null, businessUnitId: null, departmentId: id };
  }
  return VISAO_CONSOLIDADA;
}

// ---------------------------------------------------------------- Persistência: o último contexto válido (localStorage, por tenant+usuário) e o da aba (sessionStorage)

const PREFIXO_LOCAL = 'ia-bimeta.v1:ctx';
const PREFIXO_ABA = 'ia-bimeta.ctx';

function chaveDeArmazenamento(prefixo: string, usuarioId: string): string {
  return `${prefixo}:${encodeURIComponent(obterTenant())}:${encodeURIComponent(usuarioId)}`;
}

function lerGuardado(storage: () => Storage, chave: string): unknown {
  try {
    const bruto = storage().getItem(chave);
    return bruto ? (JSON.parse(bruto) as unknown) : null;
  } catch {
    return null;
  }
}

function gravarGuardado(storage: () => Storage, chave: string, c: ContextoEmpresarial | null): void {
  try {
    if (c === null) {
      storage().removeItem(chave);
    } else {
      storage().setItem(chave, JSON.stringify(c));
    }
  } catch {
    // armazenamento indisponível (modo privado, cota): a preferência vale só em memória
  }
}

/** Guarda o contexto (ou apaga, com `null`) nos dois armazenamentos do usuário. */
export function guardarContexto(usuarioId: string, c: ContextoEmpresarial | null): void {
  gravarGuardado(() => localStorage, chaveDeArmazenamento(PREFIXO_LOCAL, usuarioId), c);
  gravarGuardado(() => sessionStorage, chaveDeArmazenamento(PREFIXO_ABA, usuarioId), c);
}

/** O contexto que esta aba usa ao abrir: o da própria aba; sem ele, o último válido do usuário. */
export function lerContextoGuardado(usuarioId: string): unknown {
  return lerGuardado(() => sessionStorage, chaveDeArmazenamento(PREFIXO_ABA, usuarioId)) ?? lerGuardado(() => localStorage, chaveDeArmazenamento(PREFIXO_LOCAL, usuarioId));
}

// ---------------------------------------------------------------- Provider

export interface ValorDoContexto {
  contexto: ContextoEmpresarial;
  /** A estrutura foi carregada e o contexto guardado já foi conferido: só então as listas do Atendimento carregam (nada fora do contexto aparece). */
  pronto: boolean;
  estrutura: EstruturaDoContexto;
  mostrarSeletor: boolean;
  /** Escolhe um contexto (conferido contra a estrutura carregada). Fecha a conversa aberta, sem tocar no atendimento. */
  selecionar: (c: ContextoEmpresarial) => void;
  /** Sobe a cada troca feita pela pessoa (não na restauração inicial). */
  epocaDeTroca: number;
  /** Relê a estrutura (depois de criar, desativar ou reativar organização, unidade ou setor). */
  recarregar: () => void;
  /** H06-UI-02: organizações em que a abrangência da pessoa é parcial (vínculos). Só rotula o contexto ("Minha abrangência"); a autorização continua no servidor. */
  organizacoesRestritas: ReadonlySet<string>;
}

/** H06-UI-02: o rótulo completo e sem ambiguidade de um contexto: organização, unidade e setor separados por travessão. Nunca inventa uma unidade intermediária para o setor direto na organização. */
export function rotuloDoContexto(
  alvo: { modo: ModoDeContexto; organizationId: string | null; businessUnitId: string | null; departmentId: string | null },
  estrutura: EstruturaDoContexto,
  restritas: ReadonlySet<string> = new Set(),
): string {
  if (alvo.modo === 'consolidada') {
    return 'Visão consolidada';
  }
  const setor = alvo.departmentId ? estrutura.setores.find((s) => s.id === alvo.departmentId) : undefined;
  const unidadeId = alvo.businessUnitId ?? setor?.businessUnitId ?? null;
  const unidade = unidadeId ? estrutura.unidades.find((u) => u.id === unidadeId) : undefined;
  const organizacaoId = alvo.organizationId ?? setor?.organizationId ?? unidade?.organizationId ?? null;
  const organizacao = organizacaoId ? estrutura.organizacoes.find((o) => o.id === organizacaoId) : undefined;
  const partes: string[] = [organizacao?.name ?? 'Organização'];
  if (alvo.modo === 'organizacao') {
    partes.push(organizacaoId && restritas.has(organizacaoId) ? 'Minha abrangência' : 'Toda a organização');
    return partes.join(' — ');
  }
  if (unidade) {
    partes.push(unidade.name);
  }
  if (alvo.modo === 'setor') {
    partes.push(setor?.name ?? 'Setor');
  }
  return partes.join(' — ');
}

/**
 * H06-UI-06: o NOME da organização na estrutura já carregada (as ativas e operacionais). Fora dela (inativa, sem permissão de leitura ou estrutura ainda não carregada) volta ao identificador abreviado: nunca se amplia o acesso só para obter um nome.
 */
export function nomeDaOrganizacaoNoContexto(id: string, estrutura: EstruturaDoContexto): string {
  return estrutura.organizacoes.find((o) => o.id === id)?.name ?? `Organização ${id.slice(0, 8)}`;
}

/** H06-UI-06: o nome da unidade na estrutura carregada, com a mesma regra de {@link nomeDaOrganizacaoNoContexto}. */
export function nomeDaUnidadeNoContexto(id: string, estrutura: EstruturaDoContexto): string {
  return estrutura.unidades.find((u) => u.id === id)?.name ?? `Unidade ${id.slice(0, 8)}`;
}

const VALOR_PADRAO: ValorDoContexto = {
  contexto: VISAO_CONSOLIDADA,
  pronto: true,
  estrutura: ESTRUTURA_VAZIA,
  mostrarSeletor: false,
  selecionar: () => undefined,
  epocaDeTroca: 0,
  recarregar: () => undefined,
  organizacoesRestritas: new Set<string>(),
};

const Contexto = createContext<ValorDoContexto>(VALOR_PADRAO);

/** O contexto empresarial atual. Fora do provider, vale a visão consolidada (sem filtro). */
export function useContextoEmpresarial(): ValorDoContexto {
  return useContext(Contexto);
}

const operacional = (e: { isActive?: boolean; isOperational?: boolean }) => e.isActive !== false && e.isOperational !== false;

async function carregarEstrutura(api: ApiClient): Promise<EstruturaDoContexto> {
  // Cada leitura é apoio: sem permissão ou sem a API, a lista fica vazia e o seletor simplesmente não aparece.
  const organizacoes = await api.listarOrganizacoes({ active: true }).catch(() => [] as OrganizationResponse[]);
  const lista = Array.isArray(organizacoes) ? organizacoes.filter(operacional) : [];
  const [porOrganizacao, setores] = await Promise.all([
    Promise.all(lista.map((o) => api.listarUnidades(o.id, { active: true }).catch(() => [] as BusinessUnitResponse[]))),
    api.listarSetores({ active: true }).catch(() => [] as DepartmentResponse[]),
  ]);
  const ids = new Set(lista.map((o) => o.id));
  const unidades = porOrganizacao.flatMap((u) => (Array.isArray(u) ? u : [])).filter((u) => operacional(u) && ids.has(u.organizationId));
  const idsDeUnidade = new Set(unidades.map((u) => u.id));
  const setoresOk = (Array.isArray(setores) ? setores : []).filter(
    (s) => operacional(s) && ids.has(s.organizationId) && (s.businessUnitId === null || idsDeUnidade.has(s.businessUnitId)),
  );
  return { organizacoes: lista, unidades, setores: setoresOk };
}

interface ProviderProps {
  api: ApiClient;
  /** Nulo enquanto o usuário não foi identificado: nada é carregado nem restaurado. */
  usuarioId: string | null;
  /** H06-UI-02: organizações com abrangência parcial do usuário (vem de /auth/me); só rotula. */
  organizacoesRestritas?: readonly string[];
  children: ReactNode;
}

export function ContextoEmpresarialProvider({ api, usuarioId, organizacoesRestritas, children }: ProviderProps) {
  const [estrutura, setEstrutura] = useState<EstruturaDoContexto>(ESTRUTURA_VAZIA);
  const [contexto, setContexto] = useState<ContextoEmpresarial>(VISAO_CONSOLIDADA);
  const [carregadoPara, setCarregadoPara] = useState<string | null>(null);
  const [epocaDeTroca, setEpocaDeTroca] = useState(0);
  const [recarga, setRecarga] = useState(0);
  const restauradoPara = useRef<string | null>(null);
  const estruturaAtual = useRef(estrutura);
  estruturaAtual.current = estrutura;
  const contextoAtual = useRef(contexto);
  contextoAtual.current = contexto;

  useEffect(() => {
    if (usuarioId === null) {
      return undefined;
    }
    let vivo = true;
    void carregarEstrutura(api).then((nova) => {
      if (!vivo) {
        return;
      }
      estruturaAtual.current = nova;
      setEstrutura(nova);
      if (restauradoPara.current !== usuarioId) {
        // Primeira carga deste usuário: restaura o contexto da aba (ou o último válido), só se ele ainda existir, estiver ativo e autorizado.
        restauradoPara.current = usuarioId;
        const valido = validarContexto(lerContextoGuardado(usuarioId), nova);
        setContexto(valido);
        if (valido.modo === 'consolidada') {
          guardarContexto(usuarioId, null);
        }
      } else {
        // Releitura: o contexto atual precisa continuar valendo (a unidade pode ter sido desativada).
        setContexto((atual) => {
          const valido = validarContexto(atual, nova);
          if (valido.modo !== atual.modo) {
            guardarContexto(usuarioId, null);
          }
          return chaveDoContexto(valido) === chaveDoContexto(atual) ? atual : valido;
        });
      }
      setCarregadoPara(usuarioId);
    });
    return () => {
      vivo = false;
    };
  }, [api, usuarioId, recarga]);

  const selecionar = useCallback(
    (escolhido: ContextoEmpresarial) => {
      if (usuarioId === null) {
        return;
      }
      const valido = validarContexto(escolhido, estruturaAtual.current);
      if (chaveDoContexto(contextoAtual.current) !== chaveDoContexto(valido)) {
        contextoAtual.current = valido;
        setContexto(valido);
        setEpocaDeTroca((e) => e + 1);
      }
      guardarContexto(usuarioId, valido.modo === 'consolidada' ? null : valido);
    },
    [usuarioId],
  );

  const recarregar = useCallback(() => setRecarga((r) => r + 1), []);

  const pronto = usuarioId === null || carregadoPara === usuarioId;
  const restritas = useMemo(() => new Set(organizacoesRestritas ?? []), [organizacoesRestritas]);
  const valor = useMemo<ValorDoContexto>(
    () => ({
      contexto: pronto ? contexto : VISAO_CONSOLIDADA,
      pronto,
      estrutura,
      mostrarSeletor: pronto && seletorNecessario(estrutura),
      selecionar,
      epocaDeTroca,
      recarregar,
      organizacoesRestritas: restritas,
    }),
    [pronto, contexto, estrutura, selecionar, epocaDeTroca, recarregar, restritas],
  );

  return <Contexto.Provider value={valor}>{children}</Contexto.Provider>;
}
