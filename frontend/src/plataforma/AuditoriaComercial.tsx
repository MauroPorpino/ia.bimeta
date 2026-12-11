import { useEffect, useState } from 'react';
import { descreverErroPlataforma, type PlataformaApi } from './api';
import type { CommercialAuditItem } from './comercial-modelo';
import type { Pagina } from './types';
import { POR_PAGINA, ROTULO_RESULTADO, formatarData } from './util';

/** Etapa 07.2A: a auditoria COMERCIAL (recorte platform.commercial.* imposto pela API). Os eventos não carregam preços nem valores; o motivo é o código do catálogo, com a descrição oficial. */
export function AuditoriaComercial({ api }: { api: PlataformaApi }) {
  const [pagina, setPagina] = useState(1);
  const [operacao, setOperacao] = useState('');
  const [filtro, setFiltro] = useState('');
  const [dados, setDados] = useState<Pagina<CommercialAuditItem> | null>(null);
  const [erro, setErro] = useState<string | null>(null);

  useEffect(() => {
    let ativo = true;
    setErro(null);
    api
      .auditoriaComercial({ page: pagina, pageSize: POR_PAGINA, operation: filtro })
      .then((d) => ativo && setDados(d))
      .catch((f) => ativo && setErro(descreverErroPlataforma(f)));
    return () => {
      ativo = false;
    };
  }, [api, pagina, filtro]);

  const totalDePaginas = dados ? Math.max(1, Math.ceil(dados.total / POR_PAGINA)) : 1;

  return (
    <div className="pl-pagina">
      <h2>Auditoria comercial</h2>
      <form
        className="filtros pl-filtros"
        role="search"
        aria-label="Filtrar a auditoria comercial"
        onSubmit={(e) => {
          e.preventDefault();
          setPagina(1);
          setFiltro(operacao.trim());
        }}
      >
        <label>
          Operação contém
          <input value={operacao} onChange={(e) => setOperacao(e.target.value)} placeholder="ex.: publish" />
        </label>
        <button type="submit" className="btn">
          Filtrar
        </button>
      </form>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {!dados && !erro && <p className="discreto">Carregando a auditoria comercial...</p>}
      {dados && dados.items.length === 0 && <p className="discreto">Nenhum registro encontrado.</p>}
      {dados && dados.items.length > 0 && (
        <div className="pl-tabela-rolagem">
          <table className="tabela-execucoes">
            <thead>
              <tr>
                <th>Quando</th>
                <th>Operação</th>
                <th>Recurso</th>
                <th>Motivo</th>
                <th>Resultado</th>
                <th>Ator</th>
              </tr>
            </thead>
            <tbody>
              {dados.items.map((a) => (
                <tr key={a.id}>
                  <td>{formatarData(a.occurredAt)}</td>
                  <td>
                    <code>{a.operation}</code>
                  </td>
                  <td>
                    {a.resourceType}
                    {a.resourceId && (
                      <>
                        <br />
                        <code>{a.resourceId}</code>
                      </>
                    )}
                  </td>
                  <td>{a.reasonDescription ?? a.reason ?? '-'}</td>
                  <td>
                    <span className={a.outcome === 'Success' ? 'etiqueta' : 'etiqueta etiqueta-aviso'}>{ROTULO_RESULTADO[a.outcome] ?? a.outcome}</span>
                  </td>
                  <td>
                    <code>{a.actorUserId ?? '-'}</code>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {dados && dados.total > 0 && (
        <nav className="acoes" aria-label="Paginação">
          <button type="button" className="btn btn-pequeno" disabled={pagina <= 1} onClick={() => setPagina((p) => p - 1)}>
            Anterior
          </button>
          <span className="discreto">
            Página {pagina} de {totalDePaginas} ({dados.total} registros)
          </span>
          <button type="button" className="btn btn-pequeno" disabled={pagina >= totalDePaginas} onClick={() => setPagina((p) => p + 1)}>
            Próxima
          </button>
        </nav>
      )}
    </div>
  );
}
