import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import type { ApiClient } from '../../api/client';
import type { StructureChange } from '../../api/types';
import { LIMITE_DO_MOTIVO, mensagemDeErroDeEstrutura, motivoValido, situacaoDaEstrutura } from '../../estrutura';
import { Dialogo } from '../Dialogo';

/** A situação cadastral (Ativa/Inativa) e, quando é o caso, a operacional (bloqueada por estrutura superior inativa). */
export function EtiquetasDeSituacao({ estrutura, compartilhado = false }: { estrutura: { isActive?: boolean; isOperational?: boolean }; compartilhado?: boolean }) {
  const situacao = situacaoDaEstrutura(estrutura);
  return (
    <>
      <span className={situacao.ativa ? 'etiqueta' : 'etiqueta etiqueta-aviso'}>{situacao.rotulo}</span>
      {situacao.bloqueada && !compartilhado && <span className="etiqueta etiqueta-falha">Bloqueada por estrutura superior inativa</span>}
      {/* H06-FUN-02: num setor que atende outras organizações, esta indicação é a da organização RESPONSÁVEL; não diz o estado das organizações atendidas (BL-47, Etapa 07). */}
      {situacao.bloqueada && compartilhado && (
        <span
          className="etiqueta etiqueta-falha"
          title="Esta indicação vale para a organização responsável pelo setor. A situação em cada organização atendida não é apresentada nesta tela e não é afetada pela situação da responsável."
        >
          Bloqueado na organização responsável
        </span>
      )}
    </>
  );
}

/** Avisos informativos do cadastro (CNPJ duplicado): nunca bloqueiam. */
export function AvisosCadastrais({ avisos }: { avisos?: string[] }) {
  if (!avisos || avisos.length === 0) {
    return null;
  }
  return (
    <ul className="avisos-cadastrais" aria-label="Avisos do cadastro">
      {avisos.map((a) => (
        <li key={a} className="aviso">
          {a}
        </li>
      ))}
    </ul>
  );
}

export type FiltroDeSituacao = 'todas' | 'ativas' | 'inativas';

export function filtroParaApi(filtro: FiltroDeSituacao): boolean | undefined {
  return filtro === 'ativas' ? true : filtro === 'inativas' ? false : undefined;
}

export interface FiltrosDaLista {
  busca: string;
  situacao: FiltroDeSituacao;
}

export const SEM_FILTRO: FiltrosDaLista = { busca: '', situacao: 'todas' };

/** Busca por texto e filtro Ativas/Inativas/Todas, aplicados ao enviar. */
export function BarraDeFiltros({ rotuloDaBusca, valor, onAplicar, children }: { rotuloDaBusca: string; valor: FiltrosDaLista; onAplicar: (f: FiltrosDaLista) => void; children?: React.ReactNode }) {
  const [rascunho, setRascunho] = useState<FiltrosDaLista>(valor);
  function aplicar(evento: FormEvent) {
    evento.preventDefault();
    onAplicar(rascunho);
  }
  return (
    <form className="filtros acoes" role="search" aria-label={`Filtros: ${rotuloDaBusca}`} onSubmit={aplicar}>
      {children}
      <label>
        {rotuloDaBusca}
        <input type="search" value={rascunho.busca} onChange={(e) => setRascunho({ ...rascunho, busca: e.target.value })} />
      </label>
      <label>
        Situação
        <select value={rascunho.situacao} onChange={(e) => setRascunho({ ...rascunho, situacao: e.target.value as FiltroDeSituacao })}>
          <option value="todas">Todas</option>
          <option value="ativas">Ativas</option>
          <option value="inativas">Inativas</option>
        </select>
      </label>
      <button type="submit" className="btn">
        Filtrar
      </button>
    </form>
  );
}

interface DialogoDeSituacaoProps {
  /** "organização", "unidade" ou "setor". */
  tipo: string;
  nome: string;
  /** `true` = reativar; `false` = desativar. */
  ativar: boolean;
  onConfirmar: (motivo: string) => Promise<void>;
  onCancelar: () => void;
}

/**
 * Desativar ou reativar exige confirmação explícita E motivo (1 a 400 caracteres): sem exclusão física. O botão só habilita com os dois; o erro do servidor
 * aparece no próprio diálogo, que permanece aberto.
 */
export function DialogoDeSituacao({ tipo, nome, ativar, onConfirmar, onCancelar }: DialogoDeSituacaoProps) {
  const [motivo, setMotivo] = useState('');
  const [confirmado, setConfirmado] = useState(false);
  const [erro, setErro] = useState<string | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const emAndamento = useRef(false);
  const acao = ativar ? 'Reativar' : 'Desativar';
  const valido = confirmado && motivoValido(motivo);

  async function enviar(evento: FormEvent) {
    evento.preventDefault();
    if (!valido || emAndamento.current) {
      return;
    }
    emAndamento.current = true;
    setOcupado(true);
    setErro(null);
    try {
      await onConfirmar(motivo.trim());
    } catch (falha) {
      setErro(mensagemDeErroDeEstrutura(falha));
      setOcupado(false);
    } finally {
      emAndamento.current = false;
    }
  }

  return (
    <Dialogo titulo={`${acao} ${tipo}`} onFechar={onCancelar}>
      <form className="revisao-formulario" onSubmit={(e) => void enviar(e)}>
        <p>
          {ativar
            ? `Reativar ${tipo} "${nome}"? Ela volta a operar, se as estruturas superiores estiverem ativas.`
            : `Desativar ${tipo} "${nome}"? O cadastro e o histórico são preservados (não há exclusão), mas o que depende dela deixa de operar.`}
        </p>
        <label>
          Motivo (obrigatório)
          <textarea value={motivo} maxLength={LIMITE_DO_MOTIVO} rows={3} onChange={(e) => setMotivo(e.target.value)} required />
        </label>
        <span className="discreto">
          {motivo.trim().length} de {LIMITE_DO_MOTIVO} caracteres
        </span>
        <label className="linha-confirmacao">
          <input type="checkbox" checked={confirmado} onChange={(e) => setConfirmado(e.target.checked)} />
          Confirmo que desejo {ativar ? 'reativar' : 'desativar'} {tipo} "{nome}".
        </label>
        {erro && (
          <p className="erro-campo" role="alert">
            {erro}
          </p>
        )}
        <div className="acoes">
          <button type="submit" className={ativar ? 'btn btn-primario' : 'btn btn-perigo'} disabled={!valido || ocupado}>
            {acao}
          </button>
          <button type="button" className="btn" onClick={onCancelar}>
            Cancelar
          </button>
        </div>
      </form>
    </Dialogo>
  );
}

const ROTULO_ACAO: Record<string, string> = {
  Created: 'Criada',
  Updated: 'Alterada',
  Deactivated: 'Desativada',
  Reactivated: 'Reativada',
  CoverageChanged: 'Abrangência alterada',
  // Códigos reais gravados pelo backend (H06-UI-07): a operação aparece no idioma da interface.
  create: 'Criação',
  update: 'Alteração de dados',
  deactivate: 'Desativação',
  reactivate: 'Reativação',
  coverage: 'Alteração da abrangência',
};

const ROTULO_VALOR: Record<string, string> = {
  Own: 'somente a organização responsável',
  AllOrganization: 'toda a organização responsável',
  AllTenant: 'todas as organizações da empresa',
  Selected: 'organizações e unidades selecionadas',
  active: 'ativa',
  inactive: 'inativa',
  Headquarters: 'Matriz',
  Branch: 'Filial',
  Store: 'Loja',
  Office: 'Escritório',
  DistributionCenter: 'Centro de distribuição',
  Factory: 'Fábrica',
  Other: 'Outro',
  Unspecified: 'Não especificado',
};

const PADRAO_DE_ID = /(unit|org):([0-9a-fA-F-]{36})/g;

/**
 * H06-UI-07: traduz os valores técnicos do histórico (Own, AllTenant, Selected, unit:UUID, org:UUID...) para o idioma da interface, com o NOME da estrutura quando a pessoa pode ler. Estrutura que não pode ser identificada é descrita sem o UUID
 * ("unidade não identificada"): nada é inventado nem vaza para quem não pode ver. O texto original continua guardado no servidor, intacto.
 */
export function traduzirValorDoHistorico(texto: string | null | undefined, nomes: ReadonlyMap<string, string>): string {
  if (!texto) {
    return '';
  }
  const comNomes = texto.replace(PADRAO_DE_ID, (_t, tipo: string, id: string) => {
    const nome = nomes.get(id.toLowerCase());
    return nome ? `${tipo === 'unit' ? 'unidade' : 'organização'} ${nome}` : `${tipo === 'unit' ? 'unidade' : 'organização'} não identificada`;
  });
  return comNomes
    .split(/(\s*[|:,]\s*)/)
    .map((parte) => ROTULO_VALOR[parte.trim()] ?? parte)
    .join('')
    .replace(/(\s*\|\s*)+$/, ''); // campos vazios no fim do registro técnico não viram barras soltas
}

/** O histórico de alterações de uma estrutura: o que mudou, o motivo e quando. */
export function DialogoDeHistorico({ titulo, carregar, onFechar, api }: { titulo: string; carregar: () => Promise<StructureChange[]>; onFechar: () => void; api?: ApiClient }) {
  const [mudancas, setMudancas] = useState<StructureChange[] | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [nomes, setNomes] = useState<ReadonlyMap<string, string>>(new Map());
  const [responsaveis, setResponsaveis] = useState<ReadonlyMap<string, string>>(new Map());
  const carregarRef = useRef(carregar);
  carregarRef.current = carregar;
  const apiRef = useRef(api);
  apiRef.current = api;
  const idDaLista = useId();

  useEffect(() => {
    let vivo = true;
    carregarRef
      .current()
      .then(async (lidas) => {
        const lista = Array.isArray(lidas) ? lidas : [];
        if (!vivo) {
          return;
        }
        setMudancas(lista);
        const cliente = apiRef.current;
        if (!cliente) {
          return;
        }
        // Só o que a pessoa PODE ler resolve nome; o resto fica "não identificado" (H06-UI-07: nenhum UUID, nada inventado, nada vaza).
        const quem = [...new Set(lista.map((m) => m.actorUserId).filter((x): x is string => !!x))];
        const resolvidos = new Map<string, string>();
        await Promise.all(
          quem.map(async (id) => {
            try {
              const u = await cliente.obterUsuario(id);
              resolvidos.set(id, u.displayName);
            } catch {
              // sem permissão para ler este usuário: continua "não identificado"
            }
          }),
        );
        if (vivo) {
          setResponsaveis(resolvidos);
        }
        const temId = new RegExp(PADRAO_DE_ID.source);
        if (lista.some((m) => temId.test(`${m.previous ?? ''} ${m.next ?? ''}`))) {
          const mapa = new Map<string, string>();
          try {
            const orgs = await cliente.listarOrganizacoes({});
            for (const o of Array.isArray(orgs) ? orgs : []) {
              mapa.set(o.id.toLowerCase(), o.name);
              const unidades = await cliente.listarUnidades(o.id, {}).catch(() => []);
              for (const u of Array.isArray(unidades) ? unidades : []) {
                mapa.set(u.id.toLowerCase(), u.name);
              }
            }
          } catch {
            // sem leitura: os nomes ficam "não identificados"
          }
          if (vivo) {
            setNomes(mapa);
          }
        }
      })
      .catch((falha: unknown) => vivo && setErro(mensagemDeErroDeEstrutura(falha)));
    return () => {
      vivo = false;
    };
  }, []);

  return (
    <Dialogo titulo={titulo} onFechar={onFechar}>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {mudancas === null && !erro && <p className="discreto">Carregando...</p>}
      {mudancas?.length === 0 && <p className="discreto">Nenhuma alteração registrada.</p>}
      {mudancas && mudancas.length > 0 && (
        <ul className="historico-estrutura" aria-labelledby={idDaLista}>
          {mudancas.map((m) => (
            <li key={m.id}>
              <strong>{ROTULO_ACAO[m.action] ?? m.action}</strong> <span className="discreto">{new Date(m.occurredAt).toLocaleString('pt-BR')}</span>
              <div className="discreto">
                Responsável: {m.actorUserId ? (responsaveis.get(m.actorUserId) ?? 'usuário não identificado') : 'não registrado'}
              </div>
              {m.reason && <div>Motivo: {m.reason}</div>}
              {m.previous && <div className="discreto">Antes: {traduzirValorDoHistorico(m.previous, nomes)}</div>}
              {m.next && <div className="discreto">Depois: {traduzirValorDoHistorico(m.next, nomes)}</div>}
            </li>
          ))}
        </ul>
      )}
      <span id={idDaLista} className="sr-only">
        Histórico de alterações
      </span>
      <div className="acoes">
        <button type="button" className="btn" onClick={onFechar}>
          Fechar
        </button>
      </div>
    </Dialogo>
  );
}

/**
 * Carrega dados de uma lista. Os dados guardam a chave dos filtros em que foram lidos: ao trocar de filtro ou de organização, o que veio de outra chave não aparece
 * (nem uma resposta atrasada o grava). `recarregar` relê com os mesmos filtros.
 */
export function useCarga<T>(chave: string, carregar: () => Promise<T>): { dados: T | null; erro: string | null; recarregar: () => void } {
  const [estado, setEstado] = useState<{ chave: string; dados: T | null; erro: string | null }>({ chave: '', dados: null, erro: null });
  const [recarga, setRecarga] = useState(0);
  const carregarRef = useRef(carregar);
  carregarRef.current = carregar;

  useEffect(() => {
    let vivo = true;
    carregarRef
      .current()
      .then((dados) => vivo && setEstado({ chave, dados, erro: null }))
      .catch((falha: unknown) => vivo && setEstado({ chave, dados: null, erro: mensagemDeErroDeEstrutura(falha) }));
    return () => {
      vivo = false;
    };
  }, [chave, recarga]);

  const atual = estado.chave === chave;
  return { dados: atual ? estado.dados : null, erro: atual ? estado.erro : null, recarregar: () => setRecarga((r) => r + 1) };
}

/** Um bloco de formulário de dados cadastrais num diálogo, com o erro do servidor visível e o envio protegido contra clique duplo. */
export function FormularioEmDialogo({
  titulo,
  rotuloDoEnvio,
  podeEnviar = true,
  onEnviar,
  onCancelar,
  children,
}: {
  titulo: string;
  rotuloDoEnvio: string;
  podeEnviar?: boolean;
  onEnviar: () => Promise<void>;
  onCancelar: () => void;
  children: React.ReactNode;
}) {
  const [erro, setErro] = useState<string | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const emAndamento = useRef(false);

  async function enviar(evento: FormEvent) {
    evento.preventDefault();
    if (emAndamento.current) {
      return;
    }
    emAndamento.current = true;
    setOcupado(true);
    setErro(null);
    try {
      await onEnviar();
    } catch (falha) {
      setErro(mensagemDeErroDeEstrutura(falha));
      setOcupado(false);
    } finally {
      emAndamento.current = false;
    }
  }

  return (
    <Dialogo titulo={titulo} onFechar={onCancelar}>
      <form className="revisao-formulario" onSubmit={(e) => void enviar(e)}>
        {children}
        {erro && (
          <p className="erro-campo" role="alert">
            {erro}
          </p>
        )}
        <div className="acoes">
          <button type="submit" className="btn btn-primario" disabled={ocupado || !podeEnviar}>
            {rotuloDoEnvio}
          </button>
          <button type="button" className="btn" onClick={onCancelar}>
            Cancelar
          </button>
        </div>
      </form>
    </Dialogo>
  );
}
