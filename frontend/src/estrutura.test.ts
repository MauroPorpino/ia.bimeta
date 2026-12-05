import { describe, expect, it } from 'vitest';
import { ApiError } from './api/client';
import type { PermissionCatalog } from './api/types';
import { mensagemDeErroDeEstrutura, motivoValido, opcional, podeAbrangerTodaAEmpresa, podeGerirMapeamentos, podeVerEstrutura, situacaoDaEstrutura } from './estrutura';
import { completarCatalogo } from './usuarios';
import { ADMINISTRADOR } from './test/helpers';

const eu = (permissoes: Array<[string, string | null]>) => ({ ...ADMINISTRADOR, permissions: permissoes.map(([permission, organizationId]) => ({ permission, organizationId })) });

describe('estrutura: regras de interface', () => {
  it('o motivo vale com 1 a 400 caracteres depois de aparado', () => {
    expect(motivoValido('')).toBe(false);
    expect(motivoValido('   ')).toBe(false);
    expect(motivoValido('a')).toBe(true);
    expect(motivoValido('a'.repeat(400))).toBe(true);
    expect(motivoValido('a'.repeat(401))).toBe(false);
    expect(motivoValido(` ${'a'.repeat(400)} `)).toBe(true);
  });

  it('distingue a situação cadastral da operacional', () => {
    expect(situacaoDaEstrutura({ isActive: true, isOperational: true })).toMatchObject({ rotulo: 'Ativa', bloqueada: false });
    expect(situacaoDaEstrutura({ isActive: true, isOperational: false })).toMatchObject({ rotulo: 'Ativa', bloqueada: true });
    expect(situacaoDaEstrutura({ isActive: false, isOperational: false })).toMatchObject({ rotulo: 'Inativa', bloqueada: false });
    expect(situacaoDaEstrutura({})).toMatchObject({ rotulo: 'Ativa', bloqueada: false });
  });

  it('campos opcionais vazios viram nulo', () => {
    expect(opcional('  ')).toBeNull();
    expect(opcional(' x ')).toBe('x');
  });

  it('permissões: leitura em qualquer escopo; tenant só no escopo do tenant', () => {
    expect(podeVerEstrutura(eu([['StructureRead', 'org']]))).toBe(true);
    expect(podeVerEstrutura(eu([['OrganizationRead', null]]))).toBe(true);
    expect(podeVerEstrutura(eu([['UserRead', null]]))).toBe(false);
    expect(podeGerirMapeamentos(eu([['EmbedManage', 'org']]))).toBe(false);
    expect(podeGerirMapeamentos(eu([['EmbedManage', null]]))).toBe(true);
    expect(podeAbrangerTodaAEmpresa(eu([['StructureManage', 'org']]))).toBe(false);
    expect(podeAbrangerTodaAEmpresa(eu([['StructureManage', null]]))).toBe(true);
  });

  it('mostra o detalhe do servidor, com os 409 conhecidos explicados', () => {
    expect(mensagemDeErroDeEstrutura(new ApiError(400, 'Dados inválidos', 'Nome obrigatório.'))).toBe('Nome obrigatório.');
    expect(mensagemDeErroDeEstrutura(new ApiError(409, 'Conflito', null, 'last-active-organization'))).toMatch(/última organização ativa/);
    expect(mensagemDeErroDeEstrutura(new ApiError(409, 'Conflito', 'Código já mapeado.', 'structure-mapping-conflict'))).toBe('Código já mapeado.');
  });

  it('o catálogo recebe o rótulo de StructureStatusManage quando o servidor ainda não o traz, sem sobrescrever o do servidor', () => {
    const base: PermissionCatalog = { permissions: [{ permission: 'UserRead', group: 'Usuários', label: 'Ver usuários', tenantOnly: false }], roles: [] };
    const completo = completarCatalogo(base);
    expect(completo.permissions.find((p) => p.permission === 'StructureStatusManage')?.label).toBe('Ativar e desativar organizações, unidades e setores');

    const doServidor: PermissionCatalog = { ...base, permissions: [...base.permissions, { permission: 'StructureStatusManage', group: 'Organizações', label: 'Rótulo do servidor', tenantOnly: false }] };
    expect(completarCatalogo(doServidor)).toBe(doServidor);
  });
});
