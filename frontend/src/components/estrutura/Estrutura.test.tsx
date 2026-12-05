import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApi } from '../../api/client';
import type { BusinessUnitResponse, CurrentUser, DepartmentResponse, OrganizationResponse, StructureMapping } from '../../api/types';
import { ADMINISTRADOR, chamadasDe, criarFetch, json, problema } from '../../test/helpers';
import { Estrutura } from './Estrutura';

const ORG = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';
const ORG_2 = 'cccccccc-cccc-4ccc-8ccc-cccccccccccc';
const UNI = 'dddddddd-dddd-4ddd-8ddd-dddddddddddd';
const SET = 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee';
const CONEXAO = 'ffffffff-ffff-4fff-8fff-ffffffffffff';

const org = (extra: Partial<OrganizationResponse> = {}): OrganizationResponse => ({ id: ORG, name: 'Matriz Ltda', isActive: true, isOperational: true, warnings: [], ...extra });
const unidade = (extra: Partial<BusinessUnitResponse> = {}): BusinessUnitResponse => ({ id: UNI, organizationId: ORG, name: 'Loja Centro', kind: 'Store', isActive: true, isOperational: true, ...extra });
const setor = (extra: Partial<DepartmentResponse> = {}): DepartmentResponse => ({
  id: SET,
  organizationId: ORG,
  businessUnitId: UNI,
  name: 'Caixa',
  coverage: 'Own',
  isActive: true,
  isOperational: true,
  covered: [],
  ...extra,
});

function eu(permissoes: string[], organizationId: string | null = null): CurrentUser {
  return { ...ADMINISTRADOR, permissions: permissoes.map((permission) => ({ permission, organizationId })) };
}

/** Duas organizações ativas: nenhuma é "a única", então "Desativar" vem habilitado (a antecipação H06-UI-05 só vale para a única ativa). */
const DUAS_ATIVAS = () => json([org(), org({ id: ORG_2, name: 'Filial Ltda' })]);

const TUDO = ['OrganizationRead', 'OrganizationCreate', 'StructureRead', 'StructureManage', 'StructureStatusManage'];

function renderizar(me: CurrentUser, extras: Parameters<typeof criarFetch>[0] = {}) {
  const f = criarFetch({
    'GET /organizations': json([org()]),
    [`GET /organizations/${ORG}/business-units`]: json([unidade()]),
    'GET /departments': json([setor()]),
    ...extras,
  });
  vi.stubGlobal('fetch', f);
  render(<Estrutura api={createApi()} me={me} />);
  return f;
}

const aba = (nome: string) => userEvent.click(screen.getByRole('button', { name: nome }));

afterEach(() => {
  vi.restoreAllMocks();
});

describe('Estrutura → Organizações', () => {
  it('lista com situação cadastral e operacional e mostra os avisos de CNPJ sem bloquear', async () => {
    renderizar(eu(TUDO), {
      'GET /organizations': json([
        org({ warnings: ['CNPJ já informado em outra organização.'] }),
        org({ id: ORG_2, name: 'Antiga', isActive: false, isOperational: false }),
        org({ id: 'x3', name: 'Presa', isActive: true, isOperational: false }),
      ]),
    });

    expect(await screen.findByText('Matriz Ltda')).toBeTruthy();
    expect(screen.getByText('CNPJ já informado em outra organização.')).toBeTruthy();
    const antiga = screen.getByText('Antiga').closest('li')!;
    expect(within(antiga).getByText('Inativa')).toBeTruthy();
    const presa = screen.getByText('Presa').closest('li')!;
    expect(within(presa).getByText('Ativa')).toBeTruthy();
    expect(within(presa).getByText('Bloqueada por estrutura superior inativa')).toBeTruthy();
  });

  it('busca por texto e filtro Ativas/Inativas/Todas vão à API', async () => {
    const f = renderizar(eu(TUDO));
    await screen.findByText('Matriz Ltda');

    const filtros = screen.getByRole('search', { name: 'Filtros: Buscar organização' });
    await userEvent.type(within(filtros).getByLabelText('Buscar organização'), 'mat');
    await userEvent.selectOptions(within(filtros).getByLabelText('Situação'), 'inativas');
    await userEvent.click(within(filtros).getByRole('button', { name: 'Filtrar' }));

    await waitFor(() => expect(chamadasDe(f, 'GET /organizations').some((c) => c.consulta.get('search') === 'mat' && c.consulta.get('active') === 'false')).toBe(true));
    // o filtro Ativas manda active=true; Todas não manda o parâmetro
    await userEvent.selectOptions(within(filtros).getByLabelText('Situação'), 'ativas');
    await userEvent.click(within(filtros).getByRole('button', { name: 'Filtrar' }));
    await waitFor(() => expect(chamadasDe(f, 'GET /organizations').some((c) => c.consulta.get('active') === 'true')).toBe(true));
  });

  it('cria uma organização com os dados cadastrais e mostra os avisos devolvidos', async () => {
    const f = renderizar(eu(TUDO), {
      'POST /organizations': (req) => json({ ...org({ name: String(req.corpo?.name) }), warnings: ['CNPJ duplicado: já existe em "Outra".'] }, 201),
    });
    await screen.findByText('Matriz Ltda');

    await userEvent.click(screen.getByRole('button', { name: 'Nova organização' }));
    const dialogo = screen.getByRole('dialog');
    const salvar = within(dialogo).getByRole('button', { name: 'Salvar' }) as HTMLButtonElement;
    expect(salvar.disabled).toBe(true);
    await userEvent.type(within(dialogo).getByLabelText('Nome'), 'Nova Empresa');
    await userEvent.type(within(dialogo).getByLabelText('CNPJ ou identificador fiscal'), '12.345.678/0001-90');
    await userEvent.click(salvar);

    await waitFor(() => expect(chamadasDe(f, 'POST /organizations')).toHaveLength(1));
    expect(chamadasDe(f, 'POST /organizations')[0]!.corpo).toMatchObject({ name: 'Nova Empresa', taxId: '12.345.678/0001-90', country: 'BR', timeZone: 'America/Sao_Paulo' });
    expect(await screen.findByText('CNPJ duplicado: já existe em "Outra".')).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('desativar exige confirmação E motivo (1 a 400 caracteres); o corpo leva os dois', async () => {
    const f = renderizar(eu(TUDO), { 'GET /organizations': DUAS_ATIVAS(), [`POST /organizations/${ORG}/status`]: new Response(null, { status: 204 }) });
    await screen.findByText('Matriz Ltda');

    await userEvent.click(screen.getByRole('button', { name: 'Desativar Matriz Ltda' }));
    const dialogo = screen.getByRole('dialog');
    const confirmar = within(dialogo).getByRole('button', { name: 'Desativar' }) as HTMLButtonElement;
    expect(confirmar.disabled).toBe(true);

    // só motivo: não basta
    await userEvent.type(within(dialogo).getByLabelText('Motivo (obrigatório)'), 'Encerrou as atividades');
    expect(confirmar.disabled).toBe(true);
    // só confirmação, com motivo em branco: não basta
    await userEvent.clear(within(dialogo).getByLabelText('Motivo (obrigatório)'));
    await userEvent.type(within(dialogo).getByLabelText('Motivo (obrigatório)'), '   ');
    await userEvent.click(within(dialogo).getByRole('checkbox'));
    expect(confirmar.disabled).toBe(true);

    await userEvent.clear(within(dialogo).getByLabelText('Motivo (obrigatório)'));
    await userEvent.type(within(dialogo).getByLabelText('Motivo (obrigatório)'), '  Encerrou as atividades ');
    expect(confirmar.disabled).toBe(false);
    await userEvent.click(confirmar);

    await waitFor(() => expect(chamadasDe(f, `POST /organizations/${ORG}/status`)).toHaveLength(1));
    expect(chamadasDe(f, `POST /organizations/${ORG}/status`)[0]!.corpo).toEqual({ active: false, reason: 'Encerrou as atividades', confirmed: true });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('o motivo respeita o limite de 400 caracteres', async () => {
    renderizar(eu(TUDO), { 'GET /organizations': DUAS_ATIVAS() });
    await screen.findByText('Matriz Ltda');
    await userEvent.click(screen.getByRole('button', { name: 'Desativar Matriz Ltda' }));

    const motivo = within(screen.getByRole('dialog')).getByLabelText('Motivo (obrigatório)') as HTMLTextAreaElement;
    expect(motivo.maxLength).toBe(400);
  });

  it('reativar uma inativa usa active=true, com motivo e confirmação', async () => {
    const f = renderizar(eu(TUDO), {
      'GET /organizations': json([org({ isActive: false, isOperational: false })]),
      [`POST /organizations/${ORG}/status`]: new Response(null, { status: 204 }),
    });
    await screen.findByText('Matriz Ltda');

    await userEvent.click(screen.getByRole('button', { name: 'Reativar Matriz Ltda' }));
    const dialogo = screen.getByRole('dialog');
    await userEvent.type(within(dialogo).getByLabelText('Motivo (obrigatório)'), 'Voltou a operar');
    await userEvent.click(within(dialogo).getByRole('checkbox'));
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Reativar' }));

    await waitFor(() => expect(chamadasDe(f, `POST /organizations/${ORG}/status`)).toHaveLength(1));
    expect(chamadasDe(f, `POST /organizations/${ORG}/status`)[0]!.corpo).toEqual({ active: true, reason: 'Voltou a operar', confirmed: true });
  });

  it('a última organização ativa não pode ser desativada: o 409 aparece no diálogo, que continua aberto', async () => {
    renderizar(eu(TUDO), {
      'GET /organizations': DUAS_ATIVAS(), // a lista (já defasada) mostra duas ativas; o backend, sob a trava, decide que esta é a última
      [`POST /organizations/${ORG}/status`]: problema(409, 'Conflito', 'Detalhe do servidor.', 'last-active-organization'),
    });
    await screen.findByText('Matriz Ltda');
    await userEvent.click(screen.getByRole('button', { name: 'Desativar Matriz Ltda' }));
    const dialogo = screen.getByRole('dialog');
    await userEvent.type(within(dialogo).getByLabelText('Motivo (obrigatório)'), 'Teste');
    await userEvent.click(within(dialogo).getByRole('checkbox'));
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Desativar' }));

    expect((await within(dialogo).findByRole('alert')).textContent).toMatch(/última organização ativa/);
    expect(screen.getByRole('dialog')).toBeTruthy();
  });

  it('H06-UI-05: a única organização ativa vê "Desativar" desabilitado, com o motivo escrito; com filtro ou visão parcial a interface não infere nada', async () => {
    renderizar(eu(TUDO));
    await screen.findByText('Matriz Ltda');

    const botao = screen.getByRole('button', { name: 'Desativar Matriz Ltda' }) as HTMLButtonElement;
    expect(botao.disabled).toBe(true);
    expect(screen.getByText(/única organização ativa da empresa/)).toBeTruthy();
    expect(botao.getAttribute('aria-describedby')).toBe('ultima-ativa-' + ORG);
  });

  it('H06-UI-05: quem só enxerga parte da estrutura (sem criar organização) não recebe a antecipação: a ação segue habilitada e o servidor decide', async () => {
    renderizar(eu(['OrganizationRead', 'StructureRead', 'StructureManage', 'StructureStatusManage'], ORG));
    await screen.findByText('Matriz Ltda');

    expect((screen.getByRole('button', { name: 'Desativar Matriz Ltda' }) as HTMLButtonElement).disabled).toBe(false);
    expect(screen.queryByText(/única organização ativa da empresa/)).toBeNull();
  });
  it('o histórico de alterações é lido da API', async () => {
    renderizar(eu(TUDO), {
      [`GET /organizations/${ORG}/changes`]: json([{ id: '1', kind: 'Organization', structureId: ORG, action: 'Deactivated', reason: 'Fechou', occurredAt: '2026-11-20T10:00:00Z' }]),
    });
    await screen.findByText('Matriz Ltda');

    await userEvent.click(screen.getByRole('button', { name: 'Histórico de Matriz Ltda' }));

    expect(await screen.findByText('Desativada')).toBeTruthy();
    expect(screen.getByText('Motivo: Fechou')).toBeTruthy();
  });

  it('sem permissões de escrita só há leitura e histórico', async () => {
    renderizar(eu(['StructureRead', 'OrganizationRead']));
    await screen.findByText('Matriz Ltda');

    expect(screen.queryByRole('button', { name: 'Nova organização' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Editar Matriz Ltda' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Desativar Matriz Ltda' })).toBeNull();
    expect(screen.getByRole('button', { name: 'Histórico de Matriz Ltda' })).toBeTruthy();
  });

  it('editar e desativar dependem de permissões diferentes', async () => {
    renderizar(eu(['StructureRead', 'StructureManage'], ORG));
    await screen.findByText('Matriz Ltda');

    expect(screen.getByRole('button', { name: 'Editar Matriz Ltda' })).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Desativar Matriz Ltda' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Nova organização' })).toBeNull();
  });

  it('o erro de validação do servidor aparece no formulário', async () => {
    renderizar(eu(TUDO), { 'POST /organizations': problema(400, 'Dados inválidos', 'O fuso horário informado não existe.') });
    await screen.findByText('Matriz Ltda');
    await userEvent.click(screen.getByRole('button', { name: 'Nova organização' }));
    const dialogo = screen.getByRole('dialog');
    await userEvent.type(within(dialogo).getByLabelText('Nome'), 'X');
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Salvar' }));

    expect((await within(dialogo).findByRole('alert')).textContent).toBe('O fuso horário informado não existe.');
  });
});

describe('Estrutura → Unidades e Setores', () => {
  it('cria uma unidade com o tipo escolhido na organização', async () => {
    const f = renderizar(eu(TUDO), { [`POST /organizations/${ORG}/business-units`]: json(unidade({ name: 'Filial Sul', kind: 'Branch' }), 201) });
    await screen.findByText('Matriz Ltda');

    await aba('Unidades');
    expect(await screen.findByText('Loja Centro')).toBeTruthy();
    expect(screen.getByText('Loja')).toBeTruthy();
    await userEvent.click(screen.getByRole('button', { name: 'Nova unidade' }));
    const dialogo = screen.getByRole('dialog');
    await userEvent.type(within(dialogo).getByLabelText('Nome'), 'Filial Sul');
    await userEvent.selectOptions(within(dialogo).getByLabelText('Tipo'), 'Branch');
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Salvar' }));

    await waitFor(() => expect(chamadasDe(f, `POST /organizations/${ORG}/business-units`)).toHaveLength(1));
    expect(chamadasDe(f, `POST /organizations/${ORG}/business-units`)[0]!.corpo).toMatchObject({ name: 'Filial Sul', kind: 'Branch' });
  });

  it('com uma só organização não há seletor de organização', async () => {
    renderizar(eu(TUDO));
    await screen.findByText('Matriz Ltda');

    await aba('Unidades');
    await screen.findByText('Loja Centro');
    expect(screen.queryByLabelText('Organização')).toBeNull();
  });

  it('unidade desativada pede motivo e confirmação pela rota da unidade', async () => {
    const f = renderizar(eu(TUDO), { [`POST /business-units/${UNI}/status`]: new Response(null, { status: 204 }) });
    await screen.findByText('Matriz Ltda');
    await aba('Unidades');
    await userEvent.click(await screen.findByRole('button', { name: 'Desativar Loja Centro' }));

    const dialogo = screen.getByRole('dialog');
    await userEvent.type(within(dialogo).getByLabelText('Motivo (obrigatório)'), 'Loja fechada');
    await userEvent.click(within(dialogo).getByRole('checkbox'));
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Desativar' }));

    await waitFor(() => expect(chamadasDe(f, `POST /business-units/${UNI}/status`)).toHaveLength(1));
    expect(chamadasDe(f, `POST /business-units/${UNI}/status`)[0]!.corpo).toEqual({ active: false, reason: 'Loja fechada', confirmed: true });
  });

  it('cria setor direto na organização e setor dentro de uma unidade', async () => {
    const f = renderizar(eu(TUDO), {
      [`POST /organizations/${ORG}/departments`]: json(setor({ businessUnitId: null }), 201),
      [`POST /business-units/${UNI}/departments`]: json(setor(), 201),
    });
    await screen.findByText('Matriz Ltda');
    await aba('Setores');
    await screen.findByText('Caixa');

    await userEvent.click(screen.getByRole('button', { name: 'Novo setor' }));
    let dialogo = screen.getByRole('dialog');
    await userEvent.type(within(dialogo).getByLabelText('Nome'), 'Financeiro');
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(chamadasDe(f, `POST /organizations/${ORG}/departments`)).toHaveLength(1));
    expect(chamadasDe(f, `POST /organizations/${ORG}/departments`)[0]!.corpo).toMatchObject({ name: 'Financeiro' });

    await userEvent.click(await screen.findByRole('button', { name: 'Novo setor' }));
    dialogo = screen.getByRole('dialog');
    await userEvent.type(within(dialogo).getByLabelText('Nome'), 'Estoque');
    await userEvent.selectOptions(within(dialogo).getByLabelText('Onde fica'), UNI);
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(chamadasDe(f, `POST /business-units/${UNI}/departments`)).toHaveLength(1));
  });

  it('abrangência: "todas as organizações" exige permissão de tenant; "selecionadas" exige ao menos um alvo e leva os alvos', async () => {
    const f = renderizar(eu(TUDO, ORG), { [`PUT /departments/${SET}/coverage`]: json(setor({ coverage: 'Selected' })) });
    await screen.findByText('Matriz Ltda');
    await aba('Setores');
    await userEvent.click(await screen.findByRole('button', { name: 'Abrangência de Caixa' }));

    const dialogo = screen.getByRole('dialog');
    expect(within(dialogo).getByText(/não concede acesso às organizações atendidas/)).toBeTruthy();
    expect((within(dialogo).getByRole('radio', { name: /Todas as organizações do tenant/ }) as HTMLInputElement).disabled).toBe(true);

    await userEvent.click(within(dialogo).getByRole('radio', { name: /selecionadas/ }));
    const salvar = within(dialogo).getByRole('button', { name: 'Salvar abrangência' }) as HTMLButtonElement;
    expect(salvar.disabled).toBe(true);
    await userEvent.click(await within(dialogo).findByRole('checkbox', { name: 'Unidade: Loja Centro' }));
    expect(salvar.disabled).toBe(false);
    await userEvent.click(salvar);

    await waitFor(() => expect(chamadasDe(f, `PUT /departments/${SET}/coverage`)).toHaveLength(1));
    expect(chamadasDe(f, `PUT /departments/${SET}/coverage`)[0]!.corpo).toEqual({ mode: 'Selected', targets: [{ organizationId: ORG, businessUnitId: UNI }] });
  });

  it('abrangência para a organização inteira não envia alvos, e o tenant pode escolher todas as organizações', async () => {
    const f = renderizar(eu(TUDO), { [`PUT /departments/${SET}/coverage`]: json(setor({ coverage: 'AllTenant' })) });
    await screen.findByText('Matriz Ltda');
    await aba('Setores');
    await userEvent.click(await screen.findByRole('button', { name: 'Abrangência de Caixa' }));

    const dialogo = screen.getByRole('dialog');
    await userEvent.click(within(dialogo).getByRole('radio', { name: /Todas as organizações do tenant/ }));
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Salvar abrangência' }));

    await waitFor(() => expect(chamadasDe(f, `PUT /departments/${SET}/coverage`)).toHaveLength(1));
    expect(chamadasDe(f, `PUT /departments/${SET}/coverage`)[0]!.corpo).toEqual({ mode: 'AllTenant', targets: [] });
  });
});

describe('Estrutura → Mapeamentos externos', () => {
  const mapeamento = (extra: Partial<StructureMapping> = {}): StructureMapping => ({
    id: 'm1',
    connectionId: CONEXAO,
    kind: 'Organization',
    externalCode: '00123',
    organizationId: ORG,
    businessUnitId: null,
    departmentId: null,
    isActive: true,
    ...extra,
  });
  const rotasDeMapeamento = (extras: Parameters<typeof criarFetch>[0] = {}) => ({
    'GET /embedded/connections': json([{ id: CONEXAO, name: 'ERP da matriz', status: 'Active' }]),
    [`GET /embedded/connections/${CONEXAO}/structure-mappings`]: json([mapeamento()]),
    ...extras,
  });

  it('só aparece para quem tem EmbedManage no tenant', async () => {
    renderizar(eu(TUDO));
    await screen.findByText('Matriz Ltda');
    expect(screen.queryByRole('button', { name: 'Mapeamentos externos' })).toBeNull();
  });

  it('EmbedManage só numa organização não basta: é permissão do escopo do tenant', async () => {
    renderizar(eu(['StructureRead', 'EmbedManage'], ORG));
    await screen.findByText('Matriz Ltda');

    expect(screen.queryByRole('button', { name: 'Mapeamentos externos' })).toBeNull();
  });

  it('lista os mapeamentos e preserva zeros à esquerda ao criar: "00123" continua "00123" no corpo', async () => {
    const f = renderizar(eu([...TUDO, 'EmbedManage']), {
      ...rotasDeMapeamento({ [`POST /embedded/connections/${CONEXAO}/structure-mappings`]: json(mapeamento({ id: 'm2', externalCode: '000450' }), 201) }),
    });
    await screen.findByText('Matriz Ltda');
    await aba('Mapeamentos externos');
    expect(await screen.findByText('00123')).toBeTruthy();

    await userEvent.click(screen.getByRole('button', { name: 'Novo mapeamento' }));
    const dialogo = screen.getByRole('dialog');
    const codigo = within(dialogo).getByLabelText('Código externo') as HTMLInputElement;
    expect(codigo.type).toBe('text');
    await userEvent.type(codigo, '000450');
    expect(codigo.value).toBe('000450');
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Salvar' }));

    await waitFor(() => expect(chamadasDe(f, `POST /embedded/connections/${CONEXAO}/structure-mappings`)).toHaveLength(1));
    const corpo = chamadasDe(f, `POST /embedded/connections/${CONEXAO}/structure-mappings`)[0]!.corpo!;
    expect(corpo).toEqual({ kind: 'Organization', externalCode: '000450', organizationId: ORG });
    expect(typeof corpo.externalCode).toBe('string');
  });

  it('ao editar, o código "00123" é enviado como texto, sem conversão para número', async () => {
    const f = renderizar(eu([...TUDO, 'EmbedManage']), {
      ...rotasDeMapeamento({ [`PUT /embedded/connections/${CONEXAO}/structure-mappings/m1`]: json(mapeamento({ externalCode: '00124' })) }),
    });
    await screen.findByText('Matriz Ltda');
    await aba('Mapeamentos externos');
    await userEvent.click(await screen.findByRole('button', { name: 'Editar código 00123' }));

    const dialogo = screen.getByRole('dialog');
    const campo = within(dialogo).getByLabelText('Código externo') as HTMLInputElement;
    expect(campo.value).toBe('00123');
    await userEvent.clear(campo);
    await userEvent.type(campo, '00124');
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Salvar' }));

    await waitFor(() => expect(chamadasDe(f, `PUT /embedded/connections/${CONEXAO}/structure-mappings/m1`)).toHaveLength(1));
    expect(chamadasDe(f, `PUT /embedded/connections/${CONEXAO}/structure-mappings/m1`)[0]!.corpo).toEqual({ externalCode: '00124' });
  });

  it('mapeamento ambíguo (409 structure-mapping-conflict) mostra o detalhe do servidor', async () => {
    renderizar(eu([...TUDO, 'EmbedManage']), {
      ...rotasDeMapeamento({ [`POST /embedded/connections/${CONEXAO}/structure-mappings`]: problema(409, 'Conflito', 'O código 7 já está mapeado nesta conexão.', 'structure-mapping-conflict') }),
    });
    await screen.findByText('Matriz Ltda');
    await aba('Mapeamentos externos');
    await userEvent.click(await screen.findByRole('button', { name: 'Novo mapeamento' }));
    const dialogo = screen.getByRole('dialog');
    await userEvent.type(within(dialogo).getByLabelText('Código externo'), '7');
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Salvar' }));

    expect((await within(dialogo).findByRole('alert')).textContent).toBe('O código 7 já está mapeado nesta conexão.');
  });

  it('desativa e reativa um mapeamento sem pedir motivo', async () => {
    const f = renderizar(eu([...TUDO, 'EmbedManage']), {
      ...rotasDeMapeamento({ [`POST /embedded/connections/${CONEXAO}/structure-mappings/m1/disable`]: json(mapeamento({ isActive: false })) }),
    });
    await screen.findByText('Matriz Ltda');
    await aba('Mapeamentos externos');
    await userEvent.click(await screen.findByRole('button', { name: 'Desativar código 00123' }));

    await waitFor(() => expect(chamadasDe(f, `POST /embedded/connections/${CONEXAO}/structure-mappings/m1/disable`)).toHaveLength(1));
  });

  it('"Testar código" resolve o código como texto e diz se a estrutura pode operar', async () => {
    const f = renderizar(eu([...TUDO, 'EmbedManage']), {
      ...rotasDeMapeamento({
        [`GET /embedded/connections/${CONEXAO}/structure-mappings/resolve`]: json({ found: true, mapping: mapeamento(), operational: false, blockedBy: 'organização inativa' }),
      }),
    });
    await screen.findByText('Matriz Ltda');
    await aba('Mapeamentos externos');
    await screen.findByText('00123');

    const teste = screen.getByRole('form', { name: 'Testar código' });
    await userEvent.type(within(teste).getByLabelText('Código a testar'), '00123');
    await userEvent.click(within(teste).getByRole('button', { name: 'Testar código' }));

    expect((await within(teste).findByRole('status')).textContent).toMatch(/não pode operar agora \(organização inativa\)/);
    const chamada = chamadasDe(f, `GET /embedded/connections/${CONEXAO}/structure-mappings/resolve`)[0]!;
    expect(chamada.consulta.get('code')).toBe('00123');
    expect(chamada.consulta.get('kind')).toBe('Organization');
  });
});

