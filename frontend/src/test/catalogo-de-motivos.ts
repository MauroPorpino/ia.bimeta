import type { CatalogoDeMotivos } from '../motivos';
import { json } from './helpers';

/**
 * Fixture de TESTE do catálogo oficial devolvido por `GET /users/sensitive-reasons` (espelha a forma do servidor, com os códigos do `SensitiveOperation`). Não é fonte normativa: a interface só a recebe pela API;
 * a correspondência com o backend é provada pelo teste de integração (`MotivosDeAuditoriaEDeCatalogoApiTests`).
 */
const D = {
  'saiu-da-empresa': 'A pessoa saiu da empresa',
  afastamento: 'Afastamento temporário',
  'solicitacao-do-usuario': 'Solicitação do próprio usuário',
  'erro-de-cadastro': 'Erro de cadastro',
  'mudanca-de-funcao': 'Mudança de função',
  reorganizacao: 'Reorganização da equipe',
  'correcao-de-cadastro': 'Correção de cadastro',
  'saiu-da-organizacao': 'A pessoa saiu da organização',
  'necessidade-operacional': 'Necessidade operacional',
  'reducao-de-acesso': 'Redução de acesso',
  'suspeita-de-vazamento': 'Suspeita de vazamento de acesso',
  'aparelho-perdido': 'Aparelho perdido ou roubado',
  'troca-de-acesso': 'Troca de acesso',
  outro: 'Outro motivo',
} as const;

const op = (kind: string, codigos: Array<keyof typeof D>) => ({ kind, reasons: codigos.map((code) => ({ code, description: D[code] })) });

export const CATALOGO_DE_MOTIVOS: CatalogoDeMotivos = {
  operations: [
    op('deactivate', ['saiu-da-empresa', 'afastamento', 'solicitacao-do-usuario', 'erro-de-cadastro', 'outro']),
    op('roleChange', ['mudanca-de-funcao', 'reorganizacao', 'correcao-de-cadastro', 'outro']),
    op('roleRevoke', ['saiu-da-organizacao', 'reorganizacao', 'correcao-de-cadastro', 'outro']),
    op('permission', ['necessidade-operacional', 'reducao-de-acesso', 'correcao-de-cadastro', 'outro']),
    op('sessions', ['suspeita-de-vazamento', 'aparelho-perdido', 'troca-de-acesso', 'outro']),
    op('linkRemoval', ['reorganizacao', 'mudanca-de-funcao', 'correcao-de-cadastro', 'outro']),
  ],
};

/** A rota simulada do catálogo, para juntar às rotas dos testes de tela. */
export const ROTA_DO_CATALOGO_DE_MOTIVOS = { 'GET /users/sensitive-reasons': json(CATALOGO_DE_MOTIVOS) };
