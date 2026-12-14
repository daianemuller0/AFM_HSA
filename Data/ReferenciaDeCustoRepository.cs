using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AfmHsa.Data;

/// <summary>
/// Uma referência de preço: o que a Howden mandou ao cliente para um part
/// number — vendido ou não, o cliente recebeu, e isso vale como referência na
/// próxima proposta. Nasce de duas formas: ao salvar uma proposta (um registro
/// por item) ou importada de uma planilha (o histórico de propostas enviadas).
/// Leva também o custo e o TA usados, para quem montar a próxima proposta.
/// </summary>
public sealed class ReferenciaDeCusto
{
    /// <summary>O id do item da proposta (salvar de novo atualiza a mesma); na planilha, um código da linha.</summary>
    public string Id { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public string Descricao { get; set; } = "";
    /// <summary>Custo unitário em R$ (sem o TA).</summary>
    public decimal Valor { get; set; }
    /// <summary>TA usado na proposta para chegar no preço meta (R$, unitário); 0 = sem TA.</summary>
    public decimal Ta { get; set; }
    /// <summary>Contenção usada na proposta (unitário, na moeda do custo), como o TA; 0 = sem contenção.</summary>
    public decimal Contencao { get; set; }
    /// <summary>yyyy-MM-dd: a data da proposta.</summary>
    public string Data { get; set; } = "";
    public string Modelo { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    /// <summary>De onde veio o custo ("digitado", "importação", "nacionalização") ou "planilha".</summary>
    public string Origem { get; set; } = "";
    public string PropostaId { get; set; } = "";
    /// <summary>O código da proposta (sem a revisão).</summary>
    public string Proposta { get; set; } = "";
    public string Cliente { get; set; } = "";
    public string Usuario { get; set; } = "";

    public string Revisao { get; set; } = "";
    /// <summary>As plantas do item (ou da proposta), como saem no Word.</summary>
    public string Plantas { get; set; } = "";
    /// <summary>UF do cliente.</summary>
    public string Estado { get; set; } = "";
    /// <summary>A unidade Howden de onde a proposta sai (HSA-SP, HSA-ES, HCHL, HPU).</summary>
    public string Intercompany { get; set; } = "";
    public decimal Quantidade { get; set; }
    /// <summary>Preço unitário enviado ao cliente, sem impostos, na <see cref="Moeda"/>.</summary>
    public decimal PrecoUnitLiquido { get; set; }
    public decimal PrecoTotalLiquido { get; set; }
    /// <summary>BRL, USD, EUR...; vazio = BRL.</summary>
    public string Moeda { get; set; } = "";

    /// <summary>Número da AF (autorização de fornecimento): preenchido = o item foi vendido.</summary>
    public string NumeroAf { get; set; } = "";
    /// <summary>Como foi vendido: "item" (preço do item) ou "pacote" (no total de um pacote).</summary>
    public string VendaPor { get; set; } = "";
    /// <summary>O valor total do pacote vendido (na <see cref="Moeda"/>), quando a venda foi por pacote.</summary>
    public decimal ValorPacote { get; set; }
    /// <summary>De onde veio o custo: "cotação" (temos cotação de fornecedor / intercompany) ou "estimado".</summary>
    public string BaseDoCusto { get; set; } = "";
    /// <summary>A moeda do custo e do TA (o custo fica na moeda em que foi feito: EUR, USD...); vazio = R$ (as antigas).</summary>
    public string MoedaCusto { get; set; } = "";
    /// <summary>A quantidade total de itens (peças) da proposta — o tamanho do pacote em que o preço foi dado.</summary>
    public decimal QtdItensPacote { get; set; }

    // ---- as colunas da base de ventiladores ----
    /// <summary>De onde vem a referência do preço: "Último fornecimento" ou "Original".</summary>
    public string UltimoFornecimento { get; set; } = "";
    /// <summary>O escopo: o tipo da oferta (ventilador completo, partes e peças…).</summary>
    public string Escopo { get; set; } = "";
    /// <summary>Quem montou a proposta.</summary>
    public string Aplicador { get; set; } = "";
    public string MarketSegments { get; set; } = "";
    public string Obs { get; set; } = "";
    /// <summary>O número da oportunidade no CRM.</summary>
    public string Crm { get; set; } = "";
    /// <summary>A situação da proposta (em elaboração, enviada, vendida, perdida…).</summary>
    public string Status { get; set; } = "";
    /// <summary>Onde fica o cliente / a planta ("Aracruz/ES", "Antofagasta (Chile)").</summary>
    public string Localizacao { get; set; } = "";
    /// <summary>O valor total líquido em R$ (convertido pela taxa da proposta quando ela é em outra moeda).</summary>
    public decimal ValorReais { get; set; }

    /// <summary>O valor em R$: o informado, ou o total líquido quando a moeda já é o real.</summary>
    public decimal ValorEmReais => ValorReais > 0m ? ValorReais : MoedaDoPreco == AfmHsa.Data.Moeda.Brl ? PrecoTotalLiquido : 0m;

    public bool Vendido => NumeroAf.Trim().Length > 0;

    public DateTime? DataComoData =>
        DateTime.TryParseExact(Data, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    public Moeda MoedaDoPreco => Moedas.Ler(Moeda);
    public Moeda MoedaDoCusto => Moedas.Ler(MoedaCusto);
}

/// <summary>
/// As referências de preço e custo das partes e peças de compressor (entidade
/// "referencias_custo"). A base dos ventiladores (<see cref="ReferenciaVentiladorRepository"/>)
/// é a mesma coisa noutra entidade, com as colunas dela.
/// </summary>
public class ReferenciaDeCustoRepository
{
    public const string OrigemPlanilha = "planilha";
    private readonly ParquetStore _store;
    private readonly string _entidade;
    private readonly string _nomeDoBackup;

    /// <summary>As colunas desta base (planilha de importação, exportação e backup), na ordem da tela.</summary>
    public (string Nome, string[] Apelidos)[] ColunasDaBase { get; }

    /// <summary>A base dos ventiladores (o item pode não ter part number: vale o modelo).</summary>
    public bool DeVentiladores { get; }

    public ReferenciaDeCustoRepository(ParquetStore store) : this(store, "referencias_custo", "referencias_de_preco", Colunas, false) { }

    protected ReferenciaDeCustoRepository(ParquetStore store, string entidade, string nomeDoBackup, (string Nome, string[] Apelidos)[] colunas, bool deVentiladores)
    {
        _store = store;
        _entidade = entidade;
        _nomeDoBackup = nomeDoBackup;
        ColunasDaBase = colunas;
        DeVentiladores = deVentiladores;
    }

    private const string ColunasDaReferencia = "id, part_number, descricao, valor, ta, data, modelo, serial_number, origem, proposta_id, proposta, cliente, usuario, " +
            "revisao, plantas, estado, intercompany, quantidade, preco_unit_liquido, preco_total_liquido, moeda, " +
            "numero_af, venda_por, valor_pacote, base_custo, moeda_custo, qtd_itens_pacote, " +
            "ultimo_fornecimento, escopo, aplicador, market_segments, obs, crm, status, localizacao, valor_reais, contencao";

    public List<ReferenciaDeCusto> Todas() => _store
        .ReadLatest(_entidade, ColunasDaReferencia, Ler)
        .Select(SepararRevisao)
        .OrderByDescending(r => r.Data).ThenByDescending(r => r.Proposta)
        .ToList();

    /// <summary>Só as referências gravadas por uma proposta (sem montar a base inteira).</summary>
    public List<ReferenciaDeCusto> DaProposta(string propostaId) => propostaId.Length == 0 ? new()
        : _store.ReadLatest(_entidade, ColunasDaReferencia, Ler, onde: r => !r.IsDBNull(9) && r.GetString(9) == propostaId).Select(SepararRevisao).ToList();

    private static ReferenciaDeCusto Ler(System.Data.IDataReader r) => new ReferenciaDeCusto
            {
                Id = Fmt.S(r, 0), PartNumber = Fmt.S(r, 1), Descricao = Fmt.S(r, 2), Valor = Fmt.Dec(Fmt.S(r, 3)),
                Ta = Fmt.Dec(Fmt.S(r, 4)), Data = Fmt.S(r, 5), Modelo = Fmt.S(r, 6), SerialNumber = Fmt.S(r, 7),
                Origem = Fmt.S(r, 8), PropostaId = Fmt.S(r, 9), Proposta = Fmt.S(r, 10), Cliente = Fmt.S(r, 11),
                Usuario = Fmt.S(r, 12), Revisao = Fmt.S(r, 13), Plantas = Fmt.S(r, 14), Estado = Fmt.S(r, 15),
                Intercompany = Fmt.S(r, 16), Quantidade = Fmt.Dec(Fmt.S(r, 17)), PrecoUnitLiquido = Fmt.Dec(Fmt.S(r, 18)),
                PrecoTotalLiquido = Fmt.Dec(Fmt.S(r, 19)), Moeda = Fmt.S(r, 20),
                NumeroAf = Fmt.S(r, 21), VendaPor = Fmt.S(r, 22), ValorPacote = Fmt.Dec(Fmt.S(r, 23)), BaseDoCusto = Fmt.S(r, 24),
                MoedaCusto = Fmt.S(r, 25), QtdItensPacote = Fmt.Dec(Fmt.S(r, 26)),
                UltimoFornecimento = Fmt.S(r, 27), Escopo = Fmt.S(r, 28), Aplicador = Fmt.S(r, 29), MarketSegments = Fmt.S(r, 30), Obs = Fmt.S(r, 31),
                Crm = Fmt.S(r, 32), Status = Fmt.S(r, 33), Localizacao = Fmt.S(r, 34), ValorReais = Fmt.Dec(Fmt.S(r, 35)),
                Contencao = Fmt.Dec(Fmt.S(r, 36)),
            };

    /// <summary>As referências antigas gravavam "CÓDIGO-C2" na proposta: vira proposta + revisão.</summary>
    private static ReferenciaDeCusto SepararRevisao(ReferenciaDeCusto r)
    {
        if (r.Revisao.Length == 0 && System.Text.RegularExpressions.Regex.Match(r.Proposta, @"^(.+)-C(\d+)$") is { Success: true } m)
        {
            r.Proposta = m.Groups[1].Value;
            r.Revisao = m.Groups[2].Value;
        }
        return r;
    }

    /// <summary>O custo mais recente do part number, de outra proposta (null = nenhum).</summary>
    public static ReferenciaDeCusto? MaisRecente(IEnumerable<ReferenciaDeCusto> todas, string? partNumber, string propostaAtual)
    {
        var pn = IntelligenceService.NormPn(partNumber);
        if (pn.Length == 0) return null;
        return todas.Where(r => DeOutra(r, propostaAtual) && IntelligenceService.NormPn(r.PartNumber) == pn && r.Valor > 0)
            .OrderByDescending(r => r.Data).ThenByDescending(r => r.Proposta).FirstOrDefault();
    }

    /// <summary>
    /// O último preço enviado para o part number, de outra proposta: primeiro
    /// o deste cliente, senão o de qualquer um (null = nenhum).
    /// </summary>
    public static ReferenciaDeCusto? UltimoPreco(IEnumerable<ReferenciaDeCusto> todas, string? partNumber, string propostaAtual, string? cliente)
    {
        var pn = IntelligenceService.NormPn(partNumber);
        if (pn.Length == 0) return null;
        var doPn = todas.Where(r => DeOutra(r, propostaAtual) && r.PrecoUnitLiquido > 0 && IntelligenceService.NormPn(r.PartNumber) == pn)
            .OrderByDescending(r => r.Data).ThenByDescending(r => r.Proposta).ThenByDescending(r => r.Revisao).ToList();
        return doPn.FirstOrDefault(r => Textos.Igual(r.Cliente, cliente) && (cliente ?? "").Trim().Length > 0) ?? doPn.FirstOrDefault();
    }

    /// <summary>
    /// A referência não é desta proposta. As importadas do Excel não têm
    /// proposta (id vazio) e valem sempre — também na proposta nova, que
    /// ainda não tem id.
    /// </summary>
    private static bool DeOutra(ReferenciaDeCusto r, string propostaAtual) =>
        r.PropostaId.Length == 0 || r.PropostaId != propostaAtual;

    public void Gravar(ReferenciaDeCusto r) => _store.WriteRow(_entidade, Linha(r));

    public void GravarVarias(IEnumerable<ReferenciaDeCusto> refs) => _store.WriteBatch(_entidade, refs.Select(Linha).ToList());

    private static IReadOnlyList<KeyValuePair<string, object?>> Linha(ReferenciaDeCusto r)
    {
        string N(decimal v) => v.ToString(CultureInfo.InvariantCulture);
        return new KeyValuePair<string, object?>[]
        {
            new("id", r.Id), new("part_number", r.PartNumber), new("descricao", r.Descricao),
            new("valor", N(r.Valor)), new("ta", N(r.Ta)),
            new("data", r.Data), new("modelo", r.Modelo), new("serial_number", r.SerialNumber), new("origem", r.Origem),
            new("proposta_id", r.PropostaId), new("proposta", r.Proposta), new("cliente", r.Cliente), new("usuario", r.Usuario),
            new("revisao", r.Revisao), new("plantas", r.Plantas), new("estado", r.Estado), new("intercompany", r.Intercompany),
            new("quantidade", N(r.Quantidade)), new("preco_unit_liquido", N(r.PrecoUnitLiquido)),
            new("preco_total_liquido", N(r.PrecoTotalLiquido)), new("moeda", r.Moeda),
            new("numero_af", r.NumeroAf), new("venda_por", r.VendaPor), new("valor_pacote", N(r.ValorPacote)), new("base_custo", r.BaseDoCusto),
            new("moeda_custo", r.MoedaCusto), new("qtd_itens_pacote", N(r.QtdItensPacote)),
            new("ultimo_fornecimento", r.UltimoFornecimento), new("escopo", r.Escopo), new("aplicador", r.Aplicador),
            new("market_segments", r.MarketSegments), new("obs", r.Obs),
            new("crm", r.Crm), new("status", r.Status), new("localizacao", r.Localizacao), new("valor_reais", N(r.ValorReais)),
            new("contencao", N(r.Contencao)),
        };
    }

    public void Apagar(string id) => _store.WriteRow(_entidade, new KeyValuePair<string, object?>[] { new("id", id) }, deleted: true);

    /// <summary>Apaga várias numa gravação só.</summary>
    public void ApagarVarias(IReadOnlyCollection<string> ids)
    {
        if (ids.Count == 0) return;
        _store.WriteBatch(_entidade, ids.Select(id => (IReadOnlyList<KeyValuePair<string, object?>>)new KeyValuePair<string, object?>[] { new("id", id) }).ToList(), deleted: true);
    }

    /// <summary>Apaga as referências gravadas por essas propostas (as importadas do Excel ficam). Devolve quantas.</summary>
    public int ApagarDasPropostas(IReadOnlyCollection<string> propostas)
    {
        var conjunto = propostas.ToHashSet();
        // leitura leve (id e proposta), sem montar a base inteira
        var ids = _store.ReadLatest(_entidade, "id, proposta_id", r => (Id: Fmt.S(r, 0), Proposta: Fmt.S(r, 1)))
            .Where(r => r.Proposta.Length > 0 && conjunto.Contains(r.Proposta)).Select(r => r.Id).ToList();
        if (ids.Count > 0)
            _store.WriteBatch(_entidade, ids.Select(id => (IReadOnlyList<KeyValuePair<string, object?>>)new KeyValuePair<string, object?>[] { new("id", id) }).ToList(), deleted: true);
        return ids.Count;
    }

    // ================= corrigir uma importação (colunas trocadas) =================

    /// <summary>As referências vindas de planilha, pelo dia (horário local) em que foram gravadas pela última vez.</summary>
    public Dictionary<DateOnly, List<ReferenciaDeCusto>> ImportadasPorDia()
    {
        var ultimo = new Dictionary<string, (long Ts, bool Apagado)>();
        foreach (var (id, ts, apagado, _) in _store.ReadHistory(_entidade, "id", r => Fmt.S(r, 0)))
            ultimo[id] = (ts, apagado);
        return Todas()
            .Where(r => r.Origem == OrigemPlanilha && ultimo.TryGetValue(r.Id, out var u) && !u.Apagado)
            .GroupBy(r => DateOnly.FromDateTime(new DateTime(ultimo[r.Id].Ts, DateTimeKind.Utc).ToLocalTime()))
            .ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>
    /// Troca o Aplicador pelo Market Segments (e vice-versa) nas referências
    /// importadas no dia — para a planilha que veio com as duas colunas
    /// invertidas. Antes, guarda o backup da base. Devolve quantas mudaram.
    /// </summary>
    public int InverterAplicadorEMercado(DateOnly dia, string usuario)
    {
        var doDia = ImportadasPorDia().GetValueOrDefault(dia) ?? new();
        if (doDia.Count == 0) return 0;
        var pasta = PastaDosBackups;
        Directory.CreateDirectory(pasta);
        var carimbo = DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
        File.WriteAllBytes(Path.Combine(pasta, $"{_nomeDoBackup}_{carimbo}_antes_da_inversao.xlsx"), Planilha(Todas()));
        foreach (var r in doDia) (r.Aplicador, r.MarketSegments) = (r.MarketSegments, r.Aplicador);
        GravarVarias(doDia);
        File.AppendAllText(Path.Combine(pasta, "correcoes.log"),
            $"{DateTime.Now:dd/MM/yyyy HH:mm:ss}\t{usuario}\tinverteu Aplicador e Market Segments\t{doDia.Count} referência(s) importadas em {dia:dd/MM/yyyy}{Environment.NewLine}");
        return doDia.Count;
    }

    // ================= excluir a base (administrador, com senha e backup) =================

    /// <summary>SHA-256 da senha de excluir a base (a senha não fica escrita no código).</summary>
    private const string HashDaSenhaDeExcluir = "a71dfc358f9ab5bb22c517cd4348e77ac0ed3ae9a101588d750ba11e42ec4de3";

    public static bool SenhaDeExcluirConfere(string? digitada)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes((digitada ?? "").Trim()));
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(HashDaSenhaDeExcluir));
    }

    /// <summary>Onde ficam os backups: na pasta de dados do sistema, em backups\referencias_de_preco (ou \referencias_ventiladores).</summary>
    public string PastaDosBackups => Path.Combine(_store.Folder, "backups", _nomeDoBackup);

    /// <summary>
    /// Limpa a lista inteira. Antes, grava o backup na pasta de dados: a
    /// planilha (as colunas da importação: arrastar de volta restaura a lista)
    /// e um .zip com os arquivos como estavam. Sem o backup gravado, não apaga.
    /// </summary>
    public (int Apagadas, string Planilha, string Arquivos) ExcluirBase(string usuario)
    {
        var todas = Todas();
        var pasta = PastaDosBackups;
        Directory.CreateDirectory(pasta);
        var carimbo = DateTime.Now.ToString("yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var planilha = Path.Combine(pasta, $"{_nomeDoBackup}_{carimbo}.xlsx");
        var arquivos = Path.Combine(pasta, $"{_nomeDoBackup}_{carimbo}_arquivos.zip");

        File.WriteAllBytes(planilha, Planilha(todas));
        System.IO.Compression.ZipFile.CreateFromDirectory(_store.PastaDa(_entidade), arquivos);
        if (!File.Exists(planilha) || new FileInfo(planilha).Length == 0 || !File.Exists(arquivos))
            throw new InvalidOperationException("o backup não foi gravado; nada foi apagado.");

        File.AppendAllText(Path.Combine(pasta, "exclusoes.log"),
            $"{DateTime.Now:dd/MM/yyyy HH:mm:ss}\t{usuario}\t{todas.Count} referência(s)\t{Path.GetFileName(planilha)}\t{Path.GetFileName(arquivos)}{Environment.NewLine}");

        _store.Clear(_entidade);
        return (todas.Count, planilha, arquivos);
    }

    /// <summary>Um backup da base (o .zip com os arquivos), com o que o registro de exclusões diz dele.</summary>
    public sealed record BackupDeReferencias(string Arquivo, DateTime Quando, string Usuario, string Quantas);

    /// <summary>Os backups na pasta de dados, do mais novo ao mais antigo.</summary>
    public List<BackupDeReferencias> Backups()
    {
        var pasta = PastaDosBackups;
        if (!Directory.Exists(pasta)) return new();
        var registro = new Dictionary<string, (string Usuario, string Quantas)>(StringComparer.OrdinalIgnoreCase);
        var log = Path.Combine(pasta, "exclusoes.log");
        if (File.Exists(log))
            foreach (var linha in File.ReadAllLines(log))
            {
                var c = linha.Split('\t');
                if (c.Length >= 5) registro[c[4].Trim()] = (c[1], c[2]);
            }
        return Directory.EnumerateFiles(pasta, $"{_nomeDoBackup}_*_arquivos.zip")
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.Name, StringComparer.Ordinal)
            .Select(f =>
            {
                var (u, q) = registro.TryGetValue(f.Name, out var r) ? r : ("", "");
                return new BackupDeReferencias(f.Name, f.LastWriteTime, u, q);
            })
            .ToList();
    }

    /// <summary>Devolve à lista o que estava no backup (junta com o que foi gravado depois). Devolve quantas referências há agora.</summary>
    public int RestaurarBackup(string arquivo)
    {
        // só um dos backups listados (nada de caminho vindo de fora)
        var b = Backups().FirstOrDefault(x => x.Arquivo == arquivo) ?? throw new InvalidOperationException("backup não encontrado na pasta.");
        _store.RestaurarDe(_entidade, Path.Combine(PastaDosBackups, b.Arquivo));
        return Todas().Count;
    }

    /// <summary>A lista em planilha, nas colunas desta base (a exportação da tela e o backup).</summary>
    public byte[] Planilha(IEnumerable<ReferenciaDeCusto> refs) =>
        AfmHsa.Data.Planilha.Xlsx("Referências", ColunasDaBase.Select(c => c.Nome).ToList(),
            refs.Select(r => (IReadOnlyList<string>)ColunasDaBase.Select(c => Campos[c.Nome].Ler(r)).ToList()).ToList());

    /// <summary>Como cada coluna da planilha sai da referência e volta para ela (exportar e importar).</summary>
    private static readonly Dictionary<string, (Func<ReferenciaDeCusto, string> Ler, Action<ReferenciaDeCusto, string> Escrever)> Campos = new()
    {
        ["Proposta"] = (r => r.Proposta, (r, v) => r.Proposta = v),
        ["Revisão"] = (r => r.Revisao, (r, v) => r.Revisao = v),
        ["Cliente"] = (r => r.Cliente, (r, v) => r.Cliente = v),
        ["Plantas"] = (r => r.Plantas, (r, v) => r.Plantas = v),
        ["Estado"] = (r => r.Estado, (r, v) => r.Estado = v),
        ["Intercompany"] = (r => r.Intercompany, (r, v) => r.Intercompany = v),
        ["Part Number"] = (r => r.PartNumber, (r, v) => r.PartNumber = v),
        ["Modelo"] = (r => r.Modelo, (r, v) => r.Modelo = v),
        ["Serial Number"] = (r => r.SerialNumber, (r, v) => r.SerialNumber = v),
        ["Quantidade"] = (r => r.Quantidade.ToString("0.##"), (r, v) => r.Quantidade = Numero(v) ?? 0m),
        ["Valor unitário líquido"] = (r => r.PrecoUnitLiquido.ToString("0.00"), (r, v) => r.PrecoUnitLiquido = Numero(v) ?? 0m),
        ["Valor total líquido"] = (r => r.PrecoTotalLiquido.ToString("0.00"), (r, v) => r.PrecoTotalLiquido = Numero(v) ?? 0m),
        ["Data"] = (r => r.DataComoData?.ToString("dd/MM/yyyy") ?? "", (r, v) => r.Data = DataIso(v)),
        ["Custo unit."] = (r => r.Valor.ToString("0.00"), (r, v) => r.Valor = Numero(v) ?? 0m),
        ["TA"] = (r => r.Ta.ToString("0.00"), (r, v) => r.Ta = Numero(v) ?? 0m),
        ["Contenção"] = (r => r.Contencao.ToString("0.00"), (r, v) => r.Contencao = Numero(v) ?? 0m),
        ["Descrição"] = (r => r.Descricao, (r, v) => r.Descricao = v),
        ["Nº AF"] = (r => r.NumeroAf, (r, v) => r.NumeroAf = v),
        ["Vendido por"] = (r => r.VendaPor, (r, v) => r.VendaPor = VendaPorDe(v)),
        ["Valor total do pacote"] = (r => r.ValorPacote > 0 ? r.ValorPacote.ToString("0.00") : "", (r, v) => r.ValorPacote = Numero(v) ?? 0m),
        ["Qtd. itens do pacote"] = (r => r.QtdItensPacote > 0 ? r.QtdItensPacote.ToString("0.##") : "", (r, v) => r.QtdItensPacote = Numero(v) ?? 0m),
        ["Base do custo"] = (r => r.BaseDoCusto, (r, v) => r.BaseDoCusto = BaseDe(v)),
        ["Moeda"] = (r => r.MoedaDoPreco.Codigo(), (r, v) => r.Moeda = Moedas.Ler(v).Codigo()),
        ["Moeda do custo"] = (r => r.MoedaDoCusto.Codigo(), (r, v) => r.MoedaCusto = Moedas.Ler(v).Codigo()),
        ["Último fornecimento / Original"] = (r => r.UltimoFornecimento, (r, v) => r.UltimoFornecimento = v),
        ["Escopo"] = (r => r.Escopo, (r, v) => r.Escopo = v),
        ["Aplicador"] = (r => r.Aplicador, (r, v) => r.Aplicador = v),
        ["Market Segments"] = (r => r.MarketSegments, (r, v) => r.MarketSegments = v),
        ["OBS"] = (r => r.Obs, (r, v) => r.Obs = v),
        // as colunas da base de ventiladores
        ["CRM"] = (r => r.Crm, (r, v) => r.Crm = v),
        ["Modelo do equipamento"] = (r => r.Modelo, (r, v) => r.Modelo = v),
        ["Valor Total (líquido)"] = (r => r.PrecoTotalLiquido > 0 ? r.PrecoTotalLiquido.ToString("0.00") : "", (r, v) => r.PrecoTotalLiquido = Numero(v) ?? 0m),
        ["Status"] = (r => r.Status, (r, v) => r.Status = v),
        ["Localização"] = (r => r.Localizacao, (r, v) => r.Localizacao = v),
        ["Valor em Reais"] = (r => r.ValorEmReais > 0 ? r.ValorEmReais.ToString("0.00") : "", (r, v) => r.ValorReais = Numero(v) ?? 0m),
    };

    // ================= planilha =================

    /// <summary>As colunas da planilha, na ordem da tela; os apelidos aceitos vêm depois do nome.</summary>
    public static readonly (string Nome, string[] Apelidos)[] Colunas =
    {
        ("Proposta", new[] { "proposta", "nossa referencia", "codigo", "codigo da proposta" }),
        ("Revisão", new[] { "revisao", "rev" }),
        ("Cliente", new[] { "cliente" }),
        ("Plantas", new[] { "plantas", "planta", "unidade do cliente" }),
        ("Estado", new[] { "estado", "uf" }),
        ("Intercompany", new[] { "intercompany", "unidade", "bu", "unidade howden" }),
        ("Part Number", new[] { "part number", "partnumber", "pn", "codigo da peca" }),
        ("Modelo", new[] { "modelo", "modelo do equipamento", "modelo do compressor", "modelo do ventilador" }),
        ("Serial Number", new[] { "serial number", "serial", "sn", "s/n", "numero de serie", "n de serie", "no de serie" }),
        ("Quantidade", new[] { "quantidade", "qtd", "qtde", "quant" }),
        ("Valor unitário líquido", new[] { "valor unitario liquido", "valor unit liquido", "preco unitario liquido", "preco unitario", "valor unitario", "unitario liquido" }),
        ("Valor total líquido", new[] { "valor total liquido", "preco total liquido", "valor total", "preco total", "total liquido" }),
        ("Data", new[] { "data", "data da proposta" }),
        ("Custo unit.", new[] { "custo unit (r$)", "custo unit", "custo unitario", "custo unit r$", "custo" }),
        ("TA", new[] { "ta (r$)", "ta", "ta r$" }),
        ("Contenção", new[] { "contencao", "contencao (r$)", "contencao r$" }),
        ("Descrição", new[] { "descricao", "descricao da peca" }),
        ("Nº AF", new[] { "n af", "numero da af", "no af", "af", "n da af", "numero af" }),
        ("Vendido por", new[] { "vendido por", "venda por", "item ou total", "item/pacote", "por item ou total" }),
        ("Valor total do pacote", new[] { "valor total do pacote", "valor do pacote", "pacote" }),
        ("Qtd. itens do pacote", new[] { "qtd itens do pacote", "quantidade de itens do pacote", "qtd total de itens", "quantidade total de itens", "itens do pacote" }),
        ("Base do custo", new[] { "base do custo", "cotacao ou estimado", "custo cotado ou estimado", "cotado/estimado" }),
        ("Moeda", new[] { "moeda", "moeda do preco", "moeda da venda" }),
        ("Moeda do custo", new[] { "moeda do custo", "moeda custo", "moeda do custo e ta" }),
    };

    /// <summary>As colunas da base de ventiladores (as que a equipe pediu), na ordem da tela.</summary>
    public static readonly (string Nome, string[] Apelidos)[] ColunasVentiladores =
    {
        ("Cliente", new[] { "cliente" }),
        ("CRM", new[] { "crm", "numero do crm", "n crm", "oportunidade crm", "numero crm" }),
        ("Data", new[] { "data", "data da proposta" }),
        ("Modelo do equipamento", new[] { "modelo do equipamento", "modelo", "modelo do ventilador" }),
        ("Último fornecimento / Original", new[] { "ultimo fornecimento / original", "ultimo fornecimento original", "ultimo fornecimetno / original", "ultimo fornecimento", "original" }),
        ("Part Number", new[] { "part number", "partnumber", "pn", "codigo da peca" }),
        ("Valor Total (líquido)", new[] { "valor total (liquido)", "valor total liquido", "valor total", "preco total liquido", "total liquido" }),
        ("Escopo", new[] { "escopo", "tipo da oferta", "escopo de fornecimento" }),
        ("Moeda", new[] { "moeda", "moeda do preco", "moeda da venda" }),
        ("Aplicador", new[] { "aplicador", "elaborado por", "responsavel" }),
        ("Market Segments", new[] { "market segments", "market segment", "segmento de mercado", "segmentos de mercado", "segmento" }),
        ("OBS", new[] { "obs", "observacao", "observacoes", "obs." }),
        ("Status", new[] { "status", "situacao" }),
        ("Localização", new[] { "localizacao", "local", "cidade", "localidade" }),
        ("Valor em Reais", new[] { "valor em reais", "valor em r$", "valor r$", "valor (r$)", "valor reais" }),
    };

    /// <summary>Colunas que podem faltar na planilha sem aviso.</summary>
    private static readonly HashSet<string> Opcionais = new()
    {
        "Moeda", "Moeda do custo", "Contenção", "Modelo", "Serial Number", "Último fornecimento / Original", "Escopo", "Aplicador", "Market Segments", "OBS",
        // ventiladores: só o cliente e o que identifica o item (modelo / part number) importam
        "CRM", "Data", "Modelo do equipamento", "Part Number", "Valor Total (líquido)", "Status", "Localização", "Valor em Reais",
    };

    private static string ChaveDaColuna(string s) =>
        new(Textos.Simples(s).Replace('º', 'o').Replace('ª', 'a').Where(c => char.IsLetterOrDigit(c) || c == ' ').ToArray());

    /// <summary>
    /// Lê a planilha (xlsx, xls ou csv) e grava as referências. A mesma linha
    /// (proposta, revisão, cliente e part number) importada de novo atualiza
    /// a que já existe, em vez de duplicar.
    /// </summary>
    public (int Gravadas, List<string> Avisos) Importar(byte[] arquivo, string nome, string usuario)
    {
        var avisos = new List<string>();
        var (cab, linhas) = ImportService.LerPlanilha(arquivo, nome);
        var indice = new Dictionary<string, int>();
        for (var i = 0; i < cab.Length; i++)
        {
            var h = ChaveDaColuna(cab[i]);
            foreach (var (col, apelidos) in ColunasDaBase)
                if (!indice.ContainsKey(col) && (ChaveDaColuna(col) == h || apelidos.Any(a => ChaveDaColuna(a) == h))) { indice[col] = i; break; }
        }
        // compressor: o part number identifica a peça; ventilador: o part number, o modelo ou a descrição
        var chaves = DeVentiladores ? new[] { "Part Number", "Modelo do equipamento", "Cliente" } : new[] { "Part Number" };
        if (!chaves.Any(indice.ContainsKey))
            return (0, new List<string> { $"A planilha não tem a coluna \"{string.Join("\", \"", chaves)}\". Baixe o modelo para ver as colunas." });
        foreach (var (col, _) in ColunasDaBase.Where(c => !Opcionais.Contains(c.Nome) && !indice.ContainsKey(c.Nome)))
            avisos.Add($"Coluna \"{col}\" não encontrada (fica vazia).");

        string C(string[] l, string col) => indice.TryGetValue(col, out var i) && i < l.Length ? (l[i] ?? "").Trim() : "";
        var novas = new List<ReferenciaDeCusto>();
        var n = 1;
        foreach (var l in linhas)
        {
            n++;
            if (chaves.All(k => C(l, k).Length == 0)) continue;
            var r = new ReferenciaDeCusto { Origem = OrigemPlanilha, Usuario = usuario };
            foreach (var (col, _) in ColunasDaBase)
                if (indice.ContainsKey(col)) Campos[col].Escrever(r, C(l, col));
            r.Moeda = Moedas.Ler(r.Moeda).Codigo();
            r.MoedaCusto = Moedas.Ler(r.MoedaCusto).Codigo();
            if (r.PrecoTotalLiquido == 0m && r.PrecoUnitLiquido > 0m && r.Quantidade > 0m) r.PrecoTotalLiquido = r.PrecoUnitLiquido * r.Quantidade;
            if (r.PrecoUnitLiquido == 0m && r.PrecoTotalLiquido > 0m && r.Quantidade > 0m) r.PrecoUnitLiquido = Math.Round(r.PrecoTotalLiquido / r.Quantidade, 2);
            if (C(l, "Data").Length > 0 && r.Data.Length == 0) avisos.Add($"Linha {n}: data \"{C(l, "Data")}\" não entendida.");
            // a moeda é o real e não veio o valor em reais: é o próprio total
            if (DeVentiladores && r.ValorReais == 0m && r.MoedaDoPreco == AfmHsa.Data.Moeda.Brl) r.ValorReais = r.PrecoTotalLiquido;
            r.Id = "pl-" + (DeVentiladores
                ? Hash($"v|{Textos.Simples(r.Cliente)}|{Textos.Simples(r.Crm)}|{r.Data}|{Textos.Simples(r.Modelo)}|{IntelligenceService.NormPn(r.PartNumber)}|{Textos.Simples(r.Localizacao)}|{Textos.Simples(r.Escopo)}")
                : Hash($"{r.Proposta}|{r.Revisao}|{r.Cliente}|{IntelligenceService.NormPn(r.PartNumber)}|{r.Plantas}"
                       + (r.SerialNumber.Length > 0 ? $"|{Textos.Simples(r.SerialNumber)}" : "")));
            novas.Add(r);
        }
        // a mesma linha duas vezes na planilha: fica a última
        novas = novas.GroupBy(r => r.Id).Select(g => g.Last()).ToList();
        if (novas.Count > 0) GravarVarias(novas);
        return (novas.Count, avisos);
    }

    /// <summary>O modelo da planilha de importação desta base, com uma linha de exemplo.</summary>
    public byte[] Modelo() => Planilha(new[]
    {
        DeVentiladores
            ? new ReferenciaDeCusto
            {
                Cliente = "Suzano", Crm = "OPP-104577", Data = "2026-11-18", Modelo = "SIROCCO 1250 BC", UltimoFornecimento = "Último fornecimento",
                PartNumber = "", PrecoTotalLiquido = 385000m, Escopo = "Ventilador completo", Moeda = "BRL", Aplicador = "Adriana S",
                MarketSegments = "Celulose e papel", Obs = "", Status = "Enviada", Localizacao = "Aracruz/ES", ValorReais = 385000m,
            }
            : new ReferenciaDeCusto
            {
                Proposta = "HSA2026-0147", Revisao = "2", Cliente = "Vale", Plantas = "São Luís", Estado = "MA", Intercompany = "HSA-SP",
                PartNumber = "HW-NAC-A", Modelo = "VX 2025", SerialNumber = "SN-123456", Quantidade = 3, PrecoUnitLiquido = 3853.22m, PrecoTotalLiquido = 11559.66m,
                Data = "2026-11-05", Valor = 2100m, Descricao = "Rolamento", NumeroAf = "AF-12345", VendaPor = "pacote", ValorPacote = 25000m, QtdItensPacote = 8,
                BaseDoCusto = Cotacao, Moeda = "BRL", MoedaCusto = "BRL",
            },
    });

    public const string Cotacao = "cotação";
    public const string Estimado = "estimado";

    /// <summary>"item", "por item", "unitário" → item; "total", "pacote", "kit" → pacote.</summary>
    public static string VendaPorDe(string? texto)
    {
        var t = Textos.Simples(texto);
        if (t.Length == 0) return "";
        return t.Contains("pacote") || t.Contains("total") || t.Contains("kit") || t.Contains("lote") ? "pacote" : "item";
    }

    /// <summary>"cotação", "cotado", "quote" → cotação; "estimado", "estimativa" → estimado.</summary>
    public static string BaseDe(string? texto)
    {
        var t = Textos.Simples(texto);
        if (t.Length == 0) return "";
        return t.StartsWith("cot") || t.Contains("quot") ? Cotacao : t.StartsWith("est") ? Estimado : "";
    }

    private static string Hash(string s) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s.ToUpperInvariant())))[..20].ToLowerInvariant();

    /// <summary>"1.234,56", "1234.56", "R$ 1.234,56" ou o número do Excel.</summary>
    public static decimal? Numero(string? texto)
    {
        var t = new string((texto ?? "").Where(c => char.IsDigit(c) || c is ',' or '.' or '-').ToArray());
        if (t.Length == 0) return null;
        var virgula = t.LastIndexOf(',');
        var ponto = t.LastIndexOf('.');
        if (virgula >= 0 && ponto >= 0)
            t = virgula > ponto ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
        else if (virgula >= 0)
            t = t.Replace(',', '.');
        else if (ponto >= 0 && t.Count(c => c == '.') > 1)
            t = t.Replace(".", "");
        return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// <summary>dd/MM/yyyy, yyyy-MM-dd ou o número de série do Excel → yyyy-MM-dd ("" = não entendida).</summary>
    public static string DataIso(string? texto)
    {
        var t = (texto ?? "").Trim();
        if (t.Length == 0) return "";
        string[] formatos = { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy", "dd-MM-yyyy", "dd.MM.yyyy", "yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm:ss" };
        if (DateTime.TryParseExact(t, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (double.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var serie) && serie is > 20000 and < 80000)
            return DateTime.FromOADate(serie).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return "";
    }
}


/// <summary>
/// As referências de preço e custo dos ventiladores (entidade
/// "referencias_ventiladores"): as propostas de ventilador salvam aqui, e não
/// na base de partes e peças de compressor.
/// </summary>
public sealed class ReferenciaVentiladorRepository : ReferenciaDeCustoRepository
{
    public ReferenciaVentiladorRepository(ParquetStore store)
        : base(store, "referencias_ventiladores", "referencias_ventiladores", ColunasVentiladores, true) { }
}
