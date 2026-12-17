using System.Globalization;

namespace AfmHsa.Data;

/// <summary>
/// Um contato da planta: quem é o cliente nas propostas (A/C, e-mail,
/// telefone e projeto), com o Nº do CRM (nossa referência) da proposta em que
/// apareceu. Gravado ao salvar a proposta, ou digitado na aba "Contatos da
/// planta". Fica ligado ao id da planta (que vem do Accountid).
/// </summary>
public sealed class ContatoDaPlanta
{
    public string Id { get; set; } = "";
    public string PlantaId { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Email { get; set; } = "";
    public string Telefone { get; set; } = "";
    public string Projeto { get; set; } = "";
    /// <summary>O Nº do CRM (nossa referência) da proposta; vazio = digitado na planta.</summary>
    public string Crm { get; set; } = "";
    public string PropostaId { get; set; } = "";
    /// <summary>yyyy-MM-dd: quando foi gravado (a data da proposta salva).</summary>
    public string Data { get; set; } = "";
    public string Usuario { get; set; } = "";
}

public sealed class ContatoDaPlantaRepository
{
    private const string Entidade = "contatos_planta";
    private readonly ParquetStore _s;
    public ContatoDaPlantaRepository(ParquetStore s) => _s = s;

    public List<ContatoDaPlanta> All() => _s.ReadLatest(Entidade,
        "id, planta_id, nome, email, telefone, projeto, crm, proposta_id, data, usuario",
        r => new ContatoDaPlanta
        {
            Id = Fmt.S(r, 0), PlantaId = Fmt.S(r, 1), Nome = Fmt.S(r, 2), Email = Fmt.S(r, 3), Telefone = Fmt.S(r, 4),
            Projeto = Fmt.S(r, 5), Crm = Fmt.S(r, 6), PropostaId = Fmt.S(r, 7), Data = Fmt.S(r, 8), Usuario = Fmt.S(r, 9),
        });

    public List<ContatoDaPlanta> DaPlanta(string plantaId) => plantaId.Length == 0 ? new()
        : All().Where(c => c.PlantaId == plantaId).OrderByDescending(c => c.Data).ThenBy(c => c.Nome).ToList();

    public void Save(ContatoDaPlanta c)
    {
        if (c.Id.Length == 0) c.Id = "ct-" + Guid.NewGuid().ToString("N")[..10];
        _s.WriteRow(Entidade, Linha(c));
    }

    public void Delete(string id) => _s.WriteRow(Entidade, new KeyValuePair<string, object?>[] { new("id", id) }, deleted: true);

    /// <summary>
    /// O contato da proposta na planta: um registro por planta + proposta (salvar de
    /// novo atualiza o mesmo, não duplica). Sem nome, e-mail e telefone, nada é gravado.
    /// </summary>
    public void GravarDaProposta(string plantaId, string propostaId, string crm, string nome, string email, string telefone,
        string projeto, string usuario)
    {
        if (plantaId.Length == 0 || propostaId.Length == 0) return;
        if (nome.Trim().Length == 0 && email.Trim().Length == 0 && telefone.Trim().Length == 0) return;
        var c = new ContatoDaPlanta
        {
            Id = $"pr-{plantaId}-{propostaId}", PlantaId = plantaId, Nome = nome.Trim(), Email = email.Trim(), Telefone = telefone.Trim(),
            Projeto = projeto.Trim(), Crm = crm.Trim(), PropostaId = propostaId, Usuario = usuario,
            Data = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
        var atual = All().FirstOrDefault(x => x.Id == c.Id);
        if (atual is not null && atual.Nome == c.Nome && atual.Email == c.Email && atual.Telefone == c.Telefone
            && atual.Projeto == c.Projeto && atual.Crm == c.Crm) return;   // nada mudou: não grava de novo
        _s.WriteRow(Entidade, Linha(c));
    }

    private static KeyValuePair<string, object?>[] Linha(ContatoDaPlanta c) => new KeyValuePair<string, object?>[]
    {
        new("id", c.Id), new("planta_id", c.PlantaId), new("nome", c.Nome), new("email", c.Email), new("telefone", c.Telefone),
        new("projeto", c.Projeto), new("crm", c.Crm), new("proposta_id", c.PropostaId), new("data", c.Data), new("usuario", c.Usuario),
    };
}

/// <summary>
/// Uma proposta aberta para um equipamento instalado: o item da proposta que
/// aponta para ele, com a peça, o valor líquido e o contato do cliente.
/// Gravada (e atualizada) ao salvar a proposta; aparece na ficha do equipamento.
/// </summary>
public sealed class PropostaAberta
{
    /// <summary>proposta + item: salvar de novo atualiza o mesmo registro.</summary>
    public string Id { get; set; } = "";
    /// <summary>O equipamento instalado (InstalledBase.Id).</summary>
    public string EquipamentoId { get; set; } = "";
    public string PlantaId { get; set; } = "";
    public string PropostaId { get; set; } = "";
    public string ItemId { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public string Descricao { get; set; } = "";
    public string Modelo { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public string Tag { get; set; } = "";
    /// <summary>yyyy-MM-dd: a data da proposta (enviada ou salva).</summary>
    public string Data { get; set; } = "";
    /// <summary>O Nº do CRM (nossa referência).</summary>
    public string Crm { get; set; } = "";
    /// <summary>Valor líquido do item (sem impostos), total da linha, na moeda da proposta.</summary>
    public decimal ValorLiquido { get; set; }
    public string Moeda { get; set; } = "";
    /// <summary>O contato do cliente nesta oportunidade (nome · e-mail · telefone).</summary>
    public string Contato { get; set; } = "";
}

public sealed class PropostaAbertaRepository
{
    private const string Entidade = "propostas_abertas_equip";
    private readonly ParquetStore _s;
    public PropostaAbertaRepository(ParquetStore s) => _s = s;

    public List<PropostaAberta> All() => _s.ReadLatest(Entidade,
        "id, equipamento_id, planta_id, proposta_id, item_id, part_number, descricao, modelo, serial_number, tag, data, crm, valor_liquido, moeda, contato",
        r => new PropostaAberta
        {
            Id = Fmt.S(r, 0), EquipamentoId = Fmt.S(r, 1), PlantaId = Fmt.S(r, 2), PropostaId = Fmt.S(r, 3), ItemId = Fmt.S(r, 4),
            PartNumber = Fmt.S(r, 5), Descricao = Fmt.S(r, 6), Modelo = Fmt.S(r, 7), SerialNumber = Fmt.S(r, 8), Tag = Fmt.S(r, 9),
            Data = Fmt.S(r, 10), Crm = Fmt.S(r, 11), ValorLiquido = Fmt.Dec(Fmt.S(r, 12)), Moeda = Fmt.S(r, 13), Contato = Fmt.S(r, 14),
        });

    /// <summary>
    /// Deixa as propostas abertas da proposta iguais às de agora: grava as novas ou
    /// mudadas e tira as dos itens que saíram ou não apontam mais para um equipamento.
    /// </summary>
    /// <param name="crm">o Nº do CRM: as revisões da mesma proposta substituem as anteriores</param>
    public void Sincronizar(string crm, string propostaId, IReadOnlyList<PropostaAberta> agora)
    {
        if (propostaId.Length == 0) return;
        var antes = All().Where(p => p.PropostaId == propostaId || (crm.Length > 0 && string.Equals(p.Crm, crm, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
        var gravar = agora.Where(p => !antes.TryGetValue(p.Id, out var a) || !Igual(a, p)).Select(Linha).ToList();
        var ids = agora.Select(p => p.Id).ToHashSet();
        var tirar = antes.Keys.Where(id => !ids.Contains(id))
            .Select(id => (IReadOnlyList<KeyValuePair<string, object?>>)new KeyValuePair<string, object?>[] { new("id", id) }).ToList();
        if (gravar.Count > 0) _s.WriteBatch(Entidade, gravar);
        if (tirar.Count > 0) _s.WriteBatch(Entidade, tirar, deleted: true);
    }

    private static bool Igual(PropostaAberta a, PropostaAberta b) =>
        a.EquipamentoId == b.EquipamentoId && a.PlantaId == b.PlantaId && a.PartNumber == b.PartNumber && a.Descricao == b.Descricao
        && a.Modelo == b.Modelo && a.SerialNumber == b.SerialNumber && a.Tag == b.Tag && a.Data == b.Data && a.Crm == b.Crm
        && a.ValorLiquido == b.ValorLiquido && a.Moeda == b.Moeda && a.Contato == b.Contato;

    private static IReadOnlyList<KeyValuePair<string, object?>> Linha(PropostaAberta p) => new KeyValuePair<string, object?>[]
    {
        new("id", p.Id), new("equipamento_id", p.EquipamentoId), new("planta_id", p.PlantaId), new("proposta_id", p.PropostaId),
        new("item_id", p.ItemId), new("part_number", p.PartNumber), new("descricao", p.Descricao), new("modelo", p.Modelo),
        new("serial_number", p.SerialNumber), new("tag", p.Tag), new("data", p.Data), new("crm", p.Crm),
        new("valor_liquido", p.ValorLiquido.ToString(CultureInfo.InvariantCulture)), new("moeda", p.Moeda), new("contato", p.Contato),
    };
}
