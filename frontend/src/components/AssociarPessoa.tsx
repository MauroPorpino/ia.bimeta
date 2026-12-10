import { useRef, useState, type FormEvent } from 'react';
import type { ApiClient } from '../api/client';
import type { AssociationResult, PermissionCatalog } from '../api/types';
import { MENSAGEM_DE_CATALOGO_INDISPONIVEL } from '../motivos';
import { MENSAGEM_DE_ASSOCIACAO_AMBIGUA, identificacaoInvalidada, mensagemDeErroDeUsuario, resultadoAmbiguo, rotuloDoPerfil } from '../usuarios';
import { SeletorDeVinculos, type VinculoEscolhido } from './estrutura/SeletorDeVinculos';
import { useMotivos } from './MotivosOficiais';
import { PerfisDoCadastro } from './PerfisDoCadastro';

interface Props {
  api: ApiClient;
  organizacaoId: string;
  organizacaoNome: string;
  /** E071-18-01: a referência opaca da identidade que o servidor confirmou na localização; é ela (e não o e-mail) que a associação apresenta. */
  referencia: string;
  /** A identificação mínima devolvida pela localização. */
  nomeDaPessoa: string;
  /** Quem associa tem abrangência parcial na organização: os vínculos são obrigatórios. */
  vinculosObrigatorios: boolean;
  /** HOM-071-01: quem opera (a pré-seleção de vínculo vem dos vínculos oficiais dessa pessoa). */
  operadorId?: string;
  podeEscolherPerfilAlto: boolean;
  catalogo: PermissionCatalog | null;
  onAssociada: (resultado: AssociationResult) => void;
  onTrocarEmail: () => void;
  /** A identificação confirmada deixou de valer: quem chama volta à consulta do e-mail, com a orientação. */
  onIdentificacaoInvalidada: () => void;
}

/**
 * DE-E07-A04: a associação de uma pessoa EXISTENTE (localizada pelo e-mail completo) à organização de destino. É a concessão de perfil existente: perfil, vínculos aditivos, motivo do catálogo oficial e confirmação explícita, numa só requisição.
 * Não cria cadastro nem vaga (a pessoa já tem a sua), não altera dados globais, credenciais, sessões nem acessos anteriores. O servidor exige de novo toda a autorização: a localização não autoriza nada.
 */
export function AssociarPessoa({ api, organizacaoId, organizacaoNome, referencia, nomeDaPessoa, vinculosObrigatorios, operadorId, podeEscolherPerfilAlto, catalogo, onAssociada, onTrocarEmail, onIdentificacaoInvalidada }: Props) {
  const [perfil, setPerfil] = useState('Attendant');
  const [vinculos, setVinculos] = useState<VinculoEscolhido[]>([]);
  const [motivo, setMotivo] = useState('');
  const [confirmado, setConfirmado] = useState(false);
  const [erro, setErro] = useState<string | null>(null);
  const [ambiguo, setAmbiguo] = useState(false);
  const [enviando, setEnviando] = useState(false);
  const emAndamento = useRef(false);
  const motivosOficiais = useMotivos();
  const motivos = motivosOficiais.de('roleChange');

  const faltaVinculo = vinculosObrigatorios && vinculos.length === 0;
  const podeEnviar = !enviando && !ambiguo && confirmado && motivo !== '' && motivos !== null && !faltaVinculo;

  async function enviar(evento: FormEvent) {
    evento.preventDefault();
    if (emAndamento.current || !podeEnviar) {
      return;
    }
    emAndamento.current = true;
    setEnviando(true);
    setErro(null);
    try {
      const resultado = await api.associarPessoaExistente(organizacaoId, { reference: referencia, role: perfil, confirmed: true, reason: motivo, structureLinks: vinculos });
      onAssociada(resultado);
    } catch (falha) {
      if (identificacaoInvalidada(falha)) {
        // Nada foi gravado: a identificação precisa ser refeita (nova consulta e nova confirmação), nunca repetida com a mesma referência.
        onIdentificacaoInvalidada();
        return;
      }

      if (resultadoAmbiguo(falha)) {
        // Nunca repete sozinho nem afirma o desfecho: bloqueia novo envio até a pessoa conferir a lista.
        setAmbiguo(true);
        setErro(MENSAGEM_DE_ASSOCIACAO_AMBIGUA);
      } else {
        setErro(mensagemDeErroDeUsuario(falha));
      }
    } finally {
      emAndamento.current = false;
      setEnviando(false);
    }
  }

  return (
    <form className="associacao-de-pessoa" aria-label="Associar pessoa existente" onSubmit={(e) => void enviar(e)}>
      <p>
        <strong>{nomeDaPessoa}</strong> já existe nesta empresa. Você pode dar a ela acesso a <strong>{organizacaoNome}</strong>, mantendo o mesmo cadastro e a mesma vaga.
      </p>
      <PerfisDoCadastro perfil={perfil} onChange={setPerfil} podeEscolherPerfilAlto={podeEscolherPerfilAlto} catalogo={catalogo} desabilitado={ambiguo} nome="perfil-da-associacao" />
      <SeletorDeVinculos
        api={api}
        organizacaoId={organizacaoId}
        nomeDaOrganizacao={organizacaoNome}
        obrigatorio={vinculosObrigatorios}
        operadorId={operadorId}
        valor={vinculos}
        onChange={setVinculos}
        desabilitado={ambiguo}
      />
      <label>
        Motivo (obrigatório)
        <select value={motivo} disabled={ambiguo || motivos === null} onChange={(e) => setMotivo(e.target.value)}>
          <option value="">Escolha o motivo</option>
          {(motivos ?? []).map((m) => (
            <option key={m.codigo} value={m.codigo}>
              {m.descricao}
            </option>
          ))}
        </select>
      </label>
      {motivosOficiais.indisponivel && (
        <p className="erro-campo" role="alert">
          {motivosOficiais.indisponivel || MENSAGEM_DE_CATALOGO_INDISPONIVEL}{' '}
          <button type="button" className="btn btn-pequeno" onClick={motivosOficiais.recarregar}>
            Tentar de novo
          </button>
        </p>
      )}
      <section aria-label="Resumo da associação" className="resumo-da-associacao">
        <ul>
          <li>Pessoa: {nomeDaPessoa}</li>
          <li>Organização: {organizacaoNome}</li>
          <li>Perfil: {rotuloDoPerfil(perfil)}</li>
          <li>Motivo: {motivo === '' ? 'ainda não escolhido' : (motivos ?? []).find((m) => m.codigo === motivo)?.descricao}</li>
          <li>Unidades e setores: {vinculos.length === 0 ? 'nenhum vínculo restritivo (o acesso vale para a organização inteira, conforme o perfil)' : vinculos.map((v) => v.rotulo ?? 'Vínculo').join('; ')}</li>
        </ul>
        <p className="discreto">
          Os vínculos são acrescentados aos que a pessoa já tenha: não substituem nem removem nenhum. Eles restringem o acesso; não concedem permissão. Os acessos que a pessoa já tem em outras organizações e a situação do cadastro não mudam.
        </p>
        <p className="discreto">Esta associação não consome nova vaga: a pessoa continua ocupando uma só vaga na empresa.</p>
      </section>
      <label className="linha-confirmacao">
        <input type="checkbox" checked={confirmado} disabled={ambiguo} onChange={(e) => setConfirmado(e.target.checked)} />
        Confirmo esta associação.
      </label>
      {erro && (
        <p className="erro-campo" role="alert">
          {erro}
        </p>
      )}
      <div className="acoes">
        <button type="submit" className="btn btn-primario" disabled={!podeEnviar}>
          {enviando ? 'Associando...' : 'Associar à organização'}
        </button>
        <button type="button" className="btn" onClick={onTrocarEmail}>
          {ambiguo ? 'Voltar e conferir a lista' : 'Trocar e-mail'}
        </button>
      </div>
    </form>
  );
}
