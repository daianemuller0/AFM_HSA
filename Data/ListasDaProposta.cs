namespace AfmHsa.Data;

/// <summary>
/// As escolhas que o modelo de proposta comercial do AFM
/// (wwwroot/modelos/proposta-comercial.docx) traz para quem monta à mão: os
/// locais de entrega (Incoterms) e as NCMs da lista "Escolher um item." de cada
/// item. Mesma ideia das ListasDaProposta do axiaisvent.
/// </summary>
public static class ListasDaProposta
{
    /// <param name="Codigo">O que fica gravado na proposta.</param>
    /// <param name="Rotulo">Como aparece na tela.</param>
    /// <param name="Texto">A linha do modelo; {0} é o local digitado.</param>
    /// <param name="PedeLocal">A linha só fica completa com o local (destino, aeroporto).</param>
    public sealed record Incoterm(string Codigo, string Rotulo, string Texto, bool PedeLocal);

    /// <summary>As seis linhas de "Local de Entrega (Incoterms 2010)" do modelo.</summary>
    public static readonly Incoterm[] Incoterms =
    {
        new("EXW", "EX-Works / FCA – Fábrica Howden em Itatiba (SP)",
            "EX-Works / FCA – Fábrica Howden em Itatiba (SP) ou subfornecedor na região de São Paulo (SP), carregado sobre caminhão (amarração e travamento por conta do cliente).", false),
        new("FCA-SANTOS", "FCA – Terminal de carga (Porto de Santos – SP)",
            "FCA – Terminal de carga (Porto de Santos – SP).", false),
        new("FCA-AEROPORTO", "FCA – Terminal de carga (Aeroporto Internacional)",
            "FCA – Terminal de carga (Aeroporto Internacional {0}).", true),
        new("CIF", "CIF – Porto de destino",
            "CIF – Porto de {0}.", true),
        new("DAP", "DAP – Local de destino",
            "DAP – {0}, carregado sobre caminhão (descarregamento por conta do cliente).", true),
        new("DDP", "DDP – Local de destino",
            "DDP – {0}, carregado sobre caminhão (descarregamento por conta do cliente).", true),
    };

    /// <summary>Local de entrega fora das seis linhas do modelo: o texto (em IncotermLocal) sai como foi escrito.</summary>
    public const string Livre = "LIVRE";

    /// <summary>A linha de entrega como sai na proposta; sem local, fica o "DESTINO" do modelo para a equipe ver.</summary>
    public static string LinhaDoIncoterm(string codigo, string local)
    {
        if (codigo == Livre) return (local ?? "").Trim();
        var i = Incoterms.FirstOrDefault(x => x.Codigo == codigo);
        if (i is null) return codigo.Trim();
        if (!i.PedeLocal) return i.Texto;
        var lugar = SoOLugar(local);
        return string.Format(i.Texto, lugar.Length > 0 ? lugar : "DESTINO (PAÍS DE DESTINO)");
    }

    /// <summary>
    /// O lugar sem o "Porto de" / "Local de" que a frase do modelo já traz —
    /// senão sairia "Porto de Porto de Callao" (o mesmo cuidado do axiaisvent).
    /// </summary>
    public static string SoOLugar(string? local)
    {
        var texto = (local ?? "").Trim();
        foreach (var repetido in new[] { "porto de ", "local de ", "aeroporto internacional ", "aeroporto de " })
            if (texto.StartsWith(repetido, StringComparison.OrdinalIgnoreCase))
                return texto[repetido.Length..].Trim();
        return texto;
    }

    /// <param name="Ipi">A alíquota de IPI que a própria opção do modelo informa.</param>
    public sealed record Ncm(string Codigo, string Texto, decimal Ipi);

    /// <summary>A lista "NCM: Escolher um item." de cada item da tabela de preço do modelo.</summary>
    public static readonly Ncm[] NcmsDoModelo =
    {
        new("8414.90.20", "8414.90.20 = 3,25% IPI (Partes e peças de Ventiladores ou coifas aspirantes)", 0.0325m),
        new("8414.59.90", "8414.59.90 = 0% IPI (Ventilador Completo)", 0m),
        new("8414.90.31", "8414.90.31 = 5% IPI (Peça de compressor que contém Pistões ou êmbolos", 0.05m),
        new("8414.90.32", "8414.90.32 = 5% IPI (Peça de compressor que contém Anéis de segmento)", 0.05m),
        new("8414.90.33", "8414.90.33 = 5% IPI (Peça de compressor que contém Blocos de cilindros ,cabeçotes e cárteres)", 0.05m),
        new("8414.90.34", "8414.90.34 = 5% IPI (Peça de compressor que contém Válvulas)", 0.05m),
        new("8414.90.39", "8414.90.39 = 0% de IPI (Outras peças de compressor)", 0m),
        new("8483.40.10", "8483.40.10 = 0% IPI (Redutores, multiplicadores, caixas de transmissão e variadores de velocidade, incluindo os conversores de torque)", 0m),
    };

    /// <summary>As NCMs da lista: as do modelo e as cadastradas nos tipos de item (pré-aquecedor…).</summary>
    public static IReadOnlyList<Ncm> Ncms => NcmsDoModelo.Concat(Cadastradas().Where(c => NcmsDoModelo.All(m => m.Codigo != c.Codigo))).ToList();

    public static Ncm? NcmDo(string? codigo) => Ncms.FirstOrDefault(n => n.Codigo == (codigo ?? "").Trim());

    private static TiposDeItemRepository? _tipos;
    private static List<Ncm> _cadastradas = new();
    private static DateTime _lidasEm = DateTime.MinValue;
    private static readonly object _trava = new();

    /// <summary>Liga a lista de NCM aos tipos de item cadastrados (no início do programa).</summary>
    public static void UsarTipos(TiposDeItemRepository repo) { lock (_trava) { _tipos = repo; _lidasEm = DateTime.MinValue; } }

    /// <summary>Relê as NCMs cadastradas na próxima consulta (alguém acabou de cadastrar).</summary>
    public static void Reler() { lock (_trava) _lidasEm = DateTime.MinValue; }

    private static List<Ncm> Cadastradas()
    {
        lock (_trava)
        {
            if (_tipos is null) return _cadastradas;
            if (DateTime.UtcNow - _lidasEm > TimeSpan.FromSeconds(20))
            {
                try { _cadastradas = _tipos.NcmsCadastradas(); } catch (Exception) { /* sem a base, ficam as do modelo */ }
                _lidasEm = DateTime.UtcNow;
            }
            return _cadastradas;
        }
    }

    /// <summary>A NCM de compressor, que o sistema usa em toda peça: 8414.90.39 = 0% de IPI (Outras peças de compressor).</summary>
    public const string NcmDeCompressor = "8414.90.39";

    /// <summary>NCM sugerida para a peça: este sistema é de compressores, então é sempre a de compressor (dá para trocar no item).</summary>
    public static string NcmPadrao(string? tipoDoEquipamento = null) => NcmDeCompressor;
}
