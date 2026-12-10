using DocumentFormat.OpenXml.Packaging;
using AfmHsa.Models;

namespace AfmHsa.Data;

/// <summary>O que a proposta em Word precisa, já lido da base.</summary>
public sealed record DadosDaPropostaWord(
    CommercialOffer Oferta,
    IReadOnlyList<CommercialOfferItem> Itens,
    Salesperson? Vendedor,
    IReadOnlyDictionary<string, Equipment> Equipamentos,
    IReadOnlyList<InstalledBase> BaseDaUnidade,
    IReadOnlyList<BomItem> Bom,
    IReadOnlyList<SalesRecord> VendasDaUnidade,
    IReadOnlyList<string>? CartaoDoVendedor = null,
    IReadOnlyList<string>? CartaoDoVendedor2 = null,
    FaturamentoDaProposta? Faturamento = null);

/// <summary>
/// Gera a proposta comercial PREENCHENDO o modelo em Word da equipe
/// (<c>wwwroot/modelos/proposta-comercial.docx</c>) — o mesmo caminho do
/// axiaisvent (PropostaWord/PropostaWordPreenchimento): o arquivo que sai é o
/// de vocês, com capa, logos, estilos, cabeçalho e rodapé, e daqui só entram
/// os dados.
///
/// <para>
/// O modelo é escrito para ser preenchido À MÃO, e por isso traz alternativas
/// com a instrução de escolher ou apagar: os representantes, os quinze
/// contatos, as faixas de pagamento, as linhas de ICMS/IPI/ISS, os seis
/// incoterms. Gerar a proposta é escolher e APAGAR. Este modelo é técnico e
/// comercial; a proposta gerada é só a COMERCIAL — a parte técnica (Proposta
/// Técnica, Escopo de Fornecimento e as informações técnicas) sai inteira.
/// </para>
///
/// <para>
/// A capa e o cabeçalho de todas as páginas são <i>content controls</i>
/// ligados às propriedades do documento (Empresa, Categoria, Título,
/// Comentários, Palavras-chave, Endereço da Empresa e Data de Publicação):
/// preencher é mexer nas duas pontas — a propriedade e o texto que o Word mostra.
/// </para>
/// </summary>
public static class PropostaWord
{
    public const string CaminhoDoModelo = "wwwroot/modelos/proposta-comercial.docx";

    /// <summary>
    /// A referência da proposta — a "Nossa referência" da capa, o "Ref." do
    /// cabeçalho e o nome dos arquivos: o código da proposta e a revisão,
    /// "HSA123.AFM.000045-C0". O pricing sai como P_&lt;referência&gt; e o custo
    /// como R_&lt;referência&gt;: os três com o mesmo código.
    /// </summary>
    /// Consolidada, termina em " - Consolidado" (o Word, o PDF, o pricing e o custo saem assim).
    public static string Referencia(CommercialOffer o) =>
        $"{Ou(o.OfferCode, "SEM-NUMERO")}-C{Ou(o.Revisao, "0")}" + (Consolidacao.Consolidada(o) ? $" - {Consolidacao.Selo}" : "");

    /// <summary>"0" → "00", "1" → "01"; o que não for número fica como está.</summary>
    public static string Revisao2(string? revisao)
    {
        var r = Ou(revisao, "0");
        return int.TryParse(r, out var n) ? n.ToString("D2") : r;
    }

    /// <summary>O nome do arquivo: "P_" + o código da proposta com a revisão, sem caractere que o Windows recuse.</summary>
    public static string NomeDoArquivo(CommercialOffer o, string extensao = "docx")
    {
        var nome = $"P_{Referencia(o)}.{extensao}";
        foreach (var c in Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }))
            nome = nome.Replace(c, '_');
        return nome;
    }

    /// <summary>
    /// Junta o que o Word precisa, com as plantas e os equipamentos da
    /// proposta: o vendedor vem da primeira planta cadastrada; a base
    /// instalada, a BOM e as vendas, de todas as plantas cadastradas e de todos
    /// os equipamentos cadastrados (inclusive os de outra planta). O
    /// equipamento não cadastrado entra como foi digitado.
    /// </summary>
    public static DadosDaPropostaWord Dados(CommercialOffer o, IReadOnlyList<CommercialOfferItem> itens,
        IReadOnlyList<ClientUnit> unidades, IReadOnlyList<Salesperson> vendedores, IReadOnlyList<Equipment> equipamentos,
        IReadOnlyList<InstalledBase> baseInstalada, IReadOnlyList<BomItem> bom, IReadOnlyList<SalesRecord> vendas)
    {
        PlantasDaProposta.Completar(o, itens, unidades, equipamentos, baseInstalada);
        var principal = unidades.FirstOrDefault(u => u.Id == PlantasDaProposta.UnidadePrincipal(o));
        var vendedor = principal is null ? null : vendedores.FirstOrDefault(v => v.Id == principal.VendedorId);
        // o vendedor escolhido na proposta manda; sem escolha, o da unidade
        var cartao = ContatosHowden.Do(o.Vendedor) is { } escolhido ? ContatosHowden.Cartao(escolhido)
            : !string.IsNullOrWhiteSpace(o.Vendedor) ? new List<string> { o.Vendedor.Trim() } : null;
        // o segundo vendedor (opcional) entra ao lado do primeiro
        var cartao2 = ContatosHowden.Do(o.Vendedor2) is { } segundo ? ContatosHowden.Cartao(segundo)
            : !string.IsNullOrWhiteSpace(o.Vendedor2) ? new List<string> { o.Vendedor2.Trim() } : null;
        var unidadesDaProposta = PlantasDaProposta.Unidades(o);

        var porChave = new Dictionary<string, Equipment>();
        foreach (var eq in o.EquipamentosDaProposta)
        {
            var cadastro = eq.Cadastrado ? equipamentos.FirstOrDefault(e => e.Id == eq.EquipmentId) : null;
            porChave[eq.Id] = new Equipment
            {
                Id = eq.Id,
                Tipo = PropostaWord.Ou(eq.Tipo, cadastro?.Tipo ?? ""),
                Modelo = PropostaWord.Ou(eq.Modelo, cadastro?.Modelo ?? ""),
                Nome = cadastro?.Nome ?? "",
                Aplicacao = PropostaWord.Ou(eq.Aplicacao, cadastro?.Aplicacao ?? ""),
                DocNum = cadastro?.DocNum ?? "",
            };
        }
        // item ligado a um equipamento cadastrado que não está na lista (proposta antiga)
        foreach (var id in itens.Select(i => i.EquipmentId).Where(x => x.Length > 0 && !porChave.ContainsKey(x)).Distinct())
            if (equipamentos.FirstOrDefault(e => e.Id == id) is { } e) porChave[id] = e;

        var cadastrados = o.EquipamentosDaProposta.Where(e => e.Cadastrado).Select(e => e.EquipmentId)
            .Concat(itens.Select(i => i.EquipmentId)).Where(x => x.Length > 0).ToHashSet();
        return new DadosDaPropostaWord(
            o, itens, vendedor, porChave,
            baseInstalada.Where(b => unidadesDaProposta.Contains(b.ClientUnitId) || cadastrados.Contains(b.EquipmentId)).ToList(),
            bom.Where(b => cadastrados.Contains(b.EquipmentId)).ToList(),
            vendas.Where(v => unidadesDaProposta.Contains((v.ClientUnitId ?? "").Trim())).ToList(),
            cartao, cartao2);
    }

    public static byte[] Gerar(DadosDaPropostaWord dados, string caminhoDoModelo)
    {
        var fluxo = new MemoryStream();
        using (var modelo = File.OpenRead(caminhoDoModelo)) modelo.CopyTo(fluxo);
        fluxo.Position = 0;

        using (var doc = WordprocessingDocument.Open(fluxo, true))
        {
            var pasta = Path.GetDirectoryName(Path.GetFullPath(caminhoDoModelo)) ?? ".";
            var termos = TermosDasBusDeFora.Ler(pasta);
            var termosPt = TermosDasBusDeFora.Ler(pasta, TermosDasBusDeFora.ArquivoPt);
            new PreenchimentoDaProposta(doc, dados, termos, termosPt).Preencher();
        }
        return fluxo.ToArray();
    }

    public static string Ou(string? valor, string padrao) =>
        string.IsNullOrWhiteSpace(valor) ? padrao : valor.Trim();
}
