import { useState } from 'react';
import type { ApiClient } from '../../api/client';
import type { BusinessUnitRequest, BusinessUnitResponse, CurrentUser, OrganizationResponse, UnitKind } from '../../api/types';
import { ROTULO_TIPO_DE_UNIDADE, TIPOS_DE_UNIDADE, opcional, podeGerirEstrutura, podeMudarSituacao, situacaoDaEstrutura } from '../../estrutura';
import { AvisosCadastrais, BarraDeFiltros, DialogoDeHistorico, DialogoDeSituacao, EtiquetasDeSituacao, FormularioEmDialogo, SEM_FILTRO, filtroParaApi, useCarga, type FiltrosDaLista } from './comuns';

interface Props {
  api: ApiClient;
  me: CurrentUser;
  organizacoes: OrganizationResponse[];
  onAlterado: () => void;
}

type DialogoAberto = { tipo: 'form'; editando: BusinessUnitResponse | null } | { tipo: 'situacao'; unidade: BusinessUnitResponse } | { tipo: 'historico'; unidade: BusinessUnitResponse };

/** Configurações → Estrutura → Unidades (matriz, filiais, lojas...) de uma organização. */
export function Unidades({ api, me, organizacoes, onAlterado }: Props) {
  const [escolhida, setEscolhida] = useState('');
  const organizacaoId = organizacoes.some((o) => o.id === escolhida) ? escolhida : (organizacoes[0]?.id ?? '');
  const organizacao = organizacoes.find((o) => o.id === organizacaoId);
  const [filtros, setFiltros] = useState<FiltrosDaLista>(SEM_FILTRO);
  const [dialogo, setDialogo] = useState<DialogoAberto | null>(null);
  const [aviso, setAviso] = useState<{ texto: string; avisos: string[] } | null>(null);
  const { dados, erro, recarregar } = useCarga(`${organizacaoId}|${filtros.busca}|${filtros.situacao}`, () =>
    organizacaoId === '' ? Promise.resolve([] as BusinessUnitResponse[]) : api.listarUnidades(organizacaoId, { search: filtros.busca, active: filtroParaApi(filtros.situacao) }),
  );

  function alterou() {
    recarregar();
    onAlterado();
  }

  const podeGerir = organizacaoId !== '' && podeGerirEstrutura(me, organizacaoId);

  return (
    <section className="estrutura-lista" aria-label="Unidades">
      <h2>Unidades</h2>
      <p className="discreto">Matriz, filiais, lojas e outras unidades de uma organização. As unidades são opcionais.</p>
      <div className="acoes">
        {podeGerir && organizacao && situacaoDaEstrutura(organizacao).ativa && (
          <button type="button" className="btn btn-primario" onClick={() => setDialogo({ tipo: 'form', editando: null })}>
            Nova unidade
          </button>
        )}
      </div>
      <BarraDeFiltros rotuloDaBusca="Buscar unidade" valor={filtros} onAplicar={setFiltros}>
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
      </BarraDeFiltros>

      {aviso && (
        <div role="status">
          <p className="aviso">{aviso.texto}</p>
          <AvisosCadastrais avisos={aviso.avisos} />
        </div>
      )}
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {dados === null && !erro && <p className="discreto">Carregando...</p>}
      {dados?.length === 0 && <p className="discreto">Nenhuma unidade encontrada.</p>}
      {dados && dados.length > 0 && (
        <ul className="lista-estrutura">
          {dados.map((u) => {
            const ativa = situacaoDaEstrutura(u).ativa;
            return (
              <li key={u.id}>
                <div className="estrutura-titulo">
                  <strong>{u.name}</strong>
                  <span className="etiqueta">{ROTULO_TIPO_DE_UNIDADE[u.kind] ?? u.kind}</span>
                  <EtiquetasDeSituacao estrutura={u} />
                </div>
                <div className="discreto">{[u.taxId ? `CNPJ/ID fiscal: ${u.taxId}` : null, u.address, u.effectiveTimeZone ?? u.timeZone].filter(Boolean).join(' · ')}</div>
                <AvisosCadastrais avisos={u.warnings} />
                <div className="acoes">
                  {podeGerir && (
                    <button type="button" className="btn btn-pequeno" aria-label={`Editar ${u.name}`} onClick={() => setDialogo({ tipo: 'form', editando: u })}>
                      Editar
                    </button>
                  )}
                  {podeMudarSituacao(me, u.organizationId) && (
                    <button type="button" className={ativa ? 'btn btn-pequeno btn-perigo' : 'btn btn-pequeno'} aria-label={`${ativa ? 'Desativar' : 'Reativar'} ${u.name}`} onClick={() => setDialogo({ tipo: 'situacao', unidade: u })}>
                      {ativa ? 'Desativar' : 'Reativar'}
                    </button>
                  )}
                  <button type="button" className="btn btn-pequeno" aria-label={`Histórico de ${u.name}`} onClick={() => setDialogo({ tipo: 'historico', unidade: u })}>
                    Histórico
                  </button>
                </div>
              </li>
            );
          })}
        </ul>
      )}

      {dialogo?.tipo === 'form' && (
        <FormularioDaUnidade
          editando={dialogo.editando}
          onCancelar={() => setDialogo(null)}
          onSalvar={async (pedido) => {
            const salva = dialogo.editando ? await api.editarUnidade(dialogo.editando.id, pedido) : await api.criarUnidade(organizacaoId, pedido);
            setDialogo(null);
            setAviso({ texto: dialogo.editando ? 'Unidade salva.' : 'Unidade criada.', avisos: salva?.warnings ?? [] });
            alterou();
          }}
        />
      )}
      {dialogo?.tipo === 'situacao' && (
        <DialogoDeSituacao
          tipo="unidade"
          nome={dialogo.unidade.name}
          ativar={!situacaoDaEstrutura(dialogo.unidade).ativa}
          onCancelar={() => setDialogo(null)}
          onConfirmar={async (motivo) => {
            const ativar = !situacaoDaEstrutura(dialogo.unidade).ativa;
            await api.situacaoDaUnidade(dialogo.unidade.id, { active: ativar, reason: motivo, confirmed: true });
            setDialogo(null);
            setAviso({ texto: ativar ? 'Unidade reativada.' : 'Unidade desativada.', avisos: [] });
            alterou();
          }}
        />
      )}
      {dialogo?.tipo === 'historico' && <DialogoDeHistorico titulo={`Histórico de ${dialogo.unidade.name}`} carregar={() => api.historicoDaUnidade(dialogo.unidade.id)} api={api} onFechar={() => setDialogo(null)} />}
    </section>
  );
}

function FormularioDaUnidade({ editando, onSalvar, onCancelar }: { editando: BusinessUnitResponse | null; onSalvar: (pedido: BusinessUnitRequest) => Promise<void>; onCancelar: () => void }) {
  const [nome, setNome] = useState(editando?.name ?? '');
  const [tipo, setTipo] = useState<UnitKind>(editando?.kind ?? 'Unspecified');
  const [cnpj, setCnpj] = useState(editando?.taxId ?? '');
  const [endereco, setEndereco] = useState(editando?.address ?? '');
  const [telefone, setTelefone] = useState(editando?.phone ?? '');
  const [email, setEmail] = useState(editando?.email ?? '');
  const [fuso, setFuso] = useState(editando?.timeZone ?? '');

  return (
    <FormularioEmDialogo
      titulo={editando ? 'Editar unidade' : 'Nova unidade'}
      rotuloDoEnvio="Salvar"
      podeEnviar={nome.trim() !== ''}
      onCancelar={onCancelar}
      onEnviar={() => onSalvar({ name: nome.trim(), kind: tipo, taxId: opcional(cnpj), address: opcional(endereco), phone: opcional(telefone), email: opcional(email), timeZone: opcional(fuso) })}
    >
      <label>
        Nome
        <input value={nome} onChange={(e) => setNome(e.target.value)} required maxLength={200} />
      </label>
      <label>
        Tipo
        <select value={tipo} onChange={(e) => setTipo(e.target.value as UnitKind)}>
          {TIPOS_DE_UNIDADE.map((t) => (
            <option key={t} value={t}>
              {ROTULO_TIPO_DE_UNIDADE[t]}
            </option>
          ))}
        </select>
      </label>
      <label>
        CNPJ ou identificador fiscal
        <input value={cnpj} onChange={(e) => setCnpj(e.target.value)} maxLength={40} />
      </label>
      <span className="discreto">Opcional. Dentro da empresa, o mesmo CNPJ só pode repetir entre a organização e a própria unidade matriz; qualquer outra duplicidade é recusada.</span>
      <label>
        Endereço
        <input value={endereco} onChange={(e) => setEndereco(e.target.value)} maxLength={400} />
      </label>
      <label>
        Telefone
        <input value={telefone} onChange={(e) => setTelefone(e.target.value)} maxLength={40} />
      </label>
      <label>
        E-mail
        <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} maxLength={320} />
      </label>
      <label>
        Fuso horário (IANA; vazio = o da organização)
        <input value={fuso} onChange={(e) => setFuso(e.target.value)} maxLength={60} />
      </label>
    </FormularioEmDialogo>
  );
}
