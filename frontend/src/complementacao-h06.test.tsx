import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApi } from './api/client';
import type { BusinessUnitResponse, OrganizationResponse } from './api/types';
import { ConversationPanel } from './components/ConversationPanel';
import { ESTRUTURA_VAZIA, nomeDaOrganizacaoNoContexto, nomeDaUnidadeNoContexto, type EstruturaDoContexto } from './contexto-empresarial';
import { USUARIO, criarFetch, item, json } from './test/helpers';

const ID = 'cccccccc-cccc-4ccc-8ccc-cccccccccccc';

function painel(canClaim: boolean | null | undefined) {
  vi.stubGlobal(
    'fetch',
    criarFetch({
      [`GET /contact-center/items/${ID}`]: () => json({ ...item({ status: 'Waiting' }), canClaim }),
      [`GET /contact-center/items/${ID}/messages`]: json({ items: [], nextCursor: null }),
    }),
  );
  return render(<ConversationPanel api={createApi()} itemId={ID} me={USUARIO} nomeDoContato="Mauro" onErroDeRede={vi.fn()} onErroDeAcao={vi.fn()} onAlterado={vi.fn()} intervaloMs={60_000} />);
}

afterEach(() => vi.unstubAllGlobals());

describe('H06-UI-05: "Assumir" para quem só acompanha o atendimento', () => {
  it('quem não é atendente da fila (canClaim falso) vê a ação desabilitada e o motivo escrito junto', async () => {
    painel(false);

    const botao = (await screen.findByRole('button', { name: 'Assumir' })) as HTMLButtonElement;
    expect(botao.disabled).toBe(true);
    expect(await screen.findByText(/só atendentes da fila podem assumi-lo/)).toBeTruthy();
    expect(botao.getAttribute('aria-describedby')).toBe('motivo-assumir');
  });

  it.each([true, null, undefined])('com canClaim %s (atendente ou desconhecido) a ação continua habilitada: o backend é quem recusa', async (valor) => {
    painel(valor);

    const botao = (await screen.findByRole('button', { name: 'Assumir' })) as HTMLButtonElement;
    expect(botao.disabled).toBe(false);
    expect(screen.queryByText(/só atendentes da fila podem assumi-lo/)).toBeNull();
  });
});

const estrutura = {
  organizacoes: [{ id: 'aaaaaaaa-0000-4000-8000-00000000000a', name: 'Alfa Laboratórios' } as OrganizationResponse],
  unidades: [{ id: 'bbbbbbbb-0000-4000-8000-00000000000b', organizationId: 'aaaaaaaa-0000-4000-8000-00000000000a', name: 'Filial Norte' } as BusinessUnitResponse],
  setores: [],
} as EstruturaDoContexto;

describe('H06-UI-06: nomes das organizações e unidades onde antes havia só o identificador', () => {
  it('usa o nome da estrutura carregada', () => {
    expect(nomeDaOrganizacaoNoContexto('aaaaaaaa-0000-4000-8000-00000000000a', estrutura)).toBe('Alfa Laboratórios');
    expect(nomeDaUnidadeNoContexto('bbbbbbbb-0000-4000-8000-00000000000b', estrutura)).toBe('Filial Norte');
  });

  it('fora da estrutura carregada (inativa, sem permissão de leitura, ainda carregando) volta ao identificador abreviado, sem ampliar acesso', () => {
    expect(nomeDaOrganizacaoNoContexto('12345678-0000-4000-8000-000000000000', ESTRUTURA_VAZIA)).toBe('Organização 12345678');
    expect(nomeDaUnidadeNoContexto('87654321-0000-4000-8000-000000000000', ESTRUTURA_VAZIA)).toBe('Unidade 87654321');
  });
});
