/**
 * Motivos PREDEFINIDOS das confirmações sensíveis de usuário (decisão de 05/12/2026, alternativa B): nada de texto livre.
 * 07.1 B3 (complementação): o BACKEND é a fonte única — códigos, descrições e a associação entre motivo e operação vêm de `GET /users/sensitive-reasons`
 * (`SensitiveOperation`). Este arquivo NÃO mantém lista de motivos: só os tipos e as funções que leem o catálogo recebido. Sem o catálogo, nenhuma operação que exija motivo é oferecida.
 */
export interface MotivoOpcao {
  codigo: string;
  descricao: string;
}

/** A forma do catálogo oficial devolvido pelo servidor. */
export interface CatalogoDeMotivos {
  operations: Array<{ kind: string; reasons: Array<{ code: string; description: string }> }>;
}

/** As operações sensíveis do catálogo (os nomes são os `kind` do servidor). */
export type OperacaoSensivel = 'deactivate' | 'roleChange' | 'roleRevoke' | 'permission' | 'sessions' | 'linkRemoval';

export const MENSAGEM_DE_CATALOGO_INDISPONIVEL =
  'Não foi possível carregar a lista oficial de motivos. A operação fica indisponível até o catálogo ser carregado; tente novamente.';

/** Os motivos de uma operação, na ordem do servidor; nulo se o catálogo não está disponível ou não traz a operação (nunca uma lista de reserva). */
export function motivosDa(catalogo: CatalogoDeMotivos | null, operacao: OperacaoSensivel): MotivoOpcao[] | null {
  const achada = catalogo?.operations.find((o) => o.kind === operacao);
  return achada ? achada.reasons.map((r) => ({ codigo: r.code, descricao: r.description })) : null;
}
