import type { PermissionCatalog } from '../api/types';
import { DESCRICAO_DO_PERFIL, PERFIS, perfilExigePermissaoDePerfil, rotuloDoPerfil } from '../usuarios';
import { PermissoesDoPerfil } from './UsoDeUsuarios';

interface Props {
  perfil: string;
  onChange: (perfil: string) => void;
  /** Quem cadastra pode administrar permissões na organização: só então Administrador e Supervisor são oferecidos (o servidor decide de qualquer forma). */
  podeEscolherPerfilAlto: boolean;
  catalogo: PermissionCatalog | null;
  desabilitado?: boolean;
  /** Distingue os grupos de opções quando há mais de um na tela. */
  nome?: string;
}

/** Os quatro perfis aprovados, cada um com descrição objetiva, e a prévia informativa das permissões padrão (o servidor continua sendo a autoridade). */
export function PerfisDoCadastro({ perfil, onChange, podeEscolherPerfilAlto, catalogo, desabilitado = false, nome = 'perfil-do-cadastro' }: Props) {
  return (
    <>
      <fieldset className="perfis-do-cadastro">
        <legend>Perfil</legend>
        {PERFIS.map((p) => {
          const bloqueado = perfilExigePermissaoDePerfil(p) && !podeEscolherPerfilAlto;
          return (
            <label key={p} className="opcao-de-perfil">
              <input type="radio" name={nome} value={p} checked={perfil === p} disabled={bloqueado || desabilitado} onChange={() => onChange(p)} />
              <span>
                <strong>{rotuloDoPerfil(p)}</strong> — {DESCRICAO_DO_PERFIL[p]}
                {bloqueado && <span className="discreto"> (exige autorização para administrar permissões)</span>}
              </span>
            </label>
          );
        })}
      </fieldset>
      <PermissoesDoPerfil catalogo={catalogo} perfil={perfil} />
      <p className="discreto">A prévia é informativa: as permissões efetivas também dependem de restrições e da abrangência, e quem decide é o servidor.</p>
    </>
  );
}
