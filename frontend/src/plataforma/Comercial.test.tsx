import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import { chamadasDe, criarFetch, json } from '../test/helpers';
import { createPlataformaApi, definirSessaoPlataforma, reiniciarSessaoPlataformaParaTeste } from './api';
import { ContratoDaEmpresa } from './Comercial';
import fonteComercial from './Comercial.tsx?raw';
import fonteFormatacao from './comercial-modelo.ts?raw';
import { descreverDisponiveis, descreverLimite, formatarMoeda, formatarPercentual, primeiroDoMesSeguinte, type CompanyCommercial, type PriceTableSummary, type ReasonGroup } from './comercial-modelo';
import { situacaoDaPermissao } from './Operadores';
import { PlataformaApp } from './PlataformaApp';
import type { PlatformMe } from './types';

// Etapa 07.2A (B4) — dados SINTÉTICOS. O frontend só formata as cadeias do backend (TC-2A-47) e decide o que MOSTRAR pelas permissões (a API decide o que vale).

const DEPOIS = new Date(Date.now() + 3_600_000).toISOString();

afterEach(() => {
  reiniciarSessaoPlataformaParaTeste();
});

function eu(permissoes: string[]): PlatformMe {
  return {
    id: 'op000000-0000-4000-8000-000000000001',
    email: 'ana@bimeta.local',
    displayName: 'Ana Operadora',
    grants: [],
    preferredLocale: null,
    permissions: permissoes.map((permission) => ({ permission, organizationId: null })),
  };
}

const MOTIVOS: ReasonGroup[] = [
  { operation: 'PrepareContract', reasons: [{ code: 'nova-contratacao-em-preparacao', description: 'Nova contratação em preparação' }] },
  { operation: 'PublishVersion', reasons: [{ code: 'revisao-de-precos', description: 'Revisão de preços' }] },
];

const TABELA: PriceTableSummary = {
  id: 'tab00000-0000-4000-8000-000000000001',
  name: 'SINTÉTICA A',
  description: null,
  currency: 'BRL',
  isDefault: true,
  status: 'Active',
  revision: 2,
  versionCount: 1,
  currentVersionId: 'ver00000-0000-4000-8000-000000000001',
  currentVersionNumber: 1,
  updatedAt: '2026-12-10T10:00:00Z',
};

function contrato(sobrescrever: Partial<CompanyCommercial['seatSummary']> = {}): CompanyCommercial {
  return {
    commercial: {
      slug: 'empresa-sintetica',
      customerTenantId: 'ten00000-0000-4000-8000-000000000001',
      contract: {
        id: 'con00000-0000-4000-8000-000000000001',
        status: 'Preparation',
        currency: 'BRL',
        priceTableId: TABELA.id,
        priceTableName: TABELA.name,
        priceTableVersionId: TABELA.currentVersionId!,
        priceTableVersionNumber: 1,
        versionCompositionHash: 'a'.repeat(64),
        versionMinimumQuantity: 1,
        licensedQuantity: 7,
        plannedStartDate: '2027-01-01',
        plannedEndDate: null,
        revision: 3,
        referenceDate: '2027-01-01',
        calculation: {
          quantity: 7,
          currency: 'BRL',
          portions: [{ index: 0, from: 1, to: null, unitPrice: '19.39', quantity: 7, subtotal: '135.73' }],
          tableReference: '135.73',
          composition: { variant: 'NegotiatedFee', reference: '135.73', negotiated: '199.99', variation: '64.26', direction: 'above', monthly: '199.99' },
          calculationRuleVersion: 'licensing-calc-v1',
        },
        signals: [{ code: 'commercial.negotiated-above-table', message: 'A mensalidade negociada está acima da referência da tabela (informativo).' }],
        conditions: [],
      },
      previous: [],
      commercialToday: '2026-12-10',
      commercialTimeZone: 'America/Sao_Paulo',
      notice: 'Registro preparatório — não altera vagas, limite nem situação da empresa.',
    },
    seatSummary: { limitKind: 'Unlimited', limit: null, occupied: 4, available: null, exceededBy: 0, ...sobrescrever },
  };
}

describe('formatação monetária sobre a cadeia (TC-2A-47, 67, 78)', () => {
  it('formata em pt-BR sem converter para número, inclusive nos máximos técnicos e com sinal', () => {
    expect(formatarMoeda('2075.00')).toBe('R$ 2.075,00');
    expect(formatarMoeda('350.97')).toBe('R$ 350,97');
    expect(formatarMoeda('0.00')).toBe('R$ 0,00');
    expect(formatarMoeda('-640.00')).toBe('-R$ 640,00');
    expect(formatarMoeda('9999999999000.00')).toBe('R$ 9.999.999.999.000,00');
    expect(formatarMoeda('9999999999999999.99')).toBe('R$ 9.999.999.999.999.999,99'); // além do Number.MAX_SAFE_INTEGER: exato
    expect(formatarPercentual('12.5000')).toBe('12,5000 %');
    expect(formatarMoeda('valor-invalido')).toBe('valor-invalido'); // nunca inventa
    expect(formatarMoeda(null)).toBe('-');
  });

  it('o código comercial do frontend não faz aritmética monetária', () => {
    for (const fonte of [fonteComercial, fonteFormatacao]) {
      expect(fonte).not.toMatch(/parseFloat|toFixed|Number\(\s*\w*\.(unitPrice|monthly|amount|value)|Math\.round/);
    }
  });

  it('ilimitado é texto, nunca zero (H18)', () => {
    expect(descreverLimite({ limitKind: 'Unlimited', limit: null, occupied: 3, available: null, exceededBy: 0 })).toBe('Ilimitado');
    expect(descreverLimite({ limitKind: 'LegacyUnlimited', limit: null, occupied: 3, available: null, exceededBy: 0 })).toBe('Ilimitado (empresa legada)');
    expect(descreverDisponiveis({ limitKind: 'Unlimited', limit: null, occupied: 3, available: null, exceededBy: 0 })).toBe('Ilimitado');
    expect(descreverDisponiveis({ limitKind: 'Limited', limit: 3, occupied: 3, available: 0, exceededBy: 0 })).toBe('0');
    expect(primeiroDoMesSeguinte('2026-12-10')).toBe('2027-01-01');
  });
});

describe('área Comercial no painel', () => {
  it('aparece só com a permissão comercial; a auditoria comercial só com a sua', async () => {
    window.history.replaceState(null, '', '/plataforma/comercial');
    definirSessaoPlataforma('tok-sintetico', DEPOIS);
    const f = criarFetch({
      'GET /auth/me': json(eu(['PlatformCommercialRead'])),
      'GET /platform/commercial/reasons': json(MOTIVOS),
      'GET /platform/commercial/price-tables': json([TABELA]),
    });
    render(<PlataformaApp api={createPlataformaApi({ fetchFn: f })} />);
    const menu = await screen.findByRole('navigation', { name: 'Menu da plataforma' });
    expect(within(menu).getByRole('button', { name: 'Comercial' })).toBeTruthy();
    expect(within(menu).queryByRole('button', { name: 'Auditoria comercial' })).toBeNull();
    expect(within(menu).queryByRole('button', { name: 'Empresas' })).toBeNull();
    expect(await screen.findByText('SINTÉTICA A')).toBeTruthy();
    // Só consulta: nenhuma ação de gestão de tabela.
    expect(screen.queryByRole('form', { name: 'Nova tabela comercial' })).toBeNull();
    expect(screen.getAllByText(/Registro preparatório/).length).toBeGreaterThan(0);
  });

  it('com gestão de tabelas mostra a criação e envia só o nome (a moeda é fixa)', async () => {
    window.history.replaceState(null, '', '/plataforma/comercial');
    definirSessaoPlataforma('tok-sintetico', DEPOIS);
    const f = criarFetch({
      'GET /auth/me': json(eu(['PlatformCommercialRead', 'PlatformPriceTableManage', 'PlatformCommercialAuditRead'])),
      'GET /platform/commercial/reasons': json(MOTIVOS),
      'GET /platform/commercial/price-tables': json([]),
      'POST /platform/commercial/price-tables': json({ table: { ...TABELA, id: 'tab-nova', name: 'SINTÉTICA B' }, versions: [], commercialToday: '2026-12-10', commercialTimeZone: 'America/Sao_Paulo' }, 201),
      'GET /platform/commercial/price-tables/tab-nova': json({ table: { ...TABELA, id: 'tab-nova', name: 'SINTÉTICA B' }, versions: [], commercialToday: '2026-12-10', commercialTimeZone: 'America/Sao_Paulo' }),
    });
    render(<PlataformaApp api={createPlataformaApi({ fetchFn: f })} />);
    const menu = await screen.findByRole('navigation', { name: 'Menu da plataforma' });
    expect(within(menu).getByRole('button', { name: 'Auditoria comercial' })).toBeTruthy();
    const u = userEvent.setup();
    await u.type(await screen.findByPlaceholderText('Nome da tabela'), 'SINTÉTICA B');
    await u.click(screen.getByRole('button', { name: 'Criar' }));
    expect(await screen.findByRole('heading', { name: /SINTÉTICA B/ })).toBeTruthy();
    expect(chamadasDe(f, 'POST /platform/commercial/price-tables')[0]?.corpo).toEqual({ name: 'SINTÉTICA B', currency: 'BRL' });
  });
});

describe('contrato preparatório (B2)', () => {
  it('mostra a faixa preparatória, "Ilimitado" como texto e a negociada ACIMA da tabela sem chamá-la de desconto', async () => {
    const f = criarFetch({ 'GET /platform/companies/empresa-sintetica/commercial/contract': json(contrato()) });
    render(<ContratoDaEmpresa api={createPlataformaApi({ fetchFn: f })} me={eu(['PlatformCommercialRead'])} motivos={MOTIVOS} tabelas={[TABELA]} slug="empresa-sintetica" />);
    expect(await screen.findByText('Registro preparatório — não altera vagas, limite nem situação da empresa.')).toBeTruthy();
    const ocupacao = screen.getByLabelText('Ocupação agregada');
    expect(ocupacao.textContent).toContain('Ilimitado');
    expect(ocupacao.textContent).not.toMatch(/disponíveis\s*0/);
    expect(screen.getByText('acima da tabela: R$ 64,26')).toBeTruthy();
    expect(screen.getByText('R$ 199,99')).toBeTruthy();
    expect(screen.queryByText(/Desconto/)).toBeNull();
    // Só consulta: nenhum formulário de alteração.
    expect(screen.queryByRole('form', { name: 'Alterar contrato preparatório' })).toBeNull();
    expect(screen.queryByRole('form', { name: 'Registrar condição especial' })).toBeNull();
  });

  it('com gestão de contratos prepara pelo backend com confirmação e motivo do catálogo', async () => {
    const vazio = contrato({ limitKind: 'Limited', limit: 3, occupied: 1, available: 2 });
    vazio.commercial.contract = null;
    const f = criarFetch({
      'GET /platform/companies/empresa-sintetica/commercial/contract': json(vazio),
      'POST /platform/companies/empresa-sintetica/commercial/contract': json(contrato({ limitKind: 'Limited', limit: 3, occupied: 1, available: 2 }), 201),
    });
    render(<ContratoDaEmpresa api={createPlataformaApi({ fetchFn: f })} me={eu(['PlatformCommercialRead', 'PlatformContractManage'])} motivos={MOTIVOS} tabelas={[TABELA]} slug="empresa-sintetica" />);
    const u = userEvent.setup();
    const form = await screen.findByRole('form', { name: 'Preparar contrato' });
    await u.type(within(form).getByLabelText('Licenças'), '7');
    await u.selectOptions(within(form).getByLabelText('Motivo'), 'nova-contratacao-em-preparacao');
    await u.click(within(form).getByRole('button', { name: 'Preparar contrato' }));
    expect(await screen.findByText(/7 licença\(s\) · início planejado 01\/01\/2027/)).toBeTruthy();
    expect(chamadasDe(f, 'POST /platform/companies/empresa-sintetica/commercial/contract')[0]?.corpo).toEqual({
      versionId: TABELA.currentVersionId,
      quantity: 7,
      plannedStartDate: '2027-01-01',
      reason: 'nova-contratacao-em-preparacao',
      confirm: true,
    });
  });
});

describe('correções da auditoria do Prompt 04 (E072A-04-01 e 05)', () => {
  const MOTIVOS_ALTERACAO: ReasonGroup[] = [...MOTIVOS, { operation: 'ChangeContract', reasons: [{ code: 'revisao-de-quantidade', description: 'Revisão de quantidade' }] }];

  function comNegociadaEFim(): CompanyCommercial {
    const d = contrato();
    d.commercial.contract!.plannedEndDate = '2027-08-01';
    d.commercial.contract!.conditions = [
      { id: 'cnd00000-0000-4000-8000-000000000001', kind: 'NegotiatedFee', percent: null, amount: '199.99', validFrom: '2027-01-01', validUntil: null, status: 'Registered', phase: 'Future', recordedOn: '2026-12-10', cancelledOn: null, endScheduledOn: null, revision: 1 },
    ];
    return d;
  }

  it('E072A-04-01: sem a permissão de condições, a alteração do contrato não oferece substituir a negociada', async () => {
    const f = criarFetch({ 'GET /platform/companies/empresa-sintetica/commercial/contract': json(comNegociadaEFim()) });
    render(<ContratoDaEmpresa api={createPlataformaApi({ fetchFn: f })} me={eu(['PlatformCommercialRead', 'PlatformContractManage'])} motivos={MOTIVOS_ALTERACAO} tabelas={[TABELA]} slug="empresa-sintetica" />);
    const form = await screen.findByRole('form', { name: 'Alterar contrato preparatório' });
    const revisao = within(form).getByLabelText('Revisão expressa da mensalidade negociada');
    expect(within(revisao).queryByRole('option', { name: 'Substituir a partir do mês seguinte' })).toBeNull();
    expect(within(revisao).getByRole('option', { name: 'Manter o valor negociado' })).toBeTruthy();
  });

  it('E072A-04-01: com as duas permissões, substituir é oferecido', async () => {
    const f = criarFetch({ 'GET /platform/companies/empresa-sintetica/commercial/contract': json(comNegociadaEFim()) });
    render(<ContratoDaEmpresa api={createPlataformaApi({ fetchFn: f })} me={eu(['PlatformCommercialRead', 'PlatformContractManage', 'PlatformDiscountManage'])} motivos={MOTIVOS_ALTERACAO} tabelas={[TABELA]} slug="empresa-sintetica" />);
    const form = await screen.findByRole('form', { name: 'Alterar contrato preparatório' });
    expect(within(within(form).getByLabelText('Revisão expressa da mensalidade negociada')).getByRole('option', { name: 'Substituir a partir do mês seguinte' })).toBeTruthy();
  });

  it('E072A-04-05: a alteração mantém o término planejado por padrão e só o remove por escolha expressa', async () => {
    const f = criarFetch({
      'GET /platform/companies/empresa-sintetica/commercial/contract': json(comNegociadaEFim()),
      'PUT /platform/companies/empresa-sintetica/commercial/contract': json(comNegociadaEFim()),
    });
    render(<ContratoDaEmpresa api={createPlataformaApi({ fetchFn: f })} me={eu(['PlatformCommercialRead', 'PlatformContractManage'])} motivos={MOTIVOS_ALTERACAO} tabelas={[TABELA]} slug="empresa-sintetica" />);
    const u = userEvent.setup();
    const form = await screen.findByRole('form', { name: 'Alterar contrato preparatório' });
    const termino = within(form).getByLabelText(/Término planejado \(atual: 01\/08\/2027\)/);
    expect((termino as HTMLSelectElement).value).toBe('keep');
    await u.selectOptions(within(form).getByLabelText('Revisão expressa da mensalidade negociada'), 'keep');
    await u.selectOptions(within(form).getByLabelText('Motivo'), 'revisao-de-quantidade');
    await u.click(within(form).getByRole('button', { name: 'Salvar alteração' }));
    await screen.findByRole('form', { name: 'Alterar contrato preparatório' });
    const corpo = chamadasDe(f, 'PUT /platform/companies/empresa-sintetica/commercial/contract')[0]?.corpo as Record<string, unknown>;
    expect(corpo.plannedEndDateAction).toBe('keep');
    expect('plannedEndDate' in corpo).toBe(false);

    await u.selectOptions(termino, 'clear');
    await u.selectOptions(within(form).getByLabelText('Motivo'), 'revisao-de-quantidade');
    await u.click(within(form).getByRole('button', { name: 'Salvar alteração' }));
    await screen.findByRole('form', { name: 'Alterar contrato preparatório' });
    expect((chamadasDe(f, 'PUT /platform/companies/empresa-sintetica/commercial/contract')[1]?.corpo as Record<string, unknown>).plannedEndDateAction).toBe('clear');
  });
});

describe('E072A-04-02: restrição da transição comercial no detalhe do operador', () => {
  it('a restrição da transição tem rótulo próprio (só a aprovação expressa a remove)', () => {
    expect(situacaoDaPermissao({ fromRole: true, override: 'Deny', transitionRestricted: true })).toBe('Aguardando aprovação (transição comercial)');
    expect(situacaoDaPermissao({ fromRole: true, override: 'Deny', transitionRestricted: true, individualRestriction: true })).toBe('Retirada individualmente (aprovação comercial pendente)'); // R2, Prompt 09
    expect(situacaoDaPermissao({ fromRole: true, override: 'Deny', transitionRestricted: false })).toBe('Retirada');
    expect(situacaoDaPermissao({ fromRole: true, override: null })).toBe('Herdada do perfil');
  });
});
