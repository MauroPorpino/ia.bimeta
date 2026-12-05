import { useEffect, useState } from 'react';
import type { ApiClient } from '../../api/client';
import type { BusinessUnitResponse, CoverageTarget, CurrentUser, DepartmentCoverage, DepartmentRequest, DepartmentResponse, OrganizationResponse } from '../../api/types';
import {
  ABRANGENCIAS,
  ROTULO_ABRANGENCIA,
  TEXTO_DE_AJUDA_DO_COMPARTILHAMENTO,
  mensagemDeErroDeEstrutura,
  opcional,
  podeAbrangerTodaAEmpresa,
  podeGerirEstrutura,
  podeMudarSituacao,
  situacaoDaEstrutura,
} from '../../estrutura';
import { Dialogo } from '../Dialogo';
import { BarraDeFiltros, DialogoDeHistorico, DialogoDeSituacao, EtiquetasDeSituacao, FormularioEmDialogo, SEM_FILTRO, filtroParaApi, useCarga, type FiltrosDaLista } from './comuns';

interface Props {
  api: ApiClient;
  me: CurrentUser;
  organizacoes: OrganizationResponse[];
  onAlterado: () => void;
}

type DialogoAberto =
  | { tipo: 'form'; editando: DepartmentResponse | null }
  | { tipo: 'situacao'; setor: DepartmentResponse }
  | { tipo: 'historico'; setor: DepartmentResponse }
  | { tipo: 'abrangencia'; setor: DepartmentResponse };

const DIRETOS = '__diretos';

/** Configurações → Estrutura → Setores: dentro de uma unidade ou direto na organização, com abrangência (compartilhamento) configurável. */
export function Setores({ api, me, organizacoes, onAlterado }: Props) {
  const [escolhida, setEscolhida] = useState('');
  const organizacaoId = organizacoes.some((o) => o.id === escolhida) ? escolhida : (organizacoes[0]?.id ?? '');
  const [unidadeFiltro, setUnidadeFiltro] = useState('');
  const [filtros, setFiltros] = useState<FiltrosDaLista>(SEM_FILTRO);
  const [dialogo, setDialogo] = useState<DialogoAberto | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);

  const unidades = useCarga(`unidades|${organizacaoId}`, () => (organizacaoId === '' ? Promise.resolve([] as BusinessUnitResponse[]) : api.listarUnidades(organizacaoId)));
  const unidadesDaOrganizacao = unidades.dados ?? [];
  const unidadeValida = unidadeFiltro === DIRETOS || unidadesDaOrganizacao.some((u) => u.id === unidadeFiltro) ? unidadeFiltro : '';

  const { dados, erro, recarregar } = useCarga(`${organizacaoId}|${unidadeValida}|${filtros.busca}|${filtros.situacao}`, () =>
    organizacaoId === ''
      ? Promise.resolve([] as DepartmentResponse[])
      : api.listarSetores({
          organizationId: organizacaoId,
          businessUnitId: unidadeValida !== '' && unidadeValida !== DIRETOS ? unidadeValida : undefined,
          directOnly: unidadeValida === DIRETOS,
          search: filtros.busca,
          active: filtroParaApi(filtros.situacao),
        }),
  );

  function alterou() {
    recarregar();
    onAlterado();
  }

  const nomeDaUnidade = new Map(unidadesDaOrganizacao.map((u) => [u.id, u.name]));
  const podeGerir = organizacaoId !== '' && podeGerirEstrutura(me, organizacaoId);

  return (
    <section className="estrutura-lista" aria-label="Setores">
      <h2>Setores</h2>
      <p className="discreto">Um setor pertence a uma unidade ou fica direto na organização (sem unidade). Setores são opcionais.</p>
      <div className="acoes">
        {podeGerir && (
          <button type="button" className="btn btn-primario" onClick={() => setDialogo({ tipo: 'form', editando: null })}>
            Novo setor
          </button>
        )}
      </div>
      <BarraDeFiltros rotuloDaBusca="Buscar setor" valor={filtros} onAplicar={setFiltros}>
        {organizacoes.length > 1 && (
          <label>
            Organização
            <select value={organizacaoId} onChange={(e) => setEscolhida(e.target.value)}>
              {organizacoes.map((o) => (
                <option key={o.id} value={o.id}>
                  {o.name}
                </option>
              ))}
            </select>
          </label>
        )}
        <label>
          Local
          <select value={unidadeValida} onChange={(e) => setUnidadeFiltro(e.target.value)}>
            <option value="">Todos</option>
            <option value={DIRETOS}>Direto na organização</option>
            {unidadesDaOrganizacao.map((u) => (
              <option key={u.id} value={u.id}>
                Unidade {u.name}
              </option>
            ))}
          </select>
        </label>
      </BarraDeFiltros>

      {aviso && (
        <p className="aviso" role="status">
          {aviso}
        </p>
      )}
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {dados === null && !erro && <p className="discreto">Carregando...</p>}
      {dados?.length === 0 && <p className="discreto">Nenhum setor encontrado.</p>}
      {dados && dados.length > 0 && (
        <ul className="lista-estrutura">
          {dados.map((s) => {
            const ativa = situacaoDaEstrutura(s).ativa;
            return (
              <li key={s.id}>
                <div className="estrutura-titulo">
                  <strong>{s.name}</strong>
                  <span className="etiqueta">{s.businessUnitId ? `Unidade ${nomeDaUnidade.get(s.businessUnitId) ?? ''}`.trim() : 'Direto na organização'}</span>
                  <EtiquetasDeSituacao estrutura={s} compartilhado={s.coverage !== 'Own'} />
                </div>
                {s.description && <div className="discreto">{s.description}</div>}
                <div className="discreto">
                  Abrangência: {ROTULO_ABRANGENCIA[s.coverage] ?? s.coverage}
                  {s.coverage === 'Selected' && ` (${s.covered?.length ?? 0} selecionada${(s.covered?.length ?? 0) === 1 ? '' : 's'})`}
                </div>
                <div className="acoes">
                  {podeGerirEstrutura(me, s.organizationId) && (
                    <>
                      <button type="button" className="btn btn-pequeno" aria-label={`Editar ${s.name}`} onClick={() => setDialogo({ tipo: 'form', editando: s })}>
                        Editar
                      </button>
                      <button type="button" className="btn btn-pequeno" aria-label={`Abrangência de ${s.name}`} onClick={() => setDialogo({ tipo: 'abrangencia', setor: s })}>
                        Abrangência
                      </button>
                    </>
                  )}
                  {podeMudarSituacao(me, s.organizationId) && (
                    <button type="button" className={ativa ? 'btn btn-pequeno btn-perigo' : 'btn btn-pequeno'} aria-label={`${ativa ? 'Desativar' : 'Reativar'} ${s.name}`} onClick={() => setDialogo({ tipo: 'situacao', setor: s })}>
                      {ativa ? 'Desativar' : 'Reativar'}
                    </button>
                  )}
                  <button type="button" className="btn btn-pequeno" aria-label={`Histórico de ${s.name}`} onClick={() => setDialogo({ tipo: 'historico', setor: s })}>
                    Histórico
                  </button>
                </div>
              </li>
            );
          })}
        </ul>
      )}

      {dialogo?.tipo === 'form' && (
        <FormularioDoSetor
          editando={dialogo.editando}
          unidades={unidadesDaOrganizacao.filter((u) => situacaoDaEstrutura(u).ativa)}
          localInicial={unidadeValida !== '' && unidadeValida !== DIRETOS ? unidadeValida : ''}
          onCancelar={() => setDialogo(null)}
          onSalvar={async (pedido, unidadeId) => {
            if (dialogo.editando) {
              await api.editarSetor(dialogo.editando.id, pedido);
            } else if (unidadeId === '') {
              await api.criarSetorNaOrganizacao(organizacaoId, pedido);
            } else {
              await api.criarSetorNaUnidade(unidadeId, pedido);
            }
            setDialogo(null);
            setAviso(dialogo.editando ? 'Setor salvo.' : 'Setor criado.');
            alterou();
          }}
        />
      )}
      {dialogo?.tipo === 'situacao' && (
        <DialogoDeSituacao
          tipo="setor"
          nome={dialogo.setor.name}
          ativar={!situacaoDaEstrutura(dialogo.setor).ativa}
          onCancelar={() => setDialogo(null)}
          onConfirmar={async (motivo) => {
            const ativar = !situacaoDaEstrutura(dialogo.setor).ativa;
            await api.situacaoDoSetor(dialogo.setor.id, { active: ativar, reason: motivo, confirmed: true });
            setDialogo(null);
            setAviso(ativar ? 'Setor reativado.' : 'Setor desativado.');
            alterou();
          }}
        />
      )}
      {dialogo?.tipo === 'historico' && <DialogoDeHistorico titulo={`Histórico de ${dialogo.setor.name}`} carregar={() => api.historicoDoSetor(dialogo.setor.id)} api={api} onFechar={() => setDialogo(null)} />}
      {dialogo?.tipo === 'abrangencia' && (
        <DialogoDeAbrangencia
          api={api}
          me={me}
          setor={dialogo.setor}
          organizacoes={organizacoes}
          onCancelar={() => setDialogo(null)}
          onSalvo={() => {
            setDialogo(null);
            setAviso('Abrangência do setor salva.');
            alterou();
          }}
        />
      )}
    </section>
  );
}

function FormularioDoSetor({
  editando,
  unidades,
  localInicial,
  onSalvar,
  onCancelar,
}: {
  editando: DepartmentResponse | null;
  unidades: BusinessUnitResponse[];
  localInicial: string;
  onSalvar: (pedido: DepartmentRequest, unidadeId: string) => Promise<void>;
  onCancelar: () => void;
}) {
  const [nome, setNome] = useState(editando?.name ?? '');
  const [descricao, setDescricao] = useState(editando?.description ?? '');
  const [local, setLocal] = useState(localInicial);

  return (
    <FormularioEmDialogo
      titulo={editando ? 'Editar setor' : 'Novo setor'}
      rotuloDoEnvio="Salvar"
      podeEnviar={nome.trim() !== ''}
      onCancelar={onCancelar}
      onEnviar={() => onSalvar({ name: nome.trim(), description: opcional(descricao) }, local)}
    >
      <label>
        Nome
        <input value={nome} onChange={(e) => setNome(e.target.value)} required maxLength={200} />
      </label>
      <label>
        Descrição
        <input value={descricao} onChange={(e) => setDescricao(e.target.value)} maxLength={400} />
      </label>
      {!editando && (
        <label>
          Onde fica
          <select value={local} onChange={(e) => setLocal(e.target.value)}>
            <option value="">Direto na organização (sem unidade)</option>
            {unidades.map((u) => (
              <option key={u.id} value={u.id}>
                Unidade {u.name}
              </option>
            ))}
          </select>
        </label>
      )}
    </FormularioEmDialogo>
  );
}

const chaveDoAlvo = (a: CoverageTarget) => `${a.organizationId}|${a.businessUnitId ?? ''}`;

function DialogoDeAbrangencia({
  api,
  me,
  setor,
  organizacoes,
  onSalvo,
  onCancelar,
}: {
  api: ApiClient;
  me: CurrentUser;
  setor: DepartmentResponse;
  organizacoes: OrganizationResponse[];
  onSalvo: () => void;
  onCancelar: () => void;
}) {
  const [modo, setModo] = useState<DepartmentCoverage>(setor.coverage);
  const [alvos, setAlvos] = useState<Set<string>>(() => new Set((setor.covered ?? []).map(chaveDoAlvo)));
  const [unidadesPorOrg, setUnidadesPorOrg] = useState<Record<string, BusinessUnitResponse[]>>({});
  const [erro, setErro] = useState<string | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const podeTenant = podeAbrangerTodaAEmpresa(me);

  // As unidades de cada organização só são lidas quando a abrangência "selecionadas" está escolhida.
  useEffect(() => {
    if (modo !== 'Selected') {
      return undefined;
    }
    let vivo = true;
    void Promise.all(organizacoes.map((o) => api.listarUnidades(o.id).then((lista) => [o.id, lista] as const).catch(() => [o.id, [] as BusinessUnitResponse[]] as const))).then((pares) => {
      if (vivo) {
        setUnidadesPorOrg(Object.fromEntries(pares));
      }
    });
    return () => {
      vivo = false;
    };
  }, [api, modo, organizacoes]);

  function alternar(alvo: CoverageTarget) {
    setAlvos((atual) => {
      const novo = new Set(atual);
      const chave = chaveDoAlvo(alvo);
      if (novo.has(chave)) {
        novo.delete(chave);
      } else {
        novo.add(chave);
      }
      return novo;
    });
  }

  const marcados: CoverageTarget[] = [...alvos].map((chave) => {
    const [organizationId, businessUnitId] = chave.split('|');
    return businessUnitId ? { organizationId: organizationId ?? '', businessUnitId } : { organizationId: organizationId ?? '' };
  });
  const valido = modo !== 'Selected' || marcados.length > 0;

  async function salvar() {
    if (!valido || ocupado) {
      return;
    }
    setOcupado(true);
    setErro(null);
    try {
      await api.definirAbrangenciaDoSetor(setor.id, { mode: modo, targets: modo === 'Selected' ? marcados : [] });
      onSalvo();
    } catch (falha) {
      setErro(mensagemDeErroDeEstrutura(falha));
      setOcupado(false);
    }
  }

  return (
    <Dialogo titulo={`Abrangência de ${setor.name}`} onFechar={onCancelar}>
      <p className="discreto">{TEXTO_DE_AJUDA_DO_COMPARTILHAMENTO}</p>
      <fieldset className="abrangencia-modos">
        <legend>Quem este setor atende</legend>
        {ABRANGENCIAS.map((m) => (
          <label key={m} className="linha-confirmacao">
            <input type="radio" name="abrangencia" value={m} checked={modo === m} disabled={m === 'AllTenant' && !podeTenant} onChange={() => setModo(m)} />
            {ROTULO_ABRANGENCIA[m]}
            {m === 'AllTenant' && !podeTenant && <span className="discreto"> (exige permissão no nível da empresa)</span>}
          </label>
        ))}
      </fieldset>
      {modo === 'Selected' && (
        <fieldset className="abrangencia-alvos">
          <legend>Unidades e organizações atendidas</legend>
          {organizacoes.map((o) => (
            <div key={o.id}>
              <strong>{o.name}</strong>
              <label className="linha-confirmacao">
                <input type="checkbox" checked={alvos.has(chaveDoAlvo({ organizationId: o.id }))} onChange={() => alternar({ organizationId: o.id })} />
                Organização (setores diretos): {o.name}
              </label>
              {(unidadesPorOrg[o.id] ?? []).map((u) => (
                <label key={u.id} className="linha-confirmacao">
                  <input type="checkbox" checked={alvos.has(chaveDoAlvo({ organizationId: o.id, businessUnitId: u.id }))} onChange={() => alternar({ organizationId: o.id, businessUnitId: u.id })} />
                  Unidade: {u.name}
                </label>
              ))}
            </div>
          ))}
        </fieldset>
      )}
      {modo === 'Selected' && marcados.length === 0 && <p className="discreto">Escolha ao menos uma unidade ou organização.</p>}
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      <div className="acoes">
        <button type="button" className="btn btn-primario" disabled={!valido || ocupado} onClick={() => void salvar()}>
          Salvar abrangência
        </button>
        <button type="button" className="btn" onClick={onCancelar}>
          Cancelar
        </button>
      </div>
    </Dialogo>
  );
}
