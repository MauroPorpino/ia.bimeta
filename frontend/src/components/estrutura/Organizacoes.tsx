import { useState } from 'react';
import type { ApiClient } from '../../api/client';
import type { CurrentUser, OrganizationRequest, OrganizationResponse } from '../../api/types';
import { opcional, podeCriarOrganizacao, podeGerirEstrutura, podeMudarSituacao, situacaoDaEstrutura } from '../../estrutura';
import { AvisosCadastrais, BarraDeFiltros, DialogoDeHistorico, DialogoDeSituacao, EtiquetasDeSituacao, FormularioEmDialogo, SEM_FILTRO, filtroParaApi, useCarga, type FiltrosDaLista } from './comuns';

interface Props {
  api: ApiClient;
  me: CurrentUser;
  /** Criou, editou ou mudou a situação: as outras abas e o seletor de contexto relêem a estrutura. */
  onAlterado: () => void;
}

type Dialogo = { tipo: 'form'; editando: OrganizationResponse | null } | { tipo: 'situacao'; org: OrganizationResponse } | { tipo: 'historico'; org: OrganizationResponse };

/** Configurações → Estrutura → Organizações. */
export function Organizacoes({ api, me, onAlterado }: Props) {
  const [filtros, setFiltros] = useState<FiltrosDaLista>(SEM_FILTRO);
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const [aviso, setAviso] = useState<{ texto: string; avisos: string[] } | null>(null);
  const { dados, erro, recarregar } = useCarga(`${filtros.busca}|${filtros.situacao}`, () => api.listarOrganizacoes({ search: filtros.busca, active: filtroParaApi(filtros.situacao) }));

  function alterou() {
    recarregar();
    onAlterado();
  }

  // H06-UI-05: a ÚLTIMA organização ativa não pode ser desativada (o backend recusa de qualquer forma, sob a trava do tenant). A interface só antecipa o motivo quando TEM a lista completa: sem filtro e para quem enxerga o tenant inteiro; com filtro
  // ou visão parcial não infere nada (a ação continua habilitada e o backend explica a recusa).
  const listaCompleta = filtros.situacao === 'todas' && filtros.busca.trim() === '' && podeCriarOrganizacao(me);
  const ultimaAtiva = listaCompleta && (dados?.filter((o) => situacaoDaEstrutura(o).ativa).length ?? 0) === 1;

  return (
    <section className="estrutura-lista" aria-label="Organizações">
      <h2>Organizações</h2>
      <div className="acoes">
        {podeCriarOrganizacao(me) && (
          <button type="button" className="btn btn-primario" onClick={() => setDialogo({ tipo: 'form', editando: null })}>
            Nova organização
          </button>
        )}
      </div>
      <BarraDeFiltros rotuloDaBusca="Buscar organização" valor={filtros} onAplicar={setFiltros} />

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
      {dados?.length === 0 && <p className="discreto">Nenhuma organização encontrada.</p>}
      {dados && dados.length > 0 && (
        <ul className="lista-estrutura">
          {dados.map((org) => {
            const ativa = situacaoDaEstrutura(org).ativa;
            return (
              <li key={org.id}>
                <div className="estrutura-titulo">
                  <strong>{org.name}</strong>
                  <EtiquetasDeSituacao estrutura={org} />
                </div>
                <div className="discreto">
                  {[org.legalName, org.taxId ? `CNPJ/ID fiscal: ${org.taxId}` : null, org.timeZone].filter(Boolean).join(' · ')}
                </div>
                <AvisosCadastrais avisos={org.warnings} />
                <div className="acoes">
                  {podeGerirEstrutura(me, org.id) && (
                    <button type="button" className="btn btn-pequeno" aria-label={`Editar ${org.name}`} onClick={() => setDialogo({ tipo: 'form', editando: org })}>
                      Editar
                    </button>
                  )}
                  {podeMudarSituacao(me, org.id) && (
                    <>
                      <button
                        type="button"
                        className={ativa ? 'btn btn-pequeno btn-perigo' : 'btn btn-pequeno'}
                        aria-label={`${ativa ? 'Desativar' : 'Reativar'} ${org.name}`}
                        disabled={ativa && ultimaAtiva}
                        aria-describedby={ativa && ultimaAtiva ? `ultima-ativa-${org.id}` : undefined}
                        onClick={() => setDialogo({ tipo: 'situacao', org })}
                      >
                        {ativa ? 'Desativar' : 'Reativar'}
                      </button>
                      {ativa && ultimaAtiva && (
                        <span id={`ultima-ativa-${org.id}`} className="discreto">
                          É a única organização ativa da empresa: não pode ser desativada.
                        </span>
                      )}
                    </>
                  )}
                  <button type="button" className="btn btn-pequeno" aria-label={`Histórico de ${org.name}`} onClick={() => setDialogo({ tipo: 'historico', org })}>
                    Histórico
                  </button>
                </div>
              </li>
            );
          })}
        </ul>
      )}

      {dialogo?.tipo === 'form' && (
        <FormularioDaOrganizacao
          editando={dialogo.editando}
          onCancelar={() => setDialogo(null)}
          onSalvar={async (pedido) => {
            const salva = dialogo.editando ? await api.editarOrganizacao(dialogo.editando.id, pedido) : await api.criarOrganizacao(pedido);
            setDialogo(null);
            setAviso({ texto: dialogo.editando ? 'Organização salva.' : 'Organização criada.', avisos: salva?.warnings ?? [] });
            alterou();
          }}
        />
      )}
      {dialogo?.tipo === 'situacao' && (
        <DialogoDeSituacao
          tipo="organização"
          nome={dialogo.org.name}
          ativar={!situacaoDaEstrutura(dialogo.org).ativa}
          onCancelar={() => setDialogo(null)}
          onConfirmar={async (motivo) => {
            const ativar = !situacaoDaEstrutura(dialogo.org).ativa;
            await api.situacaoDaOrganizacao(dialogo.org.id, { active: ativar, reason: motivo, confirmed: true });
            setDialogo(null);
            setAviso({ texto: ativar ? 'Organização reativada.' : 'Organização desativada.', avisos: [] });
            alterou();
          }}
        />
      )}
      {dialogo?.tipo === 'historico' && <DialogoDeHistorico titulo={`Histórico de ${dialogo.org.name}`} carregar={() => api.historicoDaOrganizacao(dialogo.org.id)} api={api} onFechar={() => setDialogo(null)} />}
    </section>
  );
}

function FormularioDaOrganizacao({ editando, onSalvar, onCancelar }: { editando: OrganizationResponse | null; onSalvar: (pedido: OrganizationRequest) => Promise<void>; onCancelar: () => void }) {
  const [nome, setNome] = useState(editando?.name ?? '');
  const [razao, setRazao] = useState(editando?.legalName ?? '');
  const [fantasia, setFantasia] = useState(editando?.tradeName ?? '');
  const [cnpj, setCnpj] = useState(editando?.taxId ?? '');
  const [pais, setPais] = useState(editando?.country ?? 'BR');
  const [fuso, setFuso] = useState(editando?.timeZone ?? 'America/Sao_Paulo');
  const [telefone, setTelefone] = useState(editando?.phone ?? '');
  const [email, setEmail] = useState(editando?.email ?? '');
  const [endereco, setEndereco] = useState(editando?.address ?? '');

  return (
    <FormularioEmDialogo
      titulo={editando ? 'Editar organização' : 'Nova organização'}
      rotuloDoEnvio="Salvar"
      podeEnviar={nome.trim() !== ''}
      onCancelar={onCancelar}
      onEnviar={() =>
        onSalvar({
          name: nome.trim(),
          legalName: opcional(razao),
          tradeName: opcional(fantasia),
          taxId: opcional(cnpj),
          country: opcional(pais)?.toUpperCase() ?? null,
          timeZone: opcional(fuso),
          phone: opcional(telefone),
          email: opcional(email),
          address: opcional(endereco),
        })
      }
    >
      <label>
        Nome
        <input value={nome} onChange={(e) => setNome(e.target.value)} required maxLength={200} />
      </label>
      <label>
        Razão social
        <input value={razao} onChange={(e) => setRazao(e.target.value)} maxLength={200} />
      </label>
      <label>
        Nome fantasia
        <input value={fantasia} onChange={(e) => setFantasia(e.target.value)} maxLength={200} />
      </label>
      <label>
        CNPJ ou identificador fiscal
        <input value={cnpj} onChange={(e) => setCnpj(e.target.value)} maxLength={40} />
      </label>
      <span className="discreto">Opcional. Não concede acesso nem identifica ninguém. Dentro da empresa, o mesmo CNPJ só pode repetir entre esta organização e a própria matriz dela; qualquer outra duplicidade é recusada.</span>
      <label>
        País (ISO de 2 letras)
        <input value={pais} onChange={(e) => setPais(e.target.value)} maxLength={2} />
      </label>
      <label>
        Fuso horário (IANA)
        <input value={fuso} onChange={(e) => setFuso(e.target.value)} maxLength={60} />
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
        Endereço
        <input value={endereco} onChange={(e) => setEndereco(e.target.value)} maxLength={400} />
      </label>
    </FormularioEmDialogo>
  );
}
