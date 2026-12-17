using System.Globalization;
using ClosedXML.Excel;
using AfmHsa.Models;

namespace AfmHsa.Data;

/// <summary>
/// Baixa a base de Clientes e Unidades em Excel (só o administrador), no mesmo
/// formato da importação: a aba "Base instalada" tem as colunas da planilha da
/// base (Accountid, ID equipamento, Segmento, Cliente…) — editar e importar de
/// volta atualiza os mesmos registros. Uma linha por equipamento; a planta sem
/// equipamento sai numa linha só com os dados dela. A aba "Contatos da planta"
/// leva os contatos gravados.
/// </summary>
public sealed class ExportacaoDaBase
{
    private readonly CompanyRepository _empresas;
    private readonly ClientUnitRepository _unidades;
    private readonly InstalledBaseRepository _base;
    private readonly EquipmentRepository _catalogo;
    private readonly ContatoDaPlantaRepository _contatos;

    public ExportacaoDaBase(CompanyRepository empresas, ClientUnitRepository unidades, InstalledBaseRepository baseInstalada,
        EquipmentRepository catalogo, ContatoDaPlantaRepository contatos)
    {
        _empresas = empresas; _unidades = unidades; _base = baseInstalada; _catalogo = catalogo; _contatos = contatos;
    }

    public const string TipoMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static string NomeDoArquivo() => $"Base_Clientes_e_Unidades_{DateTime.Now:yyyy-MM-dd_HHmm}.xlsx";

    public sealed record Resultado(byte[] Arquivo, int Plantas, int Equipamentos, int Contatos);

    public Resultado Gerar()
    {
        var empresa = _empresas.All().GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First().Nome);
        var unidades = _unidades.All();
        var unidadePorId = unidades.GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.First());
        var catalogo = _catalogo.All().GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First());
        var baseInstalada = _base.All();
        var contatos = _contatos.All();

        string Cliente(ClientUnit? u, InstalledBase? b) =>
            u is not null && empresa.TryGetValue(u.CompanyId, out var n) && n.Length > 0 ? n : b?.Client ?? "";
        static string Ou(params string?[] v) => v.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim() ?? "";

        var linhas = new List<string[]>();
        foreach (var b in baseInstalada
                     .OrderBy(b => Cliente(unidadePorId.GetValueOrDefault(b.ClientUnitId), b), StringComparer.CurrentCultureIgnoreCase)
                     .ThenBy(b => unidadePorId.GetValueOrDefault(b.ClientUnitId)?.NomeUnidade ?? b.PlantName, StringComparer.CurrentCultureIgnoreCase)
                     .ThenBy(b => b.Tag, StringComparer.CurrentCultureIgnoreCase))
        {
            var u = unidadePorId.GetValueOrDefault(b.ClientUnitId);
            var e = catalogo.GetValueOrDefault(b.EquipmentId);
            var parado = string.Equals(b.Status, "inativo", StringComparison.OrdinalIgnoreCase);
            linhas.Add(new[]
            {
                u?.AccountId ?? "",
                // o código do equipamento: o da base; sem ele, o id do registro (importar de volta acha o mesmo)
                Ou(b.IdEquipamento, b.Id),
                Ou(b.Industry, u?.Segmento), Cliente(u, b), Ou(u?.NomeUnidade, b.PlantName, b.SiteUnit),
                Ou(u?.Cidade, b.City), Ou(u?.Estado, b.State), Ou(b.Country, u?.Pais),
                Ou(b.ProductType, e?.Tipo), Ou(b.Brand, e?.Fabricante), Ou(e?.Modelo, b.ModelFamily),
                b.RefNo, b.SerialNo, b.Tag,
                Ou(b.InstallYear, b.AnoInstalacao > 0 ? b.AnoInstalacao.ToString(CultureInfo.InvariantCulture) : ""),
                Ou(b.OperatingStatus, parado ? "Parado" : "Em operação"),
                b.StatusFonte, Ou(b.ApplicationType, e?.Aplicacao), b.DetalheAplicacao, b.AplicacaoFonte, b.Fontes,
                b.IdAfmHsa, b.CodigoInterno, u?.Endereco ?? "", b.Unidades.ToString(CultureInfo.InvariantCulture),
            });
        }
        // as plantas sem equipamento também saem (só os dados da planta)
        var comEquipamento = baseInstalada.Select(b => b.ClientUnitId).ToHashSet();
        foreach (var u in unidades.Where(u => !comEquipamento.Contains(u.Id)))
        {
            var l = new string[ImportacaoDaBase.Colunas.Length];
            Array.Fill(l, "");
            l[0] = u.AccountId; l[2] = u.Segmento; l[3] = Cliente(u, null); l[4] = u.NomeUnidade; l[5] = u.Cidade; l[6] = u.Estado; l[7] = u.Pais; l[^2] = u.Endereco;
            linhas.Add(l);
        }

        using var wb = new XLWorkbook();
        Aba(wb, "Base instalada", ImportacaoDaBase.Colunas, linhas);
        var nomeDaPlanta = unidades.ToDictionary(u => u.Id, u => (Cliente(u, null), u.NomeUnidade, u.AccountId));
        Aba(wb, "Contatos da planta",
            new[] { "Accountid", "Cliente", "Site", "Nome (A/C)", "E-mail", "Telefone", "Projeto", "Nº do CRM", "Data", "Por" },
            contatos.OrderBy(c => c.PlantaId).ThenByDescending(c => c.Data).Select(c =>
            {
                var (cli, site, conta) = nomeDaPlanta.TryGetValue(c.PlantaId, out var p) ? p : ("", "", "");
                return new[] { conta, cli, site, c.Nome, c.Email, c.Telefone, c.Projeto, c.Crm,
                    DateTime.TryParse(c.Data, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy") : c.Data, c.Usuario };
            }).ToList());
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return new Resultado(ms.ToArray(), unidades.Count, baseInstalada.Count, contatos.Count);
    }

    private static void Aba(XLWorkbook wb, string nome, IReadOnlyList<string> cabecalho, IReadOnlyList<string[]> linhas)
    {
        var ws = wb.Worksheets.Add(nome);
        for (var i = 0; i < cabecalho.Count; i++)
        {
            var c = ws.Cell(1, i + 1);
            c.SetValue(cabecalho[i]);
            c.Style.Font.Bold = true;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF4FA");
        }
        for (var r = 0; r < linhas.Count; r++)
            for (var i = 0; i < cabecalho.Count && i < linhas[r].Length; i++)
                ws.Cell(r + 2, i + 1).SetValue(linhas[r][i] ?? "");   // tudo como texto: volta igual na importação
        ws.SheetView.FreezeRows(1);
        if (linhas.Count > 0) ws.Range(1, 1, linhas.Count + 1, cabecalho.Count).SetAutoFilter();
        ws.Columns().AdjustToContents(1, Math.Min(linhas.Count + 1, 500), 8.0, 50.0);
    }
}
