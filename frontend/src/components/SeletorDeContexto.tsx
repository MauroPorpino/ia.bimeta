import { contextoDoValor, rotuloDoContexto, useContextoEmpresarial, valorDoContexto, type ContextoEmpresarial } from '../contexto-empresarial';

/**
 * Alterna entre organização, unidade, setor e a visão consolidada, sem novo login. Só aparece quando há mais de uma organização ou alguma tem unidades ou setores.
 * É preferência de interface: o servidor valida cada consulta. Trocar não transfere nem encerra atendimentos; a visão consolidada não oferece ações em massa.
 * H06-UI-02: cada opção traz a identificação COMPLETA (organização — unidade — setor); quem tem abrangência parcial vê "Minha abrangência" no lugar de "Toda a organização".
 */
export function SeletorDeContexto() {
  const { contexto, estrutura, mostrarSeletor, selecionar, organizacoesRestritas } = useContextoEmpresarial();
  if (!mostrarSeletor) {
    return null;
  }
  const rotulo = (c: ContextoEmpresarial) => rotuloDoContexto(c, estrutura, organizacoesRestritas);

  return (
    <label className="seletor-contexto">
      <span className="sr-only">Contexto empresarial</span>
      <select
        aria-label="Contexto empresarial"
        title="Contexto de trabalho: só muda o que você vê; não transfere nem encerra atendimentos."
        value={valorDoContexto(contexto)}
        onChange={(e) => selecionar(contextoDoValor(e.target.value))}
      >
        <option value="">Visão consolidada</option>
        {estrutura.organizacoes.flatMap((org) => [
          <option key={`o:${org.id}`} value={`o:${org.id}`}>
            {rotulo({ modo: 'organizacao', organizationId: org.id, businessUnitId: null, departmentId: null })}
          </option>,
          ...estrutura.unidades
            .filter((u) => u.organizationId === org.id)
            .map((u) => (
              <option key={`u:${u.id}`} value={`u:${u.id}`}>
                {rotulo({ modo: 'unidade', organizationId: org.id, businessUnitId: u.id, departmentId: null })}
              </option>
            )),
          ...estrutura.setores
            .filter((s) => s.organizationId === org.id)
            .map((s) => (
              <option key={`d:${s.id}`} value={`d:${s.id}`}>
                {rotulo({ modo: 'setor', organizationId: org.id, businessUnitId: s.businessUnitId, departmentId: s.id })}
              </option>
            )),
        ])}
      </select>
    </label>
  );
}
