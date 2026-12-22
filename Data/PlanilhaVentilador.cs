using System.Globalization;

namespace AfmHsa.Data;

/// <summary>
/// As células de entrada da aba "ITEM (1 Cent)" da planilha REV.xlsm (escopo,
/// pesos da seleção, materiais, valores especiais, extras…), pelo endereço da
/// planilha ("G23", "E101", "I62", "P62"…). O que não foi preenchido vale o
/// padrão da planilha (<see cref="TabelasDaPlanilhaVentilador.Padroes"/>).
/// </summary>
public sealed class PlanilhaVentilador
{
    public Dictionary<string, string> Celulas { get; set; } = new();
    /// <summary>O custo unitário (coluna K) de cada linha no último cálculo com a tabela de custos: o total sai igual mesmo sem a tabela.</summary>
    public Dictionary<string, double> Valores { get; set; } = new();
    /// <summary>De onde vieram os valores no último cálculo (a tabela de custos ou a cópia da planilha).</summary>
    public string FonteDosValores { get; set; } = "";
}

/// <summary>As buscas na tabela de custos (tabela_rmzBD_2024 / TabelasBD_v_2025): A=ID, B..G=Cond_0..5, H=MP, I=MO, J=MP+MO, K=PC.</summary>
public sealed class PrecosDaPlanilha
{
    private readonly IReadOnlyList<TabelaDeCustos.Linha> _l;
    public string Fonte { get; }
    public PrecosDaPlanilha(IReadOnlyList<TabelaDeCustos.Linha> linhas, string fonte) { _l = linhas; Fonte = fonte; }
    public bool Vazia => _l.Count == 0;

    public static string Cond(TabelaDeCustos.Linha l, int i) => i < l.Cond.Length ? l.Cond[i] : "";
    /// <summary>A coluna da planilha (A..K) de uma linha, como texto.</summary>
    public static string Col(TabelaDeCustos.Linha l, char c) => c switch
    {
        'A' => l.Id,
        >= 'B' and <= 'G' => Cond(l, c - 'B'),
        'H' => Num(l.Mp), 'I' => Num(l.Mo), 'J' => Num(l.MpMo), 'K' => Num(l.Pc),
        _ => "",
    };
    private static string Num(decimal? d) => d is { } v ? v.ToString(CultureInfo.InvariantCulture) : "";
    public static double? Valor(TabelaDeCustos.Linha l, char c) => c switch
    {
        'H' => (double?)l.Mp, 'I' => (double?)l.Mo, 'J' => (double?)l.MpMo, 'K' => (double?)l.Pc,
        _ => double.TryParse(Col(l, c), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : null,
    };

    private static bool Ig(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
    private static bool IgNum(string a, double b) => double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? Math.Abs(x - b) < 1e-9 : false;

    /// <summary>As linhas em que cada coluna pedida é igual ao valor (texto sem diferença de maiúsculas; número pelo valor).</summary>
    public IEnumerable<TabelaDeCustos.Linha> Onde(params (char Col, object Valor)[] filtros) =>
        _l.Where(l => filtros.All(f => f.Valor switch
        {
            double d => IgNum(Col(l, f.Col), d),
            int n => IgNum(Col(l, f.Col), n),
            _ => Ig(Col(l, f.Col), f.Valor?.ToString() ?? ""),
        }));

    /// <summary>INDEX(FILTER(tabela!col, filtros),1): o primeiro valor; null = não achou (#CALC na planilha).</summary>
    public double? Primeiro(char col, params (char Col, object Valor)[] filtros) =>
        Onde(filtros).Select(l => Valor(l, col)).FirstOrDefault(v => v is not null);

    public string? PrimeiroTexto(char col, params (char Col, object Valor)[] filtros) =>
        Onde(filtros).Select(l => Col(l, col)).FirstOrDefault();

    /// <summary>R$/kg do material (coluna MP da linha com o ID).</summary>
    public double? Mp(string? id) => string.IsNullOrWhiteSpace(id) || id.Trim() == "-" ? null : Primeiro('H', ('A', id.Trim()));

    /// <summary>Valor da hora (MP+MO) de MO_Howden para o recurso e a BU.</summary>
    public double? Hora(string? recurso, string bu = "HSA") => Primeiro('J', ('A', "MO_Howden"), ('B', recurso ?? ""), ('D', bu));

    /// <summary>Os IDs distintos das linhas que passam no filtro (as listas da planilha: Lista_Chapa, Lista_MP_MO…).</summary>
    public List<string> Ids(Func<TabelaDeCustos.Linha, bool> filtro) =>
        _l.Where(filtro).Select(l => l.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public List<string> Distintos(char col, Func<TabelaDeCustos.Linha, bool> filtro) =>
        _l.Where(filtro).Select(l => Col(l, col)).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

/// <summary>
/// O cálculo da aba "ITEM (1 Cent)" da planilha REV.xlsm, linha a linha (linhas
/// 59–302 e o resumo 310–342), com as mesmas fórmulas: quantidade (G) pelo escopo,
/// peso/medida por peça (H), material (I), valor unitário (K) pela tabela de custos,
/// custo por peça (L = K×H) e custo total (M = L×G). O cubo e o eixo (74–89) vêm de
/// <see cref="CalculoEixoCubo"/>, que já foi conferido com a planilha.
/// </summary>
public sealed class CalculoPlanilhaVentilador
{
    public const string Excluso = "Excluso", Incluso = "Incluso";

    /// <summary>Uma linha calculada. H/K null = "-" na planilha.</summary>
    public sealed record Linha(int Numero, string Bloco, string Item, string Descricao, string Tipo,
        double G, double? H, string Material, string Recurso, double? K, string KTexto, double L, double M,
        string D, string E, string F, string Como);

    public sealed record ResumoLinha(string Descricao, string Item, string Tipo, double PorVentilador, double PesoUnitario, double Total);

    public sealed record Resultado(List<Linha> Linhas, List<ResumoLinha> Resumo, double Total, double PorVentilador, double PesoMp,
        List<string> Avisos, Dictionary<string, string> Auxiliares);

    // ---------------------------------------------------------------

    private readonly FichaVentilador _f;
    private readonly PlanilhaVentilador _p;
    private readonly PrecosDaPlanilha? _t;
    private readonly Dictionary<int, Linha> _linhas = new();
    private readonly List<string> _avisos = new();
    private readonly Dictionary<string, string> _aux = new();

    public CalculoPlanilhaVentilador(FichaVentilador f, PrecosDaPlanilha? tabela)
    {
        _f = f;
        _p = f.Planilha ??= new PlanilhaVentilador();
        _t = tabela is { Vazia: false } ? tabela : null;
    }

    public static Resultado Calcular(FichaVentilador f, PrecosDaPlanilha? tabela) => new CalculoPlanilhaVentilador(f, tabela).Executar();

    // ---------------- entradas ----------------

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture, Br = new("pt-BR");

    /// <summary>O valor de uma célula de entrada (o digitado ou o padrão da planilha).</summary>
    public static string Celula(FichaVentilador f, string a)
    {
        if (f.Planilha?.Celulas.TryGetValue(a, out var v) == true && v is not null) return v;
        return TabelasDaPlanilhaVentilador.Padroes.GetValueOrDefault(a, "");
    }

    private string S(string a) => Celula(_f, a).Trim();

    public static double? Numero(string? s)
    {
        s = (s ?? "").Trim();
        if (s.Length == 0) return null;
        if (double.TryParse(s, NumberStyles.Float, Inv, out var x)) return x;
        if (double.TryParse(s, NumberStyles.Number, Br, out x)) return x;
        return null;
    }

    private double? N(string a) => Numero(S(a));
    private double N0(string a) => N(a) ?? 0;

    // cabeçalho (G9..L15)
    private int Q => Math.Max(_f.Quantidade, 0);
    private string Familia => _f.Familia.Trim();
    private string Modelo => _f.Equipamento.Trim();
    public static string ArranjoDe(string a) { a = (a ?? "").Trim(); return a.Length == 0 ? "" : a.StartsWith("Arranjo", StringComparison.OrdinalIgnoreCase) ? a : "Arranjo " + a; }
    private string Arranjo => ArranjoDe(_f.Arranjo);
    public static string EntradaDe(string e) => (e ?? "").Trim() switch { "Dupla" or "Duplo" or "dupla" => "Duplo", "Simples" or "simples" => "Simples", var x => x };
    private string Entrada => EntradaDe(_f.Entrada);
    public static string FluidoDe(string t)
    {
        var s = Textos.Simples(t ?? "");
        return s.Contains("com particulado") || s.Contains("com po") ? "Gás com particulado" : s.Length == 0 ? "" : "Gás sem particulado";
    }
    private string Fluido => FluidoDe(_f.TipoFluido);
    public static string AcionamentoDe(string a)
    {
        var s = Textos.Simples(a ?? "");
        return s.Contains("indireto") || s.Contains("correia") || s.Contains("polia") ? "Indireto" : s.Length == 0 ? "" : "Direto";
    }
    private string Acionamento => AcionamentoDe(_f.Acionamento);
    public static string CaixaDe(string c)
    {
        var s = Textos.Simples(c ?? "");
        return s is "sim" || s.StartsWith("com") ? "Com caixa" : s.Length == 0 ? "" : "Sem Caixa";
    }
    private string Caixa => CaixaDe(_f.CaixaEntrada);
    private double DiametroRotor => Numero(_f.DiametroRotor) ?? 0;
    private double Temperatura => Numero(_f.TempProjeto) ?? 0;
    private double Potencia => Numero(_f.MotorPotencia) ?? 0;
    private double Rotacao => Numero(_f.MotorRotacao) ?? 0;

    /// <summary>IF($G$16="Simples",1,IF($G$16="Duplo",2)) — sem entrada a planilha dá FALSE (0).</summary>
    private double NE => Entrada == "Simples" ? 1 : Entrada == "Duplo" ? 2 : 0;
    private bool Arr37 => Arranjo is "Arranjo 3" or "Arranjo 7";
    private static readonly string[] FamiliasSemHoras = { "BF", "TF", "RF", "AF", "LF", "MF" };

    // escopo
    private string Esc(string a) => a switch
    {
        "G26" => _f.EixoCubo.EscopoEixo,
        "G27" => _f.EixoCubo.EscopoCubo,
        // G41 = IFS(G13="Arranjo 4","Excluso",L11>=75,"Incluso",TRUE,"Excluso") — calculado, a não ser que a pessoa escolha
        "G41" when !(_p.Celulas.TryGetValue("G41", out var g41) && g41.Length > 0) => HeliceAuto(Arranjo, Temperatura),
        _ => S(a),
    };

    public static string HeliceAuto(string arranjo, double temperatura) =>
        ArranjoDe(arranjo) == "Arranjo 4" ? Excluso : temperatura >= 75 ? Incluso : Excluso;
    private static bool Eq(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
    private bool EscEh(string a, string v) => Eq(Esc(a), v);

    // ---------------- linhas já calculadas ----------------

    private double G(int r) => _linhas.TryGetValue(r, out var l) ? l.G : 0;
    private double? H(int r) => _linhas.TryGetValue(r, out var l) ? l.H : null;
    private double Lc(int r) => _linhas.TryGetValue(r, out var l) ? l.L : 0;

    // ---------------- tabela de custos ----------------

    /// <summary>O valor da tabela; sem a tabela, o guardado do último cálculo.</summary>
    private double? Tab(string chave, Func<PrecosDaPlanilha, double?> busca)
    {
        if (_t is not null)
        {
            var v = busca(_t);
            if (v is { } x) _p.Valores[chave] = x; else _p.Valores.Remove(chave);
            return v;
        }
        return _p.Valores.TryGetValue(chave, out var g) ? g : null;
    }

    private double? Mp(int r, string material) => Tab("K" + r, t => t.Mp(material));
    private double? Hora(int r, string recurso) => Tab("K" + r, t => t.Hora(recurso));

    /// <summary>O fator do MP+MO pelo peso total (I1084:M1108 × C1083).</summary>
    private double Fator(string material)
    {
        var c1083 = _pesoMpMo;
        var col = c1083 >= 2001 ? 2 : c1083 >= 501 ? 1 : 0;
        foreach (var f in TabelasDaPlanilhaVentilador.Fatores)
            if (material.Contains(f.Material.Trim(), StringComparison.OrdinalIgnoreCase) && material.Contains(f.Peca.Trim(), StringComparison.OrdinalIgnoreCase))
                return col switch { 0 => f.F0, 1 => f.F501, _ => f.F2001 };
        return 1;
    }

    private double _pesoMpMo;

    // ---------------- quantidade e horas digitadas ----------------

    /// <summary>A quantidade digitada na linha (coluna G); null = a da planilha.</summary>
    private double? GDigitado(int r) => _p.Celulas.TryGetValue("G" + r, out var s) && s.Trim().Length > 0 && !GsDaPlanilha.Contains(r)
        ? Numero(s) : null;

    /// <summary>As linhas em que a planilha já pede a quantidade (0 / 1 / qtd).</summary>
    private static readonly HashSet<int> GsDaPlanilha = new() { 90, 91, 92, 93, 94, 95, 119, 120, 121, 122, 165, 166, 167, 168, 169, 170, 228, 229, 230, 231, 232, 233, 234, 235, 236, 237, 243, 245, 247, 258, 259, 260, 261, 262, 263, 265, 266, 267, 268, 281, 282, 283, 288, 289, 290, 291, 292, 298, 299 };

    /// <summary>A pessoa preencheu a linha (peso / quantidade / horas digitados): ela entra mesmo fora do escopo.</summary>
    private bool Preenchida(int r) =>
        GDigitado(r) is > 0
        || (_p.Celulas.TryGetValue("E" + r, out var e) && Numero(e) is > 0)
        || (_p.Celulas.TryGetValue("H" + r, out var h) && Numero(h) is > 0);

    /// <summary>
    /// A quantidade da linha: a digitada; senão a da planilha; e, se a planilha dá 0 mas a
    /// pessoa preencheu o peso ou as horas, 1 por ventilador (a linha entra).
    /// </summary>
    private double Gq(int r, double g)
    {
        if (GDigitado(r) is { } d) return d;
        if (g == 0 && Preenchida(r)) return Math.Max(Q, 1);
        return g;
    }

    // ---------------- montagem das linhas ----------------

    private string _bloco = "";

    private void Add(int r, string item, string desc, string tipo, double g, double? h, string material, string recurso,
        double? k, string kTexto = "", string d = "", string e = "", string fcol = "", string como = "")
    {
        g = Gq(r, g);
        // horas digitadas (qualquer linha de mão de obra)
        if (tipo == "MO" && _p.Celulas.TryGetValue("H" + r, out var hs) && Numero(hs) is { } hd) h = hd;
        // a linha entrou pela quantidade digitada: sem a medida da planilha, vale o peso digitado (ou 1 un.)
        if (h is null && g > 0) h = N("E" + r) ?? (tipo == "PC" ? 1 : null);
        var l = CustoPorPeca(r, h, k, material);
        var m = r == 72 ? 0 : l * g;   // M72 = IFS(L5=0,0,…): L5 está vazia, a planilha zera o revestimento do rotor
        _linhas[r] = new Linha(r, _bloco, item, desc, tipo, g, h, material, recurso, k, kTexto, l, m, d, e, fcol, como);
    }

    /// <summary>A coluna L da planilha: K×H, com as exceções de cada linha.</summary>
    private double CustoPorPeca(int r, double? h, double? k, string material)
    {
        if (h is not { } hh || k is not { } kk) return 0;
        if (Preenchida(r)) return kk * hh;   // preenchida pela pessoa: entra mesmo com o escopo excluso
        var semMat = material.Trim() == "-";
        switch (r)
        {
            case >= 62 and <= 65:
                if (hh == 0 || semMat || EscEh("G23", Excluso)) return 0;
                return kk * hh;
            case 66:
                if (semMat || EscEh("G23", Excluso)) return 0;
                return kk * hh * 1.48 * (material.Contains("INOX", StringComparison.OrdinalIgnoreCase) ? 1.1 : 1);
            case >= 67 and <= 70:
                return semMat || EscEh("G24", Excluso) ? 0 : kk * hh;
            case 72:
                return semMat || EscEh("G25", Excluso) ? 0 : kk * hh;
            case 73:
                return EscEh("G23", Excluso) ? 0 : kk * hh;
            case 111 or 112:
                return EscEh("G23", Excluso) ? 0 : kk * hh;   // a planilha zera as horas da parte estática sem o rotor
            default:
                return kk * hh;
        }
    }

    /// <summary>E/(G/qtd): o peso total da seleção dividido pelas peças de um ventilador.</summary>
    private double? PorPeca(int r, double g) => (g = Gq(r, g)) == 0 ? null : (N(("E" + r)) ?? 0) / (g / Math.Max(Q, 1));

    // linha MP+MO padrão da caldeiraria
    private void MpMo(int r, string item, string desc, double g, double? h, string? material = null)
    {
        var mat = material ?? S("I" + r);
        double? k = mat == "-" || mat.Length == 0 ? 0
            : N("P" + r) is { } p ? p
            : Mp(r, mat) is { } v ? v * Fator(mat) : null;
        Add(r, item, desc, "MP+MO", g, h, mat, "", k, k is null ? "não está na tabela" : "");
    }

    // linha MP padrão
    private void Mpl(int r, string item, string desc, double g, double? h, bool menosEhZero = true, string? material = null)
    {
        var mat = material ?? S("I" + r);
        double? k = N("P" + r) is { } p ? p : mat == "-" || mat.Length == 0 ? (menosEhZero ? 0 : null) : Mp(r, mat);
        Add(r, item, desc, "MP", g, h, mat, "", k);
    }

    // linha MO padrão (valor da hora da tabela)
    private void Mo(int r, string item, string desc, double g, double? h)
    {
        var rec = S("J" + r).Length > 0 ? S("J" + r) : "Fábrica";
        Add(r, item, desc, "MO", g, h, "MO_Howden", rec, Hora(r, rec));
    }

    // linha PC com valor fixo (K digitável)
    private void Pc(int r, string item, string desc, double g, double? h, double? k = null, string material = "")
    {
        var kk = k ?? N("K" + r) ?? 0;
        Add(r, item, desc, "PC", g, h, material.Length > 0 ? material : S("I" + r), "", kk);
    }

    private double Extra(int r) => N("G" + r) switch { null => 0, var x when S("G" + r) == "=ItemsQuantity" || S("G" + r).Equals("ItemsQuantity", StringComparison.OrdinalIgnoreCase) => Q, var x => x!.Value };
    private double GExtra(int r) { var s = S("G" + r); return s.Equals("ItemsQuantity", StringComparison.OrdinalIgnoreCase) || s == "=ItemsQuantity" ? Q : N0("G" + r); }

    // ---------------- rotor (modelo da tabela) ----------------

    private TabelasDaPlanilhaVentilador.Rotor? RotorDoModelo =>
        TabelasDaPlanilhaVentilador.Rotores.FirstOrDefault(r => Eq(r.Modelo, Modelo));

    private static double ProximaBitola(double v)
    {
        var mm = TabelasDaPlanilhaVentilador.Bitolas.Select(b => b.Mm).Take(23).ToArray();   // C632:C654
        var i = -1;
        for (var k = 0; k < mm.Length; k++) if (mm[k] <= v) i = k;
        return i >= 0 && i + 1 < mm.Length ? mm[i + 1] : double.NaN;
    }

    /// <summary>O anel de entrada do rotor Howden (linhas 365–371): Ø interno, espessura da chapa e peso bruto.</summary>
    private (double? DiamAnel, double? Chapa, double? PesoBruto, bool Esp2) Anel()
    {
        var m = RotorDoModelo;
        if (m is null) return (null, null, null, false);
        var d = DiametroRotor;
        double? c = m.CMm ?? (m.CCoef is { } cc ? cc * d + (m.CLimite is { } lim && m.CLimCoef is { } lc ? Math.Min(lc * d > lim ? lim : lc * d, lim) : 0) : null);
        if (m.CLimite is { } lim2 && m.CLimCoef is { } lc2 && m.CCoef is { } cc2) c = cc2 * d + (lc2 * d > lim2 ? lim2 : lc2 * d);
        var gI = m.GMm ?? (m.GCoef is { } gc ? gc * d : null);
        double? fEsp = m.FCoef is { } fc ? fc * d : null;
        if (c is null || gI is null || fEsp is null) return (gI, null, null, false);
        var h = gI.Value + fEsp.Value * 2;
        var n = gI <= 650 && c < 66 ? ProximaBitola(c.Value + 10) : ProximaBitola(fEsp.Value + 20);
        var j = (gI <= 650 && c < 66 ? n * Math.Pow(h + 20, 2) : (((gI.Value + h) / 2) * Math.PI + 1400) * n * (c.Value + 20)) * 7850e-9;
        return (gI, n, j, !(n < 50));
    }

    // ---------------- cálculo ----------------

    private Resultado Executar()
    {
        var q = Q;
        var arr = Arranjo;

        // linha 365–368: o modelo do rotor
        var rot = RotorDoModelo;
        var palhetas = rot?.Palhetas ?? 0;
        var cone = rot?.Cone ?? "";
        var inox = S("I62").Contains("INOX", StringComparison.OrdinalIgnoreCase) || S("I63").Contains("INOX", StringComparison.OrdinalIgnoreCase);
        var anel = Anel();
        _aux["Anel: Ø interno [mm]"] = anel.DiamAnel is { } da ? da.ToString("0.#", Br) : "—";
        _aux["Anel: chapa [mm]"] = anel.Chapa is { } ch && !double.IsNaN(ch) ? ch.ToString("0.##", Br) : "—";
        _aux["Anel: peso bruto [kg]"] = anel.PesoBruto is { } pb && !double.IsNaN(pb) ? pb.ToString("0.#", Br) : "—";
        _aux["Palhetas do rotor"] = palhetas.ToString(Br);

        // ======== Conjunto girante ========
        _bloco = "Conjunto girante";
        var rotorIn = EscEh("G23", Incluso);
        var howden = Eq(Familia, "Howden");
        {   // 62 anel de entrada
            var g = Gq(62, rotorIn && howden ? q * NE : 0);
            double? h = g == 0 ? 0 : !rotorIn ? null : inox && anel.Esp2 ? null : howden && rotorIn && anel.PesoBruto is { } p && !double.IsNaN(p) ? Math.Round(p, 0) : null;
            if (g > 0 && inox && anel.Esp2) _avisos.Add("Anel de entrada: rotor em inox com chapa acima de 2\" — CONSULTAR (como na planilha).");
            Mpl(62, "Rotor", "Anel de entrada [+]", g, h, menosEhZero: false);
        }
        {   // 63 palhetas
            var g = Gq(63, !rotorIn ? 0 : (Eq(Familia, "Howden") || Eq(Familia, "Solyvent")) ? q * palhetas * NE : q);
            double? h = g == 0 ? 0 : (N0("E63") / (g / Math.Max(q, 1))) * 1.3 * (inox ? 1.1 : 1);
            Mpl(63, "Rotor", "Palhetas", g, h, menosEhZero: false);
        }
        {   // 64 disco central / traseiro
            var g = Gq(64, rotorIn ? q : 0);
            double? h = g == 0 ? 0 : (N0("E64") / (g / Math.Max(q, 1))) * 1.35 * (inox ? 1.1 : 1);
            Mpl(64, "Rotor", "Disco central / traseiro", g, h, menosEhZero: false);
        }
        {   // 65 disco lateral
            var g = Gq(65, rotorIn ? q * NE : 0);
            var e = N0("E65");
            var f1 = g == 0 ? 0 : (Eq(Familia, "Howden") || Eq(Familia, "Solyvent") || Eq(Familia, "Bufalo")) ? 1.42 : 1.48;
            var f2 = g == 0 ? 0 : rot is null ? 0 : cone != "Reto" ? 0.06 : 0;
            var f3 = g == 0 ? 0 : inox ? 0.1 : 0;
            Mpl(65, "Rotor", "Disco lateral", g, f1 * e + f2 * e + f3 * e, menosEhZero: false);
        }
        {   // 66 cone de proteção do cubo
            var g = Gq(66, rotorIn && howden ? q * NE : 0);
            double? h = g > 0 ? (NE == 0 ? N0("E66") : N0("E66") / NE) : 0;
            Mpl(66, "Rotor", "Cone de proteção do cubo", g, h, menosEhZero: false);
        }
        var desg = Esc("G24");
        var desgIn = !Eq(desg, Excluso);
        {   // 67..70 proteções de desgaste
            var g67 = Gq(67, desgIn ? q * palhetas * NE : 0);
            Mpl(67, "Rotor", "Prot. desgaste [Palhetas]", g67, g67 > 0 ? (NE * palhetas == 0 ? N0("E67") / Math.Max(g67 / Math.Max(q, 1), 1) : Math.Round(N0("E67") / (NE * palhetas), 1)) : 0, menosEhZero: false);
            var g68 = Gq(68, desgIn ? q : 0);
            Mpl(68, "Rotor", "Prot. desgaste [Disco Cen./Tr.]", g68, g68 > 0 ? N0("E68") / Math.Max(q, 1) : 0, menosEhZero: false);
            var g69 = Gq(69, desgIn ? q * NE : 0);
            Mpl(69, "Rotor", "Prot. desgaste [Disco Lat.]", g69, g69 > 0 ? (NE == 0 ? N0("E69") : N0("E69") / NE) : 0, menosEhZero: false);
            var g70 = Gq(70, desgIn ? q * NE : 0);
            Mpl(70, "Rotor", "Prot. desgaste [Cone]", g70, g70 > 0 ? (NE == 0 ? N0("E70") : N0("E70") / NE) : 0, menosEhZero: false);
        }
        Pc(71, "Rotor", "Parafusos ch. Desgaste", Eq(desg, "Parafusada") ? q : 0, null);
        Pc(72, "Rotor", "Revestimento", EscEh("G25", Incluso) ? q : 0, null);
        Mo(73, "Rotor", "Horas manufatura rotor [+]", rotorIn ? q : 0, N("H73"));

        // 74–89: cubo e eixo (o cálculo conferido)
        if (_f.EixoCubo.TemAlgo || true)
        {
            var (ec, det) = CalculoEixoCubo.Calcular(_f);
            var mapa = new Dictionary<string, int>
            {
                ["desconto-rotor"] = 74, ["cubo"] = 76, ["flange-cubo"] = 77, ["horas-cubo"] = 78, ["eixo"] = 80, ["flange-eixo"] = 81,
                ["chaveta"] = 82, ["trepanagem"] = 83, ["transp-trepanagem"] = 84, ["horas-eixo"] = 85, ["ponteira-forjada"] = 86,
                ["ponteira"] = 88, ["horas-ponteiras"] = 89,
            };
            foreach (var l in ec)
                if (mapa.TryGetValue(l.Codigo, out var r))
                {
                    var item = l.Codigo == "desconto-rotor" ? "Rotor" : l.Categoria;
                    var h = l.Medida is { } m ? (double)m : (double?)null;
                    var g = (double)l.Qtd; var porPeca = (double)l.PorPeca; var tot = (double)l.Total;
                    var mudou = false;
                    if (l.Tipo == "MO" && r != 74 && _p.Celulas.TryGetValue("H" + r, out var hs) && Numero(hs) is { } hd) { h = hd; mudou = true; }
                    if (GDigitado(r) is { } gd) { g = gd; mudou = true; }
                    if (mudou) { porPeca = h is { } hh ? (double)l.Valor * hh : 0; tot = porPeca * g; }
                    var lin = new Linha(r, _bloco, item, l.Descricao, l.Tipo, g, h, l.Material, l.Tipo == "MO" ? "Fábrica" : "",
                        (double)l.Valor, "", porPeca, tot, "", "", "", l.Como);
                    _linhas[r] = lin;
                }
            _avisos.AddRange(det.Avisos);
        }
        // 90–95 extras do conjunto girante
        Mpl(90, "Rotor", "Extra1 MP ROTOR", GExtra(90), PorPeca(90, GExtra(90)), menosEhZero: false);
        Mpl(91, "Rotor", "Extra2 MP ROTOR", GExtra(91), PorPeca(91, GExtra(91)), menosEhZero: false);
        Mo(92, "Rotor", "Extra1 MO ROTOR", GExtra(92), PorPeca(92, GExtra(92)));
        Mo(93, "Rotor", "Extra2 MO ROTOR", GExtra(93), PorPeca(93, GExtra(93)));
        Mpl(94, "Rotor", "Extra1 MP EIXO", GExtra(94), PorPeca(94, GExtra(94)), menosEhZero: false);
        Mo(95, "Eixo", "Extra1 MO EIXO", GExtra(95), PorPeca(95, GExtra(95)));

        // ======== Parte estática ========
        _bloco = "Parte estática";
        var carc = Esc("G29");
        var g101 = Eq(carc, "Com Chapa Desgaste") || Eq(carc, "Sem Chapa Desgaste") ? q : 0;
        var g102 = !EscEh("G30", Excluso) ? q * NE : 0;
        var g103 = Eq(carc, "Com chapa desgaste") ? q : 0;
        var g105 = EscEh("G30", "Revestimento ArcSpray") ? q : 0;
        var g106 = Eq(carc, "Gás Tight") ? q : 0;
        var g107 = Eq(S("I29"), "Sim") ? q * NE : 0;
        var g108 = EscEh("G31", "Revestimento completo") ? q : 0;
        var g109 = EscEh("G31", "Somente grapas") ? q : 0;
        var e111 = N0("E111"); var e112 = N0("E112");
        var base33 = Esc("G33");
        var g114 = Eq(base33, "Cavalete metalico") ? q : 0;
        var g115 = Eq(base33, "Base comum mancais e motor") ? q : 0;
        var g116 = Eq(base33, "Pedestais indenpendentes mancais e motor") ? q : 0;
        var g118 = EscEh("G34", Incluso) ? q : 0;

        // o peso total MP+MO (C1083) entra no fator: as medidas (H) das linhas MP+MO primeiro
        // (o cavalete metálico vem da tabela pelo Ø do rotor, o motor e o mancal)
        var f114 = CavaletePeso();
        var e117 = BaseMotorPeso();

        Func<int, double, double?> hp = (r, g) => (g = Gq(r, g)) == 0 ? null : N0("E" + r) / (g / Math.Max(q, 1));
        var hMpMo = new Dictionary<int, double?>
        {
            [101] = hp(101, g101), [102] = hp(102, g102), [105] = hp(105, g105), [106] = hp(106, g106), [107] = hp(107, g107),
            [108] = hp(108, g108), [109] = hp(109, g109),
            [114] = g114 == 0 ? null : f114 / (g114 / Math.Max(q, 1)),
            [115] = hp(115, g115), [116] = hp(116, g116), [117] = g116 == 0 ? null : e117 / (g116 / Math.Max(q, 1)), [118] = hp(118, g118),
            [121] = hp(121, GExtra(121)),
        };
        // acessórios MP+MO (as medidas)
        var acc = Acessorios(q);
        foreach (var (r, h) in acc.HMpMo) hMpMo[r] = h;
        _pesoMpMo = hMpMo.Values.Where(v => v is not null).Sum(v => v!.Value) * q;
        _aux["Peso total MP+MO [kg]"] = _pesoMpMo.ToString("0.#", Br);

        MpMo(101, "Partes Estáticas", "Carcaça", g101, hMpMo[101]);
        MpMo(102, "Partes Estáticas", "Cone Aspirante", g102, hMpMo[102]);
        Mpl(103, "Partes Estáticas", "Ch Desgaste [Espiral]", g103, hp(103, g103));
        Mpl(104, "Partes Estáticas", "Ch Desgaste [Laterais]", g103, hp(104, g103));
        MpMo(105, "Partes Estáticas", "Cone Aspirante Arc Spray", g105, hMpMo[105]);
        MpMo(106, "Partes Estáticas", "Construção Gás Tight", g106, hMpMo[106]);
        MpMo(107, "Partes Estáticas", "Construção Anti Spark + cone", g107, hMpMo[107]);
        MpMoSemFator(108, "Partes Estáticas", "Revetimento acustico completo", g108, hMpMo[108]);
        MpMoSemFator(109, "Partes Estáticas", "Grapas", g109, hMpMo[109]);
        Mo(111, "Partes Estáticas", "Horas manufatura fabrica", e111 != 0 ? q : 0, hp(111, e111 != 0 ? q : 0));
        Mo(112, "Partes Estáticas", "Horas usinagem", e112 != 0 ? q : 0, hp(112, e112 != 0 ? q : 0));
        MpMo(114, "Partes Estáticas", "Cavalete Metalico", g114, hMpMo[114]);
        MpMo(115, "Partes Estáticas", "Base comum mancais e motor", g115, hMpMo[115]);
        MpMo(116, "Partes Estáticas", "Pedestais indenpendentes mancais e motor (Curto ou chapa base)", g116, hMpMo[116]);
        MpMo(117, "Partes Estáticas", "Base para motor [+]", g116, hMpMo[117]);
        MpMo(118, "Partes Estáticas", "Base única", g118, hMpMo[118]);
        Pc(119, "Partes Estáticas", "Extra1 PC", GExtra(119), hp(119, GExtra(119)));
        Mpl(120, "Partes Estáticas", "Extra1 MP", GExtra(120), hp(120, GExtra(120)), menosEhZero: false);
        MpMo(121, "Partes Estáticas", "Extra1 MP+MO", GExtra(121), hMpMo[121]);
        Mo(122, "Partes Estáticas", "Extra1 MO", GExtra(122), hp(122, GExtra(122)));
        _linhas[114] = _linhas[114] with { D = S("D114"), E = S("E114"), F = f114.ToString("0.#", Br) };
        _linhas[117] = _linhas[117] with { E = e117.ToString("0.#", Br) };

        // ======== Acessórios ========
        _bloco = "Acessórios";
        acc.Montar();

        // ======== Produtos comprados ========
        _bloco = "Produtos comprados";
        Comprados(q);

        // ======== Engenharia / inspeções ========
        _bloco = "Engenharias / inspeções";
        Engenharia(q, arr);

        // ======== Assessoria técnica ========
        _bloco = "Assessoria técnica";
        var atOn = !EscEh("L25", Excluso);
        var e274 = N("E274"); var e275 = N0("E275");
        Mo(274, "Assistencia", "Diarias técnico", atOn ? 1 : 0, (e274 ?? 0) * 8);
        Mo(275, "Assistencia", "Diarias mobilização / desmobilização", atOn ? 1 : 0, e275 * 8);
        var gViagem = atOn && e274 is not null ? 1 : 0;
        var dias = (e274 ?? 0) + e275;
        Pc(276, "Assistencia", "Transporte casa aeroporto", gViagem, gViagem == 0 ? null : 2);
        Pc(277, "Assistencia", "Transporte Aérea/Carro", gViagem, gViagem == 0 ? null : 1);
        PcDias(278, "Assistencia", "Transporte Local", gViagem, dias);
        PcDias(279, "Assistencia", "Alimentação", gViagem, dias);
        PcDias(280, "Assistencia", "Hotel (estadia)", gViagem, dias);
        Pc(281, "Assistencia", "Item Extra 1 Assistencia PC", GExtra(281), hp(281, GExtra(281)));
        Pc(282, "Assistencia", "Item Extra 2 Assistencia PC", GExtra(282), hp(282, GExtra(282)));
        Pc(283, "Assistencia", "Item Extra 3 Assistencia PC", GExtra(283), hp(283, GExtra(283)));

        // ======== Importados / back to back ========
        _bloco = "Produtos importados";
        Pc(288, "Produtos Importados", "Motor Eletrico", GExtra(288), hp(288, GExtra(288)));
        Pc(289, "Produtos Importados", "Atuador", GExtra(289), hp(289, GExtra(289)));
        Pc(290, "Produtos Importados", "Mancal de casquilho", GExtra(290), hp(290, GExtra(290)));
        Pc(291, "Produtos Importados", "Selo de vedação", GExtra(291), hp(291, GExtra(291)));
        Pc(292, "Produtos Importados", "Silenciador", GExtra(292), hp(292, GExtra(292)));
        _bloco = "Produtos back to back";
        Pc(298, "Produtos Back to Back", "Ex. motor elétrico", GExtra(298), hp(298, GExtra(298)));
        Pc(299, "Produtos Back to Back", "Ex. pás de ventiladores", GExtra(299), hp(299, GExtra(299)));

        // ======== totais e resumo (304–342) ========
        var linhas = _linhas.Values.OrderBy(l => l.Numero).ToList();
        foreach (var l in linhas.Where(l => l.G > 0 && l.M == 0 && Preenchida(l.Numero)))
            _avisos.Add($"{l.Descricao.Replace(" [+]", "")}: preenchida, mas sem custo — escolha o material ou o valor.");
        var total = linhas.Sum(l => l.M);
        var resumo = Resumo(linhas, q);
        var pesoMp = resumo.Where(r => r.Tipo is "MP" or "MP+MO").Sum(r => r.PesoUnitario);
        _p.FonteDosValores = _t?.Fonte ?? _p.FonteDosValores;
        return new Resultado(linhas, resumo, total, q > 0 ? total / q : 0, pesoMp, _avisos.Distinct().ToList(), _aux);
    }

    private void MpMoSemFator(int r, string item, string desc, double g, double? h)
    {
        var mat = S("I" + r);
        double? k = mat == "-" || mat.Length == 0 ? 0 : N("P" + r) is { } p ? p : Mp(r, mat);
        Add(r, item, desc, "MP+MO", g, h, mat, "", k);
    }

    private void PcDias(int r, string item, string desc, double g, double dias)
    {
        // M = L × G × E (E = dias de viagem: técnico + mobilização)
        g = Gq(r, g);
        var k = N("K" + r) ?? 0;
        var h = g == 0 ? (double?)null : 1;
        var lin = h is null ? 0 : k;
        _linhas[r] = new Linha(r, _bloco, item, desc, "PC", g, h, "", "", k, "", lin, lin * g * dias, "", dias.ToString("0.##", Br), "", "valor × dias de viagem");
    }

    // ---------------- cavalete e base do motor ----------------

    private double CavaletePeso()
    {
        var diam = Math.Max(700, Math.Floor(DiametroRotor / 100) * 100);
        var v = Tab("F114", t => t.Primeiro('G', ('D', diam), ('E', S("E114")), ('F', S("D114"))));
        return v ?? 0;
    }

    private double BaseMotorPeso()
    {
        var frame = S("C1021");
        var fr = TabelasDaPlanilhaVentilador.FramesMotor.FirstOrDefault(x => Eq(x.Frame, frame));
        double lat = N("D1020") ?? fr.Lateral, tras = N("E1020") ?? fr.Traseira, pe = N("F1020") ?? fr.LargPe;
        var d1022 = lat + 100; var f1022 = pe + 100; var g1022 = 2 * 25.4;
        var d1023 = lat + 200; var e1023 = tras + 200; var g1023 = 3.0 / 4 * 25.4;
        return (2 * d1022 * f1022 * g1022 * 7850e-9) + (d1023 * e1023 * g1023 * 7850e-9);
    }

    // ---------------- acessórios (126–170) ----------------

    private sealed class AcessoriosCalc
    {
        public Dictionary<int, double?> HMpMo = new();
        public Action Montar = () => { };
    }

    private double Bitola(string a)
    {
        // VLOOKUP(pol, B632:C654, 2) — aproximado: a última bitola com polegada <= valor
        var pol = N(a) ?? 0;
        double mm = TabelasDaPlanilhaVentilador.Bitolas[0].Mm;
        foreach (var b in TabelasDaPlanilhaVentilador.Bitolas.Take(23)) if (!double.IsNaN(b.Pol) && b.Pol <= pol) mm = b.Mm;
        return mm;
    }

    private static double C632 => TabelasDaPlanilhaVentilador.Bitolas[0].Mm;
    private static double C634 => TabelasDaPlanilhaVentilador.Bitolas[2].Mm;
    private static double C645 => TabelasDaPlanilhaVentilador.Bitolas[13].Mm;

    private double PesoTransicao(string tipo, int b)
    {
        // os blocos 794–899: cc (circular/circular), cr (circular/retangular), rr (retangular/retangular)
        double perdas = N0($"C{b + 13}"), esp = Bitola($"C{b + 12}");
        double area, comp;
        if (tipo == "cc")
        {
            double d1 = N0($"C{b + 2}"), d2 = N0($"C{b + 6}"), ang = N0($"C{b + 9}");
            comp = Math.Round(Math.Abs(d2 - d1) / Math.Tan(ang / 360 * 2 * Math.PI) / 2, 0);
            area = Math.Max(Math.PI * d1, Math.PI * d2) * comp / 1e6;
        }
        else if (tipo == "cr")
        {
            double a = N0($"C{b + 2}"), bb = N0($"E{b + 2}"), d = N0($"C{b + 6}"), ang = N0($"C{b + 9}");
            comp = Math.Round(Math.Abs(d - a) / Math.Tan(ang / 360 * 2 * Math.PI) / 2, 0);
            area = Math.Max((bb + a) * 2, Math.PI * d) * comp / 1e6;
        }
        else
        {
            double a1 = N0($"C{b + 2}"), b1 = N0($"E{b + 2}"), a2 = N0($"C{b + 6}"), b2 = N0($"E{b + 6}"), ang = N0($"C{b + 9}");
            comp = Math.Round(Math.Max(Math.Abs(a2 - a1), Math.Abs(b2 - b1)) / Math.Tan(ang / 360 * 4 * Math.PI) / 2, 0);
            area = Math.Max((b1 + a1) * 2, (b2 + a2) * 2) * comp / 1e6;
        }
        var pesoRel = esp * 7850 / 1000;
        return area * (1 + perdas) * pesoRel;
    }

    private AcessoriosCalc Acessorios(int q)
    {
        var a = new AcessoriosCalc();
        Func<int, double, double?> hp = (r, g) => (g = Gq(r, g)) == 0 ? null : N0("E" + r) / (g / Math.Max(q, 1));
        var duplo = Entrada == "Duplo" ? 2 : 1;

        var chumbOn = EscEh("G35", Incluso) ? q : 0;
        var g132 = EscEh("G36", Incluso) ? q : 0;
        var g134 = EscEh("G38", Incluso) ? q : 0;
        var g135 = (EscEh("G41", Excluso) ? 0 : q) * (Arr37 ? 2 : 1);
        var g136 = (EscEh("G39", "Klingersil") ? q : 0) * (Arr37 ? 2 : 1);
        var g137 = (N("E136") is null ? 0 : EscEh("G39", "Klingersil") ? q : 0) * (Arr37 ? 2 : 1);
        var fe = Esc("G42"); var fs = Esc("G43");
        var g139 = (Eq(fe, "Circular") ? q : 0) * duplo;
        var g140 = Eq(fs, "Circular") ? q : 0;
        var g141 = (Eq(fe, "Retangular") ? q : 0) * duplo;
        var g142 = Eq(fs, "Retangular") ? q : 0;
        double? h139 = g139 == 0 ? null : (((N0("E139") + C645 / 2) * Math.PI) * C634 * C645) / 1e3 * (7.85 / 1000) * 2;
        double? h140 = g140 == 0 ? null : (((N0("E140") + C645 / 2) * Math.PI) * C634 * C645) / 1e3 * (7.85 / 1000) * 2;
        double? h141 = g141 == 0 ? null : N("D141") is { } d141 && N("F141") is { } f141 ? ((C645 * C634 * (2 * d141 + 2 * f141 + 4 * C645)) / 1e3) * (7.85 / 1000) * 2 : 0;
        double? h142 = g142 == 0 ? null : N("D142") is { } d142 && N("F142") is { } f142 ? ((C645 * C634 * (2 * d142 + 2 * f142 + 4 * C645)) / 1e3) * (7.85 / 1000) * 2 : 0;
        var part = Fluido == "Gás com particulado";
        var g143 = part && !Eq(fe, Excluso) && !Eq(fe, "Comprado") ? q : 0;
        var g144 = part && !Eq(fs, Excluso) && !Eq(fs, "Comprado") ? q : 0;
        double? Interno(double g, double? hC, double? hR, int rC, int rR) => g == 0 ? null
            : hC is null ? ((hR ?? 0) / C634 * C632 / 4 + ((2 * N0("D" + rR) + 2 * N0("F" + rR)) * C632 * 300)) / 1e3 * (7.85 / 1000)
            : hR is null ? (hC.Value / C634 * C632 / 4 + ((N0("E" + rC) + C645 / 2) * Math.PI) * C632 * 300) / 1e3 * (7.85 / 1000)
            : null;
        var h143 = Interno(g143, h139, h141, 139, 141);
        var h144 = Interno(g144, h140, h142, 140, 142);
        var g145 = EscEh("G44", Incluso) ? q : 0;
        var g146 = EscEh("G45", Incluso) ? q : 0;
        double? h145 = g145 == 0 ? null : h139 is null ? h141 / 2 : h141 is null ? h139 / 2 : null;
        double? h146 = g146 == 0 ? null : h140 is null ? h142 / 2 : h142 is null ? h140 / 2 : null;
        var te = Esc("G46"); var ts = Esc("G47");
        var g148 = Eq(te, "Circular/circular") ? q : 0; var g149 = Eq(te, "Circular/Retangular") ? q : 0; var g150 = Eq(te, "Retangular/Retangular") ? q : 0;
        var g151 = Eq(ts, "Circular/circular") ? q : 0; var g152 = Eq(ts, "Circular/Retangular") ? q : 0; var g153 = Eq(ts, "Retangular/Retangular") ? q : 0;
        // E das transições: o peso do bloco [+] (149 e 152 a planilha não liga — fica o digitado)
        double? eT(int r, double g, string tipo, int bloco) => g == 0 ? null : bloco > 0 ? PesoTransicao(tipo, bloco) : N("E" + r);
        var e148 = eT(148, g148, "cc", 794); var e149 = eT(149, g149, "cr", 0); var e150 = eT(150, g150, "rr", 830);
        var e151 = eT(151, g151, "cc", 848); var e152 = eT(152, g152, "cr", 0); var e153 = eT(153, g153, "rr", 884);
        double? hT(double g, double? e) => g == 0 ? null : (e ?? 0) / (g / Math.Max(q, 1));
        var re = Esc("G48"); var rs = Esc("G49");
        var g155 = (Eq(re, "Radial") ? q : 0) * duplo; var g156 = Eq(rs, "Radial") ? q : 0;
        double? Reg(double g, int r) => g == 0 ? null : S("E" + r) == "-" ? 0
            : TabelasDaPlanilhaVentilador.RegistrosRadiais.Where(x => Eq(x.Modelo, S("D" + r)) && Math.Abs(x.Diametro - N0("E" + r)) < 1e-9).Select(x => (double?)x.Peso).FirstOrDefault() ?? double.NaN;
        var h155 = Reg(g155, 155); var h156 = Reg(g156, 156);
        var g158 = (Eq(re, "Veneziana") ? q : 0) * duplo; var g159 = Eq(rs, "Veneziana") ? q : 0;
        double? hV(int r, double g) => g == 0 ? null : S("E" + r).Length == 0 ? 0 : N0("E" + r) / (g / Math.Max(q, 1));
        var g160 = !EscEh("G50", Excluso) ? q : 0;
        var h160 = g160 == 0 ? (double?)null : PesoDifusor();
        var sil = Esc("L34");
        var g161 = Eq(sil, Excluso) || Eq(sil, "Cotado") ? 0 : q;
        var g162 = EscEh("L35", Excluso) ? 0 : q;
        var g163 = EscEh("L36", "Polias e correias com proteção") ? q : 0;
        var g164 = EscEh("G28", Incluso) ? q : 0;

        a.HMpMo = new()
        {
            [134] = g134 == 0 ? null : N0("E134") / (g134 / Math.Max(q, 1)), [135] = g135 == 0 ? null : N("E135"),
            [139] = h139, [140] = h140, [141] = h141, [142] = h142, [143] = h143, [144] = h144, [145] = h145, [146] = h146,
            [148] = hT(g148, e148), [149] = hT(g149, e149), [150] = hT(g150, e150), [151] = hT(g151, e151), [152] = hT(g152, e152), [153] = hT(g153, e153),
            [155] = h155 is { } x155 && !double.IsNaN(x155) ? x155 : null, [156] = h156 is { } x156 && !double.IsNaN(x156) ? x156 : null,
            [158] = hV(158, g158), [159] = hV(159, g159), [160] = h160, [161] = hV(161, g161), [162] = hV(162, g162), [163] = hV(163, g163), [164] = hV(164, g164),
            [165] = GExtra(165) == 0 ? null : N("E165"), [166] = GExtra(166) == 0 ? null : N("E166"),
            [167] = GExtra(167) == 0 ? null : N("E167"), [168] = GExtra(168) == 0 ? null : N("E168"),
        };
        a.Montar = () =>
        {
            Chumbador(128, "Chumbador carcaça [+]", chumbOn, hp(128, chumbOn), 751, "C753");
            Chumbador(129, "Chumbador cavalete/base [+]", chumbOn, hp(129, chumbOn), 755, "C757");
            Chumbador(130, "Chumbador motor [+]", chumbOn, hp(130, chumbOn), 759, "C761");
            {   // 132 tela de proteção
                var mat = S("I132");
                double? k = mat == "-" ? 0 : N("P132") ?? Mp(132, mat);
                Add(132, "Partes Estáticas", "Tela proteção", "PC", g132, g132 == 0 ? null : N0("E132") * 9.05 * 1.1, mat, "", k);
            }
            MpMo(134, "Partes Estáticas", "Proteção acoplamento", g134, a.HMpMo[134]);
            MpMo(135, "Partes Estáticas", "Proteção hélice dissipação", g135, a.HMpMo[135]);
            {   // 136 selo klingersil caldeiraria
                double? h = g136 == 0 ? null : N("E136");
                Add(136, "Partes Estáticas", "Selo kligersil - calderaria", "MP+MO", g136, h, S("I136"), "", h is { } hh && hh < 3 ? 150 : 50);
            }
            Pc(137, "Produtos Comprados", "Selo kligersil - produto comprado", g137, g137 == 0 ? null : 1);
            MpMo(139, "Partes Estáticas", "Estrutura flexível circular - entrada", g139, h139);
            MpMo(140, "Partes Estáticas", "Estrutura flexível circular - saída", g140, h140);
            MpMo(141, "Partes Estáticas", "Estrutura flexível ret. - entrada", g141, h141);
            MpMo(142, "Partes Estáticas", "Estrutura flexível ret. - saída", g142, h142);
            MpMo(143, "Partes Estáticas", "Interno flexivel - entrada", g143, h143);
            MpMo(144, "Partes Estáticas", "Interno flexivel - saída", g144, h144);
            MpMo(145, "Partes Estáticas", "Contra-flange - entrada", g145, h145);
            MpMo(146, "Partes Estáticas", "Contra-flange - saída", g146, h146);
            MpMo(148, "Partes Estáticas", "Transição circ./circ. - entrada [+]", g148, a.HMpMo[148]);
            MpMo(149, "Partes Estáticas", "Transição circ./ret. - entrada [+]", g149, a.HMpMo[149]);
            MpMo(150, "Partes Estáticas", "Transição ret./ret. - entrada [+]", g150, a.HMpMo[150]);
            MpMo(151, "Partes Estáticas", "Transição circ./circ. - saída [+]", g151, a.HMpMo[151]);
            MpMo(152, "Partes Estáticas", "Transição circ./ret. - saída [+]", g152, a.HMpMo[152]);
            MpMo(153, "Partes Estáticas", "Transição ret./ret. - saída [+]", g153, a.HMpMo[153]);
            foreach (var (r, e) in new[] { (148, e148), (149, e149), (150, e150), (151, e151), (152, e152), (153, e153) })
                if (e is { } ev) _linhas[r] = _linhas[r] with { E = ev.ToString("0.##", Br) };
            MpMo(155, "Partes Estáticas", "Registro Radial - entrada", g155, a.HMpMo[155]);
            MpMo(156, "Partes Estáticas", "Registro Radial - saída", g156, a.HMpMo[156]);
            if (h155 is { } n155 && double.IsNaN(n155)) _avisos.Add("Registro radial de entrada: modelo/diâmetro fora da tabela da planilha.");
            if (h156 is { } n156 && double.IsNaN(n156)) _avisos.Add("Registro radial de saída: modelo/diâmetro fora da tabela da planilha.");
            MpMo(158, "Partes Estáticas", "Registro Veneziana - entrada", g158, a.HMpMo[158]);
            MpMo(159, "Partes Estáticas", "Registro Veneziana - saída", g159, a.HMpMo[159]);
            MpMo(160, "Partes Estáticas", "Difusor / Pelicano [+]", g160, h160);
            MpMo(161, "Partes Estáticas", "Silenciador", g161, a.HMpMo[161]);
            MpMo(162, "Partes Estáticas", "Suporte Silenciador", g162, a.HMpMo[162]);
            MpMo(163, "Partes Estáticas", "Proteção polias / correia", g163, a.HMpMo[163]);
            MpMo(164, "Partes Estáticas", "Cavalete transporte do rotor [+]", g164, a.HMpMo[164]);
            MpMo(165, "Partes Estáticas", "Extra 1 MP+MO", GExtra(165), a.HMpMo[165]);
            MpMo(166, "Partes Estáticas", "Extra 2 MP+MO", GExtra(166), a.HMpMo[166]);
            MpMo(167, "Partes Estáticas", "Extra 3 MP+MO", GExtra(167), a.HMpMo[167]);
            MpMo(168, "Partes Estáticas", "Extra 4 MP+MO", GExtra(168), a.HMpMo[168]);
            Pc(169, "Partes Estáticas", "Extra 1 PC", GExtra(169), GExtra(169) == 0 ? null : N("E169"));
            Pc(170, "Partes Estáticas", "Extra 2 PC", GExtra(170), GExtra(170) == 0 ? null : N("E170"));
        };
        return a;
    }

    private void Chumbador(int r, string desc, double g, double? h, int bloco, string celMpMo)
    {
        var sel = S("I" + r);
        var tipo = sel == "-" || sel.Length == 0 ? "" : Tab($"C{bloco + 1}t", t => t.PrimeiroTexto('F', ('A', sel)) switch { "PC" => 1, "MP+MO" => 2, _ => (double?)null }) switch { 1 => "PC", 2 => "MP+MO", _ => "" };
        double k = tipo switch
        {
            "PC" => Tab($"K{r}", t => t.Primeiro('K', ('A', sel))) ?? 0,
            "MP+MO" => (Tab($"K{r}b", t => t.Primeiro('B', ('A', sel))) ?? 0) * (Tab($"K{r}m", t => t.Mp(S(celMpMo))) ?? 0),
            _ => 0,
        };
        Add(r, "Partes Estáticas", desc, tipo.Length > 0 ? tipo : "MP+MO", g, h, sel, "", k);
    }

    private double PesoDifusor()
    {
        var tipo = Esc("G50");
        double c938 = N0("D142"), e938 = N0("F142"), ratio = N("C939") ?? 1.9, ang = N("C940") ?? 8;
        var c942 = c938 * Math.Sqrt(ratio); var e942 = e938 * Math.Sqrt(ratio);
        var s = Math.Sin(ang * Math.PI / 180);
        var comp = Math.Max(((c942 - c938) / 2) / s, ((e942 - e938) / 2) / s);
        return Eq(tipo, "Pelicano") ? N("C945") ?? 75 : (c942 * comp * 2 + e942 * comp * 2) * Bitola("C944") * 7850e-9;
    }

    // ---------------- produtos comprados (174–237) ----------------

    private void Comprados(int q)
    {
        Func<int, double, double?> hp = (r, g) => (g = Gq(r, g)) == 0 ? null : N0("E" + r) / (g / Math.Max(q, 1));
        var arr37 = Arr37 ? 2 : 1;
        Pc(176, "Produtos Comprados", "Embalagem", q > 0 ? q : 0, hp(176, q > 0 ? q : 0));
        {   // 177 acoplamento: modelo pelo torque (C766) e Ø (C770:C771)
            var g = EscEh("G37", Incluso) ? q : 0;
            var marca = S("I177");
            var (modelo, valor) = Acoplamento(marca);
            Add(177, "Produtos Comprados", "Acoplamento [+]", "PC", g, g == 0 ? null : 1, marca, modelo, valor, valor is null ? "cotar" : "");
        }
        Pc(178, "Produtos Comprados", "Acoplamento especial", EscEh("G37", "Especial") ? q : 0, hp(178, EscEh("G37", "Especial") ? q : 0));
        var pintOn = EscEh("G32", Incluso);
        var g180 = pintOn && !EscEh("G23", Excluso) ? q : 0;
        var g181 = pintOn && !EscEh("G29", Excluso) ? q : 0;
        Pc(180, "Produtos Comprados", "Pintura parte girante", g180, hp(180, g180));
        Pc(181, "Produtos Comprados", "Pintura parte estática", g181, hp(181, g181));
        {   // 183 selo de vedação (tabela SELO por tipo, material e Ø)
            var tipo = Esc("G39");
            var g = Eq(tipo, Excluso) || Eq(tipo, "Klingersil") || Eq(tipo, "Especial") ? 0 : q;
            double? h = g == 0 ? null : arr37;
            var mat = g == 0 ? "-" : tipo.ToUpperInvariant();
            var k = g == 0 ? 0 : Tab("K183", t => t.Primeiro('K', ('B', mat), ('C', S("F183")), ('D', N0("D183"))));
            Add(183, "Produtos Comprados", "Selo de vedação", "PC", g, h, mat, "", k ?? 0, k is null ? "não está na tabela" : "", S("D183"), S("E183"), S("F183"));
        }
        {
            var g = EscEh("G39", "Especial") ? q : 0;
            Pc(184, "Produtos Comprados", "Selo de vedação comprado", g, g == 0 ? null : arr37);
        }
        Pc(185, "Produtos Comprados", "Amortecedores de vibração", EscEh("G40", Excluso) ? 0 : q, hp(185, EscEh("G40", Excluso) ? 0 : q));
        {   // 186 hélice de dissipação
            var g = EscEh("G41", Excluso) ? 0 : q;
            var e = (Arr37 ? 2 : g == 0 ? 0 : 1) * (Temperatura >= 340 ? 2 : 1);
            double? h = g == 0 ? null : e / (g / Math.Max(q, 1));
            var diam = N0("C789");
            double? k = g == 0 ? 0 : Tab("K186", t =>
            {
                var furoMin = t.Primeiro('E', ('A', "HELICE_DISSIPACAO"), ('C', diam));
                var furoMax = t.Primeiro('F', ('A', "HELICE_DISSIPACAO"), ('C', diam));
                return furoMin is null ? null : t.Primeiro('K', ('A', "HELICE_DISSIPACAO"), ('C', diam), ('E', furoMin.Value), ('F', furoMax ?? 0));
            });
            Add(186, "Produtos Comprados", "Helice de dissipação", "PC", g, h, g == 0 ? "" : "HELICE_DISSIPACAO", g == 0 ? "" : diam.ToString(Br), k, "", "", e.ToString(Br));
        }
        {   // 187/188 material do flexível (m²)
            var fe = Esc("G42"); var fs = Esc("G43");
            var duplo = Entrada == "Duplo" ? 2 : 1;
            var g187 = (Eq(fe, Excluso) || Eq(fe, "Comprado") ? 0 : q) * duplo;
            var g188 = Eq(fs, Excluso) || Eq(fs, "Comprado") ? 0 : q;
            double? m2(double g, int rC, int rR) => g == 0 ? null
                : H(rC) is null ? ((N0("D" + rR) * 2 + N0("F" + rR) * 2 + 100) * 300) / 1e6
                : H(rR) is null ? ((N0("E" + rC) * Math.PI + 100) * 300) / 1e6 : null;
            double? kf(int r, double g) => g == 0 ? 0 : S("I" + r) == "-" ? 0 : Tab("K" + r, t => t.Primeiro('K', ('A', S("I" + r))));
            Add(187, "Produtos Comprados", "Mat. Flexível entrada", "PC", g187, m2(g187, 139, 141), S("I187"), "", kf(187, g187));
            Add(188, "Produtos Comprados", "Mat. Flexível saída", "PC", g188, m2(g188, 140, 142), S("I188"), "", kf(188, g188));
            Pc(189, "Produtos Comprados", "Flexivel comprado - entrada", Eq(fe, "Comprado") ? q : 0, hp(189, Eq(fe, "Comprado") ? q : 0));
            Pc(190, "Produtos Comprados", "Flexivel comprado - saída", Eq(fs, "Comprado") ? q : 0, hp(190, Eq(fs, "Comprado") ? q : 0));
        }
        {   // 192–194 atuadores
            var at = Esc("G51");
            var g = Eq(at, Excluso) || Eq(at, "Cotado") ? 0 : q;
            double? k = g == 0 ? 0 : Tab("K192", t =>
            {
                var cod = t.PrimeiroTexto('E', ('D', at), ('B', S("D192")), ('C', S("F192")), ('F', S("I192")));
                var v = cod is null ? null : t.Primeiro('K', ('D', at), ('E', cod));
                return v is { } x && Eq(S("D192"), "Atuador JCN") ? x * ((N("EURBRL") ?? 5.35) / 5.35) : v;
            });
            Add(192, "Produtos Comprados", "Atuador", "PC", g, g == 0 ? null : 1, S("I192"), "", k, k is null ? "não está na tabela" : "", S("D192"), "", S("F192"));
            Pc(193, "Produtos Comprados", "Atuador cotado", Eq(at, "Cotado") ? q : 0, Eq(at, "Cotado") ? 1 : null);
            Pc(194, "Produtos Comprados", "Atuador pneumático", EscEh("G52", Excluso) ? 0 : q, EscEh("G52", Excluso) ? null : 1);
        }
        {   // 196–201 mancal monobloco
            var g = EscEh("G53", Excluso) ? 0 : q;
            var d = N0("E196");
            var cx = S("I198");
            double? kRol = g == 0 ? 0 : Tab("K196", t => t.Primeiro('K', ('A', "ROLAMENTO"), ('C', d)));
            double? kBuc = g == 0 ? 0 : Tab("K197", t => t.Primeiro('K', ('A', "BUCHA"), ('C', d)));
            double? kCx = g == 0 ? 0 : Tab("K198", t => t.Primeiro('K', ('B', cx)));
            double? kMp = g == 0 ? 0 : Tab("K199", t => t.Primeiro('H', ('B', cx)));
            double? hMo = g == 0 ? null : Tab("H200", t => t.Primeiro('C', ('B', cx)));
            double? hEng = g == 0 ? null : Tab("H201", t => t.Primeiro('D', ('B', cx)));
            Add(196, "Produtos Comprados", "Mancal monobloco - Rolamento", "PC", g, g == 0 ? null : 2, g == 0 ? "" : _t?.PrimeiroTexto('B', ('A', "ROLAMENTO"), ('C', d)) ?? "", "", kRol, "", "", S("E196"));
            Add(197, "Produtos Comprados", "Mancal monobloco - Bucha fixação", "PC", g, g == 0 ? null : 2, g == 0 ? "" : _t?.PrimeiroTexto('B', ('A', "BUCHA"), ('C', d)) ?? "", "", kBuc);
            Add(198, "Produtos Comprados", "Mancal monobloco - Produtos comprados", "PC", g, g == 0 ? null : 1, cx, "", kCx);
            Add(199, "Produtos Comprados", "Mancal monobloco - Materia prima", "MP", g, g == 0 ? null : 0, "", "", kMp);
            Add(200, "Partes Estáticas", "Mancal monobloco - MO fabrica", "MO", g, hMo, "MO_Howden", "Fábrica", Hora(200, "Fábrica"));
            Add(201, "Engenharia / Inspeções e Testes", "Mancal monobloco - MO engenharia", "MO", g, hEng, "MO_Howden", "Engenharia", Hora(201, "Engenharia"));
        }
        {   // 203–206 mancal de rolamento
            var m = Esc("G54");
            var g = Eq(m, Excluso) || Eq(m, "Casquilho") || Eq(m, "Cotado") ? 0 : q;
            var tipo = Eq(m, "Graxa (SNH)") ? "SNH" : Eq(m, "Óleo (SOFN)") ? "SOFN" : "";
            var d = N0("E203");
            var cod = g == 0 ? "" : _t?.PrimeiroTexto('F', ('E', d), ('A', tipo)) ?? "";
            double? k203 = g == 0 ? 0 : Tab("K203", t => t.PrimeiroTexto('F', ('E', d), ('A', tipo)) is { } c ? t.Primeiro('K', ('F', c)) : null);
            Add(203, "Produtos Comprados", "Mancal de rolamento", "PC", g, g == 0 ? null : 2, tipo, cod, k203, k203 is null ? "não está na tabela" : "", "", S("E203"));
            double? k204 = g == 0 ? 0 : Tab("K204", t => t.Primeiro('K', ('A', "ROLAMENTO"), ('C', d)));
            double? k205 = g == 0 ? 0 : Tab("K205", t => t.Primeiro('K', ('A', "BUCHA"), ('C', d)));
            Add(204, "Produtos Comprados", "Mancal de rolamento - Rolamento", "PC", g, g == 0 ? null : 2, g == 0 ? "" : _t?.PrimeiroTexto('B', ('A', "ROLAMENTO"), ('C', d)) ?? "", "", k204);
            Add(205, "Produtos Comprados", "Mancal de rolamento - Bucha fixação", "PC", g, g == 0 ? null : 2, g == 0 ? "" : _t?.PrimeiroTexto('B', ('A', "BUCHA"), ('C', d)) ?? "", "", k205);
            var g206 = Eq(m, "Casquilho") || Eq(m, "Cotado") ? q : 0;
            Pc(206, "Produtos Comprados", "Mancal de casquilho / cotado", g206, g206 == 0 ? null : 2);
        }
        {   // 208 royalties do silenciador (pelo peso do silenciador)
            var sil = Esc("L34");
            var g = Eq(sil, Excluso) || Eq(sil, "Cotado") ? 0 : q;
            var e = N0("E161");
            var refs = new[] { ("Silenciador_100", 0.0), ("Silenciador_100", 100.0), ("Silenciador_500", 500.0), ("Silenciador_2500", 2500.0), ("Silenciador_1000000", 1000000.0) };
            var id = refs.Where(x => x.Item2 <= e).Select(x => x.Item1).LastOrDefault() ?? "Silenciador_100";
            double? k = Tab("K208", t => t.Primeiro('K', ('A', id)));
            Add(208, "Produtos Comprados", "Silenciador - royalties", "PC", g, g == 0 ? null : e / (g / Math.Max(q, 1)), id, "", k, "", "", e.ToString(Br));
        }
        Pc(210, "Produtos Comprados", "Silenciador cotado", EscEh("L34", "Cotado") ? q : 0, hp(210, EscEh("L34", "Cotado") ? q : 0));
        {
            var g = EscEh("G55", Excluso) ? 0 : q;
            var arr = Arranjo;
            double? k = g == 0 ? 0 : Tab("K211", t => t.Primeiro('K', ('A', "PLACA_IDENTIFICACAO"), ('B', "Ventilador Centrífugo"), ('C', arr), ('D', 1)));
            Add(211, "Produtos Comprados", "Placa de identificação", "PC", g, hp(211, g), "", "", k ?? 0);
        }
        Pc(212, "Produtos Comprados", "Motor Eletrico [+]", EscEh("L29", Excluso) ? 0 : q, hp(212, EscEh("L29", Excluso) ? 0 : q));
        Pc(213, "Produtos Comprados", "Sensor de vibração motor (1 por rol.)", EscEh("L30", Excluso) ? 0 : q, EscEh("L30", Excluso) ? null : 2);
        Pc(214, "Produtos Comprados", "Inversor de frequência", EscEh("L31", Excluso) ? 0 : q, hp(214, EscEh("L31", Excluso) ? 0 : q));
        Pc(215, "Produtos Comprados", "Partidor", EscEh("L32", Excluso) ? 0 : q, hp(215, EscEh("L32", Excluso) ? 0 : q));
        double? sens(string esc) => EscEh(esc, Excluso) ? null : EscEh(esc, "3 por rolamento") ? 6 : EscEh(esc, "2 por rolamento") ? 4 : 2;
        Pc(216, "Produtos Comprados", "Sensor de velocidade", EscEh("L26", Excluso) ? 0 : q, EscEh("L26", Excluso) ? null : EscEh("L26", "2 por rolamento") ? 4 : 2);
        Pc(217, "Produtos Comprados", "Sensor de temperatura", EscEh("L27", Excluso) ? 0 : q, sens("L27"));
        Pc(218, "Produtos Comprados", "Sensor de vibração", EscEh("L28", Excluso) ? 0 : q, sens("L28"));
        {
            var soma = (H(216) ?? 0) + (H(217) ?? 0) + (H(218) ?? 0);
            var g = EscEh("L26", Excluso) && EscEh("L27", Excluso) && EscEh("L28", Excluso) ? 0 : q;
            Pc(219, "Produtos Comprados", "Furos para sensores", g, soma == 0 ? null : soma, 86.6 * 0.7875);
        }
        Pc(220, "Produtos Comprados", "Painel eletrico", EscEh("L33", Excluso) ? 0 : q, EscEh("L33", Excluso) ? null : 1);
        Pc(221, "Produtos Comprados", "Freio de manutenção", EscEh("L38", Excluso) ? 0 : q, EscEh("L38", Excluso) ? null : 1);
        Pc(222, "Produtos Comprados", "Unidade de lubrificação forçada", EscEh("L37", Excluso) ? 0 : q, EscEh("L37", Excluso) ? null : 1);
        Pc(223, "Produtos Comprados", "Polias movida / motora", EscEh("L36", Excluso) ? 0 : q, EscEh("L36", Excluso) ? null : 1);
        Pc(224, "Produtos Comprados", "Correias", EscEh("L36", "Polias e Correias com Proteção") ? q : 0, EscEh("L36", "Polias e Correias com Proteção") ? 1 : null);
        Pc(225, "Produtos Comprados", "Frete", EscEh("L43", Excluso) ? 0 : q, EscEh("L43", Excluso) ? null : 1);
        Pc(226, "Produtos Comprados", "Custo JR se for exportacao", EscEh("L44", "Não") ? 0 : 1, EscEh("L44", "Não") ? null : 1);
        {   // 227 outros parafusos: 1% da caldeiraria (L101:L173)
            var soma = _linhas.Values.Where(l => l.Numero is >= 101 and <= 173).Sum(l => l.L);
            var g = soma > 0.1 ? q : 0;
            Pc(227, "Produtos Comprados", "Outros parafusos / vedações e etc.", g, g == 0 ? null : 1, soma * 0.01);
        }
        for (var r = 228; r <= 237; r++) Pc(r, "Produtos Comprados", $"Extra {r - 227} PC", GExtra(r), hp(r, GExtra(r)));
    }

    /// <summary>O acoplamento da marca: o menor modelo que aguenta o torque (C766) e os Ø (C770:C771) — a linha 772+ da planilha.</summary>
    private (string Modelo, double? Valor) Acoplamento(string marca)
    {
        if (marca.Length == 0 || marca == "-") return ("", null);
        var torque = (N("C769") ?? 1.5) * (1000 * Potencia) / ((2 * Math.PI * Rotacao) / 60);
        var dvent = (Arr37 ? N0("E203") : (double)_f.EixoCubo.DiametroEixo) - 10;
        var dmot = N("C771") ?? 90;
        _aux["Acoplamento: torque [N.m]"] = double.IsFinite(torque) ? torque.ToString("0.#", Br) : "—";
        if (_t is null)
            return (_p.Celulas.GetValueOrDefault("J177", ""), _p.Valores.TryGetValue("K177", out var g) ? g : null);
        // as colunas da tabela para o acoplamento: B marca, C modelo, D Ø máx, E torque, F rotação máx
        var cand = _t.Onde(('A', "ACOPLAMENTO")).Where(l => Eq(l.Cond.ElementAtOrDefault(0) ?? "", marca))
            .Select(l => (Modelo: PrecosDaPlanilha.Cond(l, 1), Dmax: PrecosDaPlanilha.Valor(l, 'D') ?? 0, Torque: PrecosDaPlanilha.Valor(l, 'E') ?? 0, Rot: PrecosDaPlanilha.Valor(l, 'F') ?? 0, Pc: (double?)l.Pc))
            .Where(c => Math.Max(dvent, dmot) <= c.Dmax && torque <= c.Torque && Rotacao <= c.Rot)
            .OrderBy(c => c.Torque).ThenBy(c => c.Dmax).ToList();
        if (cand.Count == 0) { _p.Celulas["J177"] = "selecione outro"; _p.Valores.Remove("K177"); return ("selecione outro", null); }
        _p.Celulas["J177"] = cand[0].Modelo;
        if (cand[0].Pc is { } v) _p.Valores["K177"] = v;
        return (cand[0].Modelo, cand[0].Pc);
    }

    // ---------------- engenharia (241–268) e horas (951–1007) ----------------

    /// <summary>A coluna da tabela de horas (I..R) pela combinação de entrada, acionamento, caixa e arranjo (I943:Q943).</summary>
    private int ColunaHoras()
    {
        var s = Entrada == "Simples"; var d = Entrada == "Duplo";
        var ind = Acionamento == "Indireto"; var dir = Acionamento == "Direto";
        var sem = Caixa == "Sem Caixa"; var com = Caixa == "Com caixa";
        var a1 = Arranjo == "Arranjo 1"; var a48 = Arranjo is "Arranjo 4" or "Arranjo 8"; var a37 = Arr37;
        var cols = new[]
        {
            s && ind && sem && a1, s && dir && sem && a48, s && ind && com && a1, s && dir && com && a48,
            s && ind && com && a37, s && dir && com && a37, d && ind && sem && a37, d && ind && com && a37, d && dir && com && a37,
        };
        return Array.IndexOf(cols, true);
    }

    public double HorasDeEngenharia()
    {
        var col = ColunaHoras();
        var fam = FamiliasSemHoras.Contains(Familia, StringComparer.OrdinalIgnoreCase);
        var mvc = Eq(Modelo, "MVC");
        double? Valor(int r, string nome, double?[] horas)
        {
            if (col < 0) return null;   // #N/A da planilha
            double? v = horas[col];
            switch (r)
            {
                case 955 or 956: return mvc ? 1 : fam ? 0 : v;
                case 957 or 970 or 973 or 1001 or 1005: return fam ? 0 : v;
                case 968:
                    var b = mvc ? 1 : fam ? 0 : v;
                    var semDesg = EscEh("G24", Excluso);
                    var f1 = !semDesg ? 1 : Eq(Familia, "Solyvent") ? 0.5 : 1;
                    var f2 = !semDesg ? 1 : Modelo is "L2N" or "L3N" or "L4N" or "L5N" ? 0 : 1;
                    return b * f1 * f2;
                case 971: return mvc ? 0 : v;
                case 975: return 4;
                case 998: return fam ? 2 : v;
                default: return v;
            }
        }
        bool Marcado(int r) => r switch
        {
            956 => S("D955").Length > 0,
            978 => Acionamento == "Indireto",
            989 => G(186) > 0,
            996 => Acionamento == "Direto",
            975 => false,
            _ => S("D" + r).Length > 0 && S("D" + r) != "-",
        };
        double soma = 0; var na = false;
        var porLinha = new Dictionary<int, double>();
        foreach (var (r, nome, horas) in TabelasDaPlanilhaVentilador.HorasEngenharia)
        {
            if (r is 994 or 995 || !Marcado(r)) continue;
            var v = Valor(r, nome, horas);
            if (v is null) { na = true; continue; }
            porLinha[r] = v.Value; soma += v.Value;
        }
        if (na) return 0;   // C1007: ISNA(SUM(...)) → 0
        var baseLme = soma;
        if (Marcado(994)) soma += Math.Floor(baseLme * 0.02 * 10 + 1e-9) / 10;
        if (Marcado(995)) soma += fam ? 0 : Math.Floor(baseLme * 0.01 * 10 + 1e-9) / 10;
        return soma;
    }

    private void Engenharia(int q, string arr)
    {
        var teste = !EscEh("L39", Excluso);
        Mo(243, "Engenharia / Inspeções e Testes", "Documentação", GExtra(243), N0("E243"));
        var horas = HorasDeEngenharia();
        _aux["Horas de engenharia (tabela)"] = horas.ToString("0.#", Br);
        Mo(244, "Engenharia / Inspeções e Testes", "Engenharia [Desenhos / ETCs] [+]", EscEh("L23", Excluso) ? 0 : 1, N("E244") ?? horas);
        Mo(245, "Engenharia / Inspeções e Testes", "Engenharia [Outros]", GExtra(245), N0("E245"));
        Mo(246, "Engenharia / Inspeções e Testes", "Engenharia elétrica", EscEh("L24", Excluso) ? 0 : 1, N0("E246"));
        Mo(247, "Engenharia / Inspeções e Testes", "Contratos", GExtra(247), N0("E247"));
        Mo(249, "Engenharia / Inspeções e Testes", "Montagem Tubulação (Fabrica)", teste ? 1 : 0, N0("E249"));
        Mo(250, "Engenharia / Inspeções e Testes", "Desmontagem Tubulação (Fábrica)", teste ? 1 : 0, N0("E250"));
        Mo(251, "Engenharia / Inspeções e Testes", "Horas teste", teste ? 1 : 0, N0("E251"));
        Mo(252, "Engenharia / Inspeções e Testes", "Montagem e desmontagem ventilador", teste ? 1 : 0, N0("E252"));
        Mo(253, "Engenharia / Inspeções e Testes", "Detalhamento projeto teste arr. 7 ou 8", teste && arr is "Arranjo 7" or "Arranjo 8" ? 1 : 0, N0("E253"));
        Mo(254, "Engenharia / Inspeções e Testes", "Detalhamento projeto teste arr. 1 ou 3", teste && arr is "Arranjo 3" or "Arranjo 7" ? 1 : 0, N0("E254"));
        Mo(255, "Engenharia / Inspeções e Testes", "Medição e Relatorio (Engenharia)", teste ? 1 : 0, N0("E255"));
        Mo(256, "Engenharia / Inspeções e Testes", "Medição Ponto Adicional (Engenharia)", teste ? 1 : 0, N0("E256"));
        var ensaios = new (int R, string Nome)[]
        {
            (258, "Kick-of meeting [no cliente]"), (259, "Ensaio - liq. penetrante"), (260, "Ensaio - radiografia"), (261, "Ensaio - ultra som"),
            (262, "Ensaio - partículas magnéticas"), (263, "Ensaio - outras"), (264, "Ensaio ABENDI / ABRACO"), (265, "Inspeção - pintura"),
            (266, "Inspeção - dimensional"), (267, "Inspeção - visual solda"), (268, "Inspeção - outros"),
        };
        foreach (var (r, nome) in ensaios)
        {
            var g = r == 264 ? (EscEh("L41", Excluso) ? 0 : 1) : GExtra(r);
            Pc(r, "Produtos Comprados", nome, g, N0("E" + r));
        }
    }

    // ---------------- resumo (310–342) ----------------

    private static readonly (string Descricao, string Item, string Tipo)[] LinhasDoResumo =
    {
        ("MP - ROTOR", "Rotor", "MP"), ("MO - ROTOR", "Rotor", "MO"), ("PC - ROTOR", "Rotor", "PC"),
        ("MP - EIXO", "Eixo", "MP"), ("MO - EIXO", "Eixo", "MO"), ("PC - EIXO", "Eixo", "PC"),
        ("MP - Cubo", "Cubo", "MP"), ("MO - Cubo", "Cubo", "MO"), ("PC - Cubo", "Cubo", "PC"),
        ("MP - PARTES ESTÁTICAS", "Partes Estáticas", "MP"), ("MO - PARTES ESTÁTICAS", "Partes Estáticas", "MO"),
        ("MP+MO - PARTES ESTÁTICAS", "Partes Estáticas", "MP+MO"), ("PC - PARTES ESTÁTICAS", "Partes Estáticas", "PC"),
        ("PRODUTOS COMPRADOS", "Produtos Comprados", "PC"), ("PRODUTOS COMPRADOS", "Produtos Comprados", "MO"), ("PRODUTOS COMPRADOS", "Produtos Comprados", "MP"),
        ("PRODUTOS IMPORTADOS", "Produtos Importados", "*"), ("PRODUTOS BACK TO BACK", "Produtos Back to Back", "*"),
        ("ENGENHARIA / INSPEÇÕES", "Engenharia / Inspeções e Testes", "MO"), ("ENGENHARIA / INSPEÇÕES", "Engenharia / Inspeções e Testes", "MP+MO"),
        ("ENGENHARIA / INSPEÇÕES", "Engenharia / Inspeções e Testes", "PC"),
        ("ASSESSORIA TÉCNICA", "Assistencia", "PC"), ("ASSESSORIA TÉCNICA", "Assistencia", "MO"),
    };

    private static List<ResumoLinha> Resumo(List<Linha> linhas, int q)
    {
        var qq = Math.Max(q, 1);
        var r = new List<ResumoLinha>();
        foreach (var (desc, item, tipo) in LinhasDoResumo)
        {
            var sel = linhas.Where(l => Eq(l.Item, item) && (tipo == "*" || Eq(l.Tipo, tipo))).ToList();
            var total = sel.Sum(l => l.M);
            var peso = tipo is "MP" or "MP+MO" ? sel.Sum(l => (l.H ?? 0) * l.G) / qq : 0;
            r.Add(new ResumoLinha(desc, item, tipo, total / qq, peso, total));
        }
        return r;
    }
}
