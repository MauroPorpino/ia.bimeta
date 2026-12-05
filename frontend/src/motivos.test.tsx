import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ConfirmarComMotivo } from './components/Dialogo';
import { MOTIVOS, descricaoDoMotivo } from './motivos';

describe('Motivos predefinidos (decisão de 05/12/2026): sem texto livre', () => {
  it('o motivo obrigatório é ESCOLHIDO numa lista da operação (sem campo de texto) e o que sai é o código', async () => {
    const aoConfirmar = vi.fn();
    render(<ConfirmarComMotivo titulo="Desativar usuário" texto={<p>x</p>} motivoObrigatorio motivos={MOTIVOS.desativar} rotuloDeConfirmar="Desativar" onConfirmar={aoConfirmar} onCancelar={vi.fn()} />);
    const dialogo = screen.getByRole('dialog');

    expect(within(dialogo).queryByRole('textbox')).toBeNull();
    const lista = within(dialogo).getByLabelText('Motivo (obrigatório)');
    expect(within(lista).getAllByRole('option').map((o) => o.textContent)).toEqual(['Escolha o motivo', ...MOTIVOS.desativar.map((m) => m.descricao)]);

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
    render(<ConfirmarComMotivo titulo="Revogar sessões" texto={<p>x</p>} motivoObrigatorio={false} motivos={MOTIVOS.sessoes} rotuloDeConfirmar="Revogar" onConfirmar={aoConfirmar} onCancelar={vi.fn()} />);
    await userEvent.click(screen.getByRole('checkbox'));
    await userEvent.click(screen.getByRole('button', { name: 'Revogar' }));
    expect(aoConfirmar).toHaveBeenCalledWith(undefined);
  });

  it('sem lista de motivos (ex.: remoção de vínculo que não amplia), não há campo de motivo', () => {
    render(<ConfirmarComMotivo titulo="Remover vínculo" texto={<p>x</p>} motivoObrigatorio={false} rotuloDeConfirmar="Remover" onConfirmar={vi.fn()} onCancelar={vi.fn()} />);
    expect(screen.queryByLabelText(/Motivo/)).toBeNull();
  });

  it('cada lista termina em "outro" e as descrições são legíveis', () => {
    for (const lista of Object.values(MOTIVOS)) {
      expect(lista[lista.length - 1]!.codigo).toBe('outro');
      expect(new Set(lista.map((m) => m.codigo)).size).toBe(lista.length);
    }
    expect(descricaoDoMotivo('aparelho-perdido')).toBe('Aparelho perdido ou roubado');
    expect(descricaoDoMotivo('desconhecido')).toBe('desconhecido');
  });
});
