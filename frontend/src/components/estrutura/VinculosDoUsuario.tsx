import { useRef, useState } from 'react';
import type { ApiClient } from '../../api/client';
import type { BusinessUnitResponse, CurrentUser, DepartmentResponse, OrganizationSummary, StructureLink, UserDetail } from '../../api/types';
import { mensagemDeErroDeEstrutura, situacaoDaEstrutura } from '../../estrutura';
import { pode } from '../../usuarios';
import { ConfirmarComMotivo } from '../Dialogo';
import { useMotivos } from '../MotivosOficiais';
import { useCarga } from './comuns';

interface Props {
  api: ApiClient;
  me: CurrentUser;
  usuario: UserDetail;
  organizacoes: OrganizationSummary[];
}

/**
 * Unidades e setores do usuário, por organização em que ele tem perfil. Os vínculos RESTRINGEM o acesso (o usuário só opera nessas unidades e setores); não concedem
 * permissão e não consomem licença extra. Sem vínculo numa organização, vale o perfil dela inteiro.
 */
export function VinculosDoUsuario({ api, me, usuario, organizacoes }: Props) {
  const organizacoesDoUsuario = [...new Set(usuario.grants.map((g) => g.organizationId).filter((o): o is string => o !== null))];
  const vinculos = useCarga(`vinculos|${usuario.id}`, () => api.listarVinculosDeEstrutura(usuario.id));
  const [erro, setErro] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const [remocao, setRemocao] = useState<{ vinculo: StructureLink; organizacaoNome: string; amplia: boolean } | null>(null);
  const emAndamento = useRef(false);
  const motivosOficiais = useMotivos();

  if (organizacoesDoUsuario.length === 0) {
    return null;
  }

  async function executar(acao: () => Promise<unknown>, mensagem: string) {
    if (emAndamento.current) {
      return;
    }
    emAndamento.current = true;
    setOcupado(true);
    setErro(null);
    setAviso(null);
    try {
      await acao();
      setAviso(mensagem);
      vinculos.recarregar();
    } catch (falha) {
      setErro(mensagemDeErroDeEstrutura(falha));
      vinculos.recarregar(); // o estado pode ter mudado entre a confirmação e a gravação: reclassifica pela lista atual
    } finally {
      emAndamento.current = false;
      setOcupado(false);
    }
  }

  const lista = Array.isArray(vinculos.dados) ? vinculos.dados : [];

  return (
    <section aria-label="Unidades e setores do usuário">
      <h4>Unidades e setores</h4>
      <p className="discreto">
        Os vínculos com unidades e setores restringem onde o usuário atua: não concedem permissão e não usam licença extra. Sem vínculo, vale o perfil da organização inteira.
      </p>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {aviso && (
        <p className="aviso" role="status">
          {aviso}
        </p>
      )}
      {vinculos.erro && <p className="discreto">Não foi possível carregar os vínculos com unidades e setores.</p>}
      {organizacoesDoUsuario.map((org) => (
        <VinculosDaOrganizacao
          key={org}
          api={api}
          organizacaoId={org}
          nome={organizacoes.find((o) => o.id === org)?.name ?? 'Outra organização'}
          podeGerir={pode(me, 'UserManage', org)}
          vinculos={lista.filter((v) => v.organizationId === org)}
          carregado={vinculos.dados !== null}
          ocupado={ocupado}
          onAdicionar={(unidadeId, setorId) =>
            executar(() => api.criarVinculoDeEstrutura(usuario.id, { organizationId: org, businessUnitId: unidadeId || null, departmentId: setorId || null }), 'Vínculo adicionado.')
          }
          onRemover={async (v) => {
            // H06-UI-09: a classificação é só da interface (o servidor decide pelo estado transacional): remover o ÚLTIMO vínculo da organização AMPLIA o acesso e exige motivo.
            setRemocao({ vinculo: v, organizacaoNome: organizacoes.find((o) => o.id === org)?.name ?? 'a organização', amplia: lista.filter((x) => x.organizationId === org).length <= 1 });
          }}
        />
      ))}
      {remocao && (
        <ConfirmarComMotivo
          titulo={remocao.amplia ? 'Remover o último vínculo (amplia o acesso)' : 'Remover vínculo'}
          texto={
            <p>
              {`Remover o vínculo de ${usuario.displayName} (${usuario.email}) com ${[remocao.vinculo.businessUnitId ? 'a unidade' : null, remocao.vinculo.departmentId ? 'o setor' : null].filter(Boolean).join(' e ')} em ${remocao.organizacaoNome}?`}
            </p>
          }
          alerta={
            remocao.amplia
              ? `Este é o último vínculo restritivo do usuário em ${remocao.organizacaoNome}: sem ele, o usuário passa a atuar em TODA a organização, conforme o perfil. Isto AMPLIA o acesso.`
              : undefined
          }
          motivoObrigatorio={remocao.amplia}
          motivos={remocao.amplia ? (motivosOficiais.de('linkRemoval') ?? undefined) : undefined}
          catalogoIndisponivel={remocao.amplia ? motivosOficiais.indisponivel : null}
          rotuloDeConfirmar="Remover vínculo"
          onConfirmar={(motivo) => {
            const alvo = remocao.vinculo;
            setRemocao(null);
            void executar(() => api.removerVinculoDeEstrutura(usuario.id, alvo.id, motivo), 'Vínculo removido.');
          }}
          onCancelar={() => setRemocao(null)}
        />
      )}
    </section>
  );
}

function VinculosDaOrganizacao({
  api,
  organizacaoId,
  nome,
  podeGerir,
  vinculos,
  carregado,
  ocupado,
  onAdicionar,
  onRemover,
}: {
  api: ApiClient;
  organizacaoId: string;
  nome: string;
  podeGerir: boolean;
  vinculos: StructureLink[];
  carregado: boolean;
  ocupado: boolean;
  onAdicionar: (unidadeId: string, setorId: string) => Promise<void>;
  onRemover: (v: StructureLink) => Promise<void>;
}) {
  const unidades = useCarga(`unidades|${organizacaoId}`, () => api.listarUnidades(organizacaoId, { active: true }));
  const setores = useCarga(`setores|${organizacaoId}`, () => api.listarSetores({ organizationId: organizacaoId, active: true }));
  const [unidadeId, setUnidadeId] = useState('');
  const [setorId, setSetorId] = useState('');
  const todasUnidades: BusinessUnitResponse[] = Array.isArray(unidades.dados) ? unidades.dados : [];
  const todosSetores: DepartmentResponse[] = Array.isArray(setores.dados) ? setores.dados : [];
  const unidadesAtivas = todasUnidades.filter((u) => situacaoDaEstrutura(u).ativa);
  // Com unidade escolhida, os setores dela; sem unidade, os setores diretos na organização.
  const setoresDisponiveis = todosSetores.filter((s) => situacaoDaEstrutura(s).ativa && (unidadeId === '' ? s.businessUnitId === null : s.businessUnitId === unidadeId));
  const nomeDaUnidade = (id: string | null) => todasUnidades.find((u) => u.id === id)?.name ?? 'Unidade';
  const nomeDoSetor = (id: string | null) => todosSetores.find((s) => s.id === id)?.name ?? 'Setor';
  const semEstrutura = unidades.dados !== null && setores.dados !== null && unidadesAtivas.length === 0 && todosSetores.length === 0;
  const podeAdicionar = podeGerir && (unidadeId !== '' || setorId !== '');

  return (
    <div className="vinculos-estrutura" role="group" aria-label={`Unidades e setores em ${nome}`}>
      <strong>{nome}</strong>
      {carregado && vinculos.length === 0 && <p className="discreto">Sem restrição: o usuário atua em toda a organização, conforme o perfil.</p>}
      {vinculos.length > 0 && (
        <ul className="lista-vinculos">
          {vinculos.map((v) => (
            <li key={v.id}>
              <span className="permissao-nome">{[v.businessUnitId ? `Unidade ${nomeDaUnidade(v.businessUnitId)}` : null, v.departmentId ? `Setor ${nomeDoSetor(v.departmentId)}` : null].filter(Boolean).join(' · ')}</span>
              {podeGerir && (
                <button
                  type="button"
                  className="btn btn-pequeno btn-perigo"
                  disabled={ocupado}
                  aria-label={`Remover vínculo ${[v.businessUnitId ? `unidade ${nomeDaUnidade(v.businessUnitId)}` : null, v.departmentId ? `setor ${nomeDoSetor(v.departmentId)}` : null].filter(Boolean).join(' ')} em ${nome}`}
                  onClick={() => void onRemover(v)}
                >
                  Remover
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
      {podeGerir && semEstrutura && <p className="discreto">Esta organização ainda não tem unidades nem setores.</p>}
      {podeGerir && !semEstrutura && (
        <div className="acoes filtros">
          <label>
            Unidade
            <select
              value={unidadeId}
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
            Setor (opcional)
            <select value={setorId} onChange={(e) => setSetorId(e.target.value)}>
              <option value="">Nenhum</option>
              {setoresDisponiveis.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.name}
                </option>
              ))}
            </select>
          </label>
          <button
            type="button"
            className="btn"
            disabled={ocupado || !podeAdicionar}
            aria-label={`Adicionar vínculo em ${nome}`}
            onClick={() => void onAdicionar(unidadeId, setorId).then(() => setSetorId(''))}
          >
            Adicionar vínculo
          </button>
        </div>
      )}
    </div>
  );
}
