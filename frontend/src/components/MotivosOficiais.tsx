import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import type { ApiClient } from '../api/client';
import { MENSAGEM_DE_CATALOGO_INDISPONIVEL, motivosDa, type CatalogoDeMotivos, type MotivoOpcao, type OperacaoSensivel } from '../motivos';

interface Valor {
  /** O catálogo oficial do servidor; nulo enquanto carrega ou se falhou. */
  catalogo: CatalogoDeMotivos | null;
  /** A mensagem de indisponibilidade; nula quando carregado (ou ainda carregando). */
  indisponivel: string | null;
  carregando: boolean;
  recarregar: () => void;
  /** Os motivos da operação, ou nulo se o catálogo não está disponível (nunca lista de reserva). */
  de: (operacao: OperacaoSensivel) => MotivoOpcao[] | null;
}

const SEM_PROVEDOR: Valor = { catalogo: null, indisponivel: MENSAGEM_DE_CATALOGO_INDISPONIVEL, carregando: false, recarregar: () => undefined, de: () => null };

const Contexto = createContext<Valor>(SEM_PROVEDOR);

/** O catálogo oficial de motivos (fora do provedor, indisponível: nenhuma operação que exija motivo é oferecida). */
export function useMotivos(): Valor {
  return useContext(Contexto);
}

/**
 * Carrega UMA vez o catálogo oficial de motivos (`GET /users/sensitive-reasons`) e o oferece às telas de usuário. A consulta não autoriza operação nenhuma (o servidor autoriza cada uma). Falha de carga = indisponível, com opção de recarregar;
 * a resposta de uma carga antiga nunca sobrescreve a de uma mais nova.
 */
export function ProvedorDeMotivos({ api, children }: { api: ApiClient; children: ReactNode }) {
  const [estado, setEstado] = useState<{ catalogo: CatalogoDeMotivos | null; erro: boolean; carregando: boolean }>({ catalogo: null, erro: false, carregando: true });
  const [recarga, setRecarga] = useState(0);

  useEffect(() => {
    let vivo = true;
    setEstado((e) => ({ ...e, carregando: true }));
    api
      .catalogoDeMotivos()
      .then((lido) => {
        if (vivo) {
          const valido = lido && Array.isArray(lido.operations) ? lido : null;
          setEstado({ catalogo: valido, erro: valido === null, carregando: false });
        }
      })
      .catch(() => {
        if (vivo) {
          setEstado({ catalogo: null, erro: true, carregando: false });
        }
      });
    return () => {
      vivo = false;
    };
  }, [api, recarga]);

  const valor: Valor = {
    catalogo: estado.catalogo,
    indisponivel: estado.catalogo === null && !estado.carregando ? MENSAGEM_DE_CATALOGO_INDISPONIVEL : null,
    carregando: estado.carregando,
    recarregar: () => setRecarga((r) => r + 1),
    de: (operacao) => motivosDa(estado.catalogo, operacao),
  };
  return <Contexto.Provider value={valor}>{children}</Contexto.Provider>;
}
