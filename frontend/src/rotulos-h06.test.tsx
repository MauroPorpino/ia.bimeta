import { describe, expect, it } from 'vitest';
import type { BusinessUnitResponse, DepartmentResponse, OrganizationResponse } from './api/types';
import { rotuloDoContexto, type EstruturaDoContexto } from './contexto-empresarial';
import { traduzirValorDoHistorico } from './components/estrutura/comuns';
import { MOTIVO_DE_BLOQUEIO, nomeHierarquicoDoMapeamento } from './components/estrutura/Mapeamentos';

const ORG = 'aaaaaaaa-0000-4000-8000-00000000000a';
const UNI = 'bbbbbbbb-0000-4000-8000-00000000000b';
const SET_UNI = 'cccccccc-0000-4000-8000-00000000000c';
const SET_DIR = 'dddddddd-0000-4000-8000-00000000000d';

const estrutura = {
  organizacoes: [{ id: ORG, name: 'Alfa Laboratórios' } as OrganizationResponse],
  unidades: [{ id: UNI, organizationId: ORG, name: 'Filial Norte' } as BusinessUnitResponse],
  setores: [
    { id: SET_UNI, organizationId: ORG, businessUnitId: UNI, name: 'Coleta' } as DepartmentResponse,
    { id: SET_DIR, organizationId: ORG, businessUnitId: null, name: 'Central de Resultados' } as DepartmentResponse,
  ],
} as EstruturaDoContexto;

describe('H06-UI-02: identificação completa do contexto empresarial', () => {
  it('organização inteira, unidade, setor da unidade e setor direto, sem inventar unidade intermediária', () => {
    expect(rotuloDoContexto({ modo: 'consolidada', organizationId: null, businessUnitId: null, departmentId: null }, estrutura)).toBe('Visão consolidada');
    expect(rotuloDoContexto({ modo: 'organizacao', organizationId: ORG, businessUnitId: null, departmentId: null }, estrutura)).toBe('Alfa Laboratórios — Toda a organização');
    expect(rotuloDoContexto({ modo: 'unidade', organizationId: ORG, businessUnitId: UNI, departmentId: null }, estrutura)).toBe('Alfa Laboratórios — Filial Norte');
    expect(rotuloDoContexto({ modo: 'setor', organizationId: ORG, businessUnitId: UNI, departmentId: SET_UNI }, estrutura)).toBe('Alfa Laboratórios — Filial Norte — Coleta');
    expect(rotuloDoContexto({ modo: 'setor', organizationId: ORG, businessUnitId: null, departmentId: SET_DIR }, estrutura)).toBe('Alfa Laboratórios — Central de Resultados');
  });

  it('quem tem abrangência parcial na organização vê "Minha abrangência", nunca "Toda a organização"', () => {
    const rotulo = rotuloDoContexto({ modo: 'organizacao', organizationId: ORG, businessUnitId: null, departmentId: null }, estrutura, new Set([ORG]));
    expect(rotulo).toBe('Alfa Laboratórios — Minha abrangência');
    expect(rotulo).not.toMatch(/Toda a organização/);
  });
});

describe('H06-UI-07: histórico administrativo legível', () => {
  it('traduz valores técnicos, troca ids por nomes e nunca expõe UUID de estrutura desconhecida', () => {
    const nomes = new Map([[UNI, 'Filial Norte']]);
    const texto = traduzirValorDoHistorico(`Selected: org:${ORG}, unit:${UNI}`, nomes);
    expect(texto).toBe('organizações e unidades selecionadas: organização não identificada, unidade Filial Norte');
    expect(texto).not.toMatch(/[0-9a-f]{8}-/);
    expect(traduzirValorDoHistorico('Own', nomes)).toBe('somente a organização responsável');
    expect(traduzirValorDoHistorico('AllTenant', nomes)).toBe('todas as organizações da empresa');
  });

  it('campos vazios no fim do registro técnico não viram barras soltas', () => {
    expect(traduzirValorDoHistorico('Suporte Alfa-Beta (R01) | | |', new Map())).toBe('Suporte Alfa-Beta (R01)');
  });
});

describe('H06-UI-06: mapeamentos com a hierarquia do destino e o bloqueio em português', () => {
  it('nomeia unidade e setor com a organização e a unidade que os contêm', () => {
    const base = { organizationId: '', businessUnitId: null as string | null, departmentId: null as string | null };
    expect(nomeHierarquicoDoMapeamento({ ...base, kind: 'BusinessUnit', businessUnitId: UNI }, estrutura.organizacoes, estrutura.unidades, estrutura.setores)).toBe('Alfa Laboratórios — Filial Norte');
    expect(nomeHierarquicoDoMapeamento({ ...base, kind: 'Department', departmentId: SET_UNI }, estrutura.organizacoes, estrutura.unidades, estrutura.setores)).toBe('Alfa Laboratórios — Filial Norte — Coleta');
    expect(nomeHierarquicoDoMapeamento({ ...base, kind: 'Department', departmentId: SET_DIR }, estrutura.organizacoes, estrutura.unidades, estrutura.setores)).toBe('Alfa Laboratórios — Central de Resultados');
  });

  it('traduz os códigos técnicos de bloqueio', () => {
    expect(MOTIVO_DE_BLOQUEIO['business-unit']).toBe('unidade inativa');
    expect(MOTIVO_DE_BLOQUEIO.organization).toBe('organização inativa');
  });
});
