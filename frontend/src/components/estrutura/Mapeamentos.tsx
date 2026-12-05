import { useState, type FormEvent } from 'react';
import type { ApiClient } from '../../api/client';
import type { BusinessUnitResponse, DepartmentResponse, MappedStructureKind, OrganizationResponse, StructureMapping, StructureMappingRequest, StructureMappingResolution } from '../../api/types';
import { ROTULO_TIPO_MAPEADO, mensagemDeErroDeEstrutura } from '../../estrutura';
import { FormularioEmDialogo, useCarga } from './comuns';

interface Props {
  api: ApiClient;
  organizacoes: OrganizationResponse[];
}

const TIPOS: MappedStructureKind[] = ['Organization', 'BusinessUnit', 'Department'];

/** O código externo só não pode ser vazio: nunca é aparado, convertido nem reformatado ("00123" continua "00123"). */
export const codigoExternoValido = (codigo: string) => codigo.trim() !== '';

/** H06-UI-06: o motivo técnico do bloqueio (código do gate) em português. */
export const MOTIVO_DE_BLOQUEIO: Record<string, string> = {
  organization: 'organização inativa',
  'business-unit': 'unidade inativa',
  unit: 'unidade inativa',
  department: 'setor inativo',
  coverage: 'fora da abrangência do setor',
  'not-found': 'estrutura não encontrada',
  'department-organization': 'organização responsável pelo setor inativa',
  'department-unit': 'unidade do setor inativa',
};

/** H06-UI-06: o nome do destino com a hierarquia que elimina a ambiguidade: Organização — Unidade — Setor (setor direto na organização não ganha unidade inventada). */
export function nomeHierarquicoDoMapeamento(m: Pick<StructureMapping, 'kind' | 'organizationId' | 'businessUnitId' | 'departmentId'>, organizacoes: OrganizationResponse[], unidades: BusinessUnitResponse[], setores: DepartmentResponse[]): string {
  const org = (id: string | null | undefined) => organizacoes.find((o) => o.id === id)?.name;
  if (m.kind === 'Organization') {
    return org(m.organizationId) ?? 'Organização';
  }
  if (m.kind === 'BusinessUnit') {
    const unidade = unidades.find((u) => u.id === m.businessUnitId);
    return [org(unidade?.organizationId), unidade?.name ?? 'Unidade'].filter(Boolean).join(' — ');
  }
  const setor = setores.find((s) => s.id === m.departmentId);
  const unidade = setor?.businessUnitId ? unidades.find((u) => u.id === setor.businessUnitId) : undefined;
  return [org(setor?.organizationId), unidade?.name, setor?.name ?? 'Setor'].filter(Boolean).join(' — ');
}

/** Configurações → Estrutura → Mapeamentos externos: código do sistema de origem (texto) para organização, unidade ou setor, por conexão do Embedded. */
export function Mapeamentos({ api, organizacoes }: Props) {
  const conexoes = useCarga('conexoes', () => api.listarConexoesEmbedded());
  const [escolhida, setEscolhida] = useState('');
  const lista = Array.isArray(conexoes.dados) ? conexoes.dados : [];
  const conexaoId = lista.some((c) => c.id === escolhida) ? escolhida : (lista[0]?.id ?? '');
  const [tipoFiltro, setTipoFiltro] = useState<MappedStructureKind | ''>('');
  const [busca, setBusca] = useState('');
  const [buscaAplicada, setBuscaAplicada] = useState('');
  const [criando, setCriando] = useState(false);
  const [editando, setEditando] = useState<StructureMapping | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [erroDeAcao, setErroDeAcao] = useState<string | null>(null);

  // Os alvos possíveis (organizações, unidades e setores) para os nomes e para o formulário.
  const alvos = useCarga(`alvos|${organizacoes.map((o) => o.id).join(',')}`, async () => {
    const unidades = (await Promise.all(organizacoes.map((o) => api.listarUnidades(o.id).catch(() => [] as BusinessUnitResponse[])))).flat();
    const setores = await api.listarSetores().catch(() => [] as DepartmentResponse[]);
    return { unidades, setores: Array.isArray(setores) ? setores : [] };
  });
  const unidades = alvos.dados?.unidades ?? [];
  const setores = alvos.dados?.setores ?? [];

  const mapeamentos = useCarga(`${conexaoId}|${tipoFiltro}|${buscaAplicada}`, () =>
    conexaoId === '' ? Promise.resolve([] as StructureMapping[]) : api.listarMapeamentos(conexaoId, { kind: tipoFiltro || undefined, search: buscaAplicada || undefined }),
  );

  const nomeDoAlvo = (m: StructureMapping) => nomeHierarquicoDoMapeamento(m, organizacoes, unidades, setores);
  const conexaoNome = lista.find((c) => c.id === conexaoId)?.name ?? 'conexão';

  async function alternar(m: StructureMapping) {
    setErroDeAcao(null);
    setAviso(null);
    try {
      await (m.isActive ? api.desativarMapeamento(conexaoId, m.id) : api.reativarMapeamento(conexaoId, m.id));
      setAviso(m.isActive ? 'Mapeamento desativado.' : 'Mapeamento reativado.');
      mapeamentos.recarregar();
    } catch (falha) {
      setErroDeAcao(mensagemDeErroDeEstrutura(falha));
    }
  }

  if (conexoes.erro) {
    return (
      <section className="estrutura-lista" aria-label="Mapeamentos externos">
        <p className="erro-campo" role="alert">
          {conexoes.erro}
        </p>
      </section>
    );
  }

  return (
    <section className="estrutura-lista" aria-label="Mapeamentos externos">
      <h2>Mapeamentos externos</h2>
      <p className="discreto">
        Liga o código que o sistema de origem usa (texto, como "00123") a uma organização, unidade ou setor. O mapeamento não concede permissão, não cria estrutura e vale só para a conexão escolhida.
      </p>
      {conexoes.dados === null && <p className="discreto">Carregando...</p>}
      {conexoes.dados !== null && lista.length === 0 && <p className="discreto">Nenhuma conexão do Embedded cadastrada.</p>}
      {lista.length > 0 && (
        <>
          <div className="filtros acoes">
            <label>
              Conexão
              <select value={conexaoId} onChange={(e) => setEscolhida(e.target.value)}>
                {lista.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.name}
                  </option>
                ))}
              </select>
            </label>
            <label>
              Tipo
              <select value={tipoFiltro} onChange={(e) => setTipoFiltro(e.target.value as MappedStructureKind | '')}>
                <option value="">Todos</option>
                {TIPOS.map((t) => (
                  <option key={t} value={t}>
                    {ROTULO_TIPO_MAPEADO[t]}
                  </option>
                ))}
              </select>
            </label>
            <form
              className="filtros acoes"
              role="search"
              aria-label="Filtros: buscar código"
              onSubmit={(e: FormEvent) => {
                e.preventDefault();
                setBuscaAplicada(busca);
              }}
            >
              <label>
                Buscar código
                <input type="search" value={busca} onChange={(e) => setBusca(e.target.value)} />
              </label>
              <button type="submit" className="btn">
                Filtrar
              </button>
            </form>
            <button type="button" className="btn btn-primario" onClick={() => setCriando(true)}>
              Novo mapeamento
            </button>
          </div>

          <TesteDeCodigo api={api} conexaoId={conexaoId} conexaoNome={conexaoNome} nomeDoAlvo={nomeDoAlvo} />

          {aviso && (
            <p className="aviso" role="status">
              {aviso}
            </p>
          )}
          {(erroDeAcao || mapeamentos.erro) && (
            <p className="erro-campo" role="alert">
              {erroDeAcao ?? mapeamentos.erro}
            </p>
          )}
          {mapeamentos.dados === null && !mapeamentos.erro && <p className="discreto">Carregando...</p>}
          {mapeamentos.dados?.length === 0 && <p className="discreto">Nenhum mapeamento encontrado.</p>}
          {mapeamentos.dados && mapeamentos.dados.length > 0 && (
            <ul className="lista-estrutura">
              {mapeamentos.dados.map((m) => (
                <li key={m.id}>
                  <div className="estrutura-titulo">
                    <code className="codigo-externo">{m.externalCode}</code>
                    <span className="etiqueta">{ROTULO_TIPO_MAPEADO[m.kind]}</span>
                    <span>{nomeDoAlvo(m)}</span>
                    <span className={m.isActive ? 'etiqueta' : 'etiqueta etiqueta-aviso'}>{m.isActive ? 'Ativo' : 'Inativo'}</span>
                  </div>
                  <div className="acoes">
                    <button type="button" className="btn btn-pequeno" aria-label={`Editar código ${m.externalCode}`} onClick={() => setEditando(m)}>
                      Editar código
                    </button>
                    <button type="button" className={m.isActive ? 'btn btn-pequeno btn-perigo' : 'btn btn-pequeno'} aria-label={`${m.isActive ? 'Desativar' : 'Reativar'} código ${m.externalCode}`} onClick={() => void alternar(m)}>
                      {m.isActive ? 'Desativar' : 'Reativar'}
                    </button>
                  </div>
                </li>
              ))}
            </ul>
          )}
        </>
      )}

      {criando && (
        <FormularioDoMapeamento
          conexaoNome={conexaoNome}
          organizacoes={organizacoes}
          unidades={unidades}
          setores={setores}
          onCancelar={() => setCriando(false)}
          onSalvar={async (pedido) => {
            await api.criarMapeamento(conexaoId, pedido);
            setCriando(false);
            setAviso('Mapeamento criado.');
            mapeamentos.recarregar();
          }}
        />
      )}
      {editando && (
        <FormularioEdicaoDoCodigo
          mapeamento={editando}
          onCancelar={() => setEditando(null)}
          onSalvar={async (codigo) => {
            await api.editarMapeamento(conexaoId, editando.id, codigo);
            setEditando(null);
            setAviso('Código alterado.');
            mapeamentos.recarregar();
          }}
        />
      )}
    </section>
  );
}

/** "Testar código": diz qual estrutura o código resolve agora e se ela pode operar. */
function TesteDeCodigo({ api, conexaoId, conexaoNome, nomeDoAlvo }: { api: ApiClient; conexaoId: string; conexaoNome: string; nomeDoAlvo: (m: StructureMapping) => string }) {
  const [tipo, setTipo] = useState<MappedStructureKind>('Organization');
  const [codigo, setCodigo] = useState('');
  const [resultado, setResultado] = useState<StructureMappingResolution | null>(null);
  const [erro, setErro] = useState<string | null>(null);

  async function testar(evento: FormEvent) {
    evento.preventDefault();
    setErro(null);
    setResultado(null);
    try {
      setResultado(await api.resolverMapeamento(conexaoId, tipo, codigo));
    } catch (falha) {
      setErro(mensagemDeErroDeEstrutura(falha));
    }
  }

  return (
    <form className="filtros acoes teste-de-codigo" aria-label="Testar código" onSubmit={(e) => void testar(e)}>
      <label>
        Tipo a testar
        <select value={tipo} onChange={(e) => setTipo(e.target.value as MappedStructureKind)}>
          {TIPOS.map((t) => (
            <option key={t} value={t}>
              {ROTULO_TIPO_MAPEADO[t]}
            </option>
          ))}
        </select>
      </label>
      <label>
        Código a testar
        <input type="text" value={codigo} onChange={(e) => setCodigo(e.target.value)} autoComplete="off" />
      </label>
      <button type="submit" className="btn" disabled={!codigoExternoValido(codigo)}>
        Testar código
      </button>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {resultado && (
        <p className="aviso" role="status">
          {!resultado.found
            ? `Código não mapeado na conexão ${conexaoNome}.`
            : resultado.operational
              ? `Código mapeado na conexão ${conexaoNome} para ${resultado.mapping ? nomeDoAlvo(resultado.mapping) : 'a estrutura'}; a estrutura pode operar.`
              : `Código mapeado na conexão ${conexaoNome} para ${resultado.mapping ? nomeDoAlvo(resultado.mapping) : 'a estrutura'}, mas ela não pode operar agora${resultado.blockedBy ? ` (${MOTIVO_DE_BLOQUEIO[resultado.blockedBy] ?? (resultado.blockedBy.includes(' ') ? resultado.blockedBy : 'bloqueio operacional')})` : ''}.`}
        </p>
      )}
    </form>
  );
}

function FormularioDoMapeamento({
  conexaoNome,
  organizacoes,
  unidades,
  setores,
  onSalvar,
  onCancelar,
}: {
  conexaoNome: string;
  organizacoes: OrganizationResponse[];
  unidades: BusinessUnitResponse[];
  setores: DepartmentResponse[];
  onSalvar: (pedido: StructureMappingRequest) => Promise<void>;
  onCancelar: () => void;
}) {
  const [tipo, setTipo] = useState<MappedStructureKind>('Organization');
  const [codigo, setCodigo] = useState('');
  const [alvo, setAlvo] = useState('');
  const opcoes =
    tipo === 'Organization'
      ? organizacoes.map((o) => ({ id: o.id, nome: o.name }))
      : tipo === 'BusinessUnit'
        ? unidades.map((u) => ({ id: u.id, nome: nomeHierarquicoDoMapeamento({ kind: 'BusinessUnit', organizationId: '', businessUnitId: u.id, departmentId: null }, organizacoes, unidades, setores) }))
        : setores.map((s) => ({ id: s.id, nome: nomeHierarquicoDoMapeamento({ kind: 'Department', organizationId: '', businessUnitId: null, departmentId: s.id }, organizacoes, unidades, setores) }));
  const alvoValido = opcoes.some((o) => o.id === alvo) ? alvo : (opcoes[0]?.id ?? '');

  return (
    <FormularioEmDialogo
      titulo="Novo mapeamento"
      rotuloDoEnvio="Salvar"
      podeEnviar={codigoExternoValido(codigo) && alvoValido !== ''}
      onCancelar={onCancelar}
      onEnviar={() =>
        onSalvar({
          kind: tipo,
          // O código vai EXATAMENTE como foi digitado: é texto (zeros à esquerda importam).
          externalCode: codigo,
          ...(tipo === 'Organization' ? { organizationId: alvoValido } : tipo === 'BusinessUnit' ? { businessUnitId: alvoValido } : { departmentId: alvoValido }),
        })
      }
    >
      <p className="discreto">
        Conexão: <strong>{conexaoNome}</strong>
      </p>
      <label>
        Tipo
        <select
          value={tipo}
          onChange={(e) => {
            setTipo(e.target.value as MappedStructureKind);
            setAlvo('');
          }}
        >
          {TIPOS.map((t) => (
            <option key={t} value={t}>
              {ROTULO_TIPO_MAPEADO[t]}
            </option>
          ))}
        </select>
      </label>
      <label>
        {ROTULO_TIPO_MAPEADO[tipo]} interna
        <select value={alvoValido} onChange={(e) => setAlvo(e.target.value)}>
          {opcoes.map((o) => (
            <option key={o.id} value={o.id}>
              {o.nome}
            </option>
          ))}
        </select>
      </label>
      <label>
        Código externo
        <input type="text" value={codigo} onChange={(e) => setCodigo(e.target.value)} autoComplete="off" maxLength={200} />
      </label>
      <span className="discreto">O código é texto e vai exatamente como digitado, inclusive zeros à esquerda.</span>
    </FormularioEmDialogo>
  );
}

function FormularioEdicaoDoCodigo({ mapeamento, onSalvar, onCancelar }: { mapeamento: StructureMapping; onSalvar: (codigo: string) => Promise<void>; onCancelar: () => void }) {
  const [codigo, setCodigo] = useState(mapeamento.externalCode);
  return (
    <FormularioEmDialogo titulo="Editar código externo" rotuloDoEnvio="Salvar" podeEnviar={codigoExternoValido(codigo) && codigo !== mapeamento.externalCode} onCancelar={onCancelar} onEnviar={() => onSalvar(codigo)}>
      <label>
        Código externo
        <input type="text" value={codigo} onChange={(e) => setCodigo(e.target.value)} autoComplete="off" maxLength={200} />
      </label>
      <span className="discreto">O código é texto e vai exatamente como digitado, inclusive zeros à esquerda.</span>
    </FormularioEmDialogo>
  );
}
