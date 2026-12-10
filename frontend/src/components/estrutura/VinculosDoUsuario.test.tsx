import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApi } from '../../api/client';
import type { CurrentUser, StructureLink, UserDetail } from '../../api/types';
import { ADMINISTRADOR, chamadasDe, criarFetch, json, problema } from '../../test/helpers';
import { ROTA_DO_CATALOGO_DE_MOTIVOS } from '../../test/catalogo-de-motivos';
import { ProvedorDeMotivos } from '../MotivosOficiais';
import { VinculosDoUsuario } from './VinculosDoUsuario';

const ORG = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';
const UNI = 'dddddddd-dddd-4ddd-8ddd-dddddddddddd';
const SET = 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee';
const SET_DIRETO = 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeee02';
const ALVO = 'u0000000-0000-4000-8000-000000000001';

const usuario: UserDetail = {
  id: ALVO,
  email: 'paulo@demo.local',
  displayName: 'Paulo Prado',
  status: 'Active',
  authMode: 'Password',
  grants: [{ organizationId: ORG, role: 'Attendant' }],
  createdAt: '2026-11-01T10:00:00Z',
  customized: false,
  hasLiveFirstAccessToken: false,
  permissions: [],
};

const vinculo = (extra: Partial<StructureLink> = {}): StructureLink => ({ id: 'l1', userId: ALVO, organizationId: ORG, businessUnitId: UNI, departmentId: null, ...extra });

function eu(permissoes: string[]): CurrentUser {
  return { ...ADMINISTRADOR, permissions: permissoes.map((permission) => ({ permission, organizationId: null })) };
}

function renderizar(me: CurrentUser, vinculos: StructureLink[], extras: Parameters<typeof criarFetch>[0] = {}, alvo: UserDetail = usuario) {
  const f = criarFetch({
    [`GET /users/${ALVO}/structure-links`]: json(vinculos),
    [`GET /organizations/${ORG}/business-units`]: json([{ id: UNI, organizationId: ORG, name: 'Loja Centro', kind: 'Store', isActive: true, isOperational: true }]),
    'GET /departments': json([
      { id: SET, organizationId: ORG, businessUnitId: UNI, name: 'Caixa', coverage: 'Own', isActive: true, isOperational: true },
      { id: SET_DIRETO, organizationId: ORG, businessUnitId: null, name: 'Financeiro', coverage: 'Own', isActive: true, isOperational: true },
    ]),
    ...ROTA_DO_CATALOGO_DE_MOTIVOS,
    ...extras,
  });
  vi.stubGlobal('fetch', f);
  const api = createApi();
  render(
    <ProvedorDeMotivos api={api}>
      <VinculosDoUsuario api={api} me={me} usuario={alvo} organizacoes={[{ id: ORG, name: 'Matriz' }]} />
    </ProvedorDeMotivos>,
  );
  return f;
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe('Unidades e setores do usuário', () => {
  it('explica que o vínculo restringe, não concede permissão e não usa licença', async () => {
    renderizar(eu(['UserManage']), []);

    const secao = await screen.findByRole('region', { name: 'Unidades e setores do usuário' });
    expect(within(secao).getByText(/restringem onde o usuário atua: não concedem permissão e não usam licença extra/)).toBeTruthy();
  });

  it('lista os vínculos existentes com os nomes da unidade e do setor', async () => {
    renderizar(eu(['UserManage']), [vinculo(), vinculo({ id: 'l2', businessUnitId: UNI, departmentId: SET })]);

    const grupo = await screen.findByRole('group', { name: 'Unidades e setores em Matriz' });
    expect(await within(grupo).findByText('Unidade Loja Centro')).toBeTruthy();
    expect(within(grupo).getByText('Unidade Loja Centro · Setor Caixa')).toBeTruthy();
  });

  it('sem vínculos diz que o usuário atua em toda a organização', async () => {
    renderizar(eu(['UserManage']), []);

    expect(await screen.findByText(/Sem restrição: o usuário atua em toda a organização/)).toBeTruthy();
  });

  it('adiciona um vínculo escolhendo unidade e setor (do setor da unidade escolhida)', async () => {
    const f = renderizar(eu(['UserManage']), [], { [`POST /users/${ALVO}/structure-links`]: json(vinculo({ departmentId: SET }), 201) });
    const grupo = await screen.findByRole('group', { name: 'Unidades e setores em Matriz' });
    const adicionar = within(grupo).getByRole('button', { name: 'Adicionar vínculo em Matriz' }) as HTMLButtonElement;
    expect(adicionar.disabled).toBe(true);

    await within(grupo).findByRole('option', { name: 'Loja Centro' });
    await userEvent.selectOptions(within(grupo).getByLabelText('Unidade'), UNI);
    // só o setor da unidade escolhida é oferecido; o direto da organização não
    expect(within(grupo).queryByRole('option', { name: 'Financeiro' })).toBeNull();
    await userEvent.selectOptions(within(grupo).getByLabelText('Setor (opcional)'), SET);
    await userEvent.click(adicionar);

    await waitFor(() => expect(chamadasDe(f, `POST /users/${ALVO}/structure-links`)).toHaveLength(1));
    expect(chamadasDe(f, `POST /users/${ALVO}/structure-links`)[0]!.corpo).toEqual({ organizationId: ORG, businessUnitId: UNI, departmentId: SET });
    expect(await screen.findByText('Vínculo adicionado.')).toBeTruthy();
  });

  it('permite vincular só a um setor direto da organização (sem unidade)', async () => {
    const f = renderizar(eu(['UserManage']), [], { [`POST /users/${ALVO}/structure-links`]: json(vinculo({ businessUnitId: null, departmentId: SET_DIRETO }), 201) });
    const grupo = await screen.findByRole('group', { name: 'Unidades e setores em Matriz' });

    await within(grupo).findByRole('option', { name: 'Financeiro' });
    await userEvent.selectOptions(within(grupo).getByLabelText('Setor (opcional)'), SET_DIRETO);
    await userEvent.click(within(grupo).getByRole('button', { name: 'Adicionar vínculo em Matriz' }));

    await waitFor(() => expect(chamadasDe(f, `POST /users/${ALVO}/structure-links`)).toHaveLength(1));
    expect(chamadasDe(f, `POST /users/${ALVO}/structure-links`)[0]!.corpo).toEqual({ organizationId: ORG, businessUnitId: null, departmentId: SET_DIRETO });
  });

  it('remove um vínculo', async () => {
    const f = renderizar(eu(['UserManage']), [vinculo()], { [`DELETE /users/${ALVO}/structure-links/l1`]: new Response(null, { status: 204 }) });

    await userEvent.click(await screen.findByRole('button', { name: /Remover vínculo unidade Loja Centro em Matriz/ }));

    // H06-UI-09: é o ÚLTIMO vínculo da organização (amplia o acesso): confirmação com ALERTA e motivo obrigatório.
    const dialogo = await screen.findByRole('dialog');
    expect(within(dialogo).getByRole('note').textContent).toMatch(/AMPLIA o acesso/);
    const confirmar = within(dialogo).getByRole('button', { name: 'Remover vínculo' }) as HTMLButtonElement;
    expect(confirmar.disabled).toBe(true);
    await userEvent.selectOptions(within(dialogo).getByLabelText('Motivo (obrigatório)'), 'reorganizacao');
    await userEvent.click(within(dialogo).getByRole('checkbox', { name: 'Confirmo esta operação.' }));
    await userEvent.click(confirmar);

    await waitFor(() => expect(chamadasDe(f, `DELETE /users/${ALVO}/structure-links/l1`)).toHaveLength(1));
    const consulta = chamadasDe(f, `DELETE /users/${ALVO}/structure-links/l1`)[0]!.consulta;
    expect(consulta.get('confirmed')).toBe('true');
    expect(consulta.get('reason')).toBe('reorganizacao');
    expect(await screen.findByText('Vínculo removido.')).toBeTruthy();
  });

  it('catálogo de motivos indisponível: remover o ÚLTIMO vínculo (amplia o acesso) fica bloqueado e nada é enviado', async () => {
    const f = renderizar(eu(['UserManage']), [vinculo()], { 'GET /users/sensitive-reasons': problema(403, 'Forbidden'), [`DELETE /users/${ALVO}/structure-links/l1`]: new Response(null, { status: 204 }) });

    await userEvent.click(await screen.findByRole('button', { name: /Remover vínculo unidade Loja Centro em Matriz/ }));
    const dialogo = await screen.findByRole('dialog');
    expect((await within(dialogo).findByRole('alert')).textContent).toMatch(/lista oficial de motivos/);
    await userEvent.click(within(dialogo).getByRole('checkbox', { name: 'Confirmo esta operação.' }));
    const confirmar = within(dialogo).getByRole('button', { name: 'Remover vínculo' }) as HTMLButtonElement;

    expect(confirmar.disabled).toBe(true);
    expect(chamadasDe(f, `DELETE /users/${ALVO}/structure-links/l1`)).toHaveLength(0);
  });

  it('o erro do servidor (usuário sem perfil na organização) aparece sem perder a lista', async () => {
    renderizar(eu(['UserManage']), [vinculo()], { [`POST /users/${ALVO}/structure-links`]: problema(409, 'Conflito', 'O usuário não tem perfil nesta organização.') });
    const grupo = await screen.findByRole('group', { name: 'Unidades e setores em Matriz' });
    await within(grupo).findByRole('option', { name: 'Loja Centro' });
    await userEvent.selectOptions(within(grupo).getByLabelText('Unidade'), UNI);
    await userEvent.click(within(grupo).getByRole('button', { name: 'Adicionar vínculo em Matriz' }));

    expect((await screen.findByRole('alert')).textContent).toBe('O usuário não tem perfil nesta organização.');
    expect(within(grupo).getByText('Unidade Loja Centro')).toBeTruthy();
  });

  it('sem UserManage só se lê: não há adicionar nem remover', async () => {
    renderizar(eu(['UserRead']), [vinculo()]);

    const grupo = await screen.findByRole('group', { name: 'Unidades e setores em Matriz' });
    expect(await within(grupo).findByText('Unidade Loja Centro')).toBeTruthy();
    expect(within(grupo).queryByRole('button')).toBeNull();
  });

  it('usuário sem vínculo com nenhuma organização não mostra a seção', async () => {
    renderizar(eu(['UserManage']), [], {}, { ...usuario, grants: [{ organizationId: null, role: 'OrganizationAdmin' }] });

    expect(screen.queryByRole('region', { name: 'Unidades e setores do usuário' })).toBeNull();
  });
});
