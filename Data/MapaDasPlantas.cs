using System.Globalization;
using AfmHsa.Models;

namespace AfmHsa.Data;

/// <summary>
/// Onde fica cada planta, para o mapa de Clientes e Unidades. Pela ordem:
/// a posição marcada à mão no mapa; senão o endereço; senão a cidade; senão o
/// estado; senão o país. No Brasil, cidade e estado vêm da tabela do IBGE
/// (wwwroot/dados/municipios.csv) e o país de uma tabela daqui; o endereço (e,
/// fora do Brasil, a cidade e o estado) é procurado no mapa do OpenStreetMap
/// pelo navegador e a resposta fica guardada (entidade "geocodigos"), para
/// não procurar de novo. Só vão o endereço, a cidade, o estado e o país —
/// nunca o nome do cliente.
/// </summary>
public static class MapaDasPlantas
{
    public const string CaminhoDasCidades = "wwwroot/dados/municipios.csv";

    public const string Manual = "manual";
    public const string Endereco = "endereco";
    public const string Cidade = "cidade";
    public const string Estado = "estado";
    public const string Pais = "pais";

    /// <summary>A posição veio aproximada (centro do estado ou do país): pede ajuste.</summary>
    public static bool Aproximada(string origem) => origem is Estado or Pais;

    // ---- países: o centro de cada um (os mais comuns; os outros são procurados no mapa) ----

    private static readonly (string Nome, double Lat, double Lon, string[] Apelidos)[] Paises =
    {
        ("Brasil", -14.24, -51.93, new[] { "brazil", "br", "bra" }),
        ("Argentina", -38.42, -63.62, new[] { "ar", "arg" }),
        ("Chile", -35.68, -71.54, new[] { "cl", "chl" }),
        ("Peru", -9.19, -75.02, new[] { "pe", "per", "perú" }),
        ("Colômbia", 4.57, -74.30, new[] { "colombia", "co", "col" }),
        ("México", 23.63, -102.55, new[] { "mexico", "mx", "mex" }),
        ("Uruguai", -32.52, -55.77, new[] { "uruguay", "uy", "ury" }),
        ("Paraguai", -23.44, -58.44, new[] { "paraguay", "py", "pry" }),
        ("Bolívia", -16.29, -63.59, new[] { "bolivia", "bo", "bol" }),
        ("Equador", -1.83, -78.18, new[] { "ecuador", "ec", "ecu" }),
        ("Venezuela", 6.42, -66.59, new[] { "ve", "ven" }),
        ("Estados Unidos", 39.83, -98.58, new[] { "eua", "usa", "us", "united states", "estados unidos da america", "estados unidos de america" }),
        ("Canadá", 56.13, -106.35, new[] { "canada", "ca", "can" }),
        ("Portugal", 39.40, -8.22, new[] { "pt", "prt" }),
        ("Espanha", 40.46, -3.75, new[] { "spain", "españa", "espana", "es", "esp" }),
        ("Reino Unido", 54.70, -3.28, new[] { "united kingdom", "uk", "gb", "inglaterra", "england" }),
        ("Alemanha", 51.17, 10.45, new[] { "germany", "deutschland", "de", "deu" }),
        ("França", 46.23, 2.21, new[] { "france", "francia", "fr", "fra" }),
        ("Itália", 41.87, 12.57, new[] { "italy", "italia", "it", "ita" }),
        ("China", 35.86, 104.20, new[] { "cn", "chn" }),
        ("Índia", 20.59, 78.96, new[] { "india", "in", "ind" }),
        ("África do Sul", -30.56, 22.94, new[] { "south africa", "sudafrica", "za", "zaf" }),
        ("Austrália", -25.27, 133.78, new[] { "australia", "au", "aus" }),
        ("Angola", -11.20, 17.87, new[] { "ao", "ago" }),
        ("Moçambique", -18.67, 35.53, new[] { "mozambique", "mz", "moz" }),
    };

    private static readonly Lazy<Dictionary<string, (string Nome, double Lat, double Lon)>> _paises = new(() =>
    {
        var d = new Dictionary<string, (string, double, double)>();
        foreach (var (nome, lat, lon, apelidos) in Paises)
            foreach (var n in apelidos.Append(nome)) d[Textos.Simples(n)] = (nome, lat, lon);
        return d;
    });

    /// <summary>Vazio, "Brasil", "Brazil" ou "BR": a planta é do Brasil (cidade e UF pela tabela do IBGE).</summary>
    public static bool EhBrasil(string? pais) =>
        string.IsNullOrWhiteSpace(pais) || (_paises.Value.TryGetValue(Textos.Simples(pais), out var p) && p.Nome == "Brasil");

    /// <summary>O nome do país para mostrar e filtrar ("BR" → "Brasil"; vazio = Brasil).</summary>
    public static string RotuloDoPais(string? pais) => NomeDoPais(pais);

    /// <summary>O nome do país para procurar no mapa ("BR" → "Brasil").</summary>
    private static string NomeDoPais(string? pais) =>
        string.IsNullOrWhiteSpace(pais) ? "Brasil" : _paises.Value.TryGetValue(Textos.Simples(pais), out var p) ? p.Nome : pais.Trim();

    // ---- o que procurar no mapa (pelo navegador) ----

    /// <summary>Uma procura no mapa: a chave da resposta guardada e os textos a tentar, pela ordem.</summary>
    public sealed record Consulta(string Chave, string Nivel, IReadOnlyList<string> Textos);

    private static string Junta(params string?[] partes) =>
        string.Join(", ", partes.Select(x => (x ?? "").Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// As procuras da planta, pela ordem (endereço, cidade, estado, país). Só entram
    /// as que a tabela daqui não resolve: no Brasil, cidade e estado são da tabela do IBGE.
    /// </summary>
    public static List<Consulta> Consultas(ClientUnit u)
    {
        var l = new List<Consulta>();
        var pais = NomeDoPais(u.Pais);
        var brasil = EhBrasil(u.Pais);
        var cidade = (u.Cidade ?? "").Trim();
        var estado = (u.Estado ?? "").Trim();
        void Add(string nivel, params string[] textos)
        {
            var t = textos.Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (t.Count > 0) l.Add(new Consulta(nivel + "|" + Textos.Simples(t[0]), nivel, t));
        }
        var end = (u.Endereco ?? "").Trim();
        if (end.Length > 0)
            Add(Endereco, Junta(end, cidade, estado, pais), Junta(end, cidade, pais), Junta(end, pais));
        if (!brasil)
        {
            if (cidade.Length > 0) Add(Cidade, Junta(cidade, estado, pais), Junta(cidade, pais));
            if (estado.Length > 0) Add(Estado, Junta(estado, pais));
            if (!_paises.Value.ContainsKey(Textos.Simples(pais))) Add(Pais, pais);
        }
        return l;
    }

    private static readonly Lazy<(Dictionary<string, (double, double)> Cidades, Dictionary<string, List<(string Uf, double Lat, double Lon)>> PorNome, Dictionary<string, (double, double)> Estados)> _dados = new(Ler);

    private static (Dictionary<string, (double, double)>, Dictionary<string, List<(string, double, double)>>, Dictionary<string, (double, double)>) Ler()
    {
        var cidades = new Dictionary<string, (double, double)>();
        var porNome = new Dictionary<string, List<(string, double, double)>>();
        var estados = new Dictionary<string, (double, double)>();
        var caminho = Path.Combine(AppContext.BaseDirectory, CaminhoDasCidades);
        if (!File.Exists(caminho)) caminho = CaminhoDasCidades;
        if (!File.Exists(caminho)) return (cidades, porNome, estados);
        foreach (var linha in File.ReadLines(caminho))
        {
            if (linha.StartsWith('#')) continue;
            var p = linha.Split(';');
            if (p.Length < 4) continue;
            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)) continue;
            if (p[0] == "UF") { estados[p[1].ToUpperInvariant()] = (lat, lon); continue; }
            var nome = Textos.Simples(p[1]);
            cidades[$"{p[0].ToUpperInvariant()}|{nome}"] = (lat, lon);
            if (!porNome.TryGetValue(nome, out var l)) porNome[nome] = l = new();
            l.Add((p[0].ToUpperInvariant(), lat, lon));
        }
        return (cidades, porNome, estados);
    }

    /// <summary>"Itatiba - SP", "Itatiba/SP" e "Itatiba (SP)" → ("itatiba", "SP").</summary>
    private static (string Nome, string Uf) Separar(string? cidade, string? estado)
    {
        var c = (cidade ?? "").Trim();
        var uf = (estado ?? "").Trim().ToUpperInvariant();
        foreach (var sep in new[] { " - ", "/", " – ", "-" })
        {
            var i = c.LastIndexOf(sep, StringComparison.Ordinal);
            if (i > 0 && c[(i + sep.Length)..].Trim() is { Length: 2 } sigla && sigla.All(char.IsLetter))
            {
                if (uf.Length == 0) uf = sigla.ToUpperInvariant();
                c = c[..i].Trim();
                break;
            }
        }
        if (c.EndsWith(')') && c.LastIndexOf('(') is var a and > 0 && c[(a + 1)..^1].Trim() is { Length: 2 } s2)
        {
            if (uf.Length == 0) uf = s2.ToUpperInvariant();
            c = c[..a].Trim();
        }
        return (Textos.Simples(c), uf.Length == 2 ? uf : "");
    }

    private static readonly Lazy<Dictionary<string, List<string>>> _nomesPorUf = new(() =>
    {
        var d = new Dictionary<string, List<string>>();
        var caminho = Path.Combine(AppContext.BaseDirectory, CaminhoDasCidades);
        if (!File.Exists(caminho)) caminho = CaminhoDasCidades;
        if (!File.Exists(caminho)) return d;
        foreach (var linha in File.ReadLines(caminho))
        {
            if (linha.StartsWith('#')) continue;
            var p = linha.Split(';');
            if (p.Length < 4 || p[0] == "UF") continue;
            var uf = p[0].ToUpperInvariant();
            if (!d.TryGetValue(uf, out var l)) d[uf] = l = new();
            l.Add(p[1]);
        }
        foreach (var l in d.Values) l.Sort(StringComparer.CurrentCultureIgnoreCase);
        return d;
    });

    /// <summary>Os nomes dos municípios de uma UF (para sugerir na correção da cidade).</summary>
    public static IReadOnlyList<string> CidadesDa(string? uf) =>
        _nomesPorUf.Value.TryGetValue((uf ?? "").Trim().ToUpperInvariant(), out var l) ? l : Array.Empty<string>();

    public static IReadOnlyCollection<string> Ufs => _nomesPorUf.Value.Keys.OrderBy(k => k).ToList();

    /// <summary>A cidade está na base de municípios (o mapa acha a planta pela Cidade e UF).</summary>
    public static bool CidadeConhecida(string? cidade, string? uf)
    {
        var (cidades, _, _) = _dados.Value;
        var (nome, sigla) = Separar(cidade, uf);
        return nome.Length > 0 && sigla.Length > 0 && cidades.ContainsKey($"{sigla}|{nome}");
    }

    /// <summary>
    /// A posição da planta e de onde ela veio: marcada à mão; endereço; cidade;
    /// estado; país. <paramref name="achados"/> são as respostas do mapa já
    /// guardadas. null = nada encontrado (marque no mapa).
    /// </summary>
    public static (double Lat, double Lon, string Origem)? Localizar(ClientUnit u, IReadOnlyDictionary<string, PosicaoDaPlanta> manuais,
        IReadOnlyDictionary<string, Geocodigo>? achados = null)
    {
        if (manuais.TryGetValue(u.Id, out var m)) return (m.Lat, m.Lon, Manual);
        var doMapa = new Dictionary<string, (double, double)>();
        if (achados is not null)
            foreach (var c in Consultas(u))
                if (achados.TryGetValue(c.Chave, out var g) && g.Achou && !doMapa.ContainsKey(c.Nivel)) doMapa[c.Nivel] = (g.Lat, g.Lon);
        if (doMapa.TryGetValue(Endereco, out var pe)) return (pe.Item1, pe.Item2, Endereco);
        if (EhBrasil(u.Pais))
        {
            var (cidades, porNome, estados) = _dados.Value;
            var (nome, uf) = Separar(u.Cidade, u.Estado);
            if (nome.Length > 0)
            {
                if (uf.Length > 0 && cidades.TryGetValue($"{uf}|{nome}", out var c)) return (c.Item1, c.Item2, Cidade);
                // sem UF: só se o nome for de uma cidade só
                if (uf.Length == 0 && porNome.TryGetValue(nome, out var l) && l.Count == 1) return (l[0].Lat, l[0].Lon, Cidade);
            }
            if (uf.Length > 0 && estados.TryGetValue(uf, out var e)) return (e.Item1, e.Item2, Estado);
        }
        else
        {
            if (doMapa.TryGetValue(Cidade, out var pc)) return (pc.Item1, pc.Item2, Cidade);
            if (doMapa.TryGetValue(Estado, out var pu)) return (pu.Item1, pu.Item2, Estado);
        }
        if (_paises.Value.TryGetValue(Textos.Simples(NomeDoPais(u.Pais)), out var pp)) return (pp.Lat, pp.Lon, Pais);
        if (doMapa.TryGetValue(Pais, out var px)) return (px.Item1, px.Item2, Pais);
        return null;
    }

    private static int Ordem(string origem) => origem switch { Manual => 0, Endereco => 1, Cidade => 2, Estado => 3, Pais => 4, _ => 5 };

    /// <summary>
    /// As procuras que ainda podem melhorar a posição da planta (de um nível acima
    /// do que ela tem) e que ainda não foram feitas.
    /// </summary>
    public static IEnumerable<Consulta> Pendentes(ClientUnit u, IReadOnlyDictionary<string, PosicaoDaPlanta> manuais,
        IReadOnlyDictionary<string, Geocodigo> achados)
    {
        if (manuais.ContainsKey(u.Id)) yield break;
        var atual = Localizar(u, manuais, achados)?.Origem ?? "";
        foreach (var c in Consultas(u))
            if (Ordem(c.Nivel) < Ordem(atual) && !achados.ContainsKey(c.Chave)) yield return c;
    }
}

/// <summary>Uma resposta guardada da procura no mapa (Achou = false: procurado e não encontrado).</summary>
public sealed record Geocodigo(string Chave, bool Achou, double Lat, double Lon, string Texto, string Data);

/// <summary>As respostas da procura no mapa (entidade "geocodigos"), para não procurar o mesmo endereço de novo.</summary>
public sealed class GeocodigoRepository
{
    private const string Entidade = "geocodigos";
    private readonly ParquetStore _store;
    public GeocodigoRepository(ParquetStore store) => _store = store;

    public Dictionary<string, Geocodigo> Todos() => _store
        .ReadLatest(Entidade, "id, achou, lat, lon, texto, data", r => new Geocodigo(
            Fmt.S(r, 0), Fmt.S(r, 1) == "1",
            double.TryParse(Fmt.S(r, 2), NumberStyles.Float, CultureInfo.InvariantCulture, out var la) ? la : 0,
            double.TryParse(Fmt.S(r, 3), NumberStyles.Float, CultureInfo.InvariantCulture, out var lo) ? lo : 0,
            Fmt.S(r, 4), Fmt.S(r, 5)))
        .GroupBy(g => g.Chave).ToDictionary(g => g.Key, g => g.Last());

    public Geocodigo Gravar(string chave, double? lat, double? lon, string texto)
    {
        var g = new Geocodigo(chave, lat is not null && lon is not null, lat ?? 0, lon ?? 0, texto, DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        _store.WriteRow(Entidade, new KeyValuePair<string, object?>[]
        {
            new("id", chave), new("achou", g.Achou ? "1" : "0"),
            new("lat", Math.Round(g.Lat, 6).ToString(CultureInfo.InvariantCulture)), new("lon", Math.Round(g.Lon, 6).ToString(CultureInfo.InvariantCulture)),
            new("texto", texto), new("data", g.Data),
        });
        return g;
    }

    /// <summary>Esquece a resposta (o endereço mudou ou foi corrigido: procura de novo).</summary>
    public void Apagar(string chave) => _store.WriteRow(Entidade, new KeyValuePair<string, object?>[] { new("id", chave) }, deleted: true);
}

/// <summary>Uma posição marcada à mão no mapa.</summary>
public sealed record PosicaoDaPlanta(string Id, double Lat, double Lon, string Usuario, string Data);

/// <summary>
/// As posições marcadas à mão (entidade "posicoes_plantas"), à parte do
/// cadastro da planta: reimportar a base instalada não apaga o que foi ajustado.
/// </summary>
public sealed class PosicaoDaPlantaRepository
{
    private const string Entidade = "posicoes_plantas";
    private readonly ParquetStore _store;
    public PosicaoDaPlantaRepository(ParquetStore store) => _store = store;

    public Dictionary<string, PosicaoDaPlanta> Todas() => _store
        .ReadLatest(Entidade, "id, lat, lon, usuario, data", r => new PosicaoDaPlanta(
            Fmt.S(r, 0),
            double.TryParse(Fmt.S(r, 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var la) ? la : double.NaN,
            double.TryParse(Fmt.S(r, 2), NumberStyles.Float, CultureInfo.InvariantCulture, out var lo) ? lo : double.NaN,
            Fmt.S(r, 3), Fmt.S(r, 4)))
        .Where(p => !double.IsNaN(p.Lat) && !double.IsNaN(p.Lon))
        .GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.Last());

    public void Gravar(string id, double lat, double lon, string usuario) => _store.WriteRow(Entidade, new KeyValuePair<string, object?>[]
    {
        new("id", id), new("lat", Math.Round(lat, 6).ToString(CultureInfo.InvariantCulture)),
        new("lon", Math.Round(lon, 6).ToString(CultureInfo.InvariantCulture)), new("usuario", usuario),
        new("data", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
    });

    public void Apagar(string id) => _store.WriteRow(Entidade, new KeyValuePair<string, object?>[] { new("id", id) }, deleted: true);
}
