import { useEffect, useRef, useState, type FormEvent } from 'react';
import type { ApiClient } from '../api/client';
import type { AdmissionOverride, AdmissionResult, AssociationResult, CurrentUser, LookupResult, OrganizationSummary, PermissionCatalog, PermissionEffect, StructureLinkInput } from '../api/types';
import {
  MENSAGEM_DE_IDENTIFICACAO_INVALIDADA,
  MENSAGEM_DE_RESULTADO_AMBIGUO,
  mensagemDeErroDeUsuario,
  organizacoesCom,
  perfilExigePermissaoDePerfil,
  pode,
  resultadoAmbiguo,
} from '../usuarios';
import { AssociarPessoa } from './AssociarPessoa';
import { Dialogo } from './Dialogo';
import { SeletorDeVinculos, abrangenciaParcial } from './estrutura/SeletorDeVinculos';
import { useMotivos } from './MotivosOficiais';
import { PerfisDoCadastro } from './PerfisDoCadastro';

interface Props {
  api: ApiClient;
  me: CurrentUser;
  organizacoes: OrganizationSummary[];
  catalogo: PermissionCatalog | null;
  onCriado: (resultado: AdmissionResult) => void;
  /** DE-E07-A04: a pessoa já existia e foi associada à organização (sem cadastro novo e sem vaga nova). */
  onAssociada: (resultado: AssociationResult) => void;
  onCancelar: () => void;
}

type Fase =
  | { tipo: 'email' }
  | { tipo: 'novo' }
  | { tipo: 'associar'; nome: string; referencia: string }
  | { tipo: 'jaMembro' }
  | { tipo: 'naoElegivel' };

/**
 * Cadastro e associação (07.1 B3 e DE-E07-A04). Primeiro o e-mail COMPLETO: o servidor diz se a pessoa é nova (segue o cadastro simplificado: nome e perfil; vínculos obrigatórios para quem tem abrangência parcial; Avançado recolhido; tudo na MESMA requisição
 * de admissão, BL-38), se já existe e pode ser associada à organização (fluxo de associação: perfil, vínculos, motivo e confirmação, sem vaga nova), ou se não há o que fazer por aqui. A organização é escolhida sozinha quando só há uma autorizada.
 * Trocar de organização ou de e-mail descarta o resultado da verificação; a resposta de uma verificação antiga nunca vale para a atual.
 */
export function NovoUsuario({ api, me, organizacoes, catalogo, onCriado, onAssociada, onCancelar }: Props) {
  const permitidas = organizacoesCom(me, 'UserManage', organizacoes);
  const [nome, setNome] = useState('');
  const [email, setEmail] = useState('');
  const [fase, setFase] = useState<Fase>({ tipo: 'email' });
  const [localizando, setLocalizando] = useState(false);
  const [escolhida, setEscolhida] = useState('');
  const [perfil, setPerfil] = useState<string>('Attendant');
  const [vinculos, setVinculos] = useState<StructureLinkInput[]>([]);
  const [ajustes, setAjustes] = useState<AdmissionOverride[]>([]);
  const [novoAjuste, setNovoAjuste] = useState<{ permission: string; effect: PermissionEffect; reason: string }>({ permission: '', effect: 'Deny', reason: '' });
  const [erro, setErro] = useState<string | null>(null);
  const [ambiguo, setAmbiguo] = useState(false);
  const [enviando, setEnviando] = useState(false);
  const emAndamento = useRef(false);
  const verificacao = useRef(0);
  const campoDoEmail = useRef<HTMLInputElement>(null);
  const motivosOficiais = useMotivos();
  const motivosDoAjuste = motivosOficiais.de('permission');

  // Uma única organização autorizada é selecionada sozinha; com várias, a pessoa escolhe; uma escolha que deixou de ser autorizada (lista mudou) é descartada.
  const organizacao = permitidas.length === 1 ? permitidas[0]!.id : permitidas.some((o) => o.id === escolhida) ? escolhida : '';
  const nomeDaOrganizacao = permitidas.find((o) => o.id === organizacao)?.name ?? '';
  const parcial = organizacao !== '' && abrangenciaParcial(me.restrictedOrganizationIds, organizacao);
  const podeAjustar = organizacao !== '' && pode(me, 'UserPermissionManage', organizacao);

  // Trocar de organização descarta a verificação, vínculos e ajustes: pertencem à organização anterior (e invalida qualquer resposta ainda em voo).
  useEffect(() => {
    verificacao.current += 1;
    setFase({ tipo: 'email' });
    setLocalizando(false);
    setVinculos([]);
    setAjustes([]);
    setNovoAjuste({ permission: '', effect: 'Deny', reason: '' });
    setErro(null);
  }, [organizacao]);

  // O foco entra no e-mail ao abrir (o diálogo foca a si mesmo primeiro; este efeito roda depois dele).
  useEffect(() => {
    campoDoEmail.current?.focus();
  }, []);

  // Um perfil que deixou de ser permitido para a organização escolhida volta ao padrão.
  useEffect(() => {
    if (perfilExigePermissaoDePerfil(perfil) && !podeAjustar) {
      setPerfil('Attendant');
    }
  }, [perfil, podeAjustar]);

  const permissoesDeOrganizacao = (catalogo?.permissions ?? []).filter((p) => !p.tenantOnly);
  const rotuloDaPermissao = (id: string) => catalogo?.permissions.find((p) => p.permission === id)?.label ?? id;
  const faltaVinculo = parcial && vinculos.length === 0;
  const podeEnviar = !enviando && !ambiguo && organizacao !== '' && !faltaVinculo;

  function trocarEmail() {
    verificacao.current += 1;
    setFase({ tipo: 'email' });
    setLocalizando(false);
    setErro(null);
    setAmbiguo(false);
  }

  // E071-18-01: a identificação confirmada deixou de valer: volta ao e-mail, sem dados pessoais, orientando a consultar e confirmar de novo.
  function identificacaoInvalidada() {
    verificacao.current += 1;
    setFase({ tipo: 'email' });
    setLocalizando(false);
    setErro(MENSAGEM_DE_IDENTIFICACAO_INVALIDADA);
  }

  async function localizar(evento: FormEvent) {
    evento.preventDefault();
    if (localizando || organizacao === '' || email.trim() === '') {
      return;
    }
    const minha = ++verificacao.current;
    setLocalizando(true);
    setErro(null);
    try {
      const achada: LookupResult = await api.localizarPessoa(organizacao, email.trim());
      if (minha !== verificacao.current) {
        return; // resposta de uma verificação antiga (organização ou e-mail trocados): descartada
      }
      if (achada.outcome === 'NotFound') {
        setFase({ tipo: 'novo' });
      } else if (achada.outcome === 'Eligible' && achada.reference) {
        setFase({ tipo: 'associar', nome: achada.displayName ?? email.trim(), referencia: achada.reference });
      } else if (achada.outcome === 'Eligible') {
        setFase({ tipo: 'naoElegivel' }); // elegível sem referência (servidor sem a chave): nada a confirmar
      } else if (achada.outcome === 'AlreadyMember') {
        setFase({ tipo: 'jaMembro' });
      } else {
        setFase({ tipo: 'naoElegivel' });
      }
    } catch (falha) {
      if (minha === verificacao.current) {
        setErro(mensagemDeErroDeUsuario(falha));
      }
    } finally {
      if (minha === verificacao.current) {
        setLocalizando(false);
      }
    }
  }

  function adicionarAjuste() {
    if (novoAjuste.permission === '' || novoAjuste.reason === '' || ajustes.some((a) => a.permission === novoAjuste.permission)) {
      return;
    }
    setAjustes([...ajustes, { permission: novoAjuste.permission, effect: novoAjuste.effect, reason: novoAjuste.reason }]);
    setNovoAjuste({ permission: '', effect: 'Deny', reason: '' });
  }

  async function enviar(evento: FormEvent) {
    evento.preventDefault();
    if (emAndamento.current || !podeEnviar || fase.tipo !== 'novo') {
      return;
    }
    emAndamento.current = true;
    setEnviando(true);
    setErro(null);
    try {
      const resultado = await api.admitirUsuario(organizacao, {
        email: email.trim(),
        displayName: nome.trim(),
        role: perfil,
        ...(vinculos.length > 0 ? { structureLinks: vinculos } : {}),
        ...(ajustes.length > 0 ? { permissionOverrides: ajustes, confirmed: true } : {}),
      });
      onCriado(resultado);
    } catch (falha) {
      if (resultadoAmbiguo(falha)) {
        // Nunca repete sozinho nem afirma o desfecho: o formulário fica bloqueado até a pessoa conferir a lista e fechar o diálogo.
        setAmbiguo(true);
        setErro(MENSAGEM_DE_RESULTADO_AMBIGUO);
      } else {
        setErro(mensagemDeErroDeUsuario(falha));
      }
    } finally {
      emAndamento.current = false;
      setEnviando(false);
    }
  }

  if (permitidas.length === 0) {
    return (
      <Dialogo titulo="Cadastrar usuário" onFechar={onCancelar}>
        <p role="alert" className="aviso">
          Você não tem autorização para cadastrar usuários em nenhuma organização. Peça a um administrador que conceda essa autorização.
        </p>
        <div className="acoes">
          <button type="button" className="btn" onClick={onCancelar}>
            Fechar
          </button>
        </div>
      </Dialogo>
    );
  }

  const bloqueiaEmail = fase.tipo !== 'email';

  return (
    <Dialogo titulo="Cadastrar usuário" onFechar={onCancelar}>
      <form className="revisao-formulario" onSubmit={(e) => void (fase.tipo === 'novo' ? enviar(e) : localizar(e))}>
        {permitidas.length === 1 ? (
          <p className="discreto">
            Organização: <strong>{nomeDaOrganizacao}</strong>
          </p>
        ) : (
          <label>
            Organização
            <select value={organizacao} onChange={(e) => setEscolhida(e.target.value)} required disabled={ambiguo}>
              <option value="">Escolha a organização</option>
              {permitidas.map((o) => (
                <option key={o.id} value={o.id}>
                  {o.name}
                </option>
              ))}
            </select>
          </label>
        )}

        <label>
          E-mail
          <input
            type="email"
            ref={campoDoEmail}
            value={email}
            // Editar o e-mail invalida qualquer verificação em voo (a resposta de um e-mail antigo nunca vale para o novo); durante a verificação o campo fica travado.
            onChange={(e) => {
              verificacao.current += 1;
              setEmail(e.target.value);
            }}
            required
            maxLength={320}
            autoComplete="off"
            readOnly={bloqueiaEmail || localizando}
            disabled={ambiguo}
            aria-describedby="ajuda-do-email"
          />
        </label>
        <p id="ajuda-do-email" className="discreto">
          Informe o e-mail completo. Se a pessoa já existir nesta empresa, você poderá dar a ela acesso a esta organização sem novo cadastro e sem nova vaga.
        </p>

        {fase.tipo === 'email' && (
          <div className="acoes">
            <button type="submit" className="btn btn-primario" disabled={localizando || organizacao === '' || email.trim() === ''}>
              {localizando ? 'Verificando...' : 'Continuar'}
            </button>
            <button type="button" className="btn" onClick={onCancelar}>
              Cancelar
            </button>
          </div>
        )}

        {fase.tipo === 'jaMembro' && (
          <>
            <p className="aviso" role="status">
              Esta pessoa já tem acesso a {nomeDaOrganizacao}. Para alterar o perfil dela, abra-a na lista de usuários.
            </p>
            <div className="acoes">
              <button type="button" className="btn" onClick={trocarEmail}>
                Trocar e-mail
              </button>
              <button type="button" className="btn" onClick={onCancelar}>
                Fechar
              </button>
            </div>
          </>
        )}

        {fase.tipo === 'naoElegivel' && (
          <>
            <p className="aviso" role="status">
              Esta pessoa não pode ser cadastrada nem associada por aqui. Se precisar, use as opções de administração de usuários já existentes.
            </p>
            <div className="acoes">
              <button type="button" className="btn" onClick={trocarEmail}>
                Trocar e-mail
              </button>
              <button type="button" className="btn" onClick={onCancelar}>
                Fechar
              </button>
            </div>
          </>
        )}

        {fase.tipo === 'novo' && (
          <>
            <label>
              Nome completo
              <input value={nome} onChange={(e) => setNome(e.target.value)} required maxLength={200} disabled={ambiguo} />
            </label>

            <PerfisDoCadastro perfil={perfil} onChange={setPerfil} podeEscolherPerfilAlto={podeAjustar} catalogo={catalogo} desabilitado={ambiguo} />

            {organizacao !== '' && parcial && (
              <SeletorDeVinculos key={organizacao} api={api} operadorId={me.id} organizacaoId={organizacao} nomeDaOrganizacao={nomeDaOrganizacao} obrigatorio valor={vinculos} onChange={setVinculos} desabilitado={ambiguo} />
            )}

            {organizacao !== '' && (
              <details>
                <summary>Avançado</summary>
                {!parcial && (
                  <SeletorDeVinculos key={organizacao} api={api} organizacaoId={organizacao} nomeDaOrganizacao={nomeDaOrganizacao} obrigatorio={false} valor={vinculos} onChange={setVinculos} desabilitado={ambiguo} />
                )}
                {podeAjustar ? (
                  <fieldset className="ajustes-do-cadastro">
                    <legend>Permissões individuais (opcional)</legend>
                    {motivosOficiais.indisponivel && (
                      <p className="erro-campo" role="alert">
                        {motivosOficiais.indisponivel}{' '}
                        <button type="button" className="btn btn-pequeno" onClick={motivosOficiais.recarregar}>
                          Tentar de novo
                        </button>
                      </p>
                    )}
                    <p className="discreto">Concessões acrescentam uma permissão ao perfil; restrições a retiram. Uma restrição sempre prevalece sobre uma concessão.</p>
                    {ajustes.length > 0 && (
                      <ul className="lista-vinculos" aria-label="Ajustes escolhidos">
                        {ajustes.map((a) => (
                          <li key={a.permission}>
                            <span className="permissao-nome">
                              {a.effect === 'Grant' ? 'Conceder' : 'Restringir'}: {rotuloDaPermissao(a.permission)}
                            </span>
                            <button type="button" className="btn btn-pequeno" disabled={ambiguo} onClick={() => setAjustes(ajustes.filter((x) => x.permission !== a.permission))}>
                              Remover ajuste
                            </button>
                          </li>
                        ))}
                      </ul>
                    )}
                    <div className="acoes filtros">
                      <label>
                        Permissão
                        <select value={novoAjuste.permission} disabled={ambiguo} onChange={(e) => setNovoAjuste({ ...novoAjuste, permission: e.target.value })}>
                          <option value="">Escolha</option>
                          {permissoesDeOrganizacao.map((p) => (
                            <option key={p.permission} value={p.permission}>
                              {p.label}
                            </option>
                          ))}
                        </select>
                      </label>
                      <label>
                        Efeito
                        <select value={novoAjuste.effect} disabled={ambiguo} onChange={(e) => setNovoAjuste({ ...novoAjuste, effect: e.target.value as PermissionEffect })}>
                          <option value="Deny">Restringir</option>
                          <option value="Grant">Conceder</option>
                        </select>
                      </label>
                      <label>
                        Motivo
                        <select value={novoAjuste.reason} disabled={ambiguo || motivosDoAjuste === null} onChange={(e) => setNovoAjuste({ ...novoAjuste, reason: e.target.value })}>
                          <option value="">Escolha o motivo</option>
                          {(motivosDoAjuste ?? []).map((m) => (
                            <option key={m.codigo} value={m.codigo}>
                              {m.descricao}
                            </option>
                          ))}
                        </select>
                      </label>
                      <button type="button" className="btn" disabled={ambiguo || motivosDoAjuste === null || novoAjuste.permission === '' || novoAjuste.reason === ''} onClick={adicionarAjuste}>
                        Adicionar ajuste
                      </button>
                    </div>
                  </fieldset>
                ) : (
                  <p className="discreto">Ajustes individuais de permissão exigem autorização para administrar permissões nesta organização.</p>
                )}
              </details>
            )}

            <p className="discreto">O usuário nasce pendente, ocupa uma vaga e recebe um token de primeiro acesso para definir a própria senha.</p>
            <div className="acoes">
              <button type="submit" className="btn btn-primario" disabled={!podeEnviar}>
                {enviando ? 'Cadastrando...' : 'Cadastrar'}
              </button>
              <button type="button" className="btn" onClick={ambiguo ? onCancelar : trocarEmail}>
                {ambiguo ? 'Fechar e conferir a lista' : 'Trocar e-mail'}
              </button>
            </div>
          </>
        )}

        {erro && fase.tipo !== 'associar' && (
          <p className="erro-campo" role="alert">
            {erro}
          </p>
        )}
      </form>

      {fase.tipo === 'associar' && (
        <AssociarPessoa
          api={api}
          organizacaoId={organizacao}
          organizacaoNome={nomeDaOrganizacao}
          referencia={fase.referencia}
          nomeDaPessoa={fase.nome}
          vinculosObrigatorios={parcial}
          operadorId={me.id}
          podeEscolherPerfilAlto={podeAjustar}
          catalogo={catalogo}
          onAssociada={onAssociada}
          onTrocarEmail={trocarEmail}
          onIdentificacaoInvalidada={identificacaoInvalidada}
        />
      )}
    </Dialogo>
  );
}
