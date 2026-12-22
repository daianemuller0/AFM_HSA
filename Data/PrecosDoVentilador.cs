namespace AfmHsa.Data;

/// <summary>
/// De onde vêm os valores da aba de ventilador: a tabela de custos da empresa
/// (TabelasBD_v_2025, só leitura); sem ela, a cópia da tabela_rmzBD_2024 que veio
/// na planilha REV.xlsm (wwwroot/dados/tabela_rmzBD_2024.csv).
/// </summary>
public static class PrecosDoVentilador
{
    public const string CopiaDaPlanilha = "wwwroot/dados/tabela_rmzBD_2024.csv";
    private static TabelaDeCustos? _principal;
    private static TabelaDeCustos? _copia;

    public static void Configurar(TabelaDeCustos principal) => _principal = principal;

    private static TabelaDeCustos Copia()
    {
        if (_copia is not null) return _copia;
        var caminho = Path.Combine(AppContext.BaseDirectory, CopiaDaPlanilha);
        if (!File.Exists(caminho)) caminho = Path.GetFullPath(CopiaDaPlanilha);
        return _copia = new TabelaDeCustos(caminho);
    }

    /// <summary>Os valores para o cálculo: a tabela de custos; se ela não abrir, a cópia da planilha.</summary>
    public static PrecosDaPlanilha Atual()
    {
        if (_principal is { } p && p.Linhas() is { Count: > 0 } l)
            return new PrecosDaPlanilha(l, "tabela de custos (" + Path.GetFileName(p.Pasta) + ")");
        var c = Copia().Linhas();
        return new PrecosDaPlanilha(c, c.Count > 0 ? "cópia da tabela da planilha REV.xlsm (a tabela de custos da rede não abriu)" : "sem tabela de custos");
    }
}
