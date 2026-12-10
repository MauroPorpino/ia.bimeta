using System.Collections.Concurrent;

namespace IaBimeta.Identity.Application;

/// <summary>A cota de localizações estourou. O host responde 429 com <c>Retry-After</c>.</summary>
public sealed class UserLookupThrottledException : Exception
{
    public UserLookupThrottledException(TimeSpan retryAfter)
        : base("Muitas consultas. Tente novamente em instantes.")
    {
        RetryAfter = retryAfter < TimeSpan.Zero ? TimeSpan.Zero : retryAfter;
    }

    public TimeSpan RetryAfter { get; }
}

/// <summary>
/// DE-E07-A04: freio contra consultas abusivas à localização de usuário existente por e-mail completo. A partição é a PESSOA AUTENTICADA do tenant (cardinalidade limitada pelas sessões que existem; nada do que o chamador envia escolhe a partição) e cada
/// tentativa conta, inclusive as que não acham ninguém (varrer e-mails não escapa do limite). Janela fixa em memória, por instância, como o <see cref="IntegrationRateLimiter"/>: é um freio contra inundação, não contabilidade de uso, nem limite distribuído.
/// </summary>
public sealed class UserLookupRateLimiter
{
    private readonly ConcurrentDictionary<string, Window> _windows = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;
    private readonly TimeSpan _window;
    private readonly int _permits;
    private long _lastSweepTicks;

    public UserLookupRateLimiter(TimeProvider clock, IdentityOptions options)
    {
        _clock = clock;
        _window = options.LookupRateWindow;
        _permits = options.LookupPermitsPerActor;
    }

    /// <summary>Conta uma tentativa da pessoa e recusa se ela já esgotou o orçamento da janela.</summary>
    /// <exception cref="UserLookupThrottledException">O orçamento da janela acabou.</exception>
    public void Consume(Guid tenantId, Guid actorUserId)
    {
        var agora = _clock.GetUtcNow().UtcTicks;
        Sweep(agora);
        var janela = _windows.GetOrAdd(tenantId.ToString("N") + ":" + actorUserId.ToString("N"), _ => new Window(agora));
        lock (janela)
        {
            if (agora - janela.StartedTicks >= _window.Ticks)
            {
                janela.StartedTicks = agora;
                janela.Count = 0;
            }

            if (janela.Count >= _permits)
            {
                throw new UserLookupThrottledException(TimeSpan.FromTicks(Math.Max(0, janela.StartedTicks + _window.Ticks - agora)));
            }

            janela.Count++;
        }
    }

    private void Sweep(long agora)
    {
        var ultima = Interlocked.Read(ref _lastSweepTicks);
        if (agora - ultima < _window.Ticks * 4 || Interlocked.CompareExchange(ref _lastSweepTicks, agora, ultima) != ultima)
        {
            return;
        }

        foreach (var (chave, janela) in _windows)
        {
            if (agora - janela.StartedTicks >= _window.Ticks * 2)
            {
                _windows.TryRemove(chave, out _);
            }
        }
    }

    private sealed class Window(long startedTicks)
    {
        public long StartedTicks = startedTicks;
        public int Count;
    }
}
