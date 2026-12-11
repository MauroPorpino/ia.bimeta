import { useEffect, useState, type FormEvent, type ReactNode } from 'react';
import { descreverErroPlataforma, type PlataformaApi } from './api';
import {
  ROTULO_CONDICAO,
  ROTULO_FASE,
  ROTULO_HISTORICO,
  descreverDisponiveis,
  descreverLimite,
  formatarDataComercial,
  formatarExato,
  formatarMoeda,
  formatarPercentual,
  primeiroDoMesSeguinte,
  type Calculation,
  type CommercialIssue,
  type CommercialSignal,
  type CompanyCommercial,
  type Composition,
  type ContractHistory,
  type ExpansionResult,
  type PriceTableDetail,
  type PriceTableSummary,
  type QuoteResult,
  type ReadjustmentResult,
  type ReasonGroup,
  type ReductionResult,
} from './comercial-modelo';
import type { PlatformMe } from './types';
import { temPermissao } from './util';

// Etapa 07.2A (B4): a área Comercial do painel da plataforma. Tudo aqui é REGISTRO PREPARATÓRIO: nada altera limite, vagas, usuários, sessões nem situação de empresa.
// Nenhuma aritmética monetária no frontend: os valores vêm do backend como cadeias e só são formatados. As ações aparecem conforme as permissões efetivas (a API decide).

type Aba = 'tabelas' | 'contratos' | 'simulador';

interface Props {
  api: PlataformaApi;
  me: PlatformMe;
}

export const AVISO_PREPARATORIO = 'Registro preparatório — não altera vagas, limite nem situação da empresa.';

export function Comercial({ api, me }: Props) {
  const [aba, setAba] = useState<Aba>('tabelas');
  const [motivos, setMotivos] = useState<ReasonGroup[]>([]);
  const [tabelas, setTabelas] = useState<PriceTableSummary[] | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [recarga, setRecarga] = useState(0);

  useEffect(() => {
    let ativo = true;
    Promise.all([api.motivosComerciais(), api.tabelasComerciais()])
      .then(([m, t]) => {
        if (ativo) {
          setMotivos(m);
          setTabelas(t);
        }
      })
      .catch((f) => ativo && setErro(descreverErroPlataforma(f)));
    return () => {
      ativo = false;
    };
  }, [api, recarga]);

  return (
    <div className="pl-pagina">
      <h2>Comercial</h2>
      <p className="aviso" role="note">
        {AVISO_PREPARATORIO}
      </p>
      <div className="abas" role="tablist" aria-label="Áreas comerciais">
        {(
          [
            ['tabelas', 'Tabelas'],
            ['contratos', 'Contratos'],
            ['simulador', 'Simulador'],
          ] as Array<[Aba, string]>
        ).map(([chave, rotulo]) => (
          <button key={chave} type="button" role="tab" aria-selected={aba === chave} className={aba === chave ? 'aba ativa' : 'aba'} onClick={() => setAba(chave)}>
            {rotulo}
          </button>
        ))}
      </div>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {aba === 'tabelas' && <Tabelas api={api} me={me} motivos={motivos} tabelas={tabelas} onMudou={() => setRecarga((r) => r + 1)} />}
      {aba === 'contratos' && <Contratos api={api} me={me} motivos={motivos} tabelas={tabelas ?? []} />}
      {aba === 'simulador' && <Simulador api={api} tabelas={tabelas ?? []} />}
    </div>
  );
}

// ---------- Componentes comuns ----------

function SeletorDeMotivo({ motivos, operacao, valor, onMudar, rotulo = 'Motivo' }: { motivos: ReasonGroup[]; operacao: string; valor: string; onMudar: (v: string) => void; rotulo?: string }) {
  const grupo = motivos.find((g) => g.operation === operacao);
  return (
    <label>
      {rotulo}
      <select value={valor} onChange={(e) => onMudar(e.target.value)} required>
        <option value="">Escolha o motivo</option>
        {(grupo?.reasons ?? []).map((r) => (
          <option key={r.code} value={r.code}>
            {r.description}
          </option>
        ))}
      </select>
    </label>
  );
}

function Sinais({ sinais }: { sinais: CommercialSignal[] }) {
  if (sinais.length === 0) {
    return null;
  }
  return (
    <ul className="faixa-erros" aria-label="Avisos do cálculo">
      {sinais.map((s) => (
        <li key={s.code + s.message} className="faixa-erro">
          {s.message}
        </li>
      ))}
    </ul>
  );
}

/** A composição DISCRIMINADA (§6.4): a negociada nunca é apresentada como desconto (nem "desconto negativo"). */
export function ComposicaoView({ c }: { c: Composition }) {
  switch (c.variant) {
    case 'TableOnly':
      return (
        <dl className="pl-dl">
          <dt>Mensalidade pela tabela</dt>
          <dd>{formatarMoeda(c.monthly)}</dd>
        </dl>
      );
    case 'PercentDiscount':
      return (
        <dl className="pl-dl">
          <dt>Valor bruto</dt>
          <dd>{formatarMoeda(c.gross)}</dd>
          <dt>Desconto ({formatarPercentual(c.percent)})</dt>
          <dd>{formatarMoeda(c.discount)}</dd>
          <dt>Mensalidade</dt>
          <dd>
            <strong>{formatarMoeda(c.monthly)}</strong> <span className="discreto">(exato antes do arredondamento: {formatarExato(c.monthlyExact)})</span>
          </dd>
        </dl>
      );
    case 'FixedDiscount':
      return (
        <dl className="pl-dl">
          <dt>Valor bruto</dt>
          <dd>{formatarMoeda(c.gross)}</dd>
          <dt>Desconto fixo contratado</dt>
          <dd>{formatarMoeda(c.fixedAmount)}</dd>
          <dt>Desconto aplicado</dt>
          <dd>{formatarMoeda(c.discount)}</dd>
          <dt>Mensalidade</dt>
          <dd>
            <strong>{formatarMoeda(c.monthly)}</strong>
            {c.reviewRequired && <span className="etiqueta etiqueta-aviso"> revisão comercial obrigatória</span>}
          </dd>
        </dl>
      );
    case 'NegotiatedFee':
      return (
        <dl className="pl-dl">
          <dt>Referência da tabela</dt>
          <dd>{formatarMoeda(c.reference)}</dd>
          <dt>Mensalidade negociada</dt>
          <dd>
            <strong>{formatarMoeda(c.monthly)}</strong>
          </dd>
          <dt>Diferença em relação à tabela</dt>
          <dd>
            {c.direction === 'equal'
              ? 'igual à tabela'
              : `${c.direction === 'above' ? 'acima da tabela' : 'abaixo da tabela'}: ${formatarMoeda(c.variation.replace(/^-/, ''))}`}
          </dd>
        </dl>
      );
  }
}

function CalculoView({ calc, titulo }: { calc: Calculation; titulo?: ReactNode }) {
  return (
    <div className="pl-bloco-separado">
      {titulo && <h4>{titulo}</h4>}
      <div className="pl-tabela-rolagem">
        <table className="tabela-execucoes" aria-label="Parcelas por faixa">
          <thead>
            <tr>
              <th>Faixa</th>
              <th>Preço unitário</th>
              <th>Licenças na faixa</th>
              <th>Subtotal</th>
            </tr>
          </thead>
          <tbody>
            {calc.portions
              .filter((p) => p.quantity > 0)
              .map((p) => (
                <tr key={p.index}>
                  <td>
                    {p.from} a {p.to ?? 'sem limite'}
                  </td>
                  <td>{formatarMoeda(p.unitPrice)}</td>
                  <td>{p.quantity}</td>
                  <td>{formatarMoeda(p.subtotal)}</td>
                </tr>
              ))}
          </tbody>
        </table>
      </div>
      <p>
        {calc.quantity} licença(s) — referência da tabela: <strong>{formatarMoeda(calc.tableReference)}</strong>
      </p>
      <ComposicaoView c={calc.composition} />
      <p className="discreto">Regra de cálculo: {calc.calculationRuleVersion}</p>
    </div>
  );
}

function Problemas({ problemas }: { problemas: CommercialIssue[] }) {
  if (problemas.length === 0) {
    return null;
  }
  return (
    <ul className="faixa-erros" role="alert">
      {problemas.map((p, i) => (
        <li key={`${p.code}-${p.index ?? 'x'}-${i}`} className="faixa-erro">
          {p.index !== null && p.index !== undefined ? `Faixa ${p.index + 1}: ` : ''}
          {p.message}
        </li>
      ))}
    </ul>
  );
}

// ---------- Tabelas (B1) ----------

interface LinhaDeFaixa {
  from: string;
  to: string;
  unitPrice: string;
}

function Tabelas({ api, me, motivos, tabelas, onMudou }: { api: PlataformaApi; me: PlatformMe; motivos: ReasonGroup[]; tabelas: PriceTableSummary[] | null; onMudou: () => void }) {
  const pode = temPermissao(me, 'PlatformPriceTableManage');
  const [aberta, setAberta] = useState<string | null>(null);
  const [nome, setNome] = useState('');
  const [erro, setErro] = useState<string | null>(null);

  async function criar(e: FormEvent) {
    e.preventDefault();
    setErro(null);
    try {
      const d = await api.criarTabelaComercial({ name: nome.trim() });
      setNome('');
      onMudou();
      setAberta(d.table.id);
    } catch (f) {
      setErro(descreverErroPlataforma(f));
    }
  }

  if (aberta) {
    return <DetalheDaTabela api={api} me={me} motivos={motivos} id={aberta} onVoltar={() => { setAberta(null); onMudou(); }} />;
  }

  return (
    <section aria-label="Tabelas comerciais">
      {pode && (
        <form className="filtros pl-filtros" onSubmit={criar} aria-label="Nova tabela comercial">
          <label>
            Nova tabela
            <input value={nome} onChange={(e) => setNome(e.target.value)} placeholder="Nome da tabela" required maxLength={120} />
          </label>
          <button type="submit" className="btn">
            Criar
          </button>
        </form>
      )}
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {!tabelas && <p className="discreto">Carregando tabelas...</p>}
      {tabelas && tabelas.length === 0 && <p className="discreto">Nenhuma tabela comercial cadastrada.</p>}
      {tabelas && tabelas.length > 0 && (
        <div className="pl-tabela-rolagem">
          <table className="tabela-execucoes">
            <thead>
              <tr>
                <th>Tabela</th>
                <th>Moeda</th>
                <th>Versão vigente</th>
                <th>Situação</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {tabelas.map((t) => (
                <tr key={t.id}>
                  <td>
                    {t.name} {t.isDefault && <span className="etiqueta">padrão</span>}
                  </td>
                  <td>{t.currency}</td>
                  <td>{t.currentVersionNumber ? `v${t.currentVersionNumber}` : 'nenhuma vigente'}</td>
                  <td>{t.status === 'Active' ? 'Ativa' : 'Arquivada'}</td>
                  <td>
                    <button type="button" className="btn btn-pequeno" onClick={() => setAberta(t.id)}>
                      Abrir
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

function DetalheDaTabela({ api, me, motivos, id, onVoltar }: { api: PlataformaApi; me: PlatformMe; motivos: ReasonGroup[]; id: string; onVoltar: () => void }) {
  const pode = temPermissao(me, 'PlatformPriceTableManage');
  const [dados, setDados] = useState<PriceTableDetail | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [motivo, setMotivo] = useState('');
  const [acao, setAcao] = useState<'padrao' | 'arquivar' | null>(null);

  useEffect(() => {
    let ativo = true;
    api
      .tabelaComercial(id)
      .then((d) => ativo && setDados(d))
      .catch((f) => ativo && setErro(descreverErroPlataforma(f)));
    return () => {
      ativo = false;
    };
  }, [api, id]);

  async function executar(f: () => Promise<PriceTableDetail>) {
    setErro(null);
    try {
      setDados(await f());
      setAcao(null);
      setMotivo('');
    } catch (falha) {
      setErro(descreverErroPlataforma(falha));
    }
  }

  if (!dados) {
    return erro ? (
      <p className="erro-campo" role="alert">
        {erro}
      </p>
    ) : (
      <p className="discreto">Carregando...</p>
    );
  }

  const rascunho = dados.versions.find((v) => v.status === 'Draft');
  const vigente = dados.versions.find((v) => v.isCurrent);
  const ativa = dados.table.status === 'Active';

  return (
    <section aria-label={`Tabela ${dados.table.name}`}>
      <div className="pl-titulo-linha">
        <h3>
          {dados.table.name} {dados.table.isDefault && <span className="etiqueta">padrão</span>}
        </h3>
        <button type="button" className="btn btn-pequeno" onClick={onVoltar}>
          Voltar
        </button>
      </div>
      <p className="discreto">
        Moeda {dados.table.currency} · data comercial de hoje {formatarDataComercial(dados.commercialToday)} ({dados.commercialTimeZone})
      </p>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {pode && ativa && (
        <div className="acoes">
          {!rascunho && (
            <button type="button" className="btn btn-pequeno" onClick={() => void executar(() => api.novaVersao(id, vigente?.id ?? dados.versions[0]?.id))}>
              Nova versão (rascunho)
            </button>
          )}
          {!dados.table.isDefault && (
            <button type="button" className="btn btn-pequeno" onClick={() => setAcao('padrao')}>
              Definir como padrão
            </button>
          )}
          {!dados.table.isDefault && (
            <button type="button" className="btn btn-pequeno" onClick={() => setAcao('arquivar')}>
              Arquivar
            </button>
          )}
        </div>
      )}
      {acao && (
        <form
          className="pl-form-estreito"
          aria-label={acao === 'padrao' ? 'Definir tabela padrão' : 'Arquivar tabela'}
          onSubmit={(e) => {
            e.preventDefault();
            void executar(() => (acao === 'padrao' ? api.definirTabelaPadrao(id, motivo) : api.arquivarTabela(id, motivo)));
          }}
        >
          <SeletorDeMotivo motivos={motivos} operacao={acao === 'padrao' ? 'SetDefaultTable' : 'ArchiveTable'} valor={motivo} onMudar={setMotivo} />
          <div className="acoes">
            <button type="submit" className="btn" disabled={!motivo}>
              Confirmar
            </button>
            <button type="button" className="btn btn-pequeno" onClick={() => setAcao(null)}>
              Cancelar
            </button>
          </div>
        </form>
      )}
      {rascunho && pode && <EditorDeRascunho api={api} motivos={motivos} versao={rascunho} onMudou={setDados} />}
      <h4>Versões</h4>
      {dados.versions.map((v) => (
        <details key={v.id} className="pl-bloco-separado" open={v.isCurrent}>
          <summary>
            v{v.versionNumber} — {v.status === 'Published' ? 'publicada' : 'rascunho'} — vigência a partir de {formatarDataComercial(v.effectiveFrom)}
            {v.isCurrent && <span className="etiqueta"> vigente</span>}
          </summary>
          <p>Mínimo contratual (informativo): {v.minimumQuantity} licença(s)</p>
          {v.compositionHash && (
            <p className="discreto">
              Integridade (SHA-256): <code>{v.compositionHash}</code>
            </p>
          )}
          <ul>
            {v.bands.map((b) => (
              <li key={b.index}>
                {b.from} a {b.to ?? 'sem limite'}: {formatarMoeda(b.unitPrice)} por licença
              </li>
            ))}
          </ul>
        </details>
      ))}
    </section>
  );
}

function EditorDeRascunho({ api, motivos, versao, onMudou }: { api: PlataformaApi; motivos: ReasonGroup[]; versao: PriceTableDetail['versions'][number]; onMudou: (d: PriceTableDetail) => void }) {
  const [vigencia, setVigencia] = useState(versao.effectiveFrom);
  const [minimo, setMinimo] = useState(String(versao.minimumQuantity));
  const [linhas, setLinhas] = useState<LinhaDeFaixa[]>(() =>
    versao.bands.length > 0 ? versao.bands.map((b) => ({ from: String(b.from), to: b.to === null ? '' : String(b.to), unitPrice: b.unitPrice })) : [{ from: '1', to: '', unitPrice: '' }],
  );
  const [problemas, setProblemas] = useState<CommercialIssue[]>([]);
  const [previa, setPrevia] = useState<Calculation | null>(null);
  const [qtdPrevia, setQtdPrevia] = useState('');
  const [erro, setErro] = useState<string | null>(null);
  const [motivo, setMotivo] = useState('');
  const [confirmado, setConfirmado] = useState(false);

  const faixas = () => linhas.map((l) => ({ from: Number.parseInt(l.from, 10), to: l.to.trim() === '' ? null : Number.parseInt(l.to, 10), unitPrice: l.unitPrice.trim() }));

  async function validar() {
    setErro(null);
    try {
      const r = await api.validarFaixas(faixas(), qtdPrevia ? Number.parseInt(qtdPrevia, 10) : undefined);
      setProblemas(r.issues);
      setPrevia(r.preview);
    } catch (f) {
      setErro(descreverErroPlataforma(f));
    }
  }

  async function salvar() {
    setErro(null);
    try {
      onMudou(await api.salvarRascunho(versao.id, { effectiveFrom: vigencia, minimumQuantity: Number.parseInt(minimo, 10), bands: faixas(), revision: versao.revision }));
      setProblemas([]);
    } catch (f) {
      setErro(descreverErroPlataforma(f));
    }
  }

  async function publicar(e: FormEvent) {
    e.preventDefault();
    setErro(null);
    try {
      onMudou(await api.publicarVersao(versao.id, motivo));
    } catch (f) {
      setErro(descreverErroPlataforma(f));
    }
  }

  const mudar = (i: number, campo: keyof LinhaDeFaixa, valor: string) => setLinhas((ls) => ls.map((l, j) => (j === i ? { ...l, [campo]: valor } : l)));

  return (
    <div className="pl-bloco-separado" aria-label={`Rascunho v${versao.versionNumber}`}>
      <h4>Rascunho v{versao.versionNumber}</h4>
      <div className="filtros pl-filtros">
        <label>
          Vigência a partir de
          <input type="date" value={vigencia} onChange={(e) => setVigencia(e.target.value)} />
        </label>
        <label>
          Mínimo contratual (informativo)
          <input inputMode="numeric" value={minimo} onChange={(e) => setMinimo(e.target.value)} />
        </label>
      </div>
      <table className="tabela-execucoes" aria-label="Faixas do rascunho">
        <thead>
          <tr>
            <th>De</th>
            <th>Até (vazio = sem limite)</th>
            <th>Preço unitário (ex.: 99.00)</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {linhas.map((l, i) => (
            <tr key={i} className={problemas.some((p) => p.index === i) ? 'linha-com-erro' : undefined}>
              <td>
                <input aria-label={`Início da faixa ${i + 1}`} inputMode="numeric" value={l.from} onChange={(e) => mudar(i, 'from', e.target.value)} />
              </td>
              <td>
                <input aria-label={`Fim da faixa ${i + 1}`} inputMode="numeric" value={l.to} onChange={(e) => mudar(i, 'to', e.target.value)} />
              </td>
              <td>
                <input aria-label={`Preço da faixa ${i + 1}`} inputMode="decimal" value={l.unitPrice} onChange={(e) => mudar(i, 'unitPrice', e.target.value)} />
              </td>
              <td>
                <button type="button" className="btn btn-pequeno" onClick={() => setLinhas((ls) => ls.filter((_, j) => j !== i))} disabled={linhas.length === 1}>
                  Remover
                </button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="acoes">
        <button type="button" className="btn btn-pequeno" onClick={() => setLinhas((ls) => [...ls, { from: '', to: '', unitPrice: '' }])}>
          Acrescentar faixa
        </button>
        <label>
          Prévia para
          <input aria-label="Quantidade da prévia" inputMode="numeric" value={qtdPrevia} onChange={(e) => setQtdPrevia(e.target.value)} placeholder="licenças" />
        </label>
        <button type="button" className="btn btn-pequeno" onClick={() => void validar()}>
          Validar no servidor
        </button>
        <button type="button" className="btn" onClick={() => void salvar()}>
          Salvar rascunho
        </button>
      </div>
      <Problemas problemas={problemas} />
      {previa && <CalculoView calc={previa} titulo="Prévia (calculada pelo servidor)" />}
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      <form className="pl-form-estreito" onSubmit={(e) => void publicar(e)} aria-label="Publicar versão">
        <p className="aviso">A publicação é IRREVERSÍVEL: a versão publicada não pode mais ser alterada nem excluída (correções exigem nova versão). Salve o rascunho antes.</p>
        <SeletorDeMotivo motivos={motivos} operacao="PublishVersion" valor={motivo} onMudar={setMotivo} />
        <label className="pl-linha-check">
          <input type="checkbox" checked={confirmado} onChange={(e) => setConfirmado(e.target.checked)} />
          Confirmo a publicação irreversível
        </label>
        <button type="submit" className="btn" disabled={!motivo || !confirmado}>
          Publicar
        </button>
      </form>
    </div>
  );
}

// ---------- Contratos (B2) ----------

function Contratos({ api, me, motivos, tabelas }: { api: PlataformaApi; me: PlatformMe; motivos: ReasonGroup[]; tabelas: PriceTableSummary[] }) {
  const [slug, setSlug] = useState('');
  const [aberto, setAberto] = useState<string | null>(null);

  return (
    <section aria-label="Contratos preparatórios">
      <form
        className="filtros pl-filtros"
        role="search"
        aria-label="Abrir empresa"
        onSubmit={(e) => {
          e.preventDefault();
          setAberto(slug.trim() || null);
        }}
      >
        <label>
          Identificador da empresa
          <input value={slug} onChange={(e) => setSlug(e.target.value)} placeholder="ex.: empresa-exemplo" />
        </label>
        <button type="submit" className="btn">
          Abrir
        </button>
      </form>
      {aberto && <ContratoDaEmpresa key={aberto} api={api} me={me} motivos={motivos} tabelas={tabelas} slug={aberto} />}
    </section>
  );
}

export function ContratoDaEmpresa({ api, me, motivos, tabelas, slug }: { api: PlataformaApi; me: PlatformMe; motivos: ReasonGroup[]; tabelas: PriceTableSummary[]; slug: string }) {
  const podeContrato = temPermissao(me, 'PlatformContractManage');
  const podeCondicao = temPermissao(me, 'PlatformDiscountManage');
  const [dados, setDados] = useState<CompanyCommercial | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [historico, setHistorico] = useState<ContractHistory | null>(null);
  const [dataRef, setDataRef] = useState('');

  useEffect(() => {
    let ativo = true;
    api
      .contratoComercial(slug)
      .then((d) => ativo && setDados(d))
      .catch((f) => ativo && setErro(descreverErroPlataforma(f)));
    return () => {
      ativo = false;
    };
  }, [api, slug]);

  async function executar(f: () => Promise<CompanyCommercial>) {
    setErro(null);
    try {
      setDados(await f());
      setHistorico(null);
    } catch (falha) {
      setErro(descreverErroPlataforma(falha));
    }
  }

  async function verHistorico() {
    setErro(null);
    try {
      setHistorico(await api.historicoComercial(slug, dataRef || undefined));
    } catch (f) {
      setErro(descreverErroPlataforma(f));
    }
  }

  if (!dados) {
    return erro ? (
      <p className="erro-campo" role="alert">
        {erro}
      </p>
    ) : (
      <p className="discreto">Carregando...</p>
    );
  }

  const c = dados.commercial.contract;
  const v = dados.seatSummary;
  const hoje = dados.commercial.commercialToday;

  return (
    <div>
      <p className="aviso" role="note">
        {dados.commercial.notice}
      </p>
      <h3>Ocupação atual (somente informação)</h3>
      <dl className="pl-dl" aria-label="Ocupação agregada">
        <dt>Limite vigente</dt>
        <dd>{descreverLimite(v)}</dd>
        <dt>Vagas ocupadas</dt>
        <dd>{v.occupied}</dd>
        <dt>Vagas disponíveis</dt>
        <dd>{descreverDisponiveis(v)}</dd>
        {v.exceededBy > 0 && (
          <>
            <dt>Acima do limite</dt>
            <dd>{v.exceededBy}</dd>
          </>
        )}
      </dl>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {!c && (
        <>
          <p className="discreto">Nenhum contrato em preparação para esta empresa.</p>
          {podeContrato && <FormularioDeContrato motivos={motivos} tabelas={tabelas} hoje={hoje} operacao="PrepareContract" onEnviar={(p) => executar(() => api.prepararContrato(slug, p))} />}
        </>
      )}
      {c && (
        <>
          <h3>Contrato em preparação</h3>
          <p>
            Tabela {c.priceTableName} v{c.priceTableVersionNumber} · {c.licensedQuantity} licença(s) · início planejado {formatarDataComercial(c.plannedStartDate)}
            {c.plannedEndDate ? ` · fim planejado ${formatarDataComercial(c.plannedEndDate)}` : ''}
          </p>
          <Sinais sinais={c.signals} />
          <CalculoView calc={c.calculation} titulo={`Composição na referência de ${formatarDataComercial(c.referenceDate)}`} />
          <h4>Condições especiais</h4>
          {c.conditions.length === 0 && <p className="discreto">Nenhuma condição especial.</p>}
          {c.conditions.length > 0 && (
            <div className="pl-tabela-rolagem">
              <table className="tabela-execucoes">
                <thead>
                  <tr>
                    <th>Tipo</th>
                    <th>Valor</th>
                    <th>Período</th>
                    <th>Situação</th>
                    <th></th>
                  </tr>
                </thead>
                <tbody>
                  {c.conditions.map((k) => (
                    <LinhaDeCondicao key={k.id} k={k} hoje={hoje} pode={podeCondicao} motivos={motivos}
                      onEncerrar={(ate, motivo) => executar(() => api.programarEncerramento(slug, k.id, ate, motivo))}
                      onCancelar={(motivo) => executar(() => api.cancelarCondicao(slug, k.id, motivo))} />
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {podeCondicao && <FormularioDeCondicao motivos={motivos} hoje={hoje} onEnviar={(p) => executar(() => api.registrarCondicao(slug, p))} />}
          {podeContrato && (
            <>
              <FormularioDeContrato
                motivos={motivos}
                tabelas={tabelas}
                hoje={hoje}
                operacao="ChangeContract"
                inicial={{ quantity: c.licensedQuantity, plannedStartDate: c.plannedStartDate, plannedEndDate: c.plannedEndDate, tableId: c.priceTableId }}
                podeSubstituirNegociada={podeCondicao}
                comNegociada={c.conditions.some((k) => k.kind === 'NegotiatedFee' && k.status === 'Registered' && (k.validUntil === null || k.validUntil > hoje))}
                onEnviar={(p) => executar(() => api.alterarContrato(slug, { ...p, revision: c.revision }))}
              />
              <Descartar motivos={motivos} onEnviar={(motivo) => executar(() => api.descartarContrato(slug, c.revision, motivo))} />
            </>
          )}
        </>
      )}
      <h4>Histórico comercial</h4>
      <div className="filtros pl-filtros">
        <label>
          Data de referência (opcional)
          <input type="date" value={dataRef} onChange={(e) => setDataRef(e.target.value)} />
        </label>
        <button type="button" className="btn btn-pequeno" onClick={() => void verHistorico()} disabled={!c && dados.commercial.previous.length === 0}>
          Consultar histórico
        </button>
      </div>
      {historico && <HistoricoView h={historico} />}
    </div>
  );
}

function LinhaDeCondicao({ k, hoje, pode, motivos, onEncerrar, onCancelar }: {
  k: NonNullable<CompanyCommercial['commercial']['contract']>['conditions'][number];
  hoje: string;
  pode: boolean;
  motivos: ReasonGroup[];
  onEncerrar: (ate: string, motivo: string) => void;
  onCancelar: (motivo: string) => void;
}) {
  const [modo, setModo] = useState<'encerrar' | 'cancelar' | null>(null);
  const [ate, setAte] = useState(primeiroDoMesSeguinte(hoje));
  const [motivo, setMotivo] = useState('');
  const vigenteOuFutura = k.status === 'Registered' && (k.validUntil === null || k.validUntil > hoje);
  return (
    <tr>
      <td>{ROTULO_CONDICAO[k.kind] ?? k.kind}</td>
      <td>{k.kind === 'PercentDiscount' ? formatarPercentual(k.percent) : formatarMoeda(k.amount)}</td>
      <td>
        {formatarDataComercial(k.validFrom)} até {k.validUntil ? `${formatarDataComercial(k.validUntil)} (exclusivo)` : 'indeterminado'}
      </td>
      <td>{ROTULO_FASE[k.phase] ?? k.phase}</td>
      <td>
        {pode && vigenteOuFutura && !modo && (
          <>
            <button type="button" className="btn btn-pequeno" onClick={() => setModo('encerrar')}>
              Programar encerramento
            </button>
            {k.validFrom > hoje && (
              <button type="button" className="btn btn-pequeno" onClick={() => setModo('cancelar')}>
                Cancelar
              </button>
            )}
          </>
        )}
        {modo && (
          <form
            onSubmit={(e) => {
              e.preventDefault();
              if (modo === 'encerrar') {
                onEncerrar(ate, motivo);
              } else {
                onCancelar(motivo);
              }
              setModo(null);
            }}
          >
            {modo === 'encerrar' && (
              <label>
                Encerrar em (dia 1)
                <input type="date" value={ate} onChange={(e) => setAte(e.target.value)} />
              </label>
            )}
            <SeletorDeMotivo motivos={motivos} operacao={modo === 'encerrar' ? 'ScheduleConditionEnd' : 'CancelCondition'} valor={motivo} onMudar={setMotivo} />
            <button type="submit" className="btn btn-pequeno" disabled={!motivo}>
              Confirmar
            </button>
            <button type="button" className="btn btn-pequeno" onClick={() => setModo(null)}>
              Voltar
            </button>
          </form>
        )}
      </td>
    </tr>
  );
}

function FormularioDeCondicao({ motivos, hoje, onEnviar }: { motivos: ReasonGroup[]; hoje: string; onEnviar: (p: { kind: string; value: string; validFrom: string; validUntil?: string | null; reason: string }) => void }) {
  const [tipo, setTipo] = useState('PercentDiscount');
  const [valor, setValor] = useState('');
  const [inicio, setInicio] = useState(primeiroDoMesSeguinte(hoje));
  const [fim, setFim] = useState('');
  const [motivo, setMotivo] = useState('');
  return (
    <form
      className="pl-bloco-separado filtros pl-filtros"
      aria-label="Registrar condição especial"
      onSubmit={(e) => {
        e.preventDefault();
        onEnviar({ kind: tipo, value: valor.trim(), validFrom: inicio, validUntil: fim || null, reason: motivo });
      }}
    >
      <label>
        Condição
        <select value={tipo} onChange={(e) => setTipo(e.target.value)}>
          {Object.entries(ROTULO_CONDICAO).map(([k, r]) => (
            <option key={k} value={k}>
              {r}
            </option>
          ))}
        </select>
      </label>
      <label>
        {tipo === 'PercentDiscount' ? 'Percentual (ex.: 12.5000)' : 'Valor (ex.: 1500.00)'}
        <input inputMode="decimal" value={valor} onChange={(e) => setValor(e.target.value)} required />
      </label>
      <label>
        Início (dia 1)
        <input type="date" value={inicio} onChange={(e) => setInicio(e.target.value)} />
      </label>
      <label>
        Fim exclusivo (dia 1, opcional)
        <input type="date" value={fim} onChange={(e) => setFim(e.target.value)} />
      </label>
      <SeletorDeMotivo motivos={motivos} operacao="RegisterCondition" valor={motivo} onMudar={setMotivo} />
      <button type="submit" className="btn" disabled={!motivo}>
        Registrar condição
      </button>
    </form>
  );
}

/** E072A-04-05: na alteração, o término planejado é mantido, salvo alteração ou remoção expressa. */
type AcaoDoTermino = 'keep' | 'set' | 'clear';

function FormularioDeContrato({ motivos, tabelas, hoje, operacao, inicial, comNegociada, podeSubstituirNegociada, onEnviar }: {
  motivos: ReasonGroup[];
  tabelas: PriceTableSummary[];
  hoje: string;
  operacao: 'PrepareContract' | 'ChangeContract';
  inicial?: { quantity: number; plannedStartDate: string; plannedEndDate?: string | null; tableId: string };
  comNegociada?: boolean;
  podeSubstituirNegociada?: boolean;
  onEnviar: (p: { versionId: string; quantity: number; plannedStartDate: string; plannedEndDate?: string | null; plannedEndDateAction?: AcaoDoTermino; reason: string; negotiatedFeeReview?: { mode: 'keep' | 'replace'; amount?: string } }) => void;
}) {
  const publicadas = tabelas.filter((t) => t.status === 'Active' && t.currentVersionId);
  const padrao = publicadas.find((t) => t.isDefault) ?? publicadas[0];
  const [tabela, setTabela] = useState(inicial?.tableId ?? padrao?.id ?? '');
  const [quantidade, setQuantidade] = useState(inicial ? String(inicial.quantity) : '');
  const [inicio, setInicio] = useState(inicial?.plannedStartDate ?? primeiroDoMesSeguinte(hoje));
  const [acaoTermino, setAcaoTermino] = useState<AcaoDoTermino>('keep');
  const [termino, setTermino] = useState(inicial?.plannedEndDate ?? '');
  const [motivo, setMotivo] = useState('');
  const [revisao, setRevisao] = useState<'' | 'keep' | 'replace'>('');
  const [novaNegociada, setNovaNegociada] = useState('');
  const versao = publicadas.find((t) => t.id === tabela)?.currentVersionId ?? '';
  return (
    <form
      className="pl-bloco-separado filtros pl-filtros"
      aria-label={operacao === 'PrepareContract' ? 'Preparar contrato' : 'Alterar contrato preparatório'}
      onSubmit={(e) => {
        e.preventDefault();
        onEnviar({
          versionId: versao,
          quantity: Number.parseInt(quantidade, 10),
          plannedStartDate: inicio,
          ...(operacao === 'PrepareContract'
            ? termino
              ? { plannedEndDate: termino }
              : {}
            : acaoTermino === 'set'
              ? { plannedEndDateAction: 'set' as const, plannedEndDate: termino }
              : { plannedEndDateAction: acaoTermino }),
          reason: motivo,
          negotiatedFeeReview: revisao ? { mode: revisao, amount: revisao === 'replace' ? novaNegociada.trim() : undefined } : undefined,
        });
      }}
    >
      <label>
        Tabela (versão vigente)
        <select value={tabela} onChange={(e) => setTabela(e.target.value)}>
          {publicadas.map((t) => (
            <option key={t.id} value={t.id}>
              {t.name} v{t.currentVersionNumber}
              {t.isDefault ? ' (padrão)' : ''}
            </option>
          ))}
        </select>
      </label>
      <label>
        Licenças
        <input inputMode="numeric" value={quantidade} onChange={(e) => setQuantidade(e.target.value)} required />
      </label>
      <label>
        Início planejado
        <input type="date" value={inicio} onChange={(e) => setInicio(e.target.value)} />
      </label>
      {operacao === 'PrepareContract' ? (
        <label>
          Término planejado (opcional)
          <input type="date" value={termino} onChange={(e) => setTermino(e.target.value)} />
        </label>
      ) : (
        <>
          <label>
            Término planejado {inicial?.plannedEndDate ? `(atual: ${formatarDataComercial(inicial.plannedEndDate)})` : '(atual: sem término)'}
            <select value={acaoTermino} onChange={(e) => setAcaoTermino(e.target.value as AcaoDoTermino)}>
              <option value="keep">Manter</option>
              <option value="set">Alterar</option>
              {inicial?.plannedEndDate && <option value="clear">Remover o término</option>}
            </select>
          </label>
          {acaoTermino === 'set' && (
            <label>
              Novo término planejado
              <input type="date" value={termino} onChange={(e) => setTermino(e.target.value)} required />
            </label>
          )}
        </>
      )}
      {comNegociada && (
        <label>
          Revisão expressa da mensalidade negociada
          <select value={revisao} onChange={(e) => setRevisao(e.target.value as '' | 'keep' | 'replace')}>
            <option value="">Escolha</option>
            <option value="keep">Manter o valor negociado</option>
            {podeSubstituirNegociada && <option value="replace">Substituir a partir do mês seguinte</option>}
          </select>
        </label>
      )}
      {revisao === 'replace' && (
        <label>
          Nova mensalidade negociada (ex.: 1500.00)
          <input inputMode="decimal" value={novaNegociada} onChange={(e) => setNovaNegociada(e.target.value)} />
        </label>
      )}
      <SeletorDeMotivo motivos={motivos} operacao={operacao} valor={motivo} onMudar={setMotivo} />
      <button type="submit" className="btn" disabled={!motivo || !versao}>
        {operacao === 'PrepareContract' ? 'Preparar contrato' : 'Salvar alteração'}
      </button>
    </form>
  );
}

function Descartar({ motivos, onEnviar }: { motivos: ReasonGroup[]; onEnviar: (motivo: string) => void }) {
  const [motivo, setMotivo] = useState('');
  return (
    <form
      className="pl-form-estreito"
      aria-label="Descartar contrato preparatório"
      onSubmit={(e) => {
        e.preventDefault();
        onEnviar(motivo);
      }}
    >
      <SeletorDeMotivo motivos={motivos} operacao="DiscardContract" valor={motivo} onMudar={setMotivo} rotulo="Descartar contrato — motivo" />
      <button type="submit" className="btn btn-pequeno" disabled={!motivo}>
        Descartar contrato preparatório
      </button>
    </form>
  );
}

function HistoricoView({ h }: { h: ContractHistory }) {
  return (
    <div className="pl-bloco-separado">
      {h.effective && (
        <>
          <h5>Efetivo em {formatarDataComercial(h.effective.date)} (conhecimento atual)</h5>
          <ComposicaoView c={h.effective.calculation.composition} />
          {h.futureKnownAtDate.length > 0 && (
            <p>
              Condições futuras conhecidas na data:{' '}
              {h.futureKnownAtDate.map((k) => `${ROTULO_CONDICAO[k.kind] ?? k.kind} a partir de ${formatarDataComercial(k.validFrom)}`).join('; ')}
            </p>
          )}
        </>
      )}
      <h5>Registrado{h.asOf ? ` até ${formatarDataComercial(h.asOf)}` : ''}</h5>
      <ol className="pl-historico">
        {h.recorded.map((e) => (
          <li key={e.id}>
            {formatarDataComercial(e.recordedOn)} — {ROTULO_HISTORICO[e.kind] ?? e.kind}
            {e.reasonDescription ? ` (${e.reasonDescription})` : ''}
            {e.snapshot.calculation ? ` — mensalidade ${formatarMoeda(e.snapshot.calculation.composition.monthly)}` : ''}
            <span className="discreto"> · {e.commercialTimeZone}</span>
          </li>
        ))}
      </ol>
    </div>
  );
}

// ---------- Simulador (B3) ----------

function Simulador({ api, tabelas }: { api: PlataformaApi; tabelas: PriceTableSummary[] }) {
  const publicadas = tabelas.filter((t) => t.currentVersionId);
  const [tipo, setTipo] = useState<'cotacao' | 'ampliacao' | 'reducao' | 'reajuste'>('cotacao');
  const [tabela, setTabela] = useState(publicadas[0]?.id ?? '');
  const [empresa, setEmpresa] = useState('');
  const [quantidade, setQuantidade] = useState('');
  const [condicao, setCondicao] = useState('');
  const [valorCondicao, setValorCondicao] = useState('');
  const [eventos, setEventos] = useState<Array<{ quantity: string; availabilityDate: string }>>([{ quantity: '', availabilityDate: '' }]);
  const [novaQtd, setNovaQtd] = useState('');
  const [hipotetica, setHipotetica] = useState('');
  const [destino, setDestino] = useState(publicadas[0]?.id ?? '');
  const [efeito, setEfeito] = useState('');
  const [coletivo, setColetivo] = useState(false);
  const [erro, setErro] = useState<string | null>(null);
  const [cotacao, setCotacao] = useState<QuoteResult | null>(null);
  const [ampliacao, setAmpliacao] = useState<ExpansionResult | null>(null);
  const [reducao, setReducao] = useState<ReductionResult | null>(null);
  const [reajuste, setReajuste] = useState<ReadjustmentResult | null>(null);

  const versao = publicadas.find((t) => t.id === tabela)?.currentVersionId ?? undefined;
  const cenario = () => (empresa.trim() ? { companySlug: empresa.trim() } : { versionId: versao, quantity: Number.parseInt(quantidade, 10) });

  async function simular(e: FormEvent) {
    e.preventDefault();
    setErro(null);
    setCotacao(null);
    setAmpliacao(null);
    setReducao(null);
    setReajuste(null);
    try {
      if (tipo === 'cotacao') {
        setCotacao(await api.simularCotacao({ versionId: versao, quantity: Number.parseInt(quantidade, 10), condition: condicao ? { kind: condicao, value: valorCondicao.trim() } : null }));
      } else if (tipo === 'ampliacao') {
        setAmpliacao(
          await api.simularAmpliacao({
            scenario: cenario(),
            events: eventos.map((ev) => ({ quantity: Number.parseInt(ev.quantity, 10), availabilityDate: ev.availabilityDate })),
            hypotheticalNegotiatedFee: hipotetica.trim() || undefined,
          }),
        );
      } else if (tipo === 'reducao') {
        setReducao(await api.simularReducao({ scenario: cenario(), newQuantity: Number.parseInt(novaQtd, 10), hypotheticalNegotiatedFee: hipotetica.trim() || undefined }));
      } else {
        const alvo = publicadas.find((t) => t.id === destino)?.currentVersionId ?? '';
        setReajuste(await api.simularReajuste(coletivo ? { sourceVersionId: versao, targetVersionId: alvo, effectiveFrom: efeito } : { scenario: cenario(), targetVersionId: alvo, effectiveFrom: efeito }));
      }
    } catch (f) {
      setErro(descreverErroPlataforma(f));
    }
  }

  return (
    <section aria-label="Simulador comercial">
      <p className="discreto">Simulações não gravam nada e não têm efeito contratual, financeiro ou operacional.</p>
      <form className="pl-bloco-separado filtros pl-filtros" onSubmit={(e) => void simular(e)} aria-label="Simular">
        <label>
          Simulação
          <select value={tipo} onChange={(e) => setTipo(e.target.value as typeof tipo)}>
            <option value="cotacao">Cotação</option>
            <option value="ampliacao">Ampliação (proporcional)</option>
            <option value="reducao">Redução</option>
            <option value="reajuste">Reajuste</option>
          </select>
        </label>
        <label>
          Tabela (versão vigente)
          <select value={tabela} onChange={(e) => setTabela(e.target.value)}>
            {publicadas.map((t) => (
              <option key={t.id} value={t.id}>
                {t.name} v{t.currentVersionNumber}
              </option>
            ))}
          </select>
        </label>
        {tipo !== 'cotacao' && !(tipo === 'reajuste' && coletivo) && (
          <label>
            Empresa (opcional: usa o contrato preparatório)
            <input value={empresa} onChange={(e) => setEmpresa(e.target.value)} placeholder="identificador" />
          </label>
        )}
        {(tipo === 'cotacao' || !empresa.trim()) && !(tipo === 'reajuste' && coletivo) && (
          <label>
            Licenças
            <input inputMode="numeric" value={quantidade} onChange={(e) => setQuantidade(e.target.value)} />
          </label>
        )}
        {tipo === 'cotacao' && (
          <>
            <label>
              Condição hipotética
              <select value={condicao} onChange={(e) => setCondicao(e.target.value)}>
                <option value="">Nenhuma</option>
                {Object.entries(ROTULO_CONDICAO).map(([k, r]) => (
                  <option key={k} value={k}>
                    {r}
                  </option>
                ))}
              </select>
            </label>
            {condicao && (
              <label>
                Valor da condição
                <input inputMode="decimal" value={valorCondicao} onChange={(e) => setValorCondicao(e.target.value)} />
              </label>
            )}
          </>
        )}
        {tipo === 'ampliacao' &&
          eventos.map((ev, i) => (
            <div key={i} className="filtros">
              <label>
                Nova quantidade {i + 1}
                <input inputMode="numeric" value={ev.quantity} onChange={(e) => setEventos((xs) => xs.map((x, j) => (j === i ? { ...x, quantity: e.target.value } : x)))} />
              </label>
              <label>
                Disponibilização {i + 1}
                <input type="date" value={ev.availabilityDate} onChange={(e) => setEventos((xs) => xs.map((x, j) => (j === i ? { ...x, availabilityDate: e.target.value } : x)))} />
              </label>
            </div>
          ))}
        {tipo === 'ampliacao' && (
          <button type="button" className="btn btn-pequeno" onClick={() => setEventos((xs) => [...xs, { quantity: '', availabilityDate: '' }])}>
            Acrescentar evento
          </button>
        )}
        {tipo === 'reducao' && (
          <label>
            Nova quantidade
            <input inputMode="numeric" value={novaQtd} onChange={(e) => setNovaQtd(e.target.value)} />
          </label>
        )}
        {(tipo === 'ampliacao' || tipo === 'reducao') && (
          <label>
            Negociada hipotética (opcional)
            <input inputMode="decimal" value={hipotetica} onChange={(e) => setHipotetica(e.target.value)} />
          </label>
        )}
        {tipo === 'reajuste' && (
          <>
            <label className="pl-linha-check">
              <input type="checkbox" checked={coletivo} onChange={(e) => setColetivo(e.target.checked)} />
              Coletivo (todos os contratos preparatórios desta versão)
            </label>
            <label>
              Tabela de destino (versão vigente)
              <select value={destino} onChange={(e) => setDestino(e.target.value)}>
                {publicadas.map((t) => (
                  <option key={t.id} value={t.id}>
                    {t.name} v{t.currentVersionNumber}
                  </option>
                ))}
              </select>
            </label>
            <label>
              A partir de (dia 1 de mês futuro)
              <input type="date" value={efeito} onChange={(e) => setEfeito(e.target.value)} />
            </label>
          </>
        )}
        <button type="submit" className="btn" disabled={!versao}>
          Simular
        </button>
      </form>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {cotacao && (
        <>
          <Sinais sinais={cotacao.signals} />
          <CalculoView calc={cotacao.calculation} titulo={`Cotação — ${cotacao.version.tableName} v${cotacao.version.versionNumber}${cotacao.hypotheticalCondition ? ' (condição hipotética)' : ''}`} />
        </>
      )}
      {ampliacao && (
        <div className="pl-bloco-separado" aria-label="Resultado da ampliação">
          <Sinais sinais={ampliacao.signals} />
          {ampliacao.months.map((m) => (
            <div key={m.periodStart}>
              <h5>
                {formatarDataComercial(m.periodStart)} a {formatarDataComercial(m.periodEnd)} ({m.periodDays} dias)
              </h5>
              <table className="tabela-execucoes">
                <thead>
                  <tr>
                    <th>Disponibilização</th>
                    <th>Licenças</th>
                    <th>Mensalidade antes → depois</th>
                    <th>Acréscimo</th>
                    <th>Dias (r/n)</th>
                    <th>Proporcional exato</th>
                    <th>Proporcional</th>
                  </tr>
                </thead>
                <tbody>
                  {m.events.map((ev) => (
                    <tr key={ev.order}>
                      <td>{formatarDataComercial(ev.availabilityDate)}</td>
                      <td>
                        {ev.previousQuantity} → {ev.newQuantity}
                      </td>
                      <td>
                        {formatarMoeda(ev.previousMonthly)} → {formatarMoeda(ev.newMonthly)}
                      </td>
                      <td>{formatarMoeda(ev.delta)}</td>
                      <td>
                        {ev.remainingDays}/{ev.periodDays}
                      </td>
                      <td>{formatarExato(ev.proratedExact)}</td>
                      <td>{formatarMoeda(ev.prorated)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <p>Total do mês: {formatarMoeda(m.total)}</p>
            </div>
          ))}
          <p>
            <strong>Total proporcional: {formatarMoeda(ampliacao.grandTotal)}</strong>
          </p>
        </div>
      )}
      {reducao && (
        <div aria-label="Resultado da redução">
          <Sinais sinais={reducao.signals} />
          <p>Nova mensalidade a partir de {formatarDataComercial(reducao.effectiveFrom)} (sem proporcional e sem restituição).</p>
          <CalculoView calc={reducao.current} titulo={`Atual (${reducao.currentQuantity})`} />
          <CalculoView calc={reducao.reduced} titulo={`Reduzida (${reducao.newQuantity})`} />
        </div>
      )}
      {reajuste && (
        <div className="pl-tabela-rolagem" aria-label="Resultado do reajuste">
          <p>
            Reajuste {reajuste.mode === 'collective' ? 'coletivo' : 'individual'} a partir de {formatarDataComercial(reajuste.effectiveFrom)}: v{reajuste.source.versionNumber} → v{reajuste.target.versionNumber}
          </p>
          <table className="tabela-execucoes">
            <thead>
              <tr>
                <th>Empresa</th>
                <th>Licenças</th>
                <th>Condição</th>
                <th>Mensalidade atual</th>
                <th>Mensalidade reajustada</th>
                <th>Diferença</th>
              </tr>
            </thead>
            <tbody>
              {reajuste.items.map((it, i) => (
                <tr key={it.contractId ?? i}>
                  <td>{it.companySlug ?? '-'}</td>
                  <td>{it.quantity}</td>
                  <td>{it.conditionKind ? ROTULO_CONDICAO[it.conditionKind] : 'nenhuma'}</td>
                  <td>{formatarMoeda(it.current.composition.monthly)}</td>
                  <td>{formatarMoeda(it.readjusted.composition.monthly)}</td>
                  <td>{formatarMoeda(it.difference)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
