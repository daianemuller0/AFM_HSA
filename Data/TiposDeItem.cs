using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AfmHsa.Models;

namespace AfmHsa.Data;

/// <summary>
/// O que a proposta vai propor: itens importados ou itens nacionais e, dentro
/// de cada um, o tipo do item (compressor, pré-aquecedor, ventilador
/// centrífugo…). Cada tipo tem a sua NCM e o IPI dela, que viram a NCM
/// padrão dos itens da proposta. A lista começa com os tipos do sistema e
/// cada pessoa pode incluir tipos novos (o "+") e cadastrar a NCM de cada um;
/// o que é cadastrado vale para todos.
/// </summary>
public static class TiposDeItem
{
    public const string Importados = "importados";
    public const string Nacionais = "nacionais";
    public const string VentiladorCentrifugo = "Ventilador centrífugo";

    /// <param name="Origem"><see cref="Importados"/> ou <see cref="Nacionais"/>.</param>
    /// <param name="Ipi">A alíquota (0,0325 = 3,25%).</param>
    /// <param name="Descricao">O que a NCM cobre, como aparece na lista de NCM.</param>
    /// <param name="DoSistema">Já vem com o sistema (não sai da lista; a NCM pode ser trocada).</param>
    public sealed record Tipo(string Origem, string Nome, string Ncm, decimal Ipi, string Descricao, bool DoSistema = false)
    {
        public string Id => TiposDeItem.Id(Origem, Nome);
        public bool AbreFichaDeVentilador => Origem == Nacionais && Textos.Simples(Nome) == Textos.Simples(VentiladorCentrifugo);
    }

    public static readonly Tipo[] DoSistema =
    {
        new(Importados, "Compressor", "8414.90.39", 0m, "Outras peças de compressor", true),
        new(Importados, "Pré-aquecedor", "8404.90.10", 0.0325m, "Partes de pré-aquecedor", true),
        new(Nacionais, "Compressor", "8414.90.39", 0m, "Outras peças de compressor", true),
        new(Nacionais, VentiladorCentrifugo, "8414.90.20", 0.0325m, "Partes e peças de Ventiladores ou coifas aspirantes", true),
    };

    public static string Id(string origem, string nome) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{origem}|{Textos.Simples(nome)}")))[..20].ToLowerInvariant();

    public static string RotuloDaOrigem(string? origem) => origem switch
    {
        Importados => "Itens importados",
        Nacionais => "Itens nacionais",
        _ => "",
    };

    /// <summary>"8404.90.10 = 3,25% de IPI".</summary>
    public static string TextoDaNcm(string ncm, decimal ipi) =>
        $"{ncm} = {(ipi * 100m).ToString("0.##", new CultureInfo("pt-BR"))}% de IPI";

    /// <summary>A linha da lista de NCM: "8404.90.10 = 3,25% de IPI (Partes de pré-aquecedor)".</summary>
    public static string TextoDaLista(Tipo t) =>
        TextoDaNcm(t.Ncm, t.Ipi) + (string.IsNullOrWhiteSpace(t.Descricao) ? "" : $" ({t.Descricao.Trim()})");

    /// <summary>O que a proposta propõe, para os resumos: "Itens importados · Pré-aquecedor".</summary>
    public static string Resumo(CommercialOffer o)
    {
        var origem = RotuloDaOrigem(OrigemDa(o));
        var nome = NomeDo(o);
        return string.Join(" · ", new[] { origem, nome }.Where(s => s.Length > 0));
    }

    /// <summary>A origem da proposta; as antigas de ventilador contam como nacionais.</summary>
    public static string OrigemDa(CommercialOffer o) =>
        o.OrigemDosItens is Importados or Nacionais ? o.OrigemDosItens
        : AfmHsa.Data.VentiladorCentrifugo.EhVentilador(o) ? Nacionais : "";

    public static string NomeDo(CommercialOffer o) =>
        o.TipoDeItem.Trim().Length > 0 ? o.TipoDeItem.Trim()
        : AfmHsa.Data.VentiladorCentrifugo.EhVentilador(o) ? VentiladorCentrifugo : "";
}

/// <summary>Os tipos de item cadastrados (os incluídos pelo "+" e as NCMs trocadas), para todos.</summary>
public sealed class TiposDeItemRepository
{
    private const string Entidade = "tipos_de_item";
    private readonly ParquetStore _s;
    public TiposDeItemRepository(ParquetStore s) => _s = s;

    private sealed record Linha(string Id, string Origem, string Nome, string Ncm, decimal Ipi, string Descricao);

    private List<Linha> Gravados() => _s.ReadLatest(Entidade, "id, origem, nome, ncm, ipi, descricao",
        r => new Linha(Fmt.S(r, 0), Fmt.S(r, 1), Fmt.S(r, 2), Fmt.S(r, 3), Fmt.Dec(Fmt.S(r, 4)), Fmt.S(r, 5)));

    /// <summary>Os tipos de uma origem (ou de todas): os do sistema primeiro (com a NCM cadastrada, se trocaram), depois os incluídos.</summary>
    public List<TiposDeItem.Tipo> Todos(string? origem = null)
    {
        var gravados = Gravados().Where(l => l.Nome.Trim().Length > 0).ToDictionary(l => l.Id);
        var lista = new List<TiposDeItem.Tipo>();
        foreach (var t in TiposDeItem.DoSistema)
            lista.Add(gravados.Remove(t.Id, out var g) && g.Ncm.Trim().Length > 0 ? t with { Ncm = g.Ncm.Trim(), Ipi = g.Ipi, Descricao = g.Descricao.Trim() } : t);
        lista.AddRange(gravados.Values.OrderBy(l => l.Nome, StringComparer.CurrentCultureIgnoreCase)
            .Select(l => new TiposDeItem.Tipo(l.Origem, l.Nome.Trim(), l.Ncm.Trim(), l.Ipi, l.Descricao.Trim())));
        return lista.Where(t => origem is null || t.Origem == origem).ToList();
    }

    public TiposDeItem.Tipo? Do(string origem, string nome) => Todos(origem).FirstOrDefault(t => t.Id == TiposDeItem.Id(origem, nome));

    /// <summary>Inclui um tipo novo ou troca a NCM de um que já existe.</summary>
    public void Gravar(TiposDeItem.Tipo t, string usuario) => _s.WriteRow(Entidade, new KeyValuePair<string, object?>[]
    {
        new("id", t.Id), new("origem", t.Origem), new("nome", t.Nome.Trim()), new("ncm", t.Ncm.Trim()),
        new("ipi", t.Ipi.ToString(CultureInfo.InvariantCulture)), new("descricao", t.Descricao.Trim()),
        new("usuario", usuario ?? ""), new("data", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
    });

    /// <summary>Tira da lista um tipo incluído (os do sistema ficam).</summary>
    public void Excluir(TiposDeItem.Tipo t)
    {
        if (t.DoSistema) return;
        _s.WriteRow(Entidade, new KeyValuePair<string, object?>[]
        {
            new("id", t.Id), new("origem", t.Origem), new("nome", t.Nome), new("ncm", t.Ncm),
            new("ipi", t.Ipi.ToString(CultureInfo.InvariantCulture)), new("descricao", t.Descricao), new("usuario", ""), new("data", ""),
        }, deleted: true);
    }

    /// <summary>As NCMs dos tipos que não estão na lista do modelo (entram na lista de NCM dos itens e no cálculo do IPI).</summary>
    public List<ListasDaProposta.Ncm> NcmsCadastradas() => Todos()
        .Where(t => t.Ncm.Length > 0)
        .GroupBy(t => t.Ncm)
        .Select(g => g.First())
        .Select(t => new ListasDaProposta.Ncm(t.Ncm, TiposDeItem.TextoDaLista(t), t.Ipi))
        .ToList();
}
