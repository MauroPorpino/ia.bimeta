import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import type { MotivoOpcao } from '../motivos';

interface Props {
  titulo: string;
  onFechar: () => void;
  children: ReactNode;
}

/** Diálogo modal simples e reutilizável: título, conteúdo, Esc fecha, o foco entra nele ao abrir. Não fecha ao clicar fora (evita perder, sem querer, o que está nele). */
export function Dialogo({ titulo, onFechar, children }: Props) {
  const idDoTitulo = useId();
  const caixa = useRef<HTMLDivElement>(null);

  // `onFechar` costuma ser uma função nova a cada renderização de quem chama: guardada em ref, para o foco entrar no diálogo só ao abrir (não a cada tecla digitada dentro dele).
  const fechar = useRef(onFechar);
  fechar.current = onFechar;

  useEffect(() => {
    caixa.current?.focus();
    function aoTeclar(evento: KeyboardEvent) {
      if (evento.key === 'Escape') {
        fechar.current();
      }
    }
    document.addEventListener('keydown', aoTeclar);
    return () => document.removeEventListener('keydown', aoTeclar);
  }, []);

  return (
    <div className="dialogo-fundo">
      <div ref={caixa} className="dialogo" role="dialog" aria-modal="true" aria-labelledby={idDoTitulo} tabIndex={-1}>
        <h2 id={idDoTitulo}>{titulo}</h2>
        {children}
      </div>
    </div>
  );
}

interface ConfirmarComMotivoProps {
  titulo: string;
  /** O que vai acontecer e quais as consequências (H06-UI-09: a confirmação identifica a operação, o usuário e o efeito). */
  texto: ReactNode;
  /** Quando verdadeiro, o motivo é obrigatório (o servidor também o exige). Quando falso, o campo só aparece se `motivos` for informado (então é opcional). */
  motivoObrigatorio: boolean;
  /** Os motivos predefinidos da operação (alternativa B: sem texto livre). Obrigatório quando o motivo é pedido. */
  motivos?: MotivoOpcao[];
  /** Quando preenchida, o catálogo oficial de motivos não está disponível e a operação (que depende de motivo válido) fica BLOQUEADA, com esta mensagem. */
  catalogoIndisponivel?: string | null;
  /** Destaca uma consequência especial (por exemplo, a remoção do último vínculo restritivo AMPLIA o acesso). */
  alerta?: string;
  rotuloDeConfirmar: string;
  perigo?: boolean;
  ocupado?: boolean;
  onConfirmar: (motivo: string | undefined) => void;
  onCancelar: () => void;
}

/**
 * H06-UI-09: confirmação de uma operação sensível. Exige o marcador "Confirmo" e, onde a decisão pede, o motivo, ESCOLHIDO de uma lista predefinida da operação (sem texto livre). É ajuda de interface: o backend valida confirmação e motivo e é a autoridade.
 */
export function ConfirmarComMotivo({ titulo, texto, motivoObrigatorio, motivos, catalogoIndisponivel = null, alerta, rotuloDeConfirmar, perigo = true, ocupado = false, onConfirmar, onCancelar }: ConfirmarComMotivoProps) {
  const [motivo, setMotivo] = useState('');
  const [confirmado, setConfirmado] = useState(false);
  const pedeMotivo = motivos !== undefined && motivos.length > 0;
  const valido = confirmado && catalogoIndisponivel === null && (!motivoObrigatorio || motivo !== '');
  return (
    <Dialogo titulo={titulo} onFechar={onCancelar}>
      <div>{texto}</div>
      {alerta && (
        <p className="aviso" role="note">
          {alerta}
        </p>
      )}
      {catalogoIndisponivel && (
        <p className="erro-campo" role="alert">
          {catalogoIndisponivel}
        </p>
      )}
      {pedeMotivo && (
        <label>
          {motivoObrigatorio ? 'Motivo (obrigatório)' : 'Motivo (opcional)'}
          <select value={motivo} onChange={(e) => setMotivo(e.target.value)} required={motivoObrigatorio}>
            <option value="">{motivoObrigatorio ? 'Escolha o motivo' : 'Sem motivo informado'}</option>
            {motivos.map((m) => (
              <option key={m.codigo} value={m.codigo}>
                {m.descricao}
              </option>
            ))}
          </select>
        </label>
      )}
      <label className="linha-confirmacao">
        <input type="checkbox" checked={confirmado} onChange={(e) => setConfirmado(e.target.checked)} />
        Confirmo esta operação.
      </label>
      <div className="acoes">
        <button type="button" className={perigo ? 'btn btn-perigo' : 'btn btn-primario'} disabled={!valido || ocupado} onClick={() => onConfirmar(pedeMotivo && motivo !== '' ? motivo : undefined)}>
          {rotuloDeConfirmar}
        </button>
        <button type="button" className="btn" onClick={onCancelar}>
          Cancelar
        </button>
      </div>
    </Dialogo>
  );
}

interface ConfirmarProps {
  titulo: string;
  texto: string;
  rotuloDeConfirmar: string;
  perigo?: boolean;
  ocupado?: boolean;
  onConfirmar: () => void;
  onCancelar: () => void;
}

/** Confirmação de uma ação com efeito: o texto diz o que acontece. */
export function ConfirmarAcao({ titulo, texto, rotuloDeConfirmar, perigo = false, ocupado = false, onConfirmar, onCancelar }: ConfirmarProps) {
  return (
    <Dialogo titulo={titulo} onFechar={onCancelar}>
      <p>{texto}</p>
      <div className="acoes">
        <button type="button" className={perigo ? 'btn btn-perigo' : 'btn btn-primario'} disabled={ocupado} onClick={onConfirmar}>
          {rotuloDeConfirmar}
        </button>
        <button type="button" className="btn" onClick={onCancelar}>
          Cancelar
        </button>
      </div>
    </Dialogo>
  );
}
