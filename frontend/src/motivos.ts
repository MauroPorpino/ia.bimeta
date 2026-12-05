/**
 * Motivos PREDEFINIDOS das confirmações sensíveis de usuário (decisão de 05/12/2026, alternativa B): nada de texto livre. O backend (`SensitiveOperation`) é a autoridade e recusa qualquer código fora da lista da operação;
 * aqui ficam só as descrições em português. A lista é fixa (sem módulo administrativo).
 */
export interface MotivoOpcao {
  codigo: string;
  descricao: string;
}

const OUTRO: MotivoOpcao = { codigo: 'outro', descricao: 'Outro motivo' };

export const MOTIVOS = {
  desativar: [
    { codigo: 'saiu-da-empresa', descricao: 'A pessoa saiu da empresa' },
    { codigo: 'afastamento', descricao: 'Afastamento temporário' },
    { codigo: 'solicitacao-do-usuario', descricao: 'Solicitação do próprio usuário' },
    { codigo: 'erro-de-cadastro', descricao: 'Erro de cadastro' },
    OUTRO,
  ],
  perfil: [
    { codigo: 'mudanca-de-funcao', descricao: 'Mudança de função' },
    { codigo: 'reorganizacao', descricao: 'Reorganização da equipe' },
    { codigo: 'correcao-de-cadastro', descricao: 'Correção de cadastro' },
    OUTRO,
  ],
  desvincular: [
    { codigo: 'saiu-da-organizacao', descricao: 'A pessoa saiu da organização' },
    { codigo: 'reorganizacao', descricao: 'Reorganização da equipe' },
    { codigo: 'correcao-de-cadastro', descricao: 'Correção de cadastro' },
    OUTRO,
  ],
  permissao: [
    { codigo: 'necessidade-operacional', descricao: 'Necessidade operacional' },
    { codigo: 'reducao-de-acesso', descricao: 'Redução de acesso' },
    { codigo: 'correcao-de-cadastro', descricao: 'Correção de cadastro' },
    OUTRO,
  ],
  sessoes: [
    { codigo: 'suspeita-de-vazamento', descricao: 'Suspeita de vazamento de acesso' },
    { codigo: 'aparelho-perdido', descricao: 'Aparelho perdido ou roubado' },
    { codigo: 'troca-de-acesso', descricao: 'Troca de acesso' },
    OUTRO,
  ],
  vinculo: [
    { codigo: 'reorganizacao', descricao: 'Reorganização da equipe' },
    { codigo: 'mudanca-de-funcao', descricao: 'Mudança de função' },
    { codigo: 'correcao-de-cadastro', descricao: 'Correção de cadastro' },
    OUTRO,
  ],
} satisfies Record<string, MotivoOpcao[]>;

/** A descrição em português de um código (para exibir o que a trilha guardou). Código desconhecido volta como está. */
export function descricaoDoMotivo(codigo: string): string {
  for (const lista of Object.values(MOTIVOS)) {
    const achado = lista.find((m) => m.codigo === codigo);
    if (achado) {
      return achado.descricao;
    }
  }
  return codigo;
}
