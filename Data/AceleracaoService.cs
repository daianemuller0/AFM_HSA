using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AfmHsa.Data;

/// <summary>
/// Deixa o programa rápido com a base na rede:
/// <list type="bullet">
/// <item>ao abrir, já lê em segundo plano as listas que o login e as primeiras
///   telas usam (quem entra encontra tudo na memória);</item>
/// <item>junta os arquivinhos de cada pasta da base (um por gravação) num só
///   quando passam de 30 — ao abrir e a cada 30 minutos. Nenhuma versão se
///   perde; ler um arquivo pela rede é muito mais rápido que ler centenas.</item>
/// </list>
/// </summary>
public sealed class AceleracaoService : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(30);
    private readonly IServiceProvider _sp;
    private readonly ParquetStore _store;
    private readonly ILogger<AceleracaoService> _log;

    public AceleracaoService(IServiceProvider sp, ParquetStore store, ILogger<AceleracaoService> log)
    {
        _sp = sp; _store = store; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken parar)
    {
        await Task.Yield();
        Aquecer();
        try { await Task.Delay(TimeSpan.FromSeconds(20), parar); } catch (OperationCanceledException) { return; }
        while (!parar.IsCancellationRequested)
        {
            Compactar(parar);
            try { await Task.Delay(Intervalo, parar); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>As listas do login e das primeiras telas, lidas antes de alguém pedir.</summary>
    private void Aquecer()
    {
        using var escopo = _sp.CreateScope();
        var s = escopo.ServiceProvider;
        Tentar(() => s.GetRequiredService<AppUserRepository>().All());
        Tentar(() => s.GetRequiredService<PerfisDeAcessoRepository>().Carregar());
        Tentar(() => s.GetRequiredService<OfferRepository>().All());
        Tentar(() => s.GetRequiredService<OfferRepository>().NumerosERevisoes());
        Tentar(() => s.GetRequiredService<ClientUnitRepository>().All());
        Tentar(() => s.GetRequiredService<CompanyRepository>().All());
        Tentar(() => s.GetRequiredService<EquipmentRepository>().All());
        Tentar(() => s.GetRequiredService<InstalledBaseRepository>().All());
        Tentar(() => s.GetRequiredService<SalesRecordRepository>().All());
        Tentar(() => s.GetRequiredService<ReferenciaDeCustoRepository>().Todas());
        Tentar(() => s.GetRequiredService<ReferenciaVentiladorRepository>().Todas());
        Tentar(() => s.GetRequiredService<ReferenciaDeCustoRepository>().ApagarDasPropostas(Array.Empty<string>()));
        Tentar(() => s.GetRequiredService<ReferenciaVentiladorRepository>().ApagarDasPropostas(Array.Empty<string>()));
        Tentar(() => s.GetRequiredService<FollowUpRepository>().Todos());
        Tentar(() => s.GetRequiredService<TempoRepository>().Todos());
    }

    private void Compactar(CancellationToken parar)
    {
        foreach (var entidade in _store.Entidades().ToList())
        {
            if (parar.IsCancellationRequested) return;
            try
            {
                var n = _store.Compactar(entidade);
                if (n > 0) _log.LogInformation("Base: {Entidade} — {N} arquivos juntados em um.", entidade, n);
            }
            catch (Exception ex) { _log.LogWarning(ex, "Base: não deu para juntar os arquivos de {Entidade}.", entidade); }
        }
    }

    private void Tentar(Action a)
    {
        try { a(); } catch (Exception ex) { _log.LogDebug(ex, "Aquecimento: uma lista não foi lida."); }
    }
}
