using Microsoft.AspNetCore.Components.Server.Circuits;

namespace AfmHsa.Data;

/// <summary>
/// Quantas abas do navegador estão com o sistema aberto agora (cada aba é uma
/// conexão do Blazor). O programa da máquina (desktop/) usa isso para se
/// encerrar sozinho quando ninguém está mais usando.
/// </summary>
public sealed class ConexoesDoNavegador : CircuitHandler
{
    private static int _abertas;
    private static long _mudouEm = DateTime.UtcNow.Ticks;

    /// <summary>As abas conectadas agora.</summary>
    public static int Abertas => Volatile.Read(ref _abertas);

    /// <summary>Quando a última aba abriu ou fechou (ou o programa começou).</summary>
    public static DateTime UltimaMudanca => new(Interlocked.Read(ref _mudouEm), DateTimeKind.Utc);

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _abertas);
        Interlocked.Exchange(ref _mudouEm, DateTime.UtcNow.Ticks);
        return Task.CompletedTask;
    }

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (Interlocked.Decrement(ref _abertas) < 0) Interlocked.Exchange(ref _abertas, 0);
        Interlocked.Exchange(ref _mudouEm, DateTime.UtcNow.Ticks);
        return Task.CompletedTask;
    }
}
