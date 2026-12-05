import { useState } from 'react';
import type { ApiClient } from '../../api/client';
import type { CurrentUser } from '../../api/types';
import { podeGerirMapeamentos } from '../../estrutura';
import { useCarga } from './comuns';
import { Mapeamentos } from './Mapeamentos';
import { Organizacoes } from './Organizacoes';
import { Setores } from './Setores';
import { Unidades } from './Unidades';

interface Props {
  api: ApiClient;
  me: CurrentUser;
  /** A estrutura mudou (criação, edição, ativação ou desativação): o seletor de contexto do topo relê as listas. */
  onEstruturaAlterada?: () => void;
}

type SubArea = 'organizacoes' | 'unidades' | 'setores' | 'mapeamentos';

/** Configurações → Estrutura: organizações, unidades, setores (com abrangência) e, para quem administra o Embedded no tenant, os mapeamentos externos. */
export function Estrutura({ api, me, onEstruturaAlterada }: Props) {
  const [escolhida, setEscolhida] = useState<SubArea>('organizacoes');
  const temMapeamentos = podeGerirMapeamentos(me);
  const subarea: SubArea = escolhida === 'mapeamentos' && !temMapeamentos ? 'organizacoes' : escolhida;
  const todas = useCarga('organizacoes', () => api.listarOrganizacoes());
  const organizacoes = Array.isArray(todas.dados) ? todas.dados : [];

  function alterou() {
    todas.recarregar();
    onEstruturaAlterada?.();
  }

  const abas: Array<{ id: SubArea; rotulo: string }> = [
    { id: 'organizacoes', rotulo: 'Organizações' },
    { id: 'unidades', rotulo: 'Unidades' },
    { id: 'setores', rotulo: 'Setores' },
    ...(temMapeamentos ? [{ id: 'mapeamentos' as const, rotulo: 'Mapeamentos externos' }] : []),
  ];

  return (
    <div className="config-estrutura">
      <nav className="abas-integracoes" aria-label="Estrutura empresarial">
        {abas.map((a) => (
          <button key={a.id} type="button" className="area-aba" aria-current={subarea === a.id ? 'page' : undefined} onClick={() => setEscolhida(a.id)}>
            {a.rotulo}
          </button>
        ))}
      </nav>
      <div className="estrutura-corpo">
        {todas.erro && (
          <p className="erro-campo" role="alert">
            {todas.erro}
          </p>
        )}
        {subarea === 'organizacoes' && <Organizacoes api={api} me={me} onAlterado={alterou} />}
        {subarea === 'unidades' && <Unidades api={api} me={me} organizacoes={organizacoes} onAlterado={alterou} />}
        {subarea === 'setores' && <Setores api={api} me={me} organizacoes={organizacoes} onAlterado={alterou} />}
        {subarea === 'mapeamentos' && temMapeamentos && <Mapeamentos api={api} organizacoes={organizacoes} />}
      </div>
    </div>
  );
}
