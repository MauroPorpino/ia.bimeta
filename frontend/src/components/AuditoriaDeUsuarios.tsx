import { useEffect, useState } from 'react';
import type { ApiClient } from '../api/client';
import type { AuditEventItem } from '../api/types';
import { ApiError } from '../api/client';
import { ehOperacaoDeUsuario, mensagemDeErroDeUsuario, rotuloDaOperacao } from '../usuarios';

interface Props {
  api: ApiClient;
  /** Nomes dos usuários já conhecidos (da lista), para mostrar o usuário relacionado sem consultar nada além do que o contrato oferece. */
  nomesDeUsuario: ReadonlyMap<string, string>;
}

const JANELA = 200;
/** O motivo, sem inventar nada: a descrição oficial (só quando o servidor reconhece o código), ou a distinção entre "sem motivo registrado" e "motivo não disponível para exibição" (registro histórico ou não reconhecido, que o servidor não expõe). */
function motivoDoEvento(e: AuditEventItem): string {
  if (e.reasonStatus === 'Recognized' && e.reasonDescription) {
    return e.reasonDescription;
  }
  if (e.reasonStatus === 'Unavailable') {
    return 'Motivo não disponível para exibição';
  }
  return 'Sem motivo registrado';
}

const ROTULO_DO_RESULTADO: Record<string, string> = { Success: 'Sucesso', Denied: 'Recusado', Failure: 'Falha' };

/**
 * Auditoria das operações de usuário (BL-61). Só é montada para quem tem `AuditRead` no tenant; o servidor decide e responde 403 para quem não tem. A entrega dos eventos é assíncrona (outbox):
 * um evento ausente NÃO prova que a operação falhou. Nenhum evento é inventado, e o motivo só aparece quando o servidor o devolve.
 */
export function AuditoriaDeUsuarios({ api, nomesDeUsuario }: Props) {
  const [eventos, setEventos] = useState<AuditEventItem[] | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [recarga, setRecarga] = useState(0);

  useEffect(() => {
    let vivo = true;
    api
      .listarEventosDeAuditoria({ take: JANELA })
      .then((lidos) => {
        if (vivo) {
          setEventos((Array.isArray(lidos) ? lidos : []).filter((e) => ehOperacaoDeUsuario(e.operation)));
          setErro(null);
        }
      })
      .catch((falha: unknown) => {
        if (vivo) {
          setEventos(null);
          setErro(falha instanceof ApiError && falha.status === 403 ? 'Você não tem permissão para consultar a auditoria.' : mensagemDeErroDeUsuario(falha));
        }
      });
    return () => {
      vivo = false;
    };
  }, [api, recarga]);

  const nome = (id: string | null) => (id === null ? '—' : (nomesDeUsuario.get(id) ?? 'Usuário não listado'));

  return (
    <section className="auditoria-usuarios" aria-label="Auditoria de usuários">
      <h2>Auditoria de usuários</h2>
      <p className="discreto">Mostra as operações de usuário entre os {JANELA} eventos mais recentes da auditoria do tenant.</p>
      <p className="discreto">Os eventos chegam de forma assíncrona: uma operação recente pode demorar a aparecer aqui, e isso não significa que ela falhou.</p>
      <div className="acoes">
        <button type="button" className="btn" onClick={() => setRecarga((r) => r + 1)}>
          Atualizar
        </button>
      </div>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      {eventos === null && !erro && <p className="discreto">Carregando...</p>}
      {eventos?.length === 0 && <p className="discreto">Nenhum evento de usuário entre os {JANELA} mais recentes da auditoria do tenant (a consulta não alcança eventos mais antigos).</p>}
      {eventos && eventos.length > 0 && (
        <div className="tabela-rolavel">
          <table className="tabela-execucoes">
            <caption className="sr-only">Eventos de auditoria das operações de usuário</caption>
            <thead>
              <tr>
                <th>Data e hora</th>
                <th>Responsável</th>
                <th>Operação</th>
                <th>Usuário relacionado</th>
                <th>Resultado</th>
                <th>Motivo</th>
              </tr>
            </thead>
            <tbody>
              {eventos.map((e) => (
                <tr key={e.id}>
                  <td data-rotulo="Data e hora">{new Date(e.occurredAt).toLocaleString('pt-BR')}</td>
                  <td data-rotulo="Responsável">{nome(e.actorUserId)}</td>
                  <td data-rotulo="Operação">{rotuloDaOperacao(e.operation)}</td>
                  <td data-rotulo="Usuário relacionado">{e.resourceType === 'user' ? nome(e.resourceId) : '—'}</td>
                  <td data-rotulo="Resultado">
                    <span className="etiqueta">{ROTULO_DO_RESULTADO[e.outcome] ?? e.outcome}</span>
                  </td>
                  <td data-rotulo="Motivo">{motivoDoEvento(e)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
