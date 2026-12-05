import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApi } from './api/client';
import type { BusinessUnitResponse, DepartmentResponse, OrganizationResponse } from './api/types';
import { QueuePanel } from './components/QueuePanel';
import { SeletorDeContexto } from './components/SeletorDeContexto';
import {
  ContextoEmpresarialProvider,
  VISAO_CONSOLIDADA,
  chaveDoContexto,
  guardarContexto,
  lerContextoGuardado,
  pertenceAoContexto,
  seletorNecessario,
  useContextoEmpresarial,
  validarContexto,
  type EstruturaDoContexto,
} from './contexto-empresarial';
import { ADMINISTRADOR, criarFetch, item, json } from './test/helpers';

const ORG_A = 'aaaaaaaa-0000-4000-8000-00000000000a';
const ORG_B = 'bbbbbbbb-0000-4000-8000-00000000000b';
const UNI_1 = 'cccccccc-0000-4000-8000-0000000000c1';
const SET_1 = 'dddddddd-0000-4000-8000-0000000000d1';
const SET_DIRETO = 'dddddddd-0000-4000-8000-0000000000d2';
const USUARIO = ADMINISTRADOR.id;

const org = (id: string, name: string, extra: Partial<OrganizationResponse> = {}): OrganizationResponse => ({ id, name, isActive: true, isOperational: true, ...extra });
const unidade = (id: string, organizationId: string, name: string, extra: Partial<BusinessUnitResponse> = {}): BusinessUnitResponse => ({
  id,
  organizationId,
  name,
  kind: 'Branch',
  isActive: true,
  isOperational: true,
  ...extra,
});
const setor = (id: string, organizationId: string, businessUnitId: string | null, name: string, extra: Partial<DepartmentResponse> = {}): DepartmentResponse => ({
  id,
  organizationId,
  businessUnitId,
  name,
  coverage: 'Own',
  isActive: true,
  isOperational: true,
  ...extra,
});

function estrutura(parcial: Partial<EstruturaDoContexto> = {}): EstruturaDoContexto {
  return { organizacoes: [org(ORG_A, 'Matriz'), org(ORG_B, 'Filial')], unidades: [unidade(UNI_1, ORG_A, 'Loja Centro')], setores: [setor(SET_1, ORG_A, UNI_1, 'Caixa'), setor(SET_DIRETO, ORG_A, null, 'Financeiro')], ...parcial };
}

function rotasDeEstrutura(e: EstruturaDoContexto, extras: Parameters<typeof criarFetch>[0] = {}) {
  const rotas: Parameters<typeof criarFetch>[0] = {
    'GET /organizations': json(e.organizacoes),
    'GET /departments': json(e.setores),
    ...extras,
  };
  for (const o of e.organizacoes) {
    rotas[`GET /organizations/${o.id}/business-units`] = json(e.unidades.filter((u) => u.organizationId === o.id));
  }
  return rotas;
}

afterEach(() => {
  vi.restoreAllMocks();
  window.localStorage.clear();
  window.sessionStorage.clear();
});

describe('contexto empresarial: regras puras', () => {
  it('o seletor só é necessário com mais de uma organização ou com unidades ou setores', () => {
    expect(seletorNecessario({ organizacoes: [org(ORG_A, 'Única')], unidades: [], setores: [] })).toBe(false);
    expect(seletorNecessario({ organizacoes: [org(ORG_A, 'A'), org(ORG_B, 'B')], unidades: [], setores: [] })).toBe(true);
    expect(seletorNecessario({ organizacoes: [org(ORG_A, 'A')], unidades: [unidade(UNI_1, ORG_A, 'Loja')], setores: [] })).toBe(true);
    expect(seletorNecessario({ organizacoes: [org(ORG_A, 'A')], unidades: [], setores: [setor(SET_DIRETO, ORG_A, null, 'Financeiro')] })).toBe(true);
  });

  it('valida cada modo e recalcula organização e unidade a partir da lista', () => {
    const e = estrutura();
    expect(validarContexto({ modo: 'organizacao', organizationId: ORG_B }, e)).toMatchObject({ modo: 'organizacao', organizationId: ORG_B });
    // a organização guardada junto com a unidade não é confiada: vale a da lista
    expect(validarContexto({ modo: 'unidade', businessUnitId: UNI_1, organizationId: ORG_B }, e)).toEqual({ modo: 'unidade', organizationId: ORG_A, businessUnitId: UNI_1, departmentId: null });
    expect(validarContexto({ modo: 'setor', departmentId: SET_1 }, e)).toEqual({ modo: 'setor', organizationId: ORG_A, businessUnitId: UNI_1, departmentId: SET_1 });
    expect(validarContexto({ modo: 'setor', departmentId: SET_DIRETO }, e)).toEqual({ modo: 'setor', organizationId: ORG_A, businessUnitId: null, departmentId: SET_DIRETO });
  });

  it.each([
    ['lixo', 'texto'],
    ['sem modo', {}],
    ['organização inexistente', { modo: 'organizacao', organizationId: 'x' }],
    ['unidade inexistente', { modo: 'unidade', businessUnitId: 'x' }],
    ['setor inexistente', { modo: 'setor', departmentId: 'x' }],
    ['modo desconhecido', { modo: 'tudo' }],
  ])('contexto inválido (%s) cai na visão consolidada', (_nome, candidato) => {
    expect(validarContexto(candidato, estrutura())).toEqual(VISAO_CONSOLIDADA);
  });

  it('unidade cuja organização não está autorizada, ou setor de unidade ausente, não é restaurado', () => {
    expect(validarContexto({ modo: 'unidade', businessUnitId: UNI_1 }, estrutura({ organizacoes: [org(ORG_B, 'Filial')] }))).toEqual(VISAO_CONSOLIDADA);
    expect(validarContexto({ modo: 'setor', departmentId: SET_1 }, estrutura({ unidades: [] }))).toEqual(VISAO_CONSOLIDADA);
  });

  it('a visão consolidada não filtra; cada modo filtra pelo seu campo', () => {
    const a = { organizationId: ORG_A, businessUnitId: UNI_1, departmentId: SET_1 };
    const b = { organizationId: ORG_B, businessUnitId: null, departmentId: null };
    expect(pertenceAoContexto(b, VISAO_CONSOLIDADA)).toBe(true);
    expect(pertenceAoContexto(a, { modo: 'organizacao', organizationId: ORG_A, businessUnitId: null, departmentId: null })).toBe(true);
    expect(pertenceAoContexto(b, { modo: 'organizacao', organizationId: ORG_A, businessUnitId: null, departmentId: null })).toBe(false);
    expect(pertenceAoContexto(a, { modo: 'unidade', organizationId: ORG_A, businessUnitId: UNI_1, departmentId: null })).toBe(true);
    expect(pertenceAoContexto(b, { modo: 'unidade', organizationId: ORG_A, businessUnitId: UNI_1, departmentId: null })).toBe(false);
    expect(pertenceAoContexto(a, { modo: 'setor', organizationId: ORG_A, businessUnitId: UNI_1, departmentId: SET_1 })).toBe(true);
    expect(pertenceAoContexto({ ...a, departmentId: null }, { modo: 'setor', organizationId: ORG_A, businessUnitId: UNI_1, departmentId: SET_1 })).toBe(false);
  });
});

function Sonda() {
  const { contexto, pronto, epocaDeTroca } = useContextoEmpresarial();
  return <output aria-label="sonda">{`${pronto ? 'pronto' : 'carregando'}|${chaveDoContexto(contexto)}|${epocaDeTroca}`}</output>;
}

function renderizarProvider(e: EstruturaDoContexto) {
  vi.stubGlobal('fetch', criarFetch(rotasDeEstrutura(e)));
  return render(
    <ContextoEmpresarialProvider api={createApi()} usuarioId={USUARIO}>
      <SeletorDeContexto />
      <Sonda />
    </ContextoEmpresarialProvider>,
  );
}

const sonda = () => screen.getByLabelText('sonda').textContent;

describe('seletor de contexto empresarial', () => {
  it('não aparece para uma única organização sem unidades nem setores', async () => {
    renderizarProvider({ organizacoes: [org(ORG_A, 'Única')], unidades: [], setores: [] });

    await waitFor(() => expect(sonda()).toMatch(/^pronto/));
    expect(screen.queryByRole('combobox', { name: 'Contexto empresarial' })).toBeNull();
  });

  it('aparece com mais de uma organização, e com unidades ou setores', async () => {
    renderizarProvider(estrutura());

    const seletor = await screen.findByRole('combobox', { name: 'Contexto empresarial' });
    expect((seletor as HTMLSelectElement).value).toBe('');
    expect(screen.getByRole('option', { name: 'Visão consolidada' })).toBeTruthy();
    expect(screen.getByRole('option', { name: 'Matriz — Loja Centro' })).toBeTruthy();
    expect(screen.getByRole('option', { name: 'Matriz — Loja Centro — Caixa' })).toBeTruthy();
    expect(screen.getByRole('option', { name: 'Matriz — Financeiro' })).toBeTruthy();
    // H06-UI-02: identificação completa da organização inteira (sem abrangência parcial)
    expect(screen.getByRole('option', { name: 'Matriz — Toda a organização' })).toBeTruthy();
    expect(screen.getByRole('option', { name: 'Filial — Toda a organização' })).toBeTruthy();
  });

  it('só lista estrutura ativa e operacional', async () => {
    const e = estrutura({ unidades: [unidade(UNI_1, ORG_A, 'Loja Centro', { isActive: false }), unidade('c2', ORG_A, 'Loja Presa', { isOperational: false })], setores: [] });
    renderizarProvider(e);

    await screen.findByRole('combobox', { name: 'Contexto empresarial' });
    expect(screen.queryByRole('option', { name: /Loja/ })).toBeNull();
  });

  it('trocar guarda o contexto na aba e no último válido do usuário, e sobe a época', async () => {
    renderizarProvider(estrutura());
    const seletor = await screen.findByRole('combobox', { name: 'Contexto empresarial' });

    await userEvent.selectOptions(seletor, `u:${UNI_1}`);

    await waitFor(() => expect(sonda()).toBe(`pronto|unidade|${ORG_A}|${UNI_1}||1`));
    expect(JSON.parse(window.sessionStorage.getItem(`ia-bimeta.ctx::${USUARIO}`) ?? 'null')).toMatchObject({ modo: 'unidade', businessUnitId: UNI_1 });
    expect(JSON.parse(window.localStorage.getItem(`ia-bimeta.v1:ctx::${USUARIO}`) ?? 'null')).toMatchObject({ modo: 'unidade', businessUnitId: UNI_1 });

    await userEvent.selectOptions(seletor, '');
    await waitFor(() => expect(sonda()).toMatch(/^pronto\|consolidada\|\|\|\|2$/));
    expect(window.localStorage.getItem(`ia-bimeta.v1:ctx::${USUARIO}`)).toBeNull();
  });

  it('restaura o contexto válido guardado na aba', async () => {
    guardarContexto(USUARIO, { modo: 'setor', organizationId: ORG_A, businessUnitId: UNI_1, departmentId: SET_1 });
    renderizarProvider(estrutura());

    await waitFor(() => expect(sonda()).toBe(`pronto|setor|${ORG_A}|${UNI_1}|${SET_1}|0`));
    expect(((await screen.findByRole('combobox', { name: 'Contexto empresarial' })) as HTMLSelectElement).value).toBe(`d:${SET_1}`);
  });

  it('uma aba nova (sem contexto na aba) começa do último contexto válido do usuário', async () => {
    window.localStorage.setItem(`ia-bimeta.v1:ctx::${USUARIO}`, JSON.stringify({ modo: 'organizacao', organizationId: ORG_B }));
    renderizarProvider(estrutura());

    await waitFor(() => expect(sonda()).toBe(`pronto|organizacao|${ORG_B}|||0`));
  });

  it('o contexto da aba vale mais que o último válido do usuário (abas independentes)', async () => {
    window.localStorage.setItem(`ia-bimeta.v1:ctx::${USUARIO}`, JSON.stringify({ modo: 'organizacao', organizationId: ORG_B }));
    window.sessionStorage.setItem(`ia-bimeta.ctx::${USUARIO}`, JSON.stringify({ modo: 'organizacao', organizationId: ORG_A }));
    renderizarProvider(estrutura());

    await waitFor(() => expect(sonda()).toBe(`pronto|organizacao|${ORG_A}|||0`));
  });

  it.each([
    ['inexistente', { modo: 'unidade', businessUnitId: 'inexistente' }],
    ['de outro usuário ou sem autorização (fora da lista)', { modo: 'organizacao', organizationId: 'cccccccc-0000-4000-8000-00000000ffff' }],
  ])('nunca restaura contexto %s: cai na visão consolidada e apaga o guardado', async (_nome, guardado) => {
    window.sessionStorage.setItem(`ia-bimeta.ctx::${USUARIO}`, JSON.stringify(guardado));
    window.localStorage.setItem(`ia-bimeta.v1:ctx::${USUARIO}`, JSON.stringify(guardado));
    renderizarProvider(estrutura());

    await waitFor(() => expect(sonda()).toMatch(/^pronto\|consolidada\|\|\|\|0$/));
    expect(lerContextoGuardado(USUARIO)).toBeNull();
  });

  it('nunca restaura unidade desativada (a API não a devolve entre as ativas)', async () => {
    guardarContexto(USUARIO, { modo: 'unidade', organizationId: ORG_A, businessUnitId: UNI_1, departmentId: null });
    renderizarProvider(estrutura({ unidades: [unidade(UNI_1, ORG_A, 'Loja Centro', { isActive: false })], setores: [] }));

    await waitFor(() => expect(sonda()).toMatch(/^pronto\|consolidada/));
  });

  it('não restaura nada enquanto a estrutura não foi lida (sonda carregando, visão consolidada)', async () => {
    guardarContexto(USUARIO, { modo: 'organizacao', organizationId: ORG_B, businessUnitId: null, departmentId: null });
    renderizarProvider(estrutura());

    expect(sonda()).toMatch(/^carregando\|consolidada/);
    await waitFor(() => expect(sonda()).toMatch(/^pronto\|organizacao/));
  });
});

// ---------------------------------------------------------------- Fila: respostas atrasadas

const ID_A = 'a0000000-0000-4000-8000-00000000000a';
const ID_B = 'b0000000-0000-4000-8000-00000000000b';

describe('contexto empresarial: fila de atendimento', () => {
  function montar(rotasExtras: Parameters<typeof criarFetch>[0]) {
    const itemA = item({ id: ID_A, organizationId: ORG_A, status: 'Waiting' });
    const itemB = item({ id: ID_B, organizationId: ORG_B, status: 'Waiting' });
    const retidas: Array<() => void> = [];
    let reter = false;
    const f = criarFetch({
      ...rotasDeEstrutura(estrutura({ unidades: [], setores: [] })),
      'GET /contact-center/me/queues': json([]),
      'GET /contact-center/me/presence': json({ userId: USUARIO, status: 'Available', updatedAt: null }),
      'GET /contact-center/items': async (req) => {
        const resposta = req.consulta.get('status') === 'Waiting' ? json([itemA, itemB]) : json([]);
        if (reter) {
          await new Promise<void>((liberar) => retidas.push(liberar));
        }
        return resposta;
      },
      ...rotasExtras,
    });
    vi.stubGlobal('fetch', f);
    const api = createApi();
    render(
      <ContextoEmpresarialProvider api={api} usuarioId={USUARIO}>
        <SeletorDeContexto />
        <QueuePanel
          api={api}
          me={ADMINISTRADOR}
          itemSelecionado={null}
          onSelecionar={() => undefined}
          nomes={{ [ID_A]: 'Cliente da A', [ID_B]: 'Cliente da B' }}
          garantirNomes={() => undefined}
          onErroDeRede={() => undefined}
          onErroDeAcao={() => undefined}
          versaoDaLista={0}
          intervaloMs={100_000}
        />
      </ContextoEmpresarialProvider>,
    );
    return { retidas, reter: (v: boolean) => (reter = v), f };
  }

  it('a visão consolidada mostra tudo; escolher uma organização recorta a lista', async () => {
    montar({});
    expect(await screen.findByText('Cliente da A')).toBeTruthy();
    expect(screen.getByText('Cliente da B')).toBeTruthy();

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Contexto empresarial' }), `o:${ORG_B}`);

    await waitFor(() => expect(screen.queryByText('Cliente da A')).toBeNull());
    expect(screen.getByText('Cliente da B')).toBeTruthy();
  });

  it('ao trocar de contexto a lista antiga some na hora, e a resposta atrasada do contexto anterior é descartada', async () => {
    const { retidas, reter } = montar({});
    await screen.findByText('Cliente da A');
    const seletor = screen.getByRole('combobox', { name: 'Contexto empresarial' });

    // 1) troca para A, com a resposta presa na rede: a lista consolidada anterior some imediatamente
    reter(true);
    await userEvent.selectOptions(seletor, `o:${ORG_A}`);
    expect(screen.queryByText('Cliente da A')).toBeNull();
    expect(screen.queryByText('Cliente da B')).toBeNull();
    expect(screen.getByText('Carregando...')).toBeTruthy();
    await waitFor(() => expect(retidas.length).toBeGreaterThan(0));
    const dasDoContextoA = retidas.splice(0);

    // 2) troca para B antes de a resposta de A chegar; a de B chega primeiro
    await userEvent.selectOptions(seletor, `o:${ORG_B}`);
    await waitFor(() => expect(retidas.length).toBeGreaterThan(0));
    reter(false);
    await act(async () => {
      retidas.splice(0).forEach((liberar) => liberar());
    });
    expect(await screen.findByText('Cliente da B')).toBeTruthy();

    // 3) a resposta atrasada do contexto A chega depois: não pode atualizar a tela
    await act(async () => {
      dasDoContextoA.forEach((liberar) => liberar());
      await new Promise((r) => setTimeout(r, 30));
    });
    expect(screen.queryByText('Cliente da A')).toBeNull();
    expect(screen.getByText('Cliente da B')).toBeTruthy();
  });

  it('trocar de contexto não chama nenhuma operação sobre os atendimentos (só leituras)', async () => {
    const { f } = montar({});
    await screen.findByText('Cliente da A');

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Contexto empresarial' }), `o:${ORG_B}`);
    await screen.findByText('Cliente da B');

    const escritas = f.mock.calls.filter(([, init]) => (init?.method ?? 'GET').toUpperCase() !== 'GET');
    expect(escritas).toHaveLength(0);
  });
});
