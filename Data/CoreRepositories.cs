using AfmHsa.Models;

namespace AfmHsa.Data;

// Repositórios finos por entidade sobre o ParquetStore. Leem a versão
// consolidada (mais recente por id, sem apagados). Colunas em snake_case,
// iguais ao seed/app original.

public class CompanyRepository
{
    private readonly ParquetStore _s;
    public CompanyRepository(ParquetStore s) => _s = s;

    public List<Company> All() => _s.ReadLatest("companies",
        "id, nome, segmento, cidade, estado, regiao",
        r => new Company
        {
            Id = Fmt.S(r, 0), Nome = Fmt.S(r, 1), Segmento = Fmt.S(r, 2),
            Cidade = Fmt.S(r, 3), Estado = Fmt.S(r, 4), Regiao = Fmt.S(r, 5),
        }, orderBy: "nome");

    public void Save(Company c) => _s.WriteRow("companies", new KeyValuePair<string, object?>[]
    {
        new("id", c.Id), new("nome", c.Nome), new("segmento", c.Segmento),
        new("cidade", c.Cidade), new("estado", c.Estado), new("regiao", c.Regiao),
    });

    /// <summary>Apaga TODOS os clientes, com o marcador (como as plantas).</summary>
    public void ClearAll()
    {
        _s.Clear("companies");
        _s.WriteRow("companies", new KeyValuePair<string, object?>[] { new("id", "__base_limpa__") }, deleted: true);
    }
}

public class ClientUnitRepository
{
    private readonly ParquetStore _s;
    public ClientUnitRepository(ParquetStore s) => _s = s;

    public List<ClientUnit> All() => _s.ReadLatest("clientUnits",
        "id, company_id, nome_unidade, cidade, estado, segmento, regiao, vendedor_id, cnpj, account_id, endereco, pais",
        r => new ClientUnit
        {
            Id = Fmt.S(r, 0), CompanyId = Fmt.S(r, 1), NomeUnidade = Fmt.S(r, 2),
            Cidade = Fmt.S(r, 3), Estado = Fmt.S(r, 4), Segmento = Fmt.S(r, 5),
            Regiao = Fmt.S(r, 6), VendedorId = Fmt.S(r, 7), Cnpj = Fmt.S(r, 8), AccountId = Fmt.S(r, 9),
            Endereco = Fmt.S(r, 10), Pais = Fmt.S(r, 11),
        }, orderBy: "nome_unidade");

    public void Save(ClientUnit u) => _s.WriteRow("clientUnits", new KeyValuePair<string, object?>[]
    {
        new("id", u.Id), new("company_id", u.CompanyId), new("nome_unidade", u.NomeUnidade),
        new("cidade", u.Cidade), new("estado", u.Estado), new("segmento", u.Segmento),
        new("regiao", u.Regiao), new("vendedor_id", u.VendedorId), new("cnpj", u.Cnpj), new("account_id", u.AccountId),
        new("endereco", u.Endereco), new("pais", u.Pais),
    });

    /// <summary>
    /// Apaga TODAS as plantas, deixando um marcador apagado: a entidade não fica "vazia"
    /// (senão o seed de demonstração repovoaria na próxima inicialização).
    /// </summary>
    public void ClearAll()
    {
        _s.Clear("clientUnits");
        _s.WriteRow("clientUnits", new KeyValuePair<string, object?>[] { new("id", "__base_limpa__") }, deleted: true);
    }

    public void Delete(string id) => _s.WriteRow("clientUnits",
        new KeyValuePair<string, object?>[] { new("id", id) }, deleted: true);
}

/// <summary>
/// Conversão entre a lista de segmentos de um vendedor e a coluna de texto onde ela
/// é guardada (separada por ";"). Um valor único antigo continua válido — vira uma
/// lista de um item só.
/// </summary>
public static class SegmentoTexto
{
    private static readonly char[] Separadores = { ';', '|' };

    public static List<string> Split(string? s) => (s ?? "")
        .Split(Separadores, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>Formato de armazenamento.</summary>
    public static string Join(IEnumerable<string>? segs) => string.Join("; ", Limpar(segs));

    /// <summary>Formato de exibição na tela.</summary>
    public static string Display(IEnumerable<string>? segs)
    {
        var lista = Limpar(segs);
        return lista.Count == 0 ? "—" : string.Join(", ", lista);
    }

    public static bool Contem(IEnumerable<string>? segs, string nome) =>
        segs is not null && segs.Any(s => string.Equals(s?.Trim(), nome?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static List<string> Limpar(IEnumerable<string>? segs) => (segs ?? Enumerable.Empty<string>())
        .Where(s => !string.IsNullOrWhiteSpace(s))
        .Select(s => s.Trim())
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();
}

public class SalespersonRepository
{
    private readonly ParquetStore _s;
    public SalespersonRepository(ParquetStore s) => _s = s;

    public List<Salesperson> All() => _s.ReadLatest("salespeople",
        "id, nome, email, telefone, cargo, regiao, gestor_id, ativo, perfil, segmento",
        r => new Salesperson
        {
            Id = Fmt.S(r, 0), Nome = Fmt.S(r, 1), Email = Fmt.S(r, 2),
            Telefone = Fmt.S(r, 3), Cargo = Fmt.S(r, 4), Regiao = Fmt.S(r, 5),
            GestorId = Fmt.S(r, 6),
            Ativo = r.IsDBNull(7) ? true : Fmt.Bool(Fmt.S(r, 7)),
            Perfil = Fmt.S(r, 8), Segmentos = SegmentoTexto.Split(Fmt.S(r, 9)),
        }, orderBy: "nome");

    public void Save(Salesperson s) => _s.WriteRow("salespeople", new KeyValuePair<string, object?>[]
    {
        new("id", s.Id), new("nome", s.Nome), new("email", s.Email), new("telefone", s.Telefone),
        new("cargo", s.Cargo), new("regiao", s.Regiao), new("gestor_id", s.GestorId),
        new("ativo", s.Ativo ? "true" : "false"), new("perfil", s.Perfil),
        new("segmento", SegmentoTexto.Join(s.Segmentos)),
    });

    public void Delete(string id) => _s.WriteRow("salespeople",
        new KeyValuePair<string, object?>[] { new("id", id) }, deleted: true);
}

/// <summary>Lista de segmentos de mercado — o eixo da divisão comercial.</summary>
public class SegmentRepository
{
    private readonly ParquetStore _s;
    public SegmentRepository(ParquetStore s) => _s = s;

    public List<Segment> All() => _s.ReadLatest("segments",
        "id, nome",
        r => new Segment { Id = Fmt.S(r, 0), Nome = Fmt.S(r, 1) }, orderBy: "nome");

    public void Save(Segment g) => _s.WriteRow("segments", new KeyValuePair<string, object?>[]
    {
        new("id", g.Id), new("nome", g.Nome),
    });

    public void Delete(string id) => _s.WriteRow("segments",
        new KeyValuePair<string, object?>[] { new("id", id) }, deleted: true);
}

public class EquipmentRepository
{
    private readonly ParquetStore _s;
    public EquipmentRepository(ParquetStore s) => _s = s;

    public List<Equipment> All() => _s.ReadLatest("equipment",
        "id, doc_num, tipo, modelo, nome, aplicacao, segmento, fabricante, valor_completo",
        r => new Equipment
        {
            Id = Fmt.S(r, 0), DocNum = Fmt.S(r, 1), Tipo = Fmt.S(r, 2),
            Modelo = Fmt.S(r, 3), Nome = Fmt.S(r, 4), Aplicacao = Fmt.S(r, 5),
            Segmento = Fmt.S(r, 6), Fabricante = Fmt.S(r, 7),
            ValorCompleto = Fmt.Dec(Fmt.S(r, 8)),
        }, orderBy: "nome");

    public void Save(Equipment e) => _s.WriteRow("equipment", new KeyValuePair<string, object?>[]
    {
        new("id", e.Id), new("doc_num", e.DocNum), new("tipo", e.Tipo), new("modelo", e.Modelo),
        new("nome", e.Nome), new("aplicacao", e.Aplicacao), new("segmento", e.Segmento),
        new("fabricante", e.Fabricante),
        new("valor_completo", e.ValorCompleto.ToString(System.Globalization.CultureInfo.InvariantCulture)),
    });

    public void Delete(string id) => _s.WriteRow("equipment",
        new KeyValuePair<string, object?>[] { new("id", id) }, deleted: true);
}

public class InstalledBaseRepository
{
    private readonly ParquetStore _s;
    public InstalledBaseRepository(ParquetStore s) => _s = s;

    public List<InstalledBase> All() => _s.ReadLatest("installedBase",
        "id, client_unit_id, equipment_id, quantidade, ano_instalacao, criticidade, status, vendedor_id, " +
        "hp_fan_reference_id, plant_name, city, state, country, industry, process, site_unit, product_type, " +
        "brand, model_family, designation, contract_no, serial_no, client_ref_no, ga_drawing_no, application_type, " +
        "fans_per_boiler, product_company, install_year, operating_status, end_customer, client, client_country, " +
        "project_name, ref_no, agent, tag, status_fonte, detalhe_aplicacao, aplicacao_fonte, fontes, id_afm_hsa, codigo_interno, id_equipamento",
        r => new InstalledBase
        {
            Id = Fmt.S(r, 0), ClientUnitId = Fmt.S(r, 1), EquipmentId = Fmt.S(r, 2),
            Quantidade = Fmt.Int(Fmt.S(r, 3)), AnoInstalacao = Fmt.Int(Fmt.S(r, 4)),
            Criticidade = Fmt.S(r, 5), Status = Fmt.S(r, 6), VendedorId = Fmt.S(r, 7),
            HpFanReferenceId = Fmt.S(r, 8), PlantName = Fmt.S(r, 9), City = Fmt.S(r, 10),
            State = Fmt.S(r, 11), Country = Fmt.S(r, 12), Industry = Fmt.S(r, 13),
            Process = Fmt.S(r, 14), SiteUnit = Fmt.S(r, 15), ProductType = Fmt.S(r, 16),
            Brand = Fmt.S(r, 17), ModelFamily = Fmt.S(r, 18), Designation = Fmt.S(r, 19),
            ContractNo = Fmt.S(r, 20), SerialNo = Fmt.S(r, 21), ClientRefNo = Fmt.S(r, 22),
            GaDrawingNo = Fmt.S(r, 23), ApplicationType = Fmt.S(r, 24), FansPerBoiler = Fmt.S(r, 25),
            ProductCompany = Fmt.S(r, 26), InstallYear = Fmt.S(r, 27), OperatingStatus = Fmt.S(r, 28),
            EndCustomer = Fmt.S(r, 29), Client = Fmt.S(r, 30), ClientCountry = Fmt.S(r, 31),
            ProjectName = Fmt.S(r, 32), RefNo = Fmt.S(r, 33), Agent = Fmt.S(r, 34),
            Tag = Fmt.S(r, 35),
            StatusFonte = Fmt.S(r, 36), DetalheAplicacao = Fmt.S(r, 37), AplicacaoFonte = Fmt.S(r, 38),
            Fontes = Fmt.S(r, 39), IdAfmHsa = Fmt.S(r, 40), CodigoInterno = Fmt.S(r, 41), IdEquipamento = Fmt.S(r, 42),
        });

    /// <summary>Exclui uma referência da base (marcação lógica, igual aos demais cadastros).</summary>
    public void Delete(string id) => _s.WriteRow("installedBase",
        new KeyValuePair<string, object?>[] { new("id", id) }, deleted: true);

    /// <summary>
    /// Cadastra/atualiza um equipamento instalado. Grava TODAS as colunas: a leitura
    /// consolidada pega a linha mais recente de cada id, então uma gravação parcial
    /// apagaria os campos que ficassem de fora (ex.: ao marcar um equipamento como
    /// parado, os dados vindos da planilha-mestre se perderiam).
    /// </summary>
    public void Save(InstalledBase b) => _s.WriteRow("installedBase", new KeyValuePair<string, object?>[]
    {
        new("id", b.Id),
        new("client_unit_id", b.ClientUnitId), new("equipment_id", b.EquipmentId),
        new("quantidade", b.Quantidade.ToString()), new("ano_instalacao", b.AnoInstalacao.ToString()),
        new("criticidade", b.Criticidade), new("status", b.Status), new("vendedor_id", b.VendedorId),
        new("tag", b.Tag),
        new("hp_fan_reference_id", b.HpFanReferenceId), new("plant_name", b.PlantName),
        new("city", b.City), new("state", b.State), new("country", b.Country),
        new("industry", b.Industry), new("process", b.Process), new("site_unit", b.SiteUnit),
        new("product_type", b.ProductType), new("brand", b.Brand), new("model_family", b.ModelFamily),
        new("designation", b.Designation), new("contract_no", b.ContractNo), new("serial_no", b.SerialNo),
        new("client_ref_no", b.ClientRefNo), new("ga_drawing_no", b.GaDrawingNo),
        new("application_type", b.ApplicationType), new("fans_per_boiler", b.FansPerBoiler),
        new("product_company", b.ProductCompany), new("install_year", b.InstallYear),
        new("operating_status", b.OperatingStatus), new("end_customer", b.EndCustomer),
        new("client", b.Client), new("client_country", b.ClientCountry),
        new("project_name", b.ProjectName), new("ref_no", b.RefNo), new("agent", b.Agent),
        new("status_fonte", b.StatusFonte), new("detalhe_aplicacao", b.DetalheAplicacao),
        new("aplicacao_fonte", b.AplicacaoFonte), new("fontes", b.Fontes),
        new("id_afm_hsa", b.IdAfmHsa), new("codigo_interno", b.CodigoInterno), new("id_equipamento", b.IdEquipamento),
    });

    /// <summary>Exclui de uma vez todas as referências de uma planta (um único arquivo).</summary>
    public void DeleteByUnit(string clientUnitId)
    {
        var ids = All().Where(b => b.ClientUnitId == clientUnitId).Select(b => b.Id).ToList();
        if (ids.Count == 0) return;
        var linhas = ids
            .Select(id => (IReadOnlyList<KeyValuePair<string, object?>>)
                new KeyValuePair<string, object?>[] { new("id", id) })
            .ToList();
        _s.WriteBatch("installedBase", linhas, deleted: true);
    }

    /// <summary>
    /// Apaga TODA a base instalada. Depois de limpar, grava um marcador apagado para que
    /// a entidade não fique "vazia" — senão o seed de demonstração repovoaria a base na
    /// próxima inicialização do app. O marcador não aparece em nenhuma consulta.
    /// </summary>
    public void ClearAll()
    {
        _s.Clear("installedBase");
        _s.WriteRow("installedBase",
            new KeyValuePair<string, object?>[] { new("id", "__base_limpa__") }, deleted: true);
    }
}

public class PartRepository
{
    private readonly ParquetStore _s;
    public PartRepository(ParquetStore s) => _s = s;

    public List<Part> All() => _s.ReadLatest("parts",
        "id, equipment_id, nome, ciclo_meses, critica, descritivo, codigo, valor_estimado, vender_junto, peca_complementar, observacao, ativo",
        r => new Part
        {
            Id = Fmt.S(r, 0), EquipmentId = Fmt.S(r, 1), Nome = Fmt.S(r, 2),
            CicloMeses = Fmt.Int(Fmt.S(r, 3)), Critica = Fmt.Bool(Fmt.S(r, 4)),
            Descritivo = Fmt.S(r, 5), Codigo = Fmt.S(r, 6),
            ValorEstimado = Fmt.Dec(Fmt.S(r, 7)), VenderJunto = Fmt.Bool(Fmt.S(r, 8)),
            PecaComplementar = Fmt.S(r, 9), Observacao = Fmt.S(r, 10),
            Ativo = r.IsDBNull(11) ? true : Fmt.Bool(Fmt.S(r, 11)),
        }, orderBy: "nome");

    // Regra técnica de troca. "codigo" guarda o partnumber da peça — é por ele
    // que a regra casa com as vendas do histórico.
    public void Save(Part p) => _s.WriteRow("parts", Linha(p));
    public void Delete(Part p) => _s.WriteRow("parts", Linha(p), deleted: true);

    private static IReadOnlyList<KeyValuePair<string, object?>> Linha(Part p) =>
        new KeyValuePair<string, object?>[]
        {
            new("id", p.Id), new("equipment_id", p.EquipmentId), new("nome", p.Nome),
            new("ciclo_meses", p.CicloMeses.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("critica", p.Critica ? "true" : "false"),
            new("descritivo", p.Descritivo), new("codigo", p.Codigo),
            new("valor_estimado", p.ValorEstimado.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("vender_junto", p.VenderJunto ? "true" : "false"),
            new("peca_complementar", p.PecaComplementar), new("observacao", p.Observacao),
            new("ativo", p.Ativo ? "true" : "false"),
        };
}

public class SalesRecordRepository
{
    private readonly ParquetStore _s;
    public SalesRecordRepository(ParquetStore s) => _s = s;

    private const string Cols =
        "id, data_venda, pedido, client_unit_id, equipment_id, item_vendido, quantidade, valor, vendedor_id, origem, " +
        "tag, serial_no, part_number, valor_unitario, observacao, tipo_importacao, prazo_entrega";

    public List<SalesRecord> All() => _s.ReadLatest("salesHistory", Cols,
        r =>
        {
            var qtd = Fmt.Int(Fmt.S(r, 6));
            var total = Fmt.Dec(Fmt.S(r, 7));
            var unit = Fmt.Dec(Fmt.S(r, 13));
            // registros antigos só tinham o total: o unitário sai dele
            if (unit == 0m && total != 0m && qtd > 0) unit = total / qtd;

            return new SalesRecord
            {
                Id = Fmt.S(r, 0), DataVenda = Fmt.S(r, 1), Pedido = Fmt.S(r, 2),
                ClientUnitId = Fmt.S(r, 3), EquipmentId = Fmt.S(r, 4), ItemVendido = Fmt.S(r, 5),
                Quantidade = qtd, Valor = total, ValorUnitario = unit,
                VendedorId = Fmt.S(r, 8), Origem = Fmt.S(r, 9),
                Tag = Fmt.S(r, 10), SerialNo = Fmt.S(r, 11),
                PartNumber = Fmt.S(r, 12), Observacao = Fmt.S(r, 14),
                TipoImportacao = Fmt.S(r, 15), PrazoEntrega = Fmt.S(r, 16),
            };
        }, orderBy: "data_venda DESC");

    public List<SalesRecord> ForEquip(string equipmentId) =>
        All().Where(s => s.EquipmentId == equipmentId).ToList();

    public void Save(SalesRecord s) => _s.WriteRow("salesHistory", Linha(s));
    public void Delete(SalesRecord s) => _s.WriteRow("salesHistory", Linha(s), deleted: true);

    /// <summary>Apaga (soft delete) todo o histórico de um equipamento — usado
    /// pela importação em modo "substituir" feita dentro da ficha técnica.</summary>
    public int DeleteByEquip(string equipmentId)
    {
        var regs = ForEquip(equipmentId);
        if (regs.Count == 0) return 0;
        _s.WriteBatch("salesHistory", regs.Select(Linha).ToList(), deleted: true);
        return regs.Count;
    }

    private static IReadOnlyList<KeyValuePair<string, object?>> Linha(SalesRecord s) =>
        new KeyValuePair<string, object?>[]
        {
            new("id", s.Id), new("data_venda", s.DataVenda), new("pedido", s.Pedido),
            new("client_unit_id", s.ClientUnitId), new("equipment_id", s.EquipmentId),
            new("item_vendido", s.ItemVendido),
            new("quantidade", s.Quantidade.ToString()),
            new("valor", s.Valor.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("vendedor_id", s.VendedorId), new("origem", s.Origem),
            new("tag", s.Tag), new("serial_no", s.SerialNo),
            new("part_number", s.PartNumber),
            new("valor_unitario", s.ValorUnitario.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("observacao", s.Observacao),
            new("tipo_importacao", s.TipoImportacao), new("prazo_entrega", s.PrazoEntrega),
        };
}

public class AppUserRepository
{
    private readonly ParquetStore _s;
    public AppUserRepository(ParquetStore s) => _s = s;

    public List<AppUser> All() => _s.ReadLatest("users",
        "id, nome, email, password, perfil, telefone, salesperson_id, paginas, ativo, criado_em",
        r => new AppUser
        {
            Id = Fmt.S(r, 0), Nome = Fmt.S(r, 1), Email = Fmt.S(r, 2),
            Password = Fmt.S(r, 3), Perfil = Fmt.S(r, 4), Telefone = Fmt.S(r, 5),
            SalespersonId = Fmt.S(r, 6), Paginas = Fmt.S(r, 7),
            Ativo = Fmt.S(r, 8) != "0", CriadoEm = Fmt.S(r, 9),
        }, orderBy: "nome");

    /// <summary>Grava o login (a senha já vem em hash — ver Acessos.HashDaSenha).</summary>
    public void Save(AppUser u)
    {
        if (string.IsNullOrEmpty(u.Id)) u.Id = Guid.NewGuid().ToString("N");
        if (string.IsNullOrEmpty(u.CriadoEm)) u.CriadoEm = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        _s.WriteRow("users", new KeyValuePair<string, object?>[]
        {
            new("id", u.Id), new("nome", u.Nome), new("email", u.Email), new("password", u.Password),
            new("perfil", u.Perfil), new("telefone", u.Telefone), new("salesperson_id", u.SalespersonId),
            new("paginas", u.Paginas), new("ativo", u.Ativo ? "1" : "0"), new("criado_em", u.CriadoEm),
        });
    }

    public void Delete(string id) => _s.WriteRow("users", new KeyValuePair<string, object?>[] { new("id", id) }, deleted: true);
}
