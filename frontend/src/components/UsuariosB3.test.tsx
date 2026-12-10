import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApi } from '../api/client';
import type { CurrentUser, PermissionCatalog, UserDetail, UserListItem, UserUsage } from '../api/types';
import { ADMINISTRADOR, chamadasDe, criarFetch, json, problema } from '../test/helpers';
import { ROTA_DO_CATALOGO_DE_MOTIVOS } from '../test/catalogo-de-motivos';
import { UsuariosConfig } from './UsuariosConfig';

// B3 (07.1): testes de COMPORTAMENTO da tela, com a API simulada (fetch). Eles provam o que a interface envia e mostra; NÃO provam autorização efetiva (essa é do backend, coberta pelos testes de integração).

const ORG = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';
const OUTRA_ORG = 'cccccccc-cccc-4ccc-8ccc-cccccccccccc';
const U1 = 'dddddddd-dddd-4ddd-8ddd-dddddddddd01';
const U2 = 'dddddddd-dddd-4ddd-8ddd-dddddddddd02';
const SETOR_DIRETO = 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeee01';
const TOKEN = 'tok-sintetico-B3-xyz';

const CATALOGO: PermissionCatalog = {
  permissions: [
    { permission: 'QueueRead', group: 'Filas', label: 'Ver filas', tenantOnly: false },
    { permission: 'ConversationManage', group: 'Atendimento', label: 'Gerir conversas', tenantOnly: false },
    { permission: 'AuditRead', group: 'Configurações', label: 'Consultar a auditoria', tenantOnly: true },
  ],
  roles: [
    { role: 'Attendant', profile: 'Atendente', organizationPermissions: ['QueueRead'], tenantPermissions: [] },
    { role: 'Manager', profile: 'Supervisor', organizationPermissions: ['QueueRead'], tenantPermissions: [] },
    { role: 'OrganizationAdmin', profile: 'Administrador', organizationPermissions: ['QueueRead'], tenantPermissions: [] },
    { role: 'User', profile: 'Usuário', organizationPermissions: [], tenantPermissions: [] },
  ],
};

const USO: UserUsage = { limit: 10, registrationEnabled: true, active: 3, inactive: 0, pending: 1, expired: 0, cancelled: 0, seatsUsed: 4, available: 6, overLimit: false, excess: 0 };

function usuario(sobrescrever: Partial<UserListItem> = {}): UserListItem {
  return {
    id: 'u0000000-0000-4000-8000-000000000001',
    email: 'paulo@demo-a.local',
    displayName: 'Paulo Prado',
    status: 'Active',
    authMode: 'Password',
    grants: [{ organizationId: ORG, role: 'Attendant' }],
    createdAt: '2026-11-01T10:00:00Z',
    customized: false,
    ...sobrescrever,
  };
}

function eu(permissoes: Array<[string, string | null]>, extra: Partial<CurrentUser> = {}): CurrentUser {
  return { ...ADMINISTRADOR, permissions: permissoes.map(([permission, organizationId]) => ({ permission, organizationId })), ...extra };
}

const NA_ORG = (...nomes: string[]): Array<[string, string | null]> => nomes.map((n) => [n, ORG]);
const ADMIN_DA_ORG = eu(NA_ORG('UserRead', 'UserManage', 'UserStatusManage', 'UserPermissionManage'));

function rotas(organizacoes: Array<{ id: string; name: string }>, extras: Parameters<typeof criarFetch>[0] = {}) {
  return {
    'GET /users/usage': json(USO),
    'GET /users/permission-catalog': json(CATALOGO),
    ...ROTA_DO_CATALOGO_DE_MOTIVOS,
    // DE-E07-A04: por padrão a pessoa é NOVA (a localização não acha ninguém): segue o cadastro simplificado.
    [`POST /organizations/${ORG}/users/lookup`]: json({ outcome: 'NotFound' }),
    [`POST /organizations/${OUTRA_ORG}/users/lookup`]: json({ outcome: 'NotFound' }),
    'GET /organizations': json(organizacoes),
    'GET /users': json({ items: [usuario()], total: 1, page: 1, pageSize: 20 }),
    ...extras,
  };
}

function renderizar(me: CurrentUser, extras: Parameters<typeof criarFetch>[0] = {}, organizacoes = [{ id: ORG, name: 'Matriz' }]) {
  const f = criarFetch(rotas(organizacoes, extras));
  vi.stubGlobal('fetch', f);
  render(<UsuariosConfig api={createApi()} me={me} />);
  return f;
}

const ADMISSAO = `POST /organizations/${ORG}/users/admissions`;
const RESULTADO = json({ user: usuario({ id: U1, displayName: 'Nina Nova', status: 'Pending' }), token: TOKEN, expiresAt: '2026-12-31T10:00:00Z' }, 201);
const DETALHE_U1: UserDetail = { ...usuario({ id: U1, displayName: 'Nina Nova', status: 'Pending' }), hasLiveFirstAccessToken: true, permissions: [] };

async function abrirCadastro(u: ReturnType<typeof userEvent.setup>) {
  await u.click(await screen.findByRole('button', { name: 'Cadastrar usuário' }));
  return screen.findByRole('dialog', { name: 'Cadastrar usuário' });
}

/** E-mail primeiro (a localização diz que a pessoa é nova) e só então o cadastro simplificado: nome e perfil. */
async function preencherBasico(u: ReturnType<typeof userEvent.setup>, dialogo: HTMLElement, organizacao?: string) {
  if (organizacao) {
    await u.selectOptions(within(dialogo).getByLabelText('Organização'), organizacao);
  }

  await u.type(within(dialogo).getByLabelText('E-mail'), 'nina@demo-a.local');
  await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));
  await u.type(await within(dialogo).findByLabelText('Nome completo'), 'Nina Nova');
}

afterEach(() => {
  vi.restoreAllMocks();
  window.localStorage.clear();
  window.sessionStorage.clear();
});

describe('B3 · cadastro simplificado', () => {
  it('com UMA organização autorizada não mostra seletor, a seleciona e envia só nome, e-mail e perfil (sem vínculos nem ajustes)', async () => {
    const f = renderizar(ADMIN_DA_ORG, { [ADMISSAO]: RESULTADO, [`GET /users/${U1}`]: json(DETALHE_U1) });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);

    expect(within(dialogo).queryByLabelText('Organização')).toBeNull();
    expect(within(dialogo).getByText('Matriz')).toBeTruthy();
    // Avançado fica recolhido por padrão quando nada é obrigatório.
    expect((within(dialogo).getByText('Avançado').closest('details') as HTMLDetailsElement).open).toBe(false);

    await u.click(within(dialogo).getByRole('button', { name: 'Cadastrar' }));

    const aviso = await screen.findByRole('dialog', { name: 'Token de primeiro acesso' });
    expect(chamadasDe(f, ADMISSAO)).toHaveLength(1);
    expect(chamadasDe(f, ADMISSAO)[0]!.corpo).toEqual({ email: 'nina@demo-a.local', displayName: 'Nina Nova', role: 'Attendant' });

    // O token vive só na memória do diálogo: nem storage nem URL, e some ao fechar.
    expect(within(aviso).getByText(TOKEN)).toBeTruthy();
    expect(JSON.stringify([Object.entries(window.localStorage), Object.entries(window.sessionStorage)])).not.toContain(TOKEN);
    expect(window.location.href).not.toContain(TOKEN);
    await u.click(within(aviso).getByRole('button', { name: 'Fechar' }));
    expect(document.body.textContent).not.toContain(TOKEN);
  });

  it('mostra os quatro perfis aprovados com descrição objetiva e uma prévia informativa que não substitui o servidor', async () => {
    renderizar(ADMIN_DA_ORG);
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);

    for (const perfil of ['Administrador', 'Supervisor', 'Atendente', 'Usuário']) {
      expect(within(dialogo).getByRole('radio', { name: new RegExp(perfil) })).toBeTruthy();
    }
    await u.click(within(dialogo).getByRole('radio', { name: /Supervisor/ }));
    expect(within(within(dialogo).getByLabelText('Permissões padrão do perfil Supervisor')).getByText('Ver filas')).toBeTruthy();
    expect(within(dialogo).getByText(/prévia é informativa/)).toBeTruthy();
  });

  it('com MAIS de uma organização autorizada exige escolher; só as autorizadas aparecem', async () => {
    const f = renderizar(
      eu([...NA_ORG('UserRead', 'UserManage'), ['UserManage', OUTRA_ORG]]),
      { [ADMISSAO]: RESULTADO, [`GET /users/${U1}`]: json(DETALHE_U1) },
      [
        { id: ORG, name: 'Matriz' },
        { id: OUTRA_ORG, name: 'Filial' },
        { id: 'ffffffff-ffff-4fff-8fff-ffffffffffff', name: 'Sem autorização' },
      ],
    );
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);

    const seletor = within(dialogo).getByLabelText('Organização');
    expect(within(seletor).queryByRole('option', { name: 'Sem autorização' })).toBeNull();
    await u.type(within(dialogo).getByLabelText('E-mail'), 'nina@demo-a.local');
    expect((within(dialogo).getByRole('button', { name: 'Continuar' }) as HTMLButtonElement).disabled).toBe(true); // sem organização escolhida nada é verificado

    await u.selectOptions(seletor, ORG);
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));
    await u.type(await within(dialogo).findByLabelText('Nome completo'), 'Nina Nova');
    await u.click(within(dialogo).getByRole('button', { name: 'Cadastrar' }));

    await waitFor(() => expect(chamadasDe(f, ADMISSAO)).toHaveLength(1));
  });

  it('sem nenhuma organização autorizada o diálogo orienta e não permite cadastrar', async () => {
    // UserManage só numa organização que NÃO está na lista do tenant: nada autorizado.
    renderizar(eu([['UserRead', ORG], ['UserManage', 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa']]));

    const botao = (await screen.findByRole('button', { name: 'Cadastrar usuário' })) as HTMLButtonElement;
    expect(botao.disabled).toBe(true);
    expect(screen.getByText(/Existir vaga contratual não concede essa autorização/)).toBeTruthy();
  });
});

describe('B3 · administrador restrito e admissão transacional', () => {
  const RESTRITO = eu(NA_ORG('UserRead', 'UserManage'), { restrictedOrganizationIds: [ORG] });
  const UNIDADES = { [`GET /organizations/${ORG}/business-units`]: json([{ id: U2, organizationId: ORG, name: 'Unidade Norte', kind: 'Branch', isActive: true, isOperational: true }]) };

  it('o vínculo é OBRIGATÓRIO e visível fora do Avançado; sem ele o envio fica bloqueado e a ausência não vale como organização inteira', async () => {
    const f = renderizar(RESTRITO, {
      ...UNIDADES,
      'GET /departments': json([
        { id: SETOR_DIRETO, organizationId: ORG, businessUnitId: null, name: 'Setor Direto', coverage: 'Own', isActive: true, isOperational: true },
        { id: 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeee02', organizationId: ORG, businessUnitId: U2, name: 'Setor da Unidade', coverage: 'Own', isActive: true, isOperational: true },
      ]),
      [ADMISSAO]: RESULTADO,
      [`GET /users/${U1}`]: json(DETALHE_U1),
    });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);

    const grupo = await within(dialogo).findByRole('group', { name: /Unidades e setores em Matriz/ });
    expect(within(grupo).getByText(/obrigatório/)).toBeTruthy();
    expect(grupo.closest('details')).toBeNull(); // fora de "Avançado"
    expect((within(dialogo).getByRole('button', { name: 'Cadastrar' }) as HTMLButtonElement).disabled).toBe(true);
    expect(within(grupo).getByText(/Escolha ao menos um vínculo/)).toBeTruthy();
    expect(chamadasDe(f, ADMISSAO)).toHaveLength(0);

    // Setor direto na organização NÃO exige unidade; setor de unidade só aparece com a unidade escolhida.
    expect(within(grupo).getByRole('option', { name: 'Setor Direto' })).toBeTruthy();
    expect(within(grupo).queryByRole('option', { name: 'Setor da Unidade' })).toBeNull();
    await u.selectOptions(within(grupo).getByLabelText('Setor'), SETOR_DIRETO);
    await u.click(within(grupo).getByRole('button', { name: 'Adicionar vínculo' }));
    await u.click(within(dialogo).getByRole('button', { name: 'Cadastrar' }));

    await screen.findByRole('dialog', { name: 'Token de primeiro acesso' });
    // Cadastro, perfil e vínculo vão NA MESMA requisição; nenhuma chamada posterior de vínculo (BL-38).
    expect(chamadasDe(f, ADMISSAO)).toHaveLength(1);
    expect(chamadasDe(f, ADMISSAO)[0]!.corpo).toEqual({
      email: 'nina@demo-a.local',
      displayName: 'Nina Nova',
      role: 'Attendant',
      structureLinks: [{ businessUnitId: null, departmentId: SETOR_DIRETO }],
    });
    expect(f.mock.calls.filter(([url, init]) => String(url).includes('structure-links') && (init?.method ?? 'GET') !== 'GET')).toHaveLength(0);
  });

  const MEUS_VINCULOS = `GET /users/${ADMINISTRADOR.id}/structure-links`;
  const SETOR_DA_UNIDADE = 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeee02';

  it('HOM-071-01: quem opera tem UM vínculo (unidade) na organização: ele é pré-selecionado, como o servidor o informa, e continua removível', async () => {
    renderizar(RESTRITO, { ...UNIDADES, 'GET /departments': json([]), [MEUS_VINCULOS]: json([{ id: 'l1', userId: ADMINISTRADOR.id, organizationId: ORG, businessUnitId: U2, departmentId: null }]) });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);

    const lista = await within(dialogo).findByRole('list', { name: 'Vínculos escolhidos' });
    expect(within(lista).getByText(/Unidade Unidade Norte/)).toBeTruthy();
    expect(within(lista).getByRole('button', { name: /Remover vínculo/ })).toBeTruthy();
    expect((within(dialogo).getByRole('button', { name: 'Cadastrar' }) as HTMLButtonElement).disabled).toBe(false);
  });

  it('HOM-071-01: quem é restrito a um SETOR recebe o setor pré-selecionado, nunca a unidade inteira (mesmo que a unidade seja a única listada)', async () => {
    const f = renderizar(RESTRITO, {
      ...UNIDADES,
      'GET /departments': json([{ id: SETOR_DA_UNIDADE, organizationId: ORG, businessUnitId: U2, name: 'Coleta', coverage: 'Own', isActive: true, isOperational: true }]),
      [MEUS_VINCULOS]: json([{ id: 'l1', userId: ADMINISTRADOR.id, organizationId: ORG, businessUnitId: U2, departmentId: SETOR_DA_UNIDADE }]),
      [ADMISSAO]: RESULTADO,
      [`GET /users/${U1}`]: json(DETALHE_U1),
    });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);

    const lista = await within(dialogo).findByRole('list', { name: 'Vínculos escolhidos' });
    expect(within(lista).getByText('Unidade Unidade Norte · Setor Coleta')).toBeTruthy();
    expect(within(lista).getAllByRole('listitem')).toHaveLength(1);
    await u.click(within(dialogo).getByRole('button', { name: 'Cadastrar' }));

    await screen.findByRole('dialog', { name: 'Token de primeiro acesso' });
    expect(chamadasDe(f, ADMISSAO)[0]!.corpo!.structureLinks).toEqual([{ businessUnitId: U2, departmentId: SETOR_DA_UNIDADE }]);
  });

  it('HOM-071-01: sem a leitura dos próprios vínculos nada é pré-selecionado e o envio fica bloqueado', async () => {
    renderizar(RESTRITO, { ...UNIDADES, 'GET /departments': json([]), [MEUS_VINCULOS]: problema(500, 'Falha') });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);

    const grupo = await within(dialogo).findByRole('group', { name: /Unidades e setores em Matriz/ });
    await within(grupo).findByRole('option', { name: 'Unidade Norte' });
    expect(within(dialogo).queryByRole('list', { name: 'Vínculos escolhidos' })).toBeNull();
    expect((within(dialogo).getByRole('button', { name: 'Cadastrar' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('no Avançado, ajustes individuais exigem motivo predefinido e vão com confirmed na mesma requisição; restrição prevalece (aviso)', async () => {
    const f = renderizar(ADMIN_DA_ORG, { [ADMISSAO]: RESULTADO, [`GET /users/${U1}`]: json(DETALHE_U1), [`GET /organizations/${ORG}/business-units`]: json([]), 'GET /departments': json([]) });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);

    await u.click(within(dialogo).getByText('Avançado'));
    expect(within(dialogo).getByText(/restrição sempre prevalece sobre uma concessão/)).toBeTruthy();
    const adicionar = within(dialogo).getByRole('button', { name: 'Adicionar ajuste' }) as HTMLButtonElement;
    expect(adicionar.disabled).toBe(true);
    await u.selectOptions(within(dialogo).getByLabelText('Permissão'), 'ConversationManage');
    expect(adicionar.disabled).toBe(true); // falta o motivo
    await u.selectOptions(within(dialogo).getByLabelText('Motivo'), 'necessidade-operacional');
    expect(within(dialogo).queryByRole('option', { name: 'Consultar a auditoria' })).toBeNull(); // permissão só de tenant não é oferecida
    await u.click(adicionar);
    await u.click(within(dialogo).getByRole('button', { name: 'Cadastrar' }));

    await screen.findByRole('dialog', { name: 'Token de primeiro acesso' });
    expect(chamadasDe(f, ADMISSAO)[0]!.corpo).toEqual({
      email: 'nina@demo-a.local',
      displayName: 'Nina Nova',
      role: 'Attendant',
      permissionOverrides: [{ permission: 'ConversationManage', effect: 'Deny', reason: 'necessidade-operacional' }],
      confirmed: true,
    });
  });

  it('clique duplo envia UMA só admissão', async () => {
    let resolver: (r: Response) => void = () => undefined;
    const f = renderizar(ADMIN_DA_ORG, { [ADMISSAO]: () => new Promise<Response>((r) => (resolver = r)), [`GET /users/${U1}`]: json(DETALHE_U1) });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);
    const botao = within(dialogo).getByRole('button', { name: 'Cadastrar' });

    await u.dblClick(botao);
    expect(chamadasDe(f, ADMISSAO)).toHaveLength(1);
    resolver(RESULTADO.clone());
    await screen.findByRole('dialog', { name: 'Token de primeiro acesso' });
    expect(chamadasDe(f, ADMISSAO)).toHaveLength(1);
  });

  it('falha de comunicação: não repete, não afirma sucesso nem falha e bloqueia novo envio até conferir a lista', async () => {
    const f = renderizar(ADMIN_DA_ORG, { [ADMISSAO]: () => Promise.reject(new TypeError('Failed to fetch')) });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);

    await u.click(within(dialogo).getByRole('button', { name: 'Cadastrar' }));

    expect((await within(dialogo).findByRole('alert')).textContent).toMatch(/Não foi possível confirmar se o cadastro foi concluído/);
    expect((within(dialogo).getByRole('button', { name: 'Cadastrar' }) as HTMLButtonElement).disabled).toBe(true);
    expect(chamadasDe(f, ADMISSAO)).toHaveLength(1);
    expect(screen.queryByRole('dialog', { name: 'Token de primeiro acesso' })).toBeNull();
  });

  it.each([
    ['vagas esgotadas', json({ title: 'Conflict', status: 409, code: 'user-limit-reached', limit: 4, used: 4 }, 409), /Limite de usuários atingido \(4 de 4 vagas em uso\)/],
    ['autoridade insuficiente', problema(403, 'Forbidden'), /não tem permissão/],
    ['e-mail duplicado ou conflito', problema(409, 'Conflict', 'E-mail já cadastrado'), /E-mail já cadastrado/],
  ])('recusa por %s aparece como erro, sem token e sem sucesso visual; os dados do formulário ficam', async (_nome, resposta, texto) => {
    renderizar(ADMIN_DA_ORG, { [ADMISSAO]: resposta });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);

    await u.click(within(dialogo).getByRole('button', { name: 'Cadastrar' }));

    expect((await within(dialogo).findByRole('alert')).textContent).toMatch(texto);
    expect((within(dialogo).getByLabelText('E-mail') as HTMLInputElement).value).toBe('nina@demo-a.local');
    expect(screen.queryByRole('dialog', { name: 'Token de primeiro acesso' })).toBeNull();
  });
});

describe('B3 · lista e associação', () => {
  it('a lista mostra nome, e-mail, perfil, abrangência, situação e personalização', async () => {
    renderizar(ADMIN_DA_ORG, {
      'GET /users': json({ items: [usuario({ customized: true, grants: [{ organizationId: ORG, role: 'Attendant' }, { organizationId: OUTRA_ORG, role: 'Manager' }] })], total: 1, page: 1, pageSize: 20 }),
    }, [{ id: ORG, name: 'Matriz' }, { id: OUTRA_ORG, name: 'Filial' }]);

    const tabela = await screen.findByRole('table');
    const linha = within(tabela).getByText('Paulo Prado').closest('tr')!;
    expect(within(tabela).getByRole('columnheader', { name: 'Abrangência' })).toBeTruthy();
    expect(within(linha).getByText('Atendente (Matriz); Supervisor (Filial)')).toBeTruthy(); // perfis distintos por organização, sem perfil global inventado
    // HOM-071-03: sem a leitura dos vínculos a abrangência é "no detalhe", nunca "organização inteira".
    expect(await within(linha).findByText('Matriz (abrangência no detalhe); Filial (abrangência no detalhe)')).toBeTruthy();
    expect(within(linha).getByText('Sim')).toBeTruthy();
  });

  it.each([
    ['nenhum vínculo na organização legível', [], 'Matriz (organização inteira); Filial (abrangência no detalhe)'],
    ['uma unidade', [{ businessUnitId: U2, departmentId: null }], 'Matriz: 1 unidade; Filial (abrangência no detalhe)'],
    ['um setor (com a unidade)', [{ businessUnitId: U2, departmentId: SETOR_DIRETO }], 'Matriz: 1 setor; Filial (abrangência no detalhe)'],
    ['múltiplos vínculos', [{ businessUnitId: U2, departmentId: null }, { businessUnitId: null, departmentId: SETOR_DIRETO }], 'Matriz: 2 vínculos (1 unidade, 1 setor); Filial (abrangência no detalhe)'],
  ])('HOM-071-03: a coluna Abrangência distingue %s; a organização sem leitura nunca aparece como inteira', async (_nome, vinculos, texto) => {
    const ID = 'u0000000-0000-4000-8000-000000000001';
    const f = renderizar(ADMIN_DA_ORG, {
      'GET /users': json({ items: [usuario({ grants: [{ organizationId: ORG, role: 'Attendant' }, { organizationId: OUTRA_ORG, role: 'Manager' }] })], total: 1, page: 1, pageSize: 20 }),
      [`GET /users/${ID}/structure-links`]: json(vinculos.map((v, i) => ({ id: `l${i}`, userId: ID, organizationId: ORG, ...v }))),
    }, [{ id: ORG, name: 'Matriz' }, { id: OUTRA_ORG, name: 'Filial' }]);

    const tabela = await screen.findByRole('table');
    const linha = within(tabela).getByText('Paulo Prado').closest('tr')!;
    expect(await within(linha).findByText(texto)).toBeTruthy();
    expect(chamadasDe(f, `GET /users/${ID}/structure-links`)).toHaveLength(1); // só leitura, uma por usuário da página
  });

  it('HOM-071-04: depois de personalizar uma permissão a lista é relida e "Personalizado" reflete o servidor', async () => {
    let personalizado = false;
    const DETALHE: UserDetail = { ...usuario(), hasLiveFirstAccessToken: false, permissions: [{ permission: 'QueueRead', organizationId: ORG, inProfile: true, override: null, effective: true }] };
    const ID = DETALHE.id;
    const f = renderizar(ADMIN_DA_ORG, {
      'GET /users': () => json({ items: [usuario({ customized: personalizado })], total: 1, page: 1, pageSize: 20 }),
      [`GET /users/${ID}`]: () => json({ ...DETALHE, customized: personalizado, permissions: [{ ...DETALHE.permissions[0]!, override: personalizado ? 'Deny' : null, effective: !personalizado }] }),
      [`GET /users/${ID}/structure-links`]: json([]),
      [`PUT /users/${ID}/permissions`]: () => {
        personalizado = true;
        return new Response(null, { status: 204 });
      },
    });
    const tabela = await screen.findByRole('table');
    const celula = () => within(within(tabela).getByText('Paulo Prado').closest('tr')!).getByText(/^(Sim|Não)$/);
    expect(celula().textContent).toBe('Não');

    const u = userEvent.setup();
    await u.click(screen.getByRole('button', { name: 'Abrir Paulo Prado' }));
    const listasAntes = chamadasDe(f, 'GET /users').length;
    await u.click(await screen.findByRole('button', { name: /^Retirar Ver filas/ }));
    const confirmar = await screen.findByRole('dialog', { name: 'Alterar permissão' });
    const motivo = within(confirmar).getByRole('combobox');
    await u.selectOptions(motivo, (within(motivo).getAllByRole('option')[1] as HTMLOptionElement).value);
    const caixa = within(confirmar).queryByRole('checkbox');
    if (caixa) {
      await u.click(caixa);
    }
    await u.click(within(confirmar).getByRole('button', { name: 'Confirmar alteração' }));

    await waitFor(() => expect(chamadasDe(f, `PUT /users/${ID}/permissions`)).toHaveLength(1));
    await waitFor(() => expect(chamadasDe(f, 'GET /users').length).toBeGreaterThan(listasAntes));
    await waitFor(() => expect(celula().textContent).toBe('Sim'));
  });

  it('associar usuário existente a outra organização usa PUT role com os vínculos NA MESMA operação (sem nova vaga, sem novo usuário)', async () => {
    const PUT = `PUT /organizations/${OUTRA_ORG}/users/${U1}/role`;
    let associado = false;
    const me = eu([...NA_ORG('UserRead', 'UserManage'), ['UserManage', OUTRA_ORG]], { restrictedOrganizationIds: [OUTRA_ORG] });
    const f = renderizar(
      me,
      {
        'GET /users': json({ items: [usuario({ id: U1, displayName: 'Nina Nova' })], total: 1, page: 1, pageSize: 20 }),
        [`GET /users/${U1}`]: () => json({ ...usuario({ id: U1, displayName: 'Nina Nova', grants: associado ? [{ organizationId: ORG, role: 'Attendant' }, { organizationId: OUTRA_ORG, role: 'Attendant' }] : [{ organizationId: ORG, role: 'Attendant' }] }), hasLiveFirstAccessToken: false, permissions: [] }),
        [`GET /users/${U1}/structure-links`]: () => json(associado ? [{ id: 'l9', userId: U1, organizationId: OUTRA_ORG, businessUnitId: U2, departmentId: null }] : []),
        // HOM-071-01: o vínculo oficial de quem opera em Filial (a pré-seleção vem dele).
        [`GET /users/${ADMINISTRADOR.id}/structure-links`]: json([{ id: 'l0', userId: ADMINISTRADOR.id, organizationId: OUTRA_ORG, businessUnitId: U2, departmentId: null }]),
        [`GET /organizations/${OUTRA_ORG}/business-units`]: json([{ id: U2, organizationId: OUTRA_ORG, name: 'Unidade Sul', kind: 'Branch', isActive: true, isOperational: true }]),
        [`GET /organizations/${ORG}/business-units`]: json([]),
        'GET /departments': json([]),
        [PUT]: () => {
          associado = true;
          return new Response(null, { status: 204 });
        },
      },
      [{ id: ORG, name: 'Matriz' }, { id: OUTRA_ORG, name: 'Filial' }],
    );
    const u = userEvent.setup();
    await u.click(await screen.findByRole('button', { name: 'Abrir Nina Nova' }));
    const secao = await screen.findByText('Vincular a outra organização');
    const bloco = secao.closest('.vinculo-novo') as HTMLElement;

    // A restrição do administrador torna o vínculo obrigatório: a associação sem vínculo fica bloqueada.
    const vincular = within(bloco).getByRole('button', { name: 'Vincular' }) as HTMLButtonElement;
    expect(within(bloco).getByText(/obrigatório/)).toBeTruthy();
    await waitFor(() => expect(vincular.disabled).toBe(false)); // o vínculo único de quem opera (a unidade) é pré-selecionado
    await u.click(within(bloco).getByRole('button', { name: 'Vincular' }));
    const confirmar = await screen.findByRole('dialog', { name: 'Associar à organização' });
    // A confirmação mostra o que será gravado: organização, perfil, vínculos e a semântica aditiva/restritiva.
    const resumo = within(confirmar).getByRole('list', { name: 'Resumo da associação' });
    expect(within(resumo).getByText(/Organização: Filial/)).toBeTruthy();
    expect(within(resumo).getByText(/Perfil: Atendente/)).toBeTruthy();
    expect(within(resumo).getByText(/Unidade Unidade Sul/)).toBeTruthy();
    expect(within(confirmar).getByText(/não substituem nem removem nenhum/)).toBeTruthy();
    expect(within(confirmar).getByText(/restringem o acesso; não concedem permissão/)).toBeTruthy();
    await u.click(within(confirmar).getByRole('checkbox'));
    const motivo = within(confirmar).getByRole('combobox');
    await u.selectOptions(motivo, (within(motivo).getAllByRole('option')[1] as HTMLOptionElement).value);
    await u.click(within(confirmar).getByRole('button', { name: /^(Confirmar|Alterar perfil|Vincular)/ }));

    await waitFor(() => expect(chamadasDe(f, PUT)).toHaveLength(1));
    const corpo = chamadasDe(f, PUT)[0]!.corpo!;
    expect(corpo.role).toBe('Attendant');
    expect(corpo.structureLinks).toEqual([{ businessUnitId: U2, departmentId: null }]); // o rótulo de exibição nunca é enviado
    // A abrangência é relida depois da associação: o vínculo aparece e a organização não é mostrada como "sem restrição".
    const grupo = await screen.findByRole('group', { name: 'Unidades e setores em Filial' });
    expect(await within(grupo).findByText('Unidade Unidade Sul')).toBeTruthy();
    expect(within(grupo).queryByText(/Sem restrição/)).toBeNull();
    expect(f.mock.calls.filter(([url]) => String(url).includes('/admissions'))).toHaveLength(0);
  });
});

describe('B3 · auditoria de usuários', () => {
  const EVENTO = {
    id: 'a1',
    occurredAt: '2026-12-08T10:00:00Z',
    actorUserId: ADMINISTRADOR.id,
    actorOrigin: 'Api',
    operation: 'identity.user.deactivate',
    resourceType: 'user',
    resourceId: U1,
    outcome: 'Success',
    reasonStatus: 'Recognized',
    reasonCode: 'saiu-da-empresa',
    reasonDescription: 'A pessoa saiu da empresa',
  };

  it('com AuditRead no tenant mostra data, responsável, operação, usuário, resultado e a descrição do motivo; ignora eventos que não são de usuário', async () => {
    const f = renderizar(eu([...NA_ORG('UserRead'), ['AuditRead', null]]), {
      'GET /audit-events': json([EVENTO, { ...EVENTO, id: 'a2', operation: 'identity.login', resourceType: 'session', reasonStatus: 'None', reasonCode: null, reasonDescription: null }]),
    });

    const secao = await screen.findByRole('region', { name: 'Auditoria de usuários' });
    expect(await within(secao).findByText('Desativação')).toBeTruthy();
    expect(within(secao).getByText('A pessoa saiu da empresa')).toBeTruthy();
    expect(within(secao).getByText('Sucesso')).toBeTruthy();
    expect(within(secao).getByText('Beto Administrador')).toBeTruthy();
    expect(within(secao).queryByText('identity.login')).toBeNull();
    expect(chamadasDe(f, 'GET /audit-events')).toHaveLength(1);
  });

  async function motivosDaTabela(eventos: unknown[]) {
    renderizar(eu([...NA_ORG('UserRead'), ['AuditRead', null]]), { 'GET /audit-events': json(eventos) });
    const secao = await screen.findByRole('region', { name: 'Auditoria de usuários' });
    await within(secao).findAllByText('Desativação');
    return within(secao)
      .getAllByRole('row')
      .slice(1)
      .map((l) => within(l).getAllByRole('cell').at(-1)!.textContent);
  }

  it('distingue motivo reconhecido (descrição oficial), sem motivo registrado e motivo não disponível para exibição', async () => {
    const motivos = await motivosDaTabela([
      EVENTO,
      { ...EVENTO, id: 'a3', reasonStatus: 'None', reasonCode: null, reasonDescription: null },
      { ...EVENTO, id: 'a4', reasonStatus: 'Unavailable', reasonCode: null, reasonDescription: null },
    ]);

    expect(motivos).toEqual(['A pessoa saiu da empresa', 'Sem motivo registrado', 'Motivo não disponível para exibição']);
  });

  it('contrato antigo (sem os campos de motivo) é "sem motivo registrado"; um "reason" bruto, mesmo que apareça, NUNCA é exibido', async () => {
    const { reasonStatus: _a, reasonCode: _b, reasonDescription: _c, ...antigo } = EVENTO;
    const motivos = await motivosDaTabela([antigo, { ...antigo, id: 'a5', reason: 'SEGREDO-SINTETICO-ibr_123' }]);

    expect(motivos).toEqual(['Sem motivo registrado', 'Sem motivo registrado']);
    expect(document.body.textContent).not.toContain('SEGREDO-SINTETICO');
  });

  it('operações de confirmação aparecem com rótulo legível e não como código cru', async () => {
    renderizar(eu([...NA_ORG('UserRead'), ['AuditRead', null]]), { 'GET /audit-events': json([{ ...EVENTO, operation: 'identity.user.role.change.confirmed' }]) });

    const secao = await screen.findByRole('region', { name: 'Auditoria de usuários' });
    expect(await within(secao).findByText('Perfil alterado (confirmação)')).toBeTruthy();
    expect(within(secao).queryByText('identity.user.role.change.confirmed')).toBeNull();
  });

  it('administrador local SEM AuditRead no tenant não vê a seção e a rota de auditoria nem é chamada', async () => {
    const f = renderizar(eu([...NA_ORG('UserRead', 'UserManage'), ['AuditRead', ORG]]));
    await screen.findByRole('table');

    expect(screen.queryByRole('region', { name: 'Auditoria de usuários' })).toBeNull();
    expect(chamadasDe(f, 'GET /audit-events')).toHaveLength(0);
  });

  it('lista vazia (evento ainda não entregue pela outbox) não afirma falha da operação e não inventa eventos', async () => {
    renderizar(eu([...NA_ORG('UserRead'), ['AuditRead', null]]), { 'GET /audit-events': json([]) });

    const secao = await screen.findByRole('region', { name: 'Auditoria de usuários' });
    expect(await within(secao).findByText(/Nenhum evento de usuário entre os 200 mais recentes/ )).toBeTruthy();
    expect(within(secao).getByText(/não significa que ela falhou/)).toBeTruthy();
  });

  it('403 do servidor vira mensagem de permissão, sem simular eventos', async () => {
    renderizar(eu([...NA_ORG('UserRead'), ['AuditRead', null]]), { 'GET /audit-events': problema(403, 'Forbidden') });

    const secao = await screen.findByRole('region', { name: 'Auditoria de usuários' });
    expect((await within(secao).findByRole('alert')).textContent).toMatch(/não tem permissão para consultar a auditoria/);
    expect(within(secao).queryByRole('table')).toBeNull();
  });
});

describe('B3 · painel de vagas', () => {
  it('mostra a ocupação OFICIAL do servidor (inclui pendentes), não a contagem da página', async () => {
    renderizar(ADMIN_DA_ORG);

    const painel = await screen.findByRole('region', { name: 'Uso de usuários' });
    expect(within(painel).getByText('Vagas usadas').nextElementSibling?.textContent).toBe('4'); // a lista exibida tem 1 usuário
    expect(within(painel).getByText('Vagas disponíveis').nextElementSibling?.textContent).toBe('6');
    expect(within(painel).getByText('Pendentes (reservam vaga)').nextElementSibling?.textContent).toBe('1');
  });

  it('limite ilimitado e cadastro desabilitado são apresentados como tais', async () => {
    vi.stubGlobal('fetch', criarFetch(rotas([{ id: ORG, name: 'Matriz' }], { 'GET /users/usage': json({ ...USO, limit: null, available: null, registrationEnabled: false }) })));
    render(<UsuariosConfig api={createApi()} me={ADMIN_DA_ORG} />);

    const painel = await screen.findByRole('region', { name: 'Uso de usuários' });
    expect(within(painel).getByText('Limite contratado').nextElementSibling?.textContent).toBe('Ilimitado');
    expect(within(painel).getByText('Vagas disponíveis').nextElementSibling?.textContent).toBe('Ilimitadas');
    expect(within(painel).getByText('Cadastro de novos usuários').nextElementSibling?.textContent).toBe('Desabilitado');
  });
});

describe('B3 · rótulos da auditoria', () => {
  it('o registro de confirmação aparece como confirmação (não como operação duplicada) e o código desconhecido não é inventado', async () => {
    const { rotuloDaOperacao } = await import('../usuarios');
    expect(rotuloDaOperacao('identity.user.deactivate')).toBe('Desativação');
    expect(rotuloDaOperacao('identity.user.deactivate.confirmed')).toBe('Desativação (confirmação)');
    expect(rotuloDaOperacao('identity.user.role.change.confirmed')).toBe('Perfil alterado (confirmação)');
    expect(rotuloDaOperacao('identity.user.algo-novo')).toBe('identity.user.algo-novo');
    // HOM-071-02: as operações sensíveis registradas só como `.confirmed` têm descrição em português.
    expect(rotuloDaOperacao('identity.user.permission.reset.confirmed')).toBe('Permissões restauradas ao perfil (confirmação)');
    expect(rotuloDaOperacao('identity.user.role.revoke.confirmed')).toBe('Acesso à organização revogado (confirmação)');
  });
});

describe('B3 · catálogo de motivos, troca de organização e respostas atrasadas', () => {
  it('catálogo oficial indisponível: o cadastro simples continua, mas ajustes individuais (que exigem motivo) ficam bloqueados com orientação', async () => {
    const f = renderizar(ADMIN_DA_ORG, { 'GET /users/sensitive-reasons': problema(403, 'Forbidden'), [ADMISSAO]: RESULTADO, [`GET /users/${U1}`]: json(DETALHE_U1), [`GET /organizations/${ORG}/business-units`]: json([]), 'GET /departments': json([]) });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);
    await u.click(within(dialogo).getByText('Avançado'));

    expect((await within(dialogo).findByText(/lista oficial de motivos/)).closest('p')).toBeTruthy();
    expect((within(dialogo).getByLabelText('Motivo') as HTMLSelectElement).disabled).toBe(true);
    await u.selectOptions(within(dialogo).getByLabelText('Permissão'), 'ConversationManage');
    expect((within(dialogo).getByRole('button', { name: 'Adicionar ajuste' }) as HTMLButtonElement).disabled).toBe(true);
    expect(within(dialogo).queryByRole('textbox', { name: /Motivo/ })).toBeNull();

    await u.click(within(dialogo).getByRole('button', { name: 'Cadastrar' }));
    await screen.findByRole('dialog', { name: 'Token de primeiro acesso' });
    expect(chamadasDe(f, ADMISSAO)[0]!.corpo).toEqual({ email: 'nina@demo-a.local', displayName: 'Nina Nova', role: 'Attendant' });
  });

  it('os motivos oferecidos no ajuste são os do catálogo oficial da operação "permissão", na ordem do servidor', async () => {
    renderizar(ADMIN_DA_ORG, { [`GET /organizations/${ORG}/business-units`]: json([]), 'GET /departments': json([]) });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo);
    await u.click(within(dialogo).getByText('Avançado'));

    await waitFor(() => expect((within(dialogo).getByLabelText('Motivo') as HTMLSelectElement).disabled).toBe(false));
    expect(within(within(dialogo).getByLabelText('Motivo')).getAllByRole('option').map((o) => o.textContent)).toEqual([
      'Escolha o motivo',
      'Necessidade operacional',
      'Redução de acesso',
      'Correção de cadastro',
      'Outro motivo',
    ]);
  });

  it('trocar a organização descarta vínculos e ajustes e a resposta ATRASADA da organização anterior não contamina a atual', async () => {
    const OUTRA_UNIDADE = 'dddddddd-dddd-4ddd-8ddd-dddddddddd09';
    let liberarMatriz: (r: Response) => void = () => undefined;
    const me = eu([...NA_ORG('UserRead', 'UserManage'), ['UserManage', OUTRA_ORG]], { restrictedOrganizationIds: [ORG, OUTRA_ORG] });
    const f = renderizar(
      me,
      {
        [`GET /organizations/${ORG}/business-units`]: () => new Promise<Response>((r) => (liberarMatriz = r)),
        [`GET /organizations/${OUTRA_ORG}/business-units`]: json([
          { id: OUTRA_UNIDADE, organizationId: OUTRA_ORG, name: 'Unidade da Filial A', kind: 'Branch', isActive: true, isOperational: true },
          { id: U2, organizationId: OUTRA_ORG, name: 'Unidade da Filial B', kind: 'Branch', isActive: true, isOperational: true },
        ]),
        'GET /departments': json([]),
      },
      [{ id: ORG, name: 'Matriz' }, { id: OUTRA_ORG, name: 'Filial' }],
    );
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const seletor = within(dialogo).getByLabelText('Organização');

    await preencherBasico(u, dialogo, ORG); // as unidades da Matriz ainda estão pendentes
    await u.selectOptions(seletor, OUTRA_ORG); // volta à verificação do e-mail
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));
    await within(dialogo).findByRole('option', { name: 'Unidade da Filial A' });
    liberarMatriz(json([{ id: 'dddddddd-dddd-4ddd-8ddd-dddddddddd77', organizationId: ORG, name: 'Unidade da Matriz ATRASADA', kind: 'Branch', isActive: true, isOperational: true }]));
    await new Promise((r) => setTimeout(r, 60)); // dá tempo de a resposta atrasada ser (indevidamente) aplicada, se fosse
    expect(f.mock.calls.length).toBeGreaterThan(0);

    expect(within(dialogo).queryByRole('option', { name: 'Unidade da Matriz ATRASADA' })).toBeNull();
    expect(within(dialogo).getByRole('group', { name: /Unidades e setores em Filial/ })).toBeTruthy();
    expect(within(dialogo).queryByRole('list', { name: 'Vínculos escolhidos' })).toBeNull(); // nada escolhido na organização anterior sobrevive
  });

  it('a unidade escolhida numa organização não permanece escolhida (nem é enviada) depois de trocar de organização', async () => {
    const UNIDADE_MATRIZ = 'dddddddd-dddd-4ddd-8ddd-dddddddddd31';
    const me = eu([...NA_ORG('UserRead', 'UserManage'), ['UserManage', OUTRA_ORG]], { restrictedOrganizationIds: [ORG, OUTRA_ORG] });
    renderizar(
      me,
      {
        [`GET /organizations/${ORG}/business-units`]: json([
          { id: UNIDADE_MATRIZ, organizationId: ORG, name: 'Matriz 1', kind: 'Branch', isActive: true, isOperational: true },
          { id: 'dddddddd-dddd-4ddd-8ddd-dddddddddd32', organizationId: ORG, name: 'Matriz 2', kind: 'Branch', isActive: true, isOperational: true },
        ]),
        [`GET /organizations/${OUTRA_ORG}/business-units`]: json([
          { id: U2, organizationId: OUTRA_ORG, name: 'Filial 1', kind: 'Branch', isActive: true, isOperational: true },
          { id: 'dddddddd-dddd-4ddd-8ddd-dddddddddd33', organizationId: OUTRA_ORG, name: 'Filial 2', kind: 'Branch', isActive: true, isOperational: true },
        ]),
        'GET /departments': json([]),
      },
      [{ id: ORG, name: 'Matriz' }, { id: OUTRA_ORG, name: 'Filial' }],
    );
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await preencherBasico(u, dialogo, ORG);
    const grupoMatriz = await within(dialogo).findByRole('group', { name: /Unidades e setores em Matriz/ });
    await within(grupoMatriz).findByRole('option', { name: 'Matriz 1' });
    await u.selectOptions(within(grupoMatriz).getByLabelText('Unidade'), UNIDADE_MATRIZ);
    await u.click(within(grupoMatriz).getByRole('button', { name: 'Adicionar vínculo' }));
    expect(within(dialogo).getByRole('list', { name: 'Vínculos escolhidos' })).toBeTruthy();

    await u.selectOptions(within(dialogo).getByLabelText('Organização'), OUTRA_ORG);
    // Trocar a organização descarta a verificação: o formulário volta ao e-mail e nada da organização anterior sobrevive.
    expect(within(dialogo).queryByRole('list', { name: 'Vínculos escolhidos' })).toBeNull();
    expect(within(dialogo).queryByLabelText('Nome completo')).toBeNull();
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));

    const grupoFilial = await within(dialogo).findByRole('group', { name: /Unidades e setores em Filial/ });
    await within(grupoFilial).findByRole('option', { name: 'Filial 1' });
    expect(within(dialogo).queryByRole('list', { name: 'Vínculos escolhidos' })).toBeNull();
    expect((within(grupoFilial).getByLabelText('Unidade') as HTMLSelectElement).value).toBe('');
    await u.type(await within(dialogo).findByLabelText('Nome completo'), 'Nina Nova');
    expect((within(dialogo).getByRole('button', { name: 'Cadastrar' }) as HTMLButtonElement).disabled).toBe(true); // vínculo obrigatório de novo
  });
});

describe('B3 · detalhe do usuário sem o catálogo oficial de motivos', () => {
  it('desativar e retirar vínculo (motivo obrigatório) ficam BLOQUEADOS e nada é enviado; revogar sessões (motivo opcional) segue sem o campo de motivo', async () => {
    const f = renderizar(ADMIN_DA_ORG, {
      'GET /users/sensitive-reasons': problema(403, 'Forbidden'),
      'GET /users': json({ items: [usuario({ id: U1, displayName: 'Nina Nova' })], total: 1, page: 1, pageSize: 20 }),
      [`GET /users/${U1}`]: json({ ...usuario({ id: U1, displayName: 'Nina Nova' }), hasLiveFirstAccessToken: false, permissions: [] }),
      [`GET /users/${U1}/structure-links`]: json([]),
      [`GET /organizations/${ORG}/business-units`]: json([]),
      'GET /departments': json([]),
      [`POST /users/${U1}/deactivate`]: new Response(null, { status: 204 }),
      [`POST /organizations/${ORG}/users/${U1}/sessions/revoke`]: json({ revoked: 0 }),
    });
    const u = userEvent.setup();
    await u.click(await screen.findByRole('button', { name: 'Abrir Nina Nova' }));

    await u.click(await screen.findByRole('button', { name: 'Desativar' }));
    const dialogo = await screen.findByRole('dialog', { name: /Desativar/ });
    expect((await within(dialogo).findByRole('alert')).textContent).toMatch(/lista oficial de motivos/);
    await u.click(within(dialogo).getByRole('checkbox'));
    const confirmar = within(dialogo).getByRole('button', { name: 'Desativar' }) as HTMLButtonElement;
    expect(confirmar.disabled).toBe(true);
    await u.click(confirmar);
    expect(chamadasDe(f, `POST /users/${U1}/deactivate`)).toHaveLength(0);
    expect(within(dialogo).queryByRole('textbox')).toBeNull();
    await u.click(within(dialogo).getByRole('button', { name: 'Cancelar' }));

    await u.click(screen.getByRole('button', { name: 'Retirar vínculo com Matriz' }));
    const retirar = await screen.findByRole('dialog', { name: 'Retirar vínculo' });
    expect((await within(retirar).findByRole('alert')).textContent).toMatch(/lista oficial de motivos/);
    await u.click(within(retirar).getByRole('checkbox'));
    expect((within(retirar).getByRole('button', { name: 'Retirar vínculo' }) as HTMLButtonElement).disabled).toBe(true);
    await u.click(within(retirar).getByRole('button', { name: 'Cancelar' }));

    // Motivo OPCIONAL (como no backend): sem o catálogo, a operação segue possível, sem campo de motivo e sem enviar motivo.
    await u.click(screen.getByRole('button', { name: 'Revogar sessões' }));
    const sessoes = await screen.findByRole('dialog', { name: 'Revogar sessões' });
    expect(within(sessoes).queryByLabelText(/Motivo/)).toBeNull();
    await u.click(within(sessoes).getByRole('checkbox'));
    await u.click(within(sessoes).getByRole('button', { name: 'Revogar sessões' }));
    await waitFor(() => expect(chamadasDe(f, `POST /organizations/${ORG}/users/${U1}/sessions/revoke`)).toHaveLength(1));
    expect(chamadasDe(f, `POST /organizations/${ORG}/users/${U1}/sessions/revoke`)[0]!.corpo).toEqual({ confirmed: true });
  });
});

describe('DE-E07-A04 · associação de pessoa existente por e-mail completo', () => {
  const LOOKUP = `POST /organizations/${ORG}/users/lookup`;
  const ASSOCIAR = `POST /organizations/${ORG}/users/associations`;
  const ASSOCIADA = json({ userId: U1, displayName: 'Nina Existente' });
  const DETALHE = { ...usuario({ id: U1, displayName: 'Nina Existente' }), hasLiveFirstAccessToken: false, permissions: [] };
  const ELEGIVEL = json({ outcome: 'Eligible', displayName: 'Nina Existente', reference: 'ref-sintetica-1' });
  const rotasDeDetalhe = { [`GET /users/${U1}`]: json(DETALHE), [`GET /users/${U1}/structure-links`]: json([]), [`GET /organizations/${ORG}/business-units`]: json([]), 'GET /departments': json([]) };

  async function ate(u: ReturnType<typeof userEvent.setup>, dialogo: HTMLElement) {
    await u.type(within(dialogo).getByLabelText('E-mail'), 'nina.existente@demo-a.local');
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));
    return within(dialogo).findByRole('form', { name: 'Associar pessoa existente' });
  }

  async function escolherMotivoEConfirmar(u: ReturnType<typeof userEvent.setup>, painel: HTMLElement) {
    await waitFor(() => expect((within(painel).getByLabelText('Motivo (obrigatório)') as HTMLSelectElement).disabled).toBe(false));
    await u.selectOptions(within(painel).getByLabelText('Motivo (obrigatório)'), 'reorganizacao');
    await u.click(within(painel).getByRole('checkbox', { name: 'Confirmo esta associação.' }));
  }

  it('o e-mail completo vai no CORPO (nunca na URL), a pessoa existente abre a associação (não o cadastro) e a lista ordinária não é consultada por ele', async () => {
    const f = renderizar(ADMIN_DA_ORG, { [LOOKUP]: ELEGIVEL, ...rotasDeDetalhe });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const painel = await ate(u, dialogo);

    expect(chamadasDe(f, LOOKUP)).toHaveLength(1);
    expect(chamadasDe(f, LOOKUP)[0]!.corpo).toEqual({ email: 'nina.existente@demo-a.local' });
    expect(f.mock.calls.some(([url]) => String(url).includes('nina.existente'))).toBe(false); // nem na URL nem na consulta
    expect(chamadasDe(f, 'GET /users').every((c) => !c.consulta.has('search') || c.consulta.get('search') === '')).toBe(true); // a lista ordinária não foi usada para achar a pessoa
    expect(within(painel).getByText('Nina Existente')).toBeTruthy(); // identificação mínima
    expect(within(dialogo).queryByLabelText('Nome completo')).toBeNull(); // sem cadastro novo
    expect(within(painel).getByText(/Esta associação não consome nova vaga/)).toBeTruthy();
    expect(within(painel).getByText(/não substituem nem removem nenhum/)).toBeTruthy();
    expect(within(painel).getByText(/não mudam/)).toBeTruthy(); // acessos anteriores e situação preservados
  });

  it('associa com perfil, motivo do catálogo e confirmação: UMA requisição de associação, nenhuma admissão, e a pessoa é selecionada na lista', async () => {
    const f = renderizar(ADMIN_DA_ORG, { [LOOKUP]: ELEGIVEL, [ASSOCIAR]: ASSOCIADA, ...rotasDeDetalhe });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const painel = await ate(u, dialogo);
    const enviar = within(painel).getByRole('button', { name: 'Associar à organização' }) as HTMLButtonElement;
    expect(enviar.disabled).toBe(true); // sem motivo e sem confirmação

    await u.click(within(painel).getByRole('radio', { name: /Supervisor/ }));
    await escolherMotivoEConfirmar(u, painel);
    expect(within(painel).getByText('Perfil: Supervisor')).toBeTruthy();
    expect(within(painel).getByText('Organização: Matriz')).toBeTruthy();
    await u.click(enviar);

    await waitFor(() => expect(chamadasDe(f, ASSOCIAR)).toHaveLength(1));
    expect(chamadasDe(f, ASSOCIAR)[0]!.corpo).toEqual({ reference: 'ref-sintetica-1', role: 'Manager', confirmed: true, reason: 'reorganizacao' });
    expect(chamadasDe(f, `POST /organizations/${ORG}/users/admissions`)).toHaveLength(0);
    expect(await screen.findByText(/Nina Existente agora tem acesso à organização/)).toBeTruthy();
    expect(screen.queryByRole('dialog', { name: 'Token de primeiro acesso' })).toBeNull(); // sem token: a pessoa já tem credencial
    expect(screen.queryByRole('dialog', { name: 'Cadastrar usuário' })).toBeNull();
  });

  it('administrador restrito: vínculos OBRIGATÓRIOS na associação, enviados na mesma requisição (sem o rótulo de exibição)', async () => {
    const RESTRITO = eu(NA_ORG('UserRead', 'UserManage'), { restrictedOrganizationIds: [ORG] });
    const f = renderizar(RESTRITO, {
      [LOOKUP]: ELEGIVEL,
      [ASSOCIAR]: ASSOCIADA,
      ...rotasDeDetalhe,
      [`GET /organizations/${ORG}/business-units`]: json([
        { id: U2, organizationId: ORG, name: 'Unidade A', kind: 'Branch', isActive: true, isOperational: true },
        { id: 'dddddddd-dddd-4ddd-8ddd-dddddddddd55', organizationId: ORG, name: 'Unidade B', kind: 'Branch', isActive: true, isOperational: true },
      ]),
    });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const painel = await ate(u, dialogo);
    await escolherMotivoEConfirmar(u, painel);
    const enviar = within(painel).getByRole('button', { name: 'Associar à organização' }) as HTMLButtonElement;

    expect(enviar.disabled).toBe(true); // confirmado e com motivo, mas sem vínculo: a ausência não vale como organização inteira
    expect(within(painel).getByText(/Escolha ao menos um vínculo/)).toBeTruthy();
    const grupo = await within(painel).findByRole('group', { name: /Unidades e setores em Matriz/ });
    await within(grupo).findByRole('option', { name: 'Unidade A' });
    await u.selectOptions(within(grupo).getByLabelText('Unidade'), U2);
    await u.click(within(grupo).getByRole('button', { name: 'Adicionar vínculo' }));
    expect(within(painel).getByText(/Unidades e setores: Unidade Unidade A/)).toBeTruthy(); // o resumo mostra os vínculos
    await u.click(enviar);

    await waitFor(() => expect(chamadasDe(f, ASSOCIAR)).toHaveLength(1));
    expect(chamadasDe(f, ASSOCIAR)[0]!.corpo).toEqual({ reference: 'ref-sintetica-1', role: 'Attendant', confirmed: true, reason: 'reorganizacao', structureLinks: [{ businessUnitId: U2, departmentId: null }] });
  });

  it.each([
    ['já é membro', { outcome: 'AlreadyMember' }, /já tem acesso a Matriz/],
    ['não elegível (a situação exata nunca é revelada)', { outcome: 'NotEligible' }, /não pode ser cadastrada nem associada por aqui/],
  ])('pessoa %s: mensagem clara, nenhum cadastro nem associação é oferecido', async (_nome, resposta, texto) => {
    const f = renderizar(ADMIN_DA_ORG, { [LOOKUP]: json(resposta) });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await u.type(within(dialogo).getByLabelText('E-mail'), 'nina.existente@demo-a.local');
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));

    expect(await within(dialogo).findByText(texto)).toBeTruthy();
    expect(within(dialogo).queryByLabelText('Nome completo')).toBeNull();
    expect(within(dialogo).queryByRole('form', { name: 'Associar pessoa existente' })).toBeNull();
    expect(chamadasDe(f, `POST /organizations/${ORG}/users/admissions`)).toHaveLength(0);
    expect(chamadasDe(f, ASSOCIAR)).toHaveLength(0);
    await u.click(within(dialogo).getByRole('button', { name: 'Trocar e-mail' })); // pode tentar outro e-mail
    expect(within(dialogo).getByRole('button', { name: 'Continuar' })).toBeTruthy();
  });

  it.each([
    ['429 (limite de consultas)', problema(429, 'Muitas consultas', 'x', 'lookup-throttled'), /Muitas consultas de pessoas/],
    ['403 (autoridade insuficiente)', problema(403, 'Forbidden'), /não tem permissão/],
    ['404 (organização indisponível)', problema(404, 'Não encontrado'), /fora do seu alcance/],
    ['400 (e-mail inválido)', problema(400, 'Dados inválidos', 'Informe o e-mail completo da pessoa.'), /e-mail completo/],
  ])('recusa da localização por %s aparece como erro e não vira sucesso nem cadastro', async (_nome, resposta, texto) => {
    renderizar(ADMIN_DA_ORG, { [LOOKUP]: resposta });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await u.type(within(dialogo).getByLabelText('E-mail'), 'nina.existente@demo-a.local');
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));

    expect((await within(dialogo).findByRole('alert')).textContent).toMatch(texto);
    expect(within(dialogo).queryByLabelText('Nome completo')).toBeNull();
    expect(within(dialogo).getByRole('button', { name: 'Continuar' })).toBeTruthy(); // continua no e-mail, sem avançar por conta própria
  });

  it('indisponibilidade da localização (rede): erro, sem avançar para o cadastro e sem repetir sozinha', async () => {
    const f = renderizar(ADMIN_DA_ORG, { [LOOKUP]: () => Promise.reject(new TypeError('Failed to fetch')) });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await u.type(within(dialogo).getByLabelText('E-mail'), 'nina.existente@demo-a.local');
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));

    expect((await within(dialogo).findByRole('alert')).textContent).toBeTruthy();
    expect(within(dialogo).queryByLabelText('Nome completo')).toBeNull(); // falha de verificação nunca vira "pessoa nova"
    expect(chamadasDe(f, LOOKUP)).toHaveLength(1);
  });

  it('recusa do backend na associação (autoridade, conflito) aparece como erro, a pessoa não é dada como associada e o painel continua para nova tentativa explícita', async () => {
    const f = renderizar(ADMIN_DA_ORG, { [LOOKUP]: ELEGIVEL, [ASSOCIAR]: problema(403, 'Forbidden'), ...rotasDeDetalhe });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const painel = await ate(u, dialogo);
    await escolherMotivoEConfirmar(u, painel);
    await u.click(within(painel).getByRole('button', { name: 'Associar à organização' }));

    expect((await within(painel).findByRole('alert')).textContent).toMatch(/não tem permissão/);
    expect(screen.queryByText(/agora tem acesso/)).toBeNull();
    expect(chamadasDe(f, ASSOCIAR)).toHaveLength(1);
    expect((within(painel).getByRole('button', { name: 'Associar à organização' }) as HTMLButtonElement).disabled).toBe(false);
  });

  it('clique duplo envia UMA só associação e a falha de comunicação não repete nem afirma o desfecho', async () => {
    let resolver: (r: Response) => void = () => undefined;
    const f = renderizar(ADMIN_DA_ORG, { [LOOKUP]: ELEGIVEL, [ASSOCIAR]: () => new Promise<Response>((r) => (resolver = r)), ...rotasDeDetalhe });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const painel = await ate(u, dialogo);
    await escolherMotivoEConfirmar(u, painel);
    await u.dblClick(within(painel).getByRole('button', { name: 'Associar à organização' }));
    expect(chamadasDe(f, ASSOCIAR)).toHaveLength(1);
    resolver(new Response(null, { status: 502 })); // proxy sem corpo de problema: resultado desconhecido

    expect((await within(painel).findByRole('alert')).textContent).toMatch(/Não foi possível confirmar se a associação foi concluída/);
    expect((within(painel).getByRole('button', { name: 'Associar à organização' }) as HTMLButtonElement).disabled).toBe(true);
    expect(chamadasDe(f, ASSOCIAR)).toHaveLength(1);
    expect(screen.queryByText(/agora tem acesso/)).toBeNull();
  });

  it('catálogo de motivos indisponível BLOQUEIA a associação (nenhum motivo arbitrário)', async () => {
    const f = renderizar(ADMIN_DA_ORG, { 'GET /users/sensitive-reasons': problema(403, 'Forbidden'), [LOOKUP]: ELEGIVEL, [ASSOCIAR]: ASSOCIADA, ...rotasDeDetalhe });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const painel = await ate(u, dialogo);

    expect((await within(painel).findByText(/lista oficial de motivos/)).closest('p')).toBeTruthy();
    expect((within(painel).getByLabelText('Motivo (obrigatório)') as HTMLSelectElement).disabled).toBe(true);
    await u.click(within(painel).getByRole('checkbox', { name: 'Confirmo esta associação.' }));
    expect((within(painel).getByRole('button', { name: 'Associar à organização' }) as HTMLButtonElement).disabled).toBe(true);
    expect(chamadasDe(f, ASSOCIAR)).toHaveLength(0);
  });

  it('a resposta ATRASADA da verificação de uma organização anterior é descartada ao trocar de organização', async () => {
    let liberar: (r: Response) => void = () => undefined;
    const me = eu([...NA_ORG('UserRead', 'UserManage'), ['UserManage', OUTRA_ORG]]);
    renderizar(
      me,
      { [LOOKUP]: () => new Promise<Response>((r) => (liberar = r)), [`POST /organizations/${OUTRA_ORG}/users/lookup`]: json({ outcome: 'NotFound' }) },
      [{ id: ORG, name: 'Matriz' }, { id: OUTRA_ORG, name: 'Filial' }],
    );
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    await u.selectOptions(within(dialogo).getByLabelText('Organização'), ORG);
    await u.type(within(dialogo).getByLabelText('E-mail'), 'nina.existente@demo-a.local');
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' })); // a verificação da Matriz fica pendente
    await u.selectOptions(within(dialogo).getByLabelText('Organização'), OUTRA_ORG); // o contexto mudou
    liberar(ELEGIVEL.clone()); // a Matriz responde DEPOIS: "elegível"
    await new Promise((r) => setTimeout(r, 60));

    expect(within(dialogo).queryByRole('form', { name: 'Associar pessoa existente' })).toBeNull(); // nada de associação em nome da organização anterior
    expect(within(dialogo).getByRole('button', { name: 'Continuar' })).toBeTruthy();
  });

  it('o e-mail fica travado durante a verificação e uma resposta em voo nunca vale para outro e-mail (confirmar o que foi visto)', async () => {
    let liberar: (r: Response) => void = () => undefined;
    const f = renderizar(ADMIN_DA_ORG, { [LOOKUP]: () => new Promise<Response>((r) => (liberar = r)), ...rotasDeDetalhe });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const campo = within(dialogo).getByLabelText('E-mail') as HTMLInputElement;
    await u.type(campo, 'nina.existente@demo-a.local');
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));

    expect(campo.readOnly).toBe(true); // travado enquanto verifica
    await u.type(campo, 'x'); // a digitação não altera o e-mail verificado
    expect(campo.value).toBe('nina.existente@demo-a.local');
    liberar(ELEGIVEL.clone());

    const painel = await within(dialogo).findByRole('form', { name: 'Associar pessoa existente' });
    expect(within(painel).getByText('Nina Existente')).toBeTruthy();
    expect(chamadasDe(f, LOOKUP)).toHaveLength(1);
  });

  it('o resumo da associação mostra o motivo escolhido, e o foco entra no campo de e-mail ao abrir', async () => {
    renderizar(ADMIN_DA_ORG, { [LOOKUP]: ELEGIVEL, ...rotasDeDetalhe });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    expect(document.activeElement).toBe(within(dialogo).getByLabelText('E-mail'));
    const painel = await ate(u, dialogo);
    expect(within(painel).getByText('Motivo: ainda não escolhido')).toBeTruthy();
    await waitFor(() => expect((within(painel).getByLabelText('Motivo (obrigatório)') as HTMLSelectElement).disabled).toBe(false));
    await u.selectOptions(within(painel).getByLabelText('Motivo (obrigatório)'), 'reorganizacao');

    expect(within(painel).getByText('Motivo: Reorganização da equipe')).toBeTruthy();
  });

  it('identificação confirmada que deixou de valer (409): nada é dado como associado, volta à consulta do e-mail com orientação e uma nova identificação funciona', async () => {
    let consultas = 0;
    const f = renderizar(ADMIN_DA_ORG, {
      [LOOKUP]: () => json({ outcome: 'Eligible', displayName: 'Nina Existente', reference: `ref-${++consultas}` }),
      [ASSOCIAR]: (req) => (req.corpo?.reference === 'ref-1' ? problema(409, 'Identificação inválida', 'x', 'association-confirmation-invalid') : ASSOCIADA.clone()),
      ...rotasDeDetalhe,
    });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const painel = await ate(u, dialogo);
    await escolherMotivoEConfirmar(u, painel);
    await u.click(within(painel).getByRole('button', { name: 'Associar à organização' }));

    // Volta ao e-mail, com a orientação clara e sem dado pessoal; nada foi associado.
    expect((await within(dialogo).findByRole('alert')).textContent).toBe('A identificação da pessoa não vale mais. Consulte o e-mail de novo e confirme.');
    expect(within(dialogo).queryByRole('form', { name: 'Associar pessoa existente' })).toBeNull();
    expect(screen.queryByText(/agora tem acesso/)).toBeNull();
    expect(chamadasDe(f, ASSOCIAR)).toHaveLength(1);
    expect((within(dialogo).getByLabelText('E-mail') as HTMLInputElement).readOnly).toBe(false);

    // Nova identificação e nova confirmação: a nova referência é a apresentada (a anterior nunca é reenviada).
    await u.click(within(dialogo).getByRole('button', { name: 'Continuar' }));
    const painel2 = await within(dialogo).findByRole('form', { name: 'Associar pessoa existente' });
    await escolherMotivoEConfirmar(u, painel2);
    await u.click(within(painel2).getByRole('button', { name: 'Associar à organização' }));
    await waitFor(() => expect(chamadasDe(f, ASSOCIAR)).toHaveLength(2));
    expect(chamadasDe(f, ASSOCIAR)[1]!.corpo!.reference).toBe('ref-2');
    expect(await screen.findByText(/Nina Existente agora tem acesso à organização/)).toBeTruthy();
  });

  it('a associação nunca reenvia o e-mail: só a referência confirmada', async () => {
    const f = renderizar(ADMIN_DA_ORG, { [LOOKUP]: ELEGIVEL, [ASSOCIAR]: ASSOCIADA, ...rotasDeDetalhe });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const painel = await ate(u, dialogo);
    await escolherMotivoEConfirmar(u, painel);
    await u.click(within(painel).getByRole('button', { name: 'Associar à organização' }));

    await waitFor(() => expect(chamadasDe(f, ASSOCIAR)).toHaveLength(1));
    expect(chamadasDe(f, ASSOCIAR)[0]!.corpo).not.toHaveProperty('email');
    expect(JSON.stringify(chamadasDe(f, ASSOCIAR)[0]!.corpo)).not.toContain('nina.existente');
  });

  it('trocar o e-mail descarta o resultado e permite verificar outro', async () => {
    renderizar(ADMIN_DA_ORG, { [LOOKUP]: ELEGIVEL, ...rotasDeDetalhe });
    const u = userEvent.setup();
    const dialogo = await abrirCadastro(u);
    const painel = await ate(u, dialogo);

    await u.click(within(painel).getByRole('button', { name: 'Trocar e-mail' }));

    expect(within(dialogo).queryByRole('form', { name: 'Associar pessoa existente' })).toBeNull();
    expect((within(dialogo).getByLabelText('E-mail') as HTMLInputElement).readOnly).toBe(false);
  });
});

describe('E071-18-02 · ação de associar a outra organização só para pessoa ativa', () => {
  const abrir = async (status: 'Active' | 'Inactive' | 'Pending' | 'Cancelled' | 'Expired') => {
    const f = renderizar(
      eu([...NA_ORG('UserRead', 'UserManage'), ['UserManage', OUTRA_ORG]]),
      {
        'GET /users': json({ items: [usuario({ id: U1, displayName: 'Nina Nova', status })], total: 1, page: 1, pageSize: 20 }),
        [`GET /users/${U1}`]: json({ ...usuario({ id: U1, displayName: 'Nina Nova', status }), hasLiveFirstAccessToken: false, permissions: [] }),
        [`GET /users/${U1}/structure-links`]: json([]),
        [`GET /organizations/${ORG}/business-units`]: json([]),
        [`GET /organizations/${OUTRA_ORG}/business-units`]: json([]),
        'GET /departments': json([]),
      },
      [{ id: ORG, name: 'Matriz' }, { id: OUTRA_ORG, name: 'Filial' }],
    );
    const u = userEvent.setup();
    await u.click(await screen.findByRole('button', { name: 'Abrir Nina Nova' }));
    await screen.findByRole('region', { name: 'Vínculos e perfil' });
    return f;
  };

  it('pessoa ativa: a ação "Vincular a outra organização" é oferecida', async () => {
    await abrir('Active');
    expect(await screen.findByText('Vincular a outra organização')).toBeTruthy();
  });

  it.each(['Inactive', 'Pending', 'Cancelled', 'Expired'] as const)('pessoa %s: a ação não é oferecida, há explicação e nada é chamado (o backend também recusa)', async (status) => {
    const f = await abrir(status);
    expect(await screen.findByText(/Só pessoas ativas podem ser associadas a outra organização/)).toBeTruthy();
    expect(screen.queryByText('Vincular a outra organização')).toBeNull();
    expect(f.mock.calls.some(([url, init]) => String(url).includes('/role') && (init?.method ?? 'GET') === 'PUT')).toBe(false);
  });
});
