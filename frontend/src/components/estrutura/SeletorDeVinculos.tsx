import { useEffect, useState } from 'react';
import type { ApiClient } from '../../api/client';
import type { StructureLinkInput } from '../../api/types';

/** O vínculo escolhido com o rótulo legível (só para exibir na confirmação; nunca é enviado). */
export type VinculoEscolhido = StructureLinkInput & { rotulo?: string };
import { situacaoDaEstrutura } from '../../estrutura';
import { useCarga } from './comuns';

interface Props {
  api: ApiClient;
  /** A organização da operação: as listas são sempre dela (trocar a organização descarta as respostas e as escolhas anteriores). */
  organizacaoId: string;
  nomeDaOrganizacao: string;
  /** Verdadeiro quando quem opera tem abrangência parcial na organização: pelo menos um vínculo é obrigatório, para a operação não ampliar a autoridade. */
  obrigatorio: boolean;
  valor: VinculoEscolhido[];
  onChange: (vinculos: VinculoEscolhido[]) => void;
  desabilitado?: boolean;
  /** HOM-071-01: quem opera. Com vínculo obrigatório, a pré-seleção vem dos vínculos OFICIAIS dessa pessoa (servidor), nunca de uma dedução pelas listas de estrutura. */
  operadorId?: string;
}

/**
 * Escolha dos vínculos (unidade e/ou setor) que acompanham uma admissão ou associação. As opções vêm do servidor, que já limita a leitura da estrutura à abrangência de quem opera.
 * Vínculos RESTRINGEM o acesso; não concedem permissão. Ausência de vínculo significa a organização INTEIRA (e, para quem é restrito, não é uma alternativa válida).
 * Setor direto na organização não exige unidade; setor de unidade exige a unidade escolhida.
 */
export function SeletorDeVinculos({ api, organizacaoId, nomeDaOrganizacao, obrigatorio, valor, onChange, desabilitado = false, operadorId }: Props) {
  const unidades = useCarga(`sel-unidades|${organizacaoId}`, () => api.listarUnidades(organizacaoId, { active: true }));
  const setores = useCarga(`sel-setores|${organizacaoId}`, () => api.listarSetores({ organizationId: organizacaoId, active: true }));
  const meuId = obrigatorio ? operadorId : undefined;
  const meus = useCarga(`sel-meus|${meuId ?? ''}|${organizacaoId}`, () => (meuId ? api.listarVinculosDeEstrutura(meuId) : Promise.resolve([])));
  const [unidadeId, setUnidadeId] = useState('');
  const [setorId, setSetorId] = useState('');

  const todasUnidades = Array.isArray(unidades.dados) ? unidades.dados : [];
  const todosSetores = Array.isArray(setores.dados) ? setores.dados : [];
  const unidadesAtivas = todasUnidades.filter((u) => situacaoDaEstrutura(u).ativa);
  const setoresAtivos = todosSetores.filter((s) => situacaoDaEstrutura(s).ativa);
  const setoresDisponiveis = setoresAtivos.filter((s) => (unidadeId === '' ? s.businessUnitId === null : s.businessUnitId === unidadeId));
  const carregado = unidades.dados !== null && setores.dados !== null;
  const nomeDaUnidade = (id?: string | null) => todasUnidades.find((u) => u.id === id)?.name ?? 'Unidade';
  const nomeDoSetor = (id?: string | null) => todosSetores.find((s) => s.id === id)?.name ?? 'Setor';

  // HOM-071-01: pré-seleção só quando é inequívoca e oficial: quem opera é restrito, ainda não escolheu nada e tem UM único vínculo nesta organização (lido do servidor),
  // ainda ativo nas listas. Esse vínculo é copiado como está (unidade E setor): quem é restrito a um setor nunca recebe a unidade inteira. Sem a leitura, nada é pré-selecionado.
  const meusNaOrganizacao = (Array.isArray(meus.dados) ? meus.dados : []).filter((v) => v.organizationId === organizacaoId);
  useEffect(() => {
    if (!obrigatorio || !carregado || meus.dados === null || valor.length > 0 || meusNaOrganizacao.length !== 1) {
      return;
    }
    const meu = meusNaOrganizacao[0]!;
    const unidadeOk = meu.businessUnitId === null || unidadesAtivas.some((u) => u.id === meu.businessUnitId);
    const setorOk = meu.departmentId === null || setoresAtivos.some((s) => s.id === meu.departmentId);
    if ((meu.businessUnitId === null && meu.departmentId === null) || !unidadeOk || !setorOk) {
      return;
    }
    const rotulo = [meu.businessUnitId ? `Unidade ${nomeDaUnidade(meu.businessUnitId)}` : null, meu.departmentId ? `Setor ${nomeDoSetor(meu.departmentId)}` : null].filter(Boolean).join(' · ');
    onChange([{ businessUnitId: meu.businessUnitId, departmentId: meu.departmentId, rotulo }]);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [obrigatorio, carregado, meus.dados, organizacaoId]);

  const jaEscolhido = (u: string, s: string) => valor.some((v) => (v.businessUnitId ?? '') === u && (v.departmentId ?? '') === s);
  const podeAdicionar = !desabilitado && (unidadeId !== '' || setorId !== '') && !jaEscolhido(unidadeId, setorId);

  function adicionar() {
    const rotulo = [unidadeId === '' ? null : `Unidade ${nomeDaUnidade(unidadeId)}`, setorId === '' ? null : `Setor ${nomeDoSetor(setorId)}`].filter(Boolean).join(' · ');
    onChange([...valor, { businessUnitId: unidadeId === '' ? null : unidadeId, departmentId: setorId === '' ? null : setorId, rotulo }]);
    setUnidadeId('');
    setSetorId('');
  }

  const semEstrutura = carregado && unidadesAtivas.length === 0 && setoresAtivos.length === 0;

  return (
    <fieldset className="vinculos-estrutura">
      <legend>
        Unidades e setores em {nomeDaOrganizacao} {obrigatorio ? '(obrigatório)' : '(opcional)'}
      </legend>
      <p className="discreto">
        {obrigatorio
          ? `Sua abrangência em ${nomeDaOrganizacao} é parcial: para não ampliar o acesso além do seu, escolha ao menos uma unidade ou um setor. Sem vínculo, o usuário atuaria na organização inteira, o que você não pode conceder.`
          : 'Vínculos restringem onde o usuário atua; não concedem permissão. Sem vínculo, vale o perfil da organização inteira.'}
      </p>
      {(unidades.erro || setores.erro) && (
        <p className={obrigatorio ? 'erro-campo' : 'discreto'} role={obrigatorio ? 'alert' : undefined}>
          Não foi possível carregar as unidades e os setores desta organização.
        </p>
      )}
      {valor.length > 0 && (
        <ul className="lista-vinculos" aria-label="Vínculos escolhidos">
          {valor.map((v) => (
            <li key={`${v.businessUnitId ?? ''}|${v.departmentId ?? ''}`}>
              <span className="permissao-nome">{[v.businessUnitId ? `Unidade ${nomeDaUnidade(v.businessUnitId)}` : null, v.departmentId ? `Setor ${nomeDoSetor(v.departmentId)}` : null].filter(Boolean).join(' · ')}</span>
              <button type="button" className="btn btn-pequeno" disabled={desabilitado} aria-label={`Remover vínculo ${[v.businessUnitId ? `unidade ${nomeDaUnidade(v.businessUnitId)}` : null, v.departmentId ? `setor ${nomeDoSetor(v.departmentId)}` : null].filter(Boolean).join(' ')}`} onClick={() => onChange(valor.filter((x) => x !== v))}>
                Remover
              </button>
            </li>
          ))}
        </ul>
      )}
      {obrigatorio && valor.length === 0 && carregado && !semEstrutura && (
        <p className="erro-campo" role="alert">
          Escolha ao menos um vínculo para continuar.
        </p>
      )}
      {obrigatorio && semEstrutura && (
        <p className="erro-campo" role="alert">
          Não há unidade nem setor disponível para você nesta organização; o cadastro não pode ser concluído.
        </p>
      )}
      {!semEstrutura && (
        <div className="acoes filtros">
          <label>
            Unidade
            <select
              value={unidadeId}
              disabled={desabilitado}
              onChange={(e) => {
                setUnidadeId(e.target.value);
                setSetorId('');
              }}
            >
              <option value="">Nenhuma</option>
              {unidadesAtivas.map((u) => (
                <option key={u.id} value={u.id}>
                  {u.name}
                </option>
              ))}
            </select>
          </label>
          <label>
            Setor
            <select value={setorId} disabled={desabilitado} onChange={(e) => setSetorId(e.target.value)}>
              <option value="">Nenhum</option>
              {setoresDisponiveis.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.name}
                </option>
              ))}
            </select>
          </label>
          <button type="button" className="btn" disabled={!podeAdicionar} onClick={adicionar}>
            Adicionar vínculo
          </button>
        </div>
      )}
    </fieldset>
  );
}

/** Verdadeiro quando o administrador logado tem abrangência parcial na organização (vem de /auth/me; só orienta: o servidor decide). */
export function abrangenciaParcial(restritas: readonly string[] | undefined, organizacaoId: string): boolean {
  return (restritas ?? []).includes(organizacaoId);
}
