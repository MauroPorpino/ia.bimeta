import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { createApi } from './api/client';
import { ConfirmarComMotivo } from './components/Dialogo';
import { ProvedorDeMotivos, useMotivos } from './components/MotivosOficiais';
import { MENSAGEM_DE_CATALOGO_INDISPONIVEL, motivosDa } from './motivos';
import { CATALOGO_DE_MOTIVOS } from './test/catalogo-de-motivos';
import { chamadasDe, criarFetch, json, problema } from './test/helpers';

const DESATIVAR = motivosDa(CATALOGO_DE_MOTIVOS, 'deactivate')!;
const SESSOES = motivosDa(CATALOGO_DE_MOTIVOS, 'sessions')!;

describe('Motivos predefinidos (decisão de 05/12/2026): sem texto livre', () => {
  it('o motivo obrigatório é ESCOLHIDO numa lista da operação (sem campo de texto) e o que sai é o código', async () => {
    const aoConfirmar = vi.fn();
    render(<ConfirmarComMotivo titulo="Desativar usuário" texto={<p>x</p>} motivoObrigatorio motivos={DESATIVAR} rotuloDeConfirmar="Desativar" onConfirmar={aoConfirmar} onCancelar={vi.fn()} />);
    const dialogo = screen.getByRole('dialog');

    expect(within(dialogo).queryByRole('textbox')).toBeNull();
    const lista = within(dialogo).getByLabelText('Motivo (obrigatório)');
    expect(within(lista).getAllByRole('option').map((o) => o.textContent)).toEqual(['Escolha o motivo', ...DESATIVAR.map((m) => m.descricao)]);

    const botao = within(dialogo).getByRole('button', { name: 'Desativar' }) as HTMLButtonElement;
    await userEvent.click(within(dialogo).getByRole('checkbox'));
    expect(botao.disabled).toBe(true); // confirmado, mas sem motivo
    await userEvent.selectOptions(lista, 'saiu-da-empresa');
    expect(botao.disabled).toBe(false);
    await userEvent.click(botao);
    expect(aoConfirmar).toHaveBeenCalledWith('saiu-da-empresa');
  });

  it('motivo opcional: sem escolha, nada é enviado', async () => {
    const aoConfirmar = vi.fn();
    render(<ConfirmarComMotivo titulo="Revogar sessões" texto={<p>x</p>} motivoObrigatorio={false} motivos={SESSOES} rotuloDeConfirmar="Revogar" onConfirmar={aoConfirmar} onCancelar={vi.fn()} />);
    await userEvent.click(screen.getByRole('checkbox'));
    await userEvent.click(screen.getByRole('button', { name: 'Revogar' }));
    expect(aoConfirmar).toHaveBeenCalledWith(undefined);
  });

  it('sem lista de motivos (ex.: remoção de vínculo que não amplia), não há campo de motivo', () => {
    render(<ConfirmarComMotivo titulo="Remover vínculo" texto={<p>x</p>} motivoObrigatorio={false} rotuloDeConfirmar="Remover" onConfirmar={vi.fn()} onCancelar={vi.fn()} />);
    expect(screen.queryByLabelText(/Motivo/)).toBeNull();
  });

  it('catálogo indisponível BLOQUEIA a operação que exige motivo: a confirmação não chega ao servidor, mesmo marcada', async () => {
    const aoConfirmar = vi.fn();
    render(<ConfirmarComMotivo titulo="Desativar usuário" texto={<p>x</p>} motivoObrigatorio catalogoIndisponivel={MENSAGEM_DE_CATALOGO_INDISPONIVEL} rotuloDeConfirmar="Desativar" onConfirmar={aoConfirmar} onCancelar={vi.fn()} />);
    const dialogo = screen.getByRole('dialog');

    expect(within(dialogo).getByRole('alert').textContent).toBe(MENSAGEM_DE_CATALOGO_INDISPONIVEL);
    await userEvent.click(within(dialogo).getByRole('checkbox'));
    const botao = within(dialogo).getByRole('button', { name: 'Desativar' }) as HTMLButtonElement;
    expect(botao.disabled).toBe(true);
    await userEvent.click(botao);
    expect(aoConfirmar).not.toHaveBeenCalled();
    expect(within(dialogo).queryByRole('textbox')).toBeNull(); // nenhum motivo arbitrário pode ser digitado
  });
});

describe('Catálogo oficial de motivos (fonte única no servidor)', () => {
  function Sonda() {
    const m = useMotivos();
    return (
      <div>
        <span data-testid="estado">{m.carregando ? 'carregando' : m.indisponivel ? 'indisponivel' : 'ok'}</span>
        <span data-testid="sessoes">{(m.de('sessions') ?? []).map((x) => x.codigo).join(',')}</span>
        <button type="button" onClick={m.recarregar}>
          recarregar
        </button>
      </div>
    );
  }

  it('carrega o catálogo do servidor (uma chamada) e entrega os motivos de cada operação, na ordem do servidor', async () => {
    const f = criarFetch({ 'GET /users/sensitive-reasons': json(CATALOGO_DE_MOTIVOS) });
    vi.stubGlobal('fetch', f);
    render(
      <ProvedorDeMotivos api={createApi()}>
        <Sonda />
      </ProvedorDeMotivos>,
    );

    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('ok'));
    expect(screen.getByTestId('sessoes').textContent).toBe('suspeita-de-vazamento,aparelho-perdido,troca-de-acesso,outro');
    expect(chamadasDe(f, 'GET /users/sensitive-reasons')).toHaveLength(1);
  });

  it('indisponível (403/404/rede): nenhuma lista de reserva; recarregar pede de novo e passa a funcionar', async () => {
    let tentativa = 0;
    const f = criarFetch({ 'GET /users/sensitive-reasons': () => (++tentativa === 1 ? problema(403, 'Forbidden') : json(CATALOGO_DE_MOTIVOS)) });
    vi.stubGlobal('fetch', f);
    render(
      <ProvedorDeMotivos api={createApi()}>
        <Sonda />
      </ProvedorDeMotivos>,
    );

    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('indisponivel'));
    expect(screen.getByTestId('sessoes').textContent).toBe('');

    await userEvent.click(screen.getByRole('button', { name: 'recarregar' }));
    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('ok'));
    expect(screen.getByTestId('sessoes').textContent).toContain('aparelho-perdido');
  });

  it('um corpo que não é um catálogo é tratado como indisponível (não como lista vazia utilizável)', async () => {
    vi.stubGlobal('fetch', criarFetch({ 'GET /users/sensitive-reasons': json({ qualquer: 'coisa' }) }));
    render(
      <ProvedorDeMotivos api={createApi()}>
        <Sonda />
      </ProvedorDeMotivos>,
    );

    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('indisponivel'));
  });

  it('motivosDa devolve nulo para operação ausente ou catálogo ausente (sem reserva)', () => {
    expect(motivosDa(null, 'deactivate')).toBeNull();
    expect(motivosDa({ operations: [] }, 'deactivate')).toBeNull();
    expect(motivosDa(CATALOGO_DE_MOTIVOS, 'deactivate')!.map((m) => m.codigo)).toEqual(['saiu-da-empresa', 'afastamento', 'solicitacao-do-usuario', 'erro-de-cadastro', 'outro']);
  });
});
