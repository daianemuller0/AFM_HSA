using System.Globalization;

namespace AfmHsa.Data;

/// <summary>
/// O cubo e o eixo da ficha do ventilador, como na planilha de custo
/// (aba "ITEM (1 Cent)", linhas 74–89 e o bloco EIXO, 660–748): a pessoa
/// escolhe o escopo (eixo comum, flangeado ou tubular; cubo soldado ou
/// flangeado) e dá as medidas; os pesos e as horas saem das fórmulas e das
/// tabelas da planilha. Os R$/kg e o valor da hora ficam gravados na ficha
/// (vêm da tabela de custos ao escolher o material ou em "atualizar valores").
/// </summary>
public sealed class EixoCubo
{
    public const string Excluso = "Excluso";
    public const string Eixo = "Eixo", EixoFlangeado = "Eixo Flangeado", EixoTubular = "Eixo Tubular";
    public const string CuboSoldado = "Cubo Soldado", CuboFlangeado = "Cubo Flangeado";

    /// <summary>As opções da planilha (G26 e G27).</summary>
    public static readonly string[] OpcoesEixo = { Excluso, Eixo, EixoFlangeado, EixoTubular };
    public static readonly string[] OpcoesCubo = { Excluso, CuboSoldado, CuboFlangeado };

    /// <summary>Escopo do eixo (G26).</summary>
    public string EscopoEixo { get; set; } = Excluso;
    /// <summary>Escopo do cubo (G27).</summary>
    public string EscopoCubo { get; set; } = Excluso;
    /// <summary>Ø do eixo [mm] (D80).</summary>
    public decimal DiametroEixo { get; set; }
    /// <summary>Comprimento do eixo [mm] (E80).</summary>
    public decimal ComprimentoEixo { get; set; }
    /// <summary>Espessura do flange do cubo [mm] (E77).</summary>
    public decimal EspFlangeCubo { get; set; } = 51m;
    /// <summary>Espessura do flange do eixo [mm] (E81).</summary>
    public decimal EspFlangeEixo { get; set; } = 75m;
    /// <summary>Eixo tubular: ponteira forjada no perfil? (D86) "Sim" = cotada; "Não" = usinada da barra.</summary>
    public string PonteiraForjada { get; set; } = "Não";
    /// <summary>Cotação da ponteira forjada, R$ por ponteira (K86).</summary>
    public decimal CotacaoPonteira { get; set; }
    /// <summary>O modelo do rotor na tabela da planilha (G11): dá o Ø interno do anel, base do Ø dos flanges.</summary>
    public string ModeloRotor { get; set; } = "";
    /// <summary>Ø interno do anel [mm] digitado (quando o modelo não está na tabela); null = o da tabela.</summary>
    public decimal? DiametroAnel { get; set; }

    // ---- materiais (como na planilha) e os valores gravados ----
    public string MaterialCubo { get; set; } = "ACO FOR. RED. SAE 8620 1\" a 4\"";
    public string MaterialFlangeCubo { get; set; } = "CHAPA ASTM-A-36 de 38,10 a 76,20mm";
    public string MaterialEixo { get; set; } = "ACO LAM. RED. SAE 1020/1045 até 1\" a 4\"";
    public string MaterialFlangeEixo { get; set; } = "CHAPA USI SAC 350 de 6,35mm";
    public string MaterialPonteira { get; set; } = "ACO LAM. RED. SAE 1020/1045 até 1\" a 4\"";
    public decimal ValorCubo { get; set; } = 13.3m;
    public decimal ValorFlangeCubo { get; set; } = 7.16m;
    public decimal ValorEixo { get; set; } = 8.482142857142856m;
    public decimal ValorFlangeEixo { get; set; } = 8.47m;
    public decimal ValorPonteira { get; set; } = 8.482142857142856m;
    /// <summary>Valor da hora da fábrica (MO_Howden, Fábrica, HSA).</summary>
    public decimal ValorHora { get; set; } = 300m;
    /// <summary>Normalização do eixo, R$/kg: até 10" e acima de 10" (NORMALIZAÇÃO, Cond_1 "&lt;10" / "&gt;10").</summary>
    public decimal NormalizacaoAte10 { get; set; } = 1.35m;
    public decimal NormalizacaoAcima10 { get; set; } = 2.1m;
    /// <summary>Alívio de tensões do eixo flangeado, R$/kg (ALÍVIO TENSÕES).</summary>
    public decimal AlivioTensoes { get; set; } = 0.78m;
    public decimal ValorTrepanagem { get; set; } = 30000m;
    public decimal ValorTransporteTrepanagem { get; set; } = 4000m;

    public bool TemAlgo => EscopoEixo != Excluso || EscopoCubo != Excluso;
}

public static class CalculoEixoCubo
{
    /// <summary>Uma linha calculada (como as linhas 74–89 da planilha).</summary>
    /// <param name="Medida">peso [kg], horas ou quantidade por peça; null = "-" na planilha</param>
    public sealed record Linha(string Codigo, string Categoria, string Descricao, string Tipo, decimal Qtd, decimal? Medida,
        string Unidade, string Material, decimal Valor, decimal PorPeca, decimal Total, string Como);

    /// <summary>As medidas intermediárias (para mostrar como o cálculo saiu).</summary>
    public sealed record Detalhe(decimal? DiametroAnel, string OrigemAnel, decimal DiamCubo, decimal CompCubo,
        decimal DiamFlangeCubo, decimal DiamFlangeEixo, decimal HorasEixoTabela, decimal HorasAdicFlange,
        decimal HorasTubo, decimal HorasEixo, decimal HorasCuboFlangeado, decimal DescontoRotor, decimal DiamPonteira,
        decimal CompPonteira, List<string> Avisos);

    private const decimal Aco = 7850m * 1e-9m;   // kg/mm³ (7850 kg/m³)
    private static decimal Pi => (decimal)Math.PI;

    /// <summary>O Ø do rotor da ficha (Dados técnicos), em mm.</summary>
    public static decimal? DiametroRotor(FichaVentilador f) =>
        decimal.TryParse(f.DiametroRotor.Trim().Replace(" ", ""), NumberStyles.Number, new CultureInfo("pt-BR"), out var d) && d > 0 ? d : null;

    public static TabelasDoEixo.ModeloRotor? Modelo(string? nome) =>
        string.IsNullOrWhiteSpace(nome) ? null
            : TabelasDoEixo.Modelos.FirstOrDefault(m => string.Equals(m.Modelo, nome.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>O modelo da tabela: o escolhido no bloco, senão o "Equipamento" da aba, se for um modelo da tabela.</summary>
    public static TabelasDoEixo.ModeloRotor? ModeloDa(FichaVentilador f) => Modelo(f.EixoCubo.ModeloRotor) ?? Modelo(f.Equipamento);

    /// <summary>Ø interno do anel do rotor (I365): o digitado; senão o do modelo (fixo ou × Ø do rotor).</summary>
    public static (decimal? Valor, string Origem) DiametroAnel(FichaVentilador f)
    {
        var e = f.EixoCubo;
        if (e.DiametroAnel is > 0) return (e.DiametroAnel, "digitado");
        var m = ModeloDa(f);
        if (m is null) return (null, "escolha o modelo do rotor (tabela da planilha) ou digite o Ø do anel");
        if (m.Mm is { } mm) return (mm, $"{m.Modelo}: fixo na tabela");
        var dr = DiametroRotor(f);
        if (m.Coef is { } k)
            return dr is { } d ? (k * d, $"{m.Modelo}: {k.ToString("0.####", Br)} × Ø rotor {d.ToString("0.##", Br)}")
                               : (null, $"{m.Modelo}: informe o Ø do rotor (Dados técnicos)");
        return (null, $"{m.Modelo}: sem o Ø do anel na tabela — digite");
    }

    private static readonly CultureInfo Br = new("pt-BR");

    // XLOOKUP da planilha em listas crescentes: modo 1 = exato ou o próximo maior; -1 = exato ou o próximo menor
    private static decimal ProximoMaior(decimal v, decimal[] lista, decimal seNao) { foreach (var x in lista) if (x >= v) return x; return seNao; }
    private static decimal ProximoMenor(decimal v, decimal[] lista, decimal seNao) { decimal? r = null; foreach (var x in lista) if (x <= v) r = x; return r ?? seNao; }
    private static decimal Celula(decimal?[][] t, decimal[] linhas, decimal[] colunas, decimal l, decimal c) =>
        t[Array.IndexOf(linhas, l)][Array.IndexOf(colunas, c)] ?? 0m;   // célula vazia = 0 (INDEX da planilha)

    private static decimal Cilindro(decimal d, decimal l) => 0.25m * Pi * d * d * l * Aco;

    public static (List<Linha> Linhas, Detalhe Detalhe) Calcular(FichaVentilador f)
    {
        var e = f.EixoCubo;
        decimal q = Math.Max(f.Quantidade, 1);
        var eixo = e.EscopoEixo; var cubo = e.EscopoCubo;
        bool eixoIn = eixo != EixoCubo.Excluso, cuboIn = cubo != EixoCubo.Excluso;
        bool flangeado = eixo == EixoCubo.EixoFlangeado, tubular = eixo == EixoCubo.EixoTubular;
        decimal d80 = e.DiametroEixo, e80 = e.ComprimentoEixo;
        var avisos = new List<string>();
        var (anel, origemAnel) = DiametroAnel(f);
        var i365 = anel ?? 0m;
        var r = new List<Linha>();

        // ---- cubo (76–78) ----
        decimal d76 = flangeado ? 0m : cuboIn ? d80 * 1.3m + 25m : 0m;
        decimal e76 = flangeado ? 0m : cuboIn ? d80 * 1.8m : 0m;
        decimal g76 = cuboIn ? q : 0m;
        decimal? h76 = cuboIn ? Cilindro(d76 + 25m, 1m) * (e76 + 25m) : null;
        Add(r, "cubo", "Cubo", "Cubo", "MP", g76, h76, "kg", e.MaterialCubo, e.ValorCubo,
            h76 is { } p76 && cuboIn ? e.ValorCubo * p76 : 0m,
            $"barra Ø {Mm(d76)} × {Mm(e76)} (Ø eixo × 1,3 + 25; Ø eixo × 1,8), + 25 mm de sobremetal");

        decimal d77 = flangeado ? 0m : cubo == EixoCubo.CuboFlangeado ? 0.7m * i365 : 0m;
        decimal g77 = cubo == EixoCubo.CuboFlangeado ? q : 0m;
        decimal? h77 = cubo == EixoCubo.CuboFlangeado ? Cilindro(d77, e.EspFlangeCubo) * 1.47m : null;
        Add(r, "flange-cubo", "Cubo", "Flange do cubo", "MP", g77, h77, "kg", e.MaterialFlangeCubo, e.ValorFlangeCubo,
            h77 is { } p77 && cuboIn ? e.ValorFlangeCubo * p77 : 0m,
            $"disco Ø {Mm(d77)} (0,7 × Ø anel) × esp. {Mm(e.EspFlangeCubo)}, × 1,47");

        // horas do eixo e do cubo flangeado (bloco EIXO)
        decimal c663 = cubo == EixoCubo.CuboFlangeado ? e.EspFlangeCubo : flangeado ? e.EspFlangeEixo : 0m;
        decimal c664 = ProximoMaior(d80 + 10m, TabelasDoEixo.HorasEixoDiametros, TabelasDoEixo.HorasEixoDiametros[0]);
        decimal c665 = ProximoMaior(e80, TabelasDoEixo.HorasEixoComprimentos, TabelasDoEixo.HorasEixoComprimentos[0]);
        decimal c667 = ProximoMaior(c663, TabelasDoEixo.CuboFlangeEspessuras, TabelasDoEixo.CuboFlangeEspessuras[0]);
        decimal c668 = Math.Round(i365 * 0.7m, 0, MidpointRounding.AwayFromZero);
        decimal c669 = ProximoMaior(Math.Max(d76, d80 * 1.3m + 25m), TabelasDoEixo.DescontoCuboDiametros, TabelasDoEixo.DescontoCuboDiametros[^1]);
        decimal c670 = Celula(TabelasDoEixo.HorasEixo, TabelasDoEixo.HorasEixoDiametros, TabelasDoEixo.HorasEixoComprimentos, c664, c665);
        decimal c671 = eixo == EixoCubo.Eixo ? 0m
            : TabelasDoEixo.AdicFlangeHoras[Array.IndexOf(TabelasDoEixo.AdicFlangeDiametros,
                ProximoMenor(c668, TabelasDoEixo.AdicFlangeDiametros, TabelasDoEixo.AdicFlangeDiametros[^1]))];
        var linhaCubo = ProximoMenor(c668, TabelasDoEixo.CuboFlangeDiametros, TabelasDoEixo.CuboFlangeDiametros[^1]);
        decimal c672 = Celula(TabelasDoEixo.HorasCuboFlangeado, TabelasDoEixo.CuboFlangeDiametros, TabelasDoEixo.CuboFlangeEspessuras, linhaCubo, c667);
        decimal c673 = 0m;
        if (tubular)
        {
            var lt = e80 * 0.55m;
            var i = Array.FindIndex(TabelasDoEixo.TuboComprimentos, x => x >= lt);
            if (i < 0) { i = TabelasDoEixo.TuboComprimentos.Length - 1; avisos.Add("Eixo tubular: o comprimento do tubo passa da tabela de calibração da planilha (usei a última faixa)."); }
            c673 = TabelasDoEixo.TuboHoras[i];
        }
        decimal c674 = eixo == EixoCubo.Eixo ? c670 : tubular ? Math.Truncate(c670 / 1.1m) + c671 + c673 : c670 + c671;
        decimal c675 = flangeado ? 0m : cubo == EixoCubo.CuboFlangeado ? c672 : 0m;
        decimal c679 = TabelasDoEixo.DescontoCuboHoras[Array.IndexOf(TabelasDoEixo.DescontoCuboDiametros, c669)];
        if (eixoIn && d80 > 0 && e80 > 0 && c670 == 0m) avisos.Add($"Horas do eixo: Ø {Mm(d80)} × {Mm(e80)} cai numa célula vazia da tabela da planilha (0 h) — confira as horas.");
        if (cubo == EixoCubo.CuboFlangeado && !flangeado && c672 == 0m) avisos.Add($"Horas do cubo flangeado: flange Ø {Mm(c668)} cai numa célula vazia da tabela da planilha (0 h) — confira.");

        decimal g78 = cubo == EixoCubo.CuboFlangeado ? q : 0m;
        Add(r, "horas-cubo", "Cubo", "Horas manufatura cubo flangeado", "MO", g78, c675, "h", "Fábrica", e.ValorHora,
            cuboIn ? e.ValorHora * c675 : 0m, $"tabela: flange Ø {Mm(linhaCubo)} × esp. {Mm(c667)}");

        // ---- eixo (80–89) ----
        decimal g80 = eixoIn ? q : 0m;
        decimal? h80 = g80 == 0m || d80 == 0m || e80 == 0m ? null
            : tubular ? Cilindro(d80 + 25m, e80 * 0.55m) : Cilindro(d80 + 25m, e80 + 25m);
        var inox = e.MaterialEixo.Contains("INOX", StringComparison.OrdinalIgnoreCase);
        var normalizacao = d80 >= 250m ? e.NormalizacaoAcima10 : e.NormalizacaoAte10;
        decimal l80 = h80 is not { } p80 || !eixoIn ? 0m : inox ? e.ValorEixo * p80 : e.ValorEixo * p80 + normalizacao * p80;
        Add(r, "eixo", "Eixo", "Eixo", "MP", g80, h80, "kg", e.MaterialEixo, e.ValorEixo, l80,
            (tubular ? $"tubo Ø {Mm(d80 + 25m)} × {Mm(e80 * 0.55m)} (55% do comprimento)" : $"barra Ø {Mm(d80 + 25m)} × {Mm(e80 + 25m)} (medidas + 25 mm)")
            + (inox ? "" : $" + normalização {Money(normalizacao)}/kg ({(d80 >= 250m ? "acima de 10\"" : "até 10\"")})"));

        bool comFlangeEixo = flangeado || tubular;
        decimal d81 = comFlangeEixo ? 0.7m * i365 : 0m;
        decimal g81 = comFlangeEixo ? q : 0m;
        decimal h81 = g81 != 0m ? Cilindro(d81, e.EspFlangeEixo) * 1.47m : 0m;
        Add(r, "flange-eixo", "Eixo", "Flange do eixo", "MP", g81, h81, "kg", e.MaterialFlangeEixo, e.ValorFlangeEixo,
            eixoIn ? e.ValorFlangeEixo * h81 + e.AlivioTensoes * h81 : 0m,
            $"disco Ø {Mm(d81)} (0,7 × Ø anel) × esp. {Mm(e.EspFlangeEixo)}, × 1,47 + alívio de tensões {Money(e.AlivioTensoes)}/kg");

        decimal g82 = l80 != 0m ? q : 0m;
        decimal h82 = (g82 == 0m ? 0m : 1m) + (g76 > 0m ? 1m : 0m);
        decimal k82 = Math.Min(l80 * 0.03m, 510m);
        Add(r, "chaveta", "Eixo", "Chaveta", "MP", g82, h82, "un.", "", k82, eixoIn ? k82 * h82 : 0m,
            "3% do eixo (máx. R$ 510) por chaveta; 1 no eixo + 1 se tem cubo");

        decimal gt = tubular ? q : 0m;
        Add(r, "trepanagem", "Produtos Comprados", "Trepanagem eixo tubular", "PC", gt, tubular ? 1m : null, "un.", "", e.ValorTrepanagem,
            tubular ? e.ValorTrepanagem : 0m, "eixo tubular");
        Add(r, "transp-trepanagem", "Produtos Comprados", "Transporte trepanagem", "PC", gt, tubular ? 1m : null, "un.", "", e.ValorTransporteTrepanagem,
            tubular ? e.ValorTransporteTrepanagem : 0m, "eixo tubular");

        decimal g85 = eixoIn ? q : 0m;
        decimal h85 = g85 == 0m ? 0m : c674;
        Add(r, "horas-eixo", "Eixo", "Horas manufatura eixo", "MO", g85, h85, "h", "Fábrica", e.ValorHora,
            eixoIn ? e.ValorHora * h85 : 0m,
            $"tabela: Ø {Mm(c664)} × L {Mm(c665)} = {Mm(c670)} h"
            + (tubular ? $" ÷ 1,1 (truncado) + flange {Mm(c671)} h + calibração do tubo {Mm(c673)} h" : flangeado ? $" + flange {Mm(c671)} h" : ""));

        bool forjada = string.Equals(e.PonteiraForjada, "Sim", StringComparison.OrdinalIgnoreCase);
        decimal g86 = tubular && forjada ? q * 2m : 0m;
        Add(r, "ponteira-forjada", "Eixo", "Ponteira forjada no perfil (cotada)", "MP", g86, g86 == 0m ? null : 1m, "un.", "", e.CotacaoPonteira,
            g86 == 0m || !eixoIn ? 0m : e.CotacaoPonteira, "2 por eixo tubular, valor cotado");

        decimal d88 = d80 - 50m, e88 = e80 * 0.45m / 2m + 400m;
        decimal g88 = tubular && !forjada ? q * 2m : 0m;
        decimal? h88 = g88 == 0m || d80 <= 0m || e80 <= 0m || d88 == 0m ? null : Cilindro(d88 + 25m, e88 + 25m);
        // A planilha soma C690 aqui (=IFS(…,C689,K88*H88,TRUE,K88*H88+C690)): a fórmula foi copiada da linha
        // do eixo e as referências desceram 6 linhas, caindo na tabela "Range" (C689 = 0, C690 = 900). Fica
        // igual à planilha (+ R$ 900 por ponteira) até a equipe confirmar.
        const decimal ExtraPlanilhaPonteira = 900m;
        decimal l88 = h88 is not { } p88 || !eixoIn ? 0m : e.ValorPonteira * p88 + ExtraPlanilhaPonteira;
        Add(r, "ponteira", "Eixo", "Ponteira", "MP", g88, h88, "kg", e.MaterialPonteira, e.ValorPonteira, l88,
            $"barra Ø {Mm(d88 + 25m)} × {Mm(e88 + 25m)} (Ø eixo − 50; 45% do eixo ÷ 2 + 400; + 25 mm) + R$ 900 da planilha (C690, a confirmar)");

        decimal c676 = ProximoMaior(d88 + 10m, TabelasDoEixo.PonteiraDiametros, TabelasDoEixo.PonteiraDiametros[0]);
        decimal c677 = ProximoMenor(e88, TabelasDoEixo.PonteiraComprimentos, TabelasDoEixo.PonteiraComprimentos[0]);
        decimal c678 = Celula(TabelasDoEixo.HorasPonteira, TabelasDoEixo.PonteiraDiametros, TabelasDoEixo.PonteiraComprimentos, c676, c677);
        decimal g89 = tubular ? q : 0m;
        decimal h89 = (g89 == 0m ? 0m : c678) * (forjada ? 1m : 1.3m);
        Add(r, "horas-ponteiras", "Eixo", "Horas manufatura ponteiras (par)", "MO", g89, h89, "h", "Fábrica", e.ValorHora,
            eixoIn ? e.ValorHora * h89 : 0m, $"tabela: Ø {Mm(c676)} × L {Mm(c677)} = {Mm(c678)} h{(forjada ? "" : " × 1,3 (usinada da barra)")}");

        // ---- desconto nas horas do rotor (74): cubo não soldado ----
        decimal g74 = cubo == EixoCubo.CuboFlangeado || flangeado || tubular ? 1m : 0m;
        decimal h74 = g74 != 0m ? c679 : 0m;
        var rotorEmUso = f.Linhas.Any(l => l.Secao == "mo" && l.Categoria == "Rotor" && l.Usar != "0" && l.Medida > 0m);
        decimal desconto = rotorEmUso ? h74 : 0m;
        Add(r, "desconto-rotor", "Rotor", "Redução de horas do rotor (cubo não soldado)", "MO", desconto != 0m ? q : 0m, -desconto, "h", "Fábrica", e.ValorHora,
            -e.ValorHora * desconto, rotorEmUso ? $"cubo Ø {Mm(c669)}: {Mm(c679)} h a menos na manufatura do rotor"
                : "só quando a manufatura do rotor está na ficha (horas do rotor em uso)");

        if ((d77 > 0 || d81 > 0 || cubo == EixoCubo.CuboFlangeado || comFlangeEixo) && anel is null)
            avisos.Add($"Flange: falta o Ø do anel do rotor ({origemAnel}).");
        if (eixoIn && (d80 == 0m || e80 == 0m)) avisos.Add("Eixo: informe o Ø e o comprimento.");
        if (flangeado && cuboIn)
            avisos.Add("Com eixo flangeado a planilha zera as medidas do cubo (o flange do eixo faz esse papel): o cubo fica só com o sobremetal de 25 mm. Normalmente o cubo fica \"Excluso\" neste caso.");

        return (r, new Detalhe(anel, origemAnel, d76, e76, d77, d81, c670, c671, c673, c674, c675, desconto, d88, e88, avisos));
    }

    private static void Add(List<Linha> r, string cod, string cat, string desc, string tipo, decimal qtd, decimal? medida, string un,
        string material, decimal valor, decimal porPeca, string como) =>
        r.Add(new Linha(cod, cat, desc, tipo, qtd, medida, un, material, valor, porPeca, porPeca * qtd, como));

    /// <summary>
    /// Os R$/kg dos materiais, o valor da hora da fábrica, a normalização e o alívio de tensões
    /// pela tabela de custos (como a planilha). Devolve quantos valores achou e quantos ficaram como estavam.
    /// </summary>
    public static (int Achados, int Fora) ValoresDaTabela(EixoCubo e, TabelaDeCustos t, string bu)
    {
        int achados = 0, fora = 0;
        void Por(decimal? v, Action<decimal> gravar) { if (v is decimal x) { gravar(x); achados++; } else fora++; }
        Por(t.Material(e.MaterialCubo), v => e.ValorCubo = v);
        Por(t.Material(e.MaterialFlangeCubo), v => e.ValorFlangeCubo = v);
        Por(t.Material(e.MaterialEixo), v => e.ValorEixo = v);
        Por(t.Material(e.MaterialFlangeEixo), v => e.ValorFlangeEixo = v);
        Por(t.Material(e.MaterialPonteira), v => e.ValorPonteira = v);
        Por(t.MaoDeObra("Fábrica", bu), v => e.ValorHora = v);
        Por(t.MaterialCom("NORMALIZAÇÃO", "<10"), v => e.NormalizacaoAte10 = v);
        Por(t.MaterialCom("NORMALIZAÇÃO", ">10"), v => e.NormalizacaoAcima10 = v);
        Por(t.Material("ALÍVIO TENSÕES"), v => e.AlivioTensoes = v);
        return (achados, fora);
    }

    /// <summary>O custo do cubo e do eixo no pedido (o que entra no total da aba).</summary>
    public static decimal Total(FichaVentilador f) => f.EixoCubo.TemAlgo ? Calcular(f).Linhas.Sum(l => l.Total) : 0m;

    private static string Mm(decimal v) => v.ToString("0.#", Br);
    private static string Money(decimal v) => "R$ " + v.ToString("0.00", Br);
}
