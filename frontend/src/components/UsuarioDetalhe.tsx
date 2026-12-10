import { useEffect, useRef, useState, type FormEvent } from 'react';
import type { ApiClient } from '../api/client';
import type { CurrentUser, IssuedToken, OrganizationSummary, PermissionCatalog, PermissionEffect, StructureLinkInput, UserDetail } from '../api/types';
import {
  PERFIS,
  ROTULO_SITUACAO,
  mensagemDeErroDeUsuario,
  nomeDaOrganizacao,
  organizacaoParaAcao,
  perfilExigePermissaoDePerfil,
  perfisDoUsuario,
  pode,
  podeSobre,
  rotuloDoPerfil,
} from '../usuarios';
import { ConfirmarAcao, ConfirmarComMotivo } from './Dialogo';
import { useMotivos } from './MotivosOficiais';
import { VinculosDoUsuario } from './estrutura/VinculosDoUsuario';
import { SeletorDeVinculos, abrangenciaParcial, type VinculoEscolhido } from './estrutura/SeletorDeVinculos';
import { PermissoesDoUsuario } from './PermissoesDoUsuario';
import { PermissoesDoPerfil } from './UsoDeUsuarios';

interface Props {
  api: ApiClient;
  me: CurrentUser;
  usuarioId: string;
  organizacoes: OrganizationSummary[];
  catalogo: PermissionCatalog | null;
  /** O usuário ou a vaga mudou: a lista e o painel de uso se atualizam. */
  onAlterado: () => void;
  /** Um token foi emitido: quem chama o mostra uma única vez (este componente não o guarda). */
  onToken: (titulo: string, paraQuem: string, emitido: IssuedToken) => void;
  onFechar: () => void;
}

type Confirmacao =
  | { tipo: 'desativar' }
  | { tipo: 'cancelar-admissao' }
  | { tipo: 'retirar-vinculo'; organizationId: string }
  | { tipo: 'alterar-perfil'; organizationId: string; perfil: string; vinculos?: VinculoEscolhido[] }
  | { tipo: 'revogar-sessoes'; organizationId: string }
  | { tipo: 'permissao'; titulo: string; texto: string; rotulo: string; sucesso: string; alterouVaga: boolean; acao: (motivo: string) => Promise<void> };

/** A situação concordando com "pessoa" (texto da explicação de que só pessoa ativa é associada a outra organização). */
const SITUACAO_DA_PESSOA: Record<string, string> = { Active: 'ativa', Inactive: 'inativa', Pending: 'pendente', Expired: 'expirada', Cancelled: 'cancelada' };

/** O detalhe de um usuário: dados, situação e acesso, vínculos com perfil por organização e permissões (herdadas ou personalizadas). */
export function UsuarioDetalhe({ api, me, usuarioId, organizacoes, catalogo, onAlterado, onToken, onFechar }: Props) {
  const [usuario, setUsuario] = useState<UserDetail | null>(null);
  const [erroDeCarga, setErroDeCarga] = useState<string | null>(null);
  const [recarga, setRecarga] = useState(0);
  const [nome, setNome] = useState('');
  const [email, setEmail] = useState('');
  const [erro, setErro] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const [confirmacao, setConfirmacao] = useState<Confirmacao | null>(null);
  const [perfisEscolhidos, setPerfisEscolhidos] = useState<Record<string, string>>({});
  const [novaOrganizacao, setNovaOrganizacao] = useState('');
  const [novoPerfil, setNovoPerfil] = useState<string>('Attendant');
  const [novosVinculos, setNovosVinculos] = useState<{ organizationId: string; itens: StructureLinkInput[] }>({ organizationId: '', itens: [] });
  const emAndamento = useRef(false);
  const motivosOficiais = useMotivos();

  // H06-UI-08: abrir uma nova confirmação encerra a notificação da operação ANTERIOR (um erro antigo não convive com a operação nova); cada aviso/erro pertence à operação que o gerou.
  function pedirConfirmacao(nova: Confirmacao) {
    setErro(null);
    setAviso(null);
    setConfirmacao(nova);
  }

  useEffect(() => {
    let vivo = true;
    api
      .obterUsuario(usuarioId)
      .then((lido) => {
        if (vivo) {
          setUsuario(lido);
          setNome(lido.displayName);
          setEmail(lido.email);
          setErroDeCarga(null);
        }
      })
      .catch((falha: unknown) => {
        if (vivo) {
          setErroDeCarga(mensagemDeErroDeUsuario(falha));
        }
      });
    return () => {
      vivo = false;
    };
  }, [api, usuarioId, recarga]);

  async function executar(acao: () => Promise<void>, mensagem: string | null = null, alterouVaga = true) {
    if (emAndamento.current) {
      return;
    }
    emAndamento.current = true;
    setOcupado(true);
    setErro(null);
    setAviso(null);
    try {
      await acao();
      if (mensagem) {
        setAviso(mensagem);
      }
      setRecarga((r) => r + 1);
      if (alterouVaga) {
        onAlterado();
      }
    } catch (falha) {
      setErro(mensagemDeErroDeUsuario(falha));
    } finally {
      emAndamento.current = false;
      setOcupado(false);
    }
  }

  if (erroDeCarga) {
    return (
      <div className="usuario-detalhe">
        <p className="erro-campo" role="alert">
          {erroDeCarga}
        </p>
        <button type="button" className="btn" onClick={onFechar}>
          Fechar
        </button>
      </div>
    );
  }
  if (!usuario) {
    return <p className="discreto centro">Carregando o usuário...</p>;
  }

  const alvo = usuario;
  const podeGerir = podeSobre(me, 'UserManage', alvo);
  const podeStatus = podeSobre(me, 'UserStatusManage', alvo);
  const organizacaoDaAcao = organizacaoParaAcao(alvo, me, organizacoes);
  const gerenciaPerfil = (organizacao: string) => pode(me, 'UserManage', organizacao);
  const podeVerPermissoes = catalogo !== null && alvo.permissions.length > 0;
  const vinculadas = new Set(alvo.grants.map((g) => g.organizationId));
  const organizacoesLivres = organizacoes.filter((o) => !vinculadas.has(o.id) && gerenciaPerfil(o.id));
  // Só vale a escolha que ainda é uma organização livre (depois de associar, ela deixa de ser) — senão volta à primeira livre.
  const organizacaoEscolhida = organizacoesLivres.some((o) => o.id === novaOrganizacao) ? novaOrganizacao : (organizacoesLivres[0]?.id ?? '');
  const quem = `${alvo.displayName} (${alvo.email})`;
  // Vínculos escolhidos valem só para a organização em que foram escolhidos (trocar a organização os descarta).
  const vinculosDaNova = novosVinculos.organizationId === organizacaoEscolhida ? novosVinculos.itens : [];

  function salvarDados(evento: FormEvent) {
    evento.preventDefault();
    void executar(async () => {
      await api.editarUsuario(alvo.id, { email: email.trim(), displayName: nome.trim() });
    }, 'Dados salvos.', false);
  }

  async function emitir(titulo: string, obter: () => Promise<IssuedToken>) {
    await executar(async () => {
      const emitido = await obter();
      onToken(titulo, quem, emitido);
    });
  }

  function confirmar(motivo?: string) {
    const atual = confirmacao;
    setConfirmacao(null);
    if (!atual) {
      return;
    }
    if (atual.tipo === 'desativar') {
      void executar(() => api.desativarUsuario(alvo.id, motivo), 'Usuário desativado.');
    } else if (atual.tipo === 'cancelar-admissao') {
      void executar(() => api.cancelarAdmissao(alvo.id), 'Admissão cancelada.');
    } else if (atual.tipo === 'alterar-perfil') {
      void executar(async () => {
        await api.definirPerfilNaOrganizacao(atual.organizationId, alvo.id, atual.perfil, motivo, atual.vinculos);
        if (atual.vinculos) {
          setNovaOrganizacao('');
          setNovosVinculos({ organizationId: '', itens: [] });
        }
      }, atual.vinculos ? 'Usuário associado à organização.' : 'Perfil alterado.');
    } else if (atual.tipo === 'revogar-sessoes') {
      void executar(
        async () => {
          const { revoked } = await api.revogarSessoesDoUsuario(atual.organizationId, alvo.id, motivo);
          setAviso(`${revoked} ${revoked === 1 ? 'sessão revogada' : 'sessões revogadas'}.`);
        },
        null,
        false,
      );
    } else if (atual.tipo === 'permissao') {
      void executar(() => atual.acao(motivo ?? ''), atual.sucesso, atual.alterouVaga);
    } else {
      void executar(() => api.retirarVinculoComOrganizacao(atual.organizationId, alvo.id, motivo), 'Vínculo retirado.');
    }
  }

  return (
    <div className="usuario-detalhe">
      <div className="usuario-detalhe-topo">
        {/* H06-UI-04: nome e função separados por travessão. A função é o perfil REAL dos vínculos do usuário; o nome cadastral não é alterado nem interpretado. */}
        <h3>
          {alvo.displayName}
          {alvo.grants.length > 0 && <span className="usuario-funcao"> — {perfisDoUsuario(alvo, organizacoes)}</span>}
        </h3>
        <span className="etiqueta">{ROTULO_SITUACAO[alvo.status]}</span>
        {alvo.customized && <span className="etiqueta">Personalizado</span>}
        <button type="button" className="btn btn-pequeno" onClick={onFechar}>
          Fechar detalhe
        </button>
      </div>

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

      <section aria-label="Dados do usuário">
        <h4>Dados</h4>
        <form className="revisao-formulario" onSubmit={salvarDados}>
          <label>
            Nome completo
            <input value={nome} onChange={(e) => setNome(e.target.value)} required maxLength={200} disabled={!podeGerir} />
          </label>
          <label>
            E-mail
            <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} required maxLength={320} disabled={!podeGerir} />
          </label>
          {podeGerir && (
            <div className="acoes">
              <button type="submit" className="btn btn-primario" disabled={ocupado || (nome.trim() === alvo.displayName && email.trim() === alvo.email)}>
                Salvar dados
              </button>
            </div>
          )}
        </form>
      </section>

      <section aria-label="Situação e acesso">
        <h4>Situação e acesso</h4>
        <div className="acoes">
          {alvo.status === 'Active' && podeStatus && (
            <button type="button" className="btn btn-perigo" disabled={ocupado} onClick={() => pedirConfirmacao({ tipo: 'desativar' })}>
              Desativar
            </button>
          )}
          {alvo.status === 'Inactive' && podeStatus && (
            <button type="button" className="btn" disabled={ocupado} onClick={() => void executar(() => api.reativarUsuario(alvo.id), 'Usuário reativado.')}>
              Reativar
            </button>
          )}
          {(alvo.status === 'Pending' || alvo.status === 'Expired') && podeGerir && (
            <>
              <button type="button" className="btn btn-primario" disabled={ocupado} onClick={() => void emitir('Token de primeiro acesso', () => api.emitirPrimeiroAcesso(alvo.id))}>
                {alvo.hasLiveFirstAccessToken ? 'Substituir token de primeiro acesso' : 'Emitir token de primeiro acesso'}
              </button>
              {alvo.hasLiveFirstAccessToken && (
                <button type="button" className="btn" disabled={ocupado} onClick={() => void executar(() => api.cancelarTokenDoUsuario(alvo.id), 'Token cancelado.', false)}>
                  Cancelar token
                </button>
              )}
              <button type="button" className="btn btn-perigo" disabled={ocupado} onClick={() => pedirConfirmacao({ tipo: 'cancelar-admissao' })}>
                Cancelar admissão
              </button>
            </>
          )}
          {alvo.status === 'Cancelled' && podeGerir && (
            <button type="button" className="btn btn-primario" disabled={ocupado} onClick={() => void emitirReadmissao()}>
              Readmitir
            </button>
          )}
          {alvo.status === 'Active' && podeGerir && organizacaoDaAcao !== null && (
            <>
              <button
                type="button"
                className="btn"
                disabled={ocupado}
                onClick={() => void emitir('Token de redefinição de acesso', () => api.redefinirAcessoDoUsuario(organizacaoDaAcao, alvo.id))}
              >
                Redefinir acesso
              </button>
              <button
                type="button"
                className="btn"
                disabled={ocupado}
                onClick={() => pedirConfirmacao({ tipo: 'revogar-sessoes', organizationId: organizacaoDaAcao })}
              >
                Revogar sessões
              </button>
            </>
          )}
        </div>
        {alvo.status === 'Pending' && <p className="discreto">Pendente: o usuário ainda não definiu a senha e a vaga está reservada.</p>}
        {alvo.status === 'Expired' && <p className="discreto">A admissão expirou sem o primeiro acesso: emita um novo token (exige vaga e cadastro habilitado) ou cancele a admissão.</p>}
      </section>

      <section aria-label="Vínculos e perfil">
        <h4>Vínculos e perfil</h4>
        {alvo.grants.length === 0 && <p className="discreto">Sem vínculo com organização.</p>}
        <ul className="lista-vinculos">
          {alvo.grants.map((g) => {
            const org = g.organizationId;
            const escolhido = org !== null ? (perfisEscolhidos[org] ?? g.role) : g.role;
            const nomeDoVinculo = nomeDaOrganizacao(org, organizacoes);
            return (
              <li key={org ?? 'tenant'}>
                <span className="permissao-nome">{nomeDoVinculo}</span>
                {org === null || !gerenciaPerfil(org) ? (
                  <span className="etiqueta">{rotuloDoPerfil(g.role)}</span>
                ) : (
                  <>
                    <label>
                      <span className="sr-only">Perfil em {nomeDoVinculo}</span>
                      <select value={escolhido} disabled={ocupado} aria-label={`Perfil em ${nomeDoVinculo}`} onChange={(e) => setPerfisEscolhidos((atual) => ({ ...atual, [org]: e.target.value }))}>
                        {PERFIS.map((p) => (
                          <option key={p} value={p} disabled={perfilExigePermissaoDePerfil(p) && p !== g.role && !pode(me, 'UserPermissionManage', org)}>
                            {rotuloDoPerfil(p)}
                          </option>
                        ))}
                      </select>
                    </label>
                    <button
                      type="button"
                      className="btn btn-pequeno"
                      disabled={ocupado || escolhido === g.role}
                      aria-label={`Alterar perfil em ${nomeDoVinculo}`}
                      onClick={() => pedirConfirmacao({ tipo: 'alterar-perfil', organizationId: org, perfil: escolhido })}
                    >
                      Alterar perfil
                    </button>
                    <button type="button" className="btn btn-pequeno btn-perigo" disabled={ocupado} aria-label={`Retirar vínculo com ${nomeDoVinculo}`} onClick={() => pedirConfirmacao({ tipo: 'retirar-vinculo', organizationId: org })}>
                      Retirar vínculo
                    </button>
                  </>
                )}
                {org === null && <span className="discreto">definido para a empresa inteira</span>}
              </li>
            );
          })}
        </ul>
        {organizacoesLivres.length > 0 && alvo.status !== 'Active' && (
          <p className="discreto">Só pessoas ativas podem ser associadas a outra organização; esta pessoa está {SITUACAO_DA_PESSOA[alvo.status]}. A situação não é alterada por aqui.</p>
        )}
        {organizacoesLivres.length > 0 && alvo.status === 'Active' && (
          <div className="vinculo-novo">
            <h4>Vincular a outra organização</h4>
            <div className="acoes filtros">
              <label>
                Organização
                <select value={organizacaoEscolhida} onChange={(e) => { setNovaOrganizacao(e.target.value); setNovosVinculos({ organizationId: '', itens: [] }); }}>
                  {organizacoesLivres.map((o) => (
                    <option key={o.id} value={o.id}>
                      {o.name}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                Perfil
                <select value={novoPerfil} onChange={(e) => setNovoPerfil(e.target.value)}>
                  {PERFIS.map((p) => (
                    <option key={p} value={p} disabled={perfilExigePermissaoDePerfil(p) && !pode(me, 'UserPermissionManage', organizacaoEscolhida)}>
                      {rotuloDoPerfil(p)}
                    </option>
                  ))}
                </select>
              </label>
              <button
                type="button"
                className="btn"
                disabled={ocupado || organizacaoEscolhida === '' || (abrangenciaParcial(me.restrictedOrganizationIds, organizacaoEscolhida) && vinculosDaNova.length === 0)}
                onClick={() => pedirConfirmacao({ tipo: 'alterar-perfil', organizationId: organizacaoEscolhida, perfil: novoPerfil, vinculos: vinculosDaNova })}
              >
                Vincular
              </button>
            </div>
            {(() => {
              const parcial = abrangenciaParcial(me.restrictedOrganizationIds, organizacaoEscolhida);
              const seletor = (
                <SeletorDeVinculos
                  key={organizacaoEscolhida}
                  api={api}
                  organizacaoId={organizacaoEscolhida}
                  nomeDaOrganizacao={nomeDaOrganizacao(organizacaoEscolhida, organizacoes)}
                  obrigatorio={parcial}
                  operadorId={me.id}
                  valor={vinculosDaNova}
                  onChange={(itens) => setNovosVinculos({ organizationId: organizacaoEscolhida, itens })}
                  desabilitado={ocupado}
                />
              );
              // Obrigatório fica visível; o opcional fica recolhido em "Avançado" (simples por padrão).
              return parcial ? seletor : (
                <details>
                  <summary>Avançado</summary>
                  {seletor}
                </details>
              );
            })()}
            <p className="discreto">A pessoa continua com um único cadastro e uma única vaga: associar a outra organização não cria outro usuário.</p>
            <PermissoesDoPerfil catalogo={catalogo} perfil={novoPerfil} />
          </div>
        )}
      </section>

      <VinculosDoUsuario key={recarga} api={api} me={me} usuario={alvo} organizacoes={organizacoes} />

      {podeVerPermissoes && catalogo && (
        <section aria-label="Permissões do usuário">
          <h4>Permissões</h4>
          <p className="discreto">Cada permissão vem do perfil do vínculo (herdada) ou foi personalizada para este usuário.</p>
          <PermissoesDoUsuario
            me={me}
            catalogo={catalogo}
            organizacoes={organizacoes}
            permissoes={alvo.permissions}
            ocupado={ocupado}
            onDefinir={(org: string | null, permissao: string, efeito: PermissionEffect) =>
              pedirConfirmacao({
                tipo: 'permissao',
                titulo: 'Alterar permissão',
                texto: `${efeito === 'Grant' ? 'Conceder' : 'Retirar'} a permissão "${catalogo.permissions.find((p) => p.permission === permissao)?.label ?? permissao}" a ${alvo.displayName}? A alteração vale nas sessões abertas na próxima consulta.`,
                rotulo: 'Confirmar alteração',
                sucesso: 'Permissão atualizada.',
                // HOM-071-04: a lista mostra "Personalizado" como o servidor informa; recarregá-la após o ajuste evita a indicação defasada.
                alterouVaga: true,
                acao: (motivo) => api.definirPermissaoDoUsuario(alvo.id, org, permissao, efeito, motivo),
              })
            }
            onRemover={(org, permissao) =>
              pedirConfirmacao({
                tipo: 'permissao',
                titulo: 'Remover personalização',
                texto: `Remover a personalização da permissão "${catalogo.permissions.find((p) => p.permission === permissao)?.label ?? permissao}" de ${alvo.displayName}? Ela volta ao padrão do perfil.`,
                rotulo: 'Remover personalização',
                sucesso: 'Personalização removida.',
                alterouVaga: true, // HOM-071-04: idem
                acao: (motivo) => api.removerPersonalizacaoDaPermissao(alvo.id, permissao, org, motivo),
              })
            }
            onRestaurar={(escopo) =>
              pedirConfirmacao({
                tipo: 'permissao',
                titulo: 'Restaurar permissões do perfil',
                texto: `Descartar as personalizações de permissões de ${alvo.displayName} e voltar ao padrão do perfil?`,
                rotulo: 'Restaurar padrão',
                sucesso: 'Permissões restauradas ao padrão do perfil.',
                alterouVaga: true,
                acao: (motivo) => api.restaurarPermissoesDoPerfil(alvo.id, escopo, motivo),
              })
            }
          />
        </section>
      )}

      {confirmacao?.tipo === 'desativar' && (
        <ConfirmarComMotivo
          titulo="Desativar usuário"
          texto={<p>{`Desativar ${alvo.displayName} (${alvo.email})? Isso preserva o histórico, libera a vaga e encerra as sessões do usuário.`}</p>}
          motivoObrigatorio
          motivos={motivosOficiais.de('deactivate') ?? undefined}
          catalogoIndisponivel={motivosOficiais.indisponivel}
          rotuloDeConfirmar="Desativar"
          onConfirmar={confirmar}
          onCancelar={() => setConfirmacao(null)}
        />
      )}
      {confirmacao?.tipo === 'alterar-perfil' && (
        <ConfirmarComMotivo
          titulo={confirmacao.vinculos ? 'Associar à organização' : 'Alterar perfil'}
          texto={
            confirmacao.vinculos ? (
              <>
                <p>{`Associar ${alvo.displayName} (${alvo.email}) à organização, mantendo o mesmo cadastro e a mesma vaga:`}</p>
                <ul aria-label="Resumo da associação">
                  <li>Organização: {nomeDaOrganizacao(confirmacao.organizationId, organizacoes)}</li>
                  <li>Perfil: {rotuloDoPerfil(confirmacao.perfil)}</li>
                  <li>
                    Unidades e setores:{' '}
                    {confirmacao.vinculos.length === 0 ? 'nenhum vínculo restritivo (o acesso vale para a organização inteira, conforme o perfil)' : confirmacao.vinculos.map((v) => v.rotulo ?? 'Vínculo').join('; ')}
                  </li>
                </ul>
                <p className="discreto">Os vínculos são acrescentados aos que o usuário já tem nesta organização: não substituem nem removem nenhum. Eles restringem o acesso; não concedem permissão.</p>
              </>
            ) : (
              <p>{`Definir o perfil de ${alvo.displayName} em ${nomeDaOrganizacao(confirmacao.organizationId, organizacoes)} como ${rotuloDoPerfil(confirmacao.perfil)}? As permissões da organização passam a ser as do novo perfil.`}</p>
            )
          }
          motivoObrigatorio
          motivos={motivosOficiais.de('roleChange') ?? undefined}
          catalogoIndisponivel={motivosOficiais.indisponivel}
          perigo={false}
          rotuloDeConfirmar={confirmacao.vinculos ? 'Confirmar associação' : 'Confirmar perfil'}
          onConfirmar={confirmar}
          onCancelar={() => setConfirmacao(null)}
        />
      )}
      {confirmacao?.tipo === 'revogar-sessoes' && (
        <ConfirmarComMotivo
          titulo="Revogar sessões"
          texto={<p>{`Revogar todas as sessões abertas de ${alvo.displayName}? O usuário precisará entrar de novo.`}</p>}
          motivoObrigatorio={false}
          motivos={motivosOficiais.de('sessions') ?? undefined}
          rotuloDeConfirmar="Revogar sessões"
          onConfirmar={confirmar}
          onCancelar={() => setConfirmacao(null)}
        />
      )}
      {confirmacao?.tipo === 'permissao' && (
        <ConfirmarComMotivo
          titulo={confirmacao.titulo}
          texto={<p>{confirmacao.texto}</p>}
          motivoObrigatorio
          motivos={motivosOficiais.de('permission') ?? undefined}
          catalogoIndisponivel={motivosOficiais.indisponivel}
          perigo={false}
          rotuloDeConfirmar={confirmacao.rotulo}
          onConfirmar={confirmar}
          onCancelar={() => setConfirmacao(null)}
        />
      )}
      {confirmacao?.tipo === 'cancelar-admissao' && (
        <ConfirmarAcao
          titulo="Cancelar admissão"
          texto={`Cancelar a admissão de ${alvo.displayName}? O token de primeiro acesso deixa de valer e a vaga é liberada.`}
          rotuloDeConfirmar="Cancelar admissão"
          perigo
          onConfirmar={confirmar}
          onCancelar={() => setConfirmacao(null)}
        />
      )}
      {confirmacao?.tipo === 'retirar-vinculo' && (
        <ConfirmarComMotivo
          titulo="Retirar vínculo"
          texto={<p>{`Retirar o vínculo de ${alvo.displayName} com ${nomeDaOrganizacao(confirmacao.organizationId, organizacoes)}? O usuário perde o perfil e as permissões dessa organização.`}</p>}
          motivoObrigatorio
          motivos={motivosOficiais.de('roleRevoke') ?? undefined}
          catalogoIndisponivel={motivosOficiais.indisponivel}
          rotuloDeConfirmar="Retirar vínculo"
          onConfirmar={confirmar}
          onCancelar={() => setConfirmacao(null)}
        />
      )}
    </div>
  );

  async function emitirReadmissao() {
    await executar(async () => {
      const resultado = await api.readmitirUsuario(alvo.id);
      onToken('Token de primeiro acesso (readmissão)', quem, { token: resultado.token, expiresAt: resultado.expiresAt });
    });
  }
}
