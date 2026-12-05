import { useState } from 'react';
import type { ApiClient } from '../api/client';
import type { CurrentUser } from '../api/types';
import { podeVerEstrutura } from '../estrutura';
import { podeVerIa } from '../ia';
import { podeVerUsuarios } from '../usuarios';
import { Estrutura } from './estrutura/Estrutura';
import { IaProvedores } from './IaProvedores';
import { UsuariosConfig } from './UsuariosConfig';

interface Props {
  api: ApiClient;
  me: CurrentUser;
  /** A área está escondida (a pessoa está em outra): continua montada para não perder o que estava aberto. */
  oculto?: boolean;
  /** A estrutura empresarial mudou: o seletor de contexto do topo relê as listas. */
  onEstruturaAlterada?: () => void;
}

type Secao = 'usuarios' | 'estrutura' | 'ia';

/** A área "Configurações": "Usuários" (só com a permissão UserRead), "Estrutura" (organizações, unidades e setores) e "Inteligência artificial" (só com a permissão de consultar a configuração de IA). Outras entram aqui como novas abas. */
export function Configuracoes({ api, me, oculto = false, onEstruturaAlterada }: Props) {
  const disponiveis: Secao[] = [...(podeVerUsuarios(me) ? (['usuarios'] as const) : []), ...(podeVerEstrutura(me) ? (['estrutura'] as const) : []), ...(podeVerIa(me) ? (['ia'] as const) : [])];
  const [escolhida, setEscolhida] = useState<Secao>(disponiveis[0] ?? 'usuarios');
  const secao: Secao = disponiveis.includes(escolhida) ? escolhida : (disponiveis[0] ?? escolhida);
  const rotulos: Record<Secao, string> = { usuarios: 'Usuários', estrutura: 'Estrutura', ia: 'Inteligência artificial' };

  return (
    <main className="integracoes" hidden={oculto}>
      <nav className="abas-integracoes" aria-label="Seções de configurações">
        {disponiveis.map((s) => (
          <button key={s} type="button" className="area-aba" aria-current={secao === s ? 'page' : undefined} onClick={() => setEscolhida(s)}>
            {rotulos[s]}
          </button>
        ))}
      </nav>
      <div className="integracoes-aba">
        {secao === 'usuarios' && disponiveis.includes('usuarios') && <UsuariosConfig api={api} me={me} />}
        {secao === 'estrutura' && disponiveis.includes('estrutura') && <Estrutura api={api} me={me} onEstruturaAlterada={onEstruturaAlterada} />}
        {secao === 'ia' && disponiveis.includes('ia') && <IaProvedores api={api} me={me} />}
      </div>
    </main>
  );
}
