using System.Text;
using AfmHsa.Models;

namespace AfmHsa.Data;

/// <summary>
/// Importação da base instalada no modelo novo (a planilha da base de
/// equipamentos): Accountid, ID equipamento, Segmento, Cliente, Site, Cidade, UF, País, Tipo, Fabricante,
/// Modelo, Nº referência, Nº de série, Tag / item, Ano, Situação (campo),
/// Status (fonte), Aplicação, Detalhe da aplicação, Aplicação na fonte,
/// Fontes, ID AFM_HSA, Código interno, Endereço e Quantidade (quantos
/// equipamentos iguais a linha representa; vazia = 1).
///
/// O Accountid é o código da planta: as linhas com o mesmo Accountid são a
/// mesma planta, e reimportar com outro nome atualiza a planta (o código fica
/// como histórico). O ID equipamento é o código do equipamento: vira o id do
/// registro, e reimportar atualiza o mesmo equipamento. Sem eles, vale a
/// regra antiga (cliente + site + cidade + UF; ID AFM_HSA / série / tag).
///
/// Primeiro analisa (nada é gravado): Cliente, Site, Cidade e UF são
/// obrigatórios; a planta é o cliente + site + cidade + UF, e uma planta não
/// se repete — se já existe, os equipamentos vão para ela. O mesmo cliente em
/// outras cidades são outras plantas (a Gerdau tem várias); o mesmo cliente na
/// mesma cidade com outro nome de site aparece em "possíveis repetidas" e, por
/// padrão, junta na planta que já existe (dá para marcar que é outra planta).
/// Equipamentos repetidos (mesmo ID AFM_HSA, ou mesma planta com o mesmo nº de
/// série ou tag) entram uma vez só. A localização no mapa vem do Endereço;
/// sem ele (ou não encontrado), da Cidade; depois do Estado; por fim do País.
/// </summary>
public static class ImportacaoDaBase
{
    public static readonly string[] Colunas =
    {
        "Accountid", "ID equipamento", "Segmento", "Cliente", "Site", "Cidade", "UF", "País", "Tipo", "Fabricante", "Modelo", "Nº referência",
        "Nº de série", "Tag / item", "Ano", "Situação (campo)", "Status (fonte)", "Aplicação", "Detalhe da aplicação",
        "Aplicação na fonte", "Fontes", "ID AFM_HSA", "Código interno", "Endereço", "Quantidade",
    };

    /// <summary>As colunas que identificam a planta: nenhuma é obrigatória, mas a linha sem alguma fica listada como incompleta.</summary>
    public static readonly string[] DaPlanta = { "Cliente", "Site", "Cidade", "UF" };

    /// <summary>Uma linha da planilha, já lida pelas colunas do modelo.</summary>
    public sealed record Linha(int Numero, IReadOnlyDictionary<string, string> Campos)
    {
        public string this[string coluna] => Campos.TryGetValue(coluna, out var v) ? v : "";
        public string Cliente => this["Cliente"];
        public string Site => this["Site"];
        public string Cidade => this["Cidade"];
        /// <summary>A sigla do estado em maiúsculas ("sp" → "SP"); fora do Brasil, o nome como veio ("Antofagasta").</summary>
        public string Uf => this["UF"].Trim() is { Length: <= 3 } s ? s.ToUpperInvariant() : this["UF"].Trim();
        public string AccountId => this["Accountid"];
        public string IdEquipamento => this["ID equipamento"];
    }

    /// <summary>Uma planta da importação: a que já existe no sistema (UnidadeId) ou uma nova.</summary>
    public sealed class Planta
    {
        public string Chave = "";
        public string Cliente = "", Site = "", Cidade = "", Uf = "", Pais = "", Segmento = "", AccountId = "", Endereco = "";
        /// <summary>A planta já cadastrada no sistema; vazio = nova.</summary>
        public string UnidadeId = "";
        public string UnidadeExistente = "";
        public int Equipamentos;
        public bool CidadeConhecida = true;
        /// <summary>A planta já tem a posição marcada à mão no mapa (não precisa confirmar).</summary>
        public bool PosicaoManual;
        /// <summary>O mapa precisa que a pessoa confirme a localização (cidade/UF não encontradas).</summary>
        /// <summary>Com endereço, o mapa procura por ele (e depois cidade, estado, país): não precisa confirmar aqui.</summary>
        public bool PedeLocalizacao => !CidadeConhecida && !PosicaoManual && Endereco.Length == 0 && MapaDasPlantas.EhBrasil(Pais);
        public string Rotulo => string.Join(" — ", new[] { Cliente, Site }.Where(x => x.Length > 0)) is { Length: > 0 } r ? r : "(sem cliente)";
        /// <summary>A planta já cadastrada com que esta (parecida) deve juntar; vazio = nenhuma.</summary>
        public string UnidadeProvavel = "";
    }

    /// <summary>
    /// Uma planta com o mesmo cliente, cidade e UF de outra, mas com outro nome de
    /// site: provavelmente a mesma (grafia diferente). Junta na "Destino", a não
    /// ser que a pessoa marque que é outra planta.
    /// </summary>
    public sealed record Parecida(string Chave, string Cliente, string Site, string Cidade, string Uf, string DestinoChave, string Destino, bool DestinoJaCadastrado, int Equipamentos);

    /// <summary>Uma linha sem alguma coluna da planta (entra assim mesmo).</summary>
    public sealed record Incompleta(int Linha, string Motivo, string Resumo);

    /// <summary>A localização confirmada de uma planta: a cidade/UF corrigidas e/ou a posição (latitude, longitude).</summary>
    public sealed record Localizacao(string Cidade, string Uf, double? Lat, double? Lon);

    public sealed record Repetido(int Linha, int RepeteLinha, string Planta, string Identificacao, bool JaNaBase);

    public sealed class Plano
    {
        public List<string> ColunasFaltando = new();
        public List<string> ColunasDesconhecidas = new();
        public int TotalDeLinhas;
        public List<Linha> Validas = new();
        public List<Incompleta> Incompletas = new();
        public Dictionary<string, Planta> Plantas = new();
        public List<Parecida> Parecidas = new();
        public List<Repetido> Repetidos = new();
        /// <summary>Linha → chave da planta (sem as junções das parecidas).</summary>
        public Dictionary<int, string> PlantaDaLinha = new();
        /// <summary>Linha → id do registro da base que ela atualiza (mesmo ID AFM_HSA / série / tag já gravado).</summary>
        public Dictionary<int, string> Atualiza = new();
        public HashSet<int> Ignoradas = new();
        /// <summary>Linhas cujo "já está na base" veio da planta parecida (só vale se ela juntar).</summary>
        public HashSet<int> AtualizaPelaParecida = new();

        public IEnumerable<Planta> Novas => Plantas.Values.Where(p => p.UnidadeId.Length == 0);
        public IEnumerable<Planta> Existentes => Plantas.Values.Where(p => p.UnidadeId.Length > 0);
        public int AImportar => Validas.Count - Ignoradas.Count;
    }

    // ---------------------------------------------------------------------

    /// <summary>Cabeçalho comparável: sem acento, sem "º", sem pontuação ("Nº de série" → "n de serie").</summary>
    public static string ChaveDaColuna(string s)
    {
        var t = Textos.Simples((s ?? "").Replace('º', ' ').Replace('°', ' ').Replace('ª', ' '));
        var sb = new StringBuilder();
        foreach (var ch in t) sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Outros jeitos de escrever o cabeçalho de uma coluna → a chave da coluna do modelo.</summary>
    private static readonly Dictionary<string, string> Apelidos = new()
    {
        ["account id"] = "accountid", ["account"] = "accountid", ["id da conta"] = "accountid",
        ["id do equipamento"] = "id equipamento", ["id equip"] = "id equipamento", ["equipamento id"] = "id equipamento",
        ["n de referencia"] = "n referencia", ["numero de referencia"] = "n referencia",
        ["n serie"] = "n de serie", ["numero de serie"] = "n de serie",
        ["tag"] = "tag item", ["tag item"] = "tag item",
        ["id afmhsa"] = "id afm hsa",
        ["endereco completo"] = "endereco", ["logradouro"] = "endereco", ["address"] = "endereco", ["direccion"] = "endereco", ["rua"] = "endereco",
        ["country"] = "pais",
        ["qtd"] = "quantidade", ["qtde"] = "quantidade", ["quant"] = "quantidade", ["quantity"] = "quantidade", ["qty"] = "quantidade",
        ["qtd de equipamentos"] = "quantidade", ["quantidade de equipamentos"] = "quantidade",
    };

    private static string ChaveDoCabecalho(string s) { var k = ChaveDaColuna(s); return Apelidos.TryGetValue(k, out var a) ? a : k; }

    /// <summary>O Accountid como pedaço de id ("ACC 001/2" → "ACC-001-2").</summary>
    public static string IdSeguro(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in (s ?? "").Trim()) sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-');
        return sb.ToString().Trim('-');
    }

    /// <summary>A chave da planta pelo Accountid.</summary>
    public static string ChaveDaConta(string accountId) => "acc|" + ChaveDaColuna(accountId);

    /// <summary>A chave da planta: cliente + site + cidade + UF, sem acento nem caixa.</summary>
    public static string ChaveDaPlanta(string cliente, string site, string cidade, string uf) =>
        $"{ChaveDaColuna(cliente)}|{ChaveDaColuna(site)}|{ChaveDaColuna(cidade)}|{(uf ?? "").Trim().ToUpperInvariant()}";

    private static string ChaveDoLugar(string cliente, string cidade, string uf) =>
        $"{ChaveDaColuna(cliente)}|{ChaveDaColuna(cidade)}|{(uf ?? "").Trim().ToUpperInvariant()}";

    public static Plano Analisar(string[] cabecalho, List<string[]> linhas, IReadOnlyList<Company> empresas,
        IReadOnlyList<ClientUnit> unidades, IReadOnlyList<InstalledBase> baseAtual, bool substituir,
        IReadOnlyDictionary<string, PosicaoDaPlanta>? manuais = null)
    {
        var plano = new Plano();
        var indice = new Dictionary<string, int>();
        for (int i = 0; i < cabecalho.Length; i++)
        {
            var k = ChaveDoCabecalho(cabecalho[i]);
            if (k.Length > 0 && !indice.ContainsKey(k)) indice[k] = i;
        }
        var esperadas = Colunas.ToDictionary(ChaveDaColuna, c => c);
        plano.ColunasFaltando = Colunas.Where(c => !indice.ContainsKey(ChaveDaColuna(c))).ToList();
        plano.ColunasDesconhecidas = cabecalho.Where(h => h.Trim().Length > 0 && !esperadas.ContainsKey(ChaveDoCabecalho(h))).ToList();

        // as plantas que o sistema já tem (cliente = nome da empresa; site = nome da unidade)
        var nomeDaEmpresa = empresas.GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First().Nome);
        var existentes = new Dictionary<string, ClientUnit>();
        var existentesPorLugar = new Dictionary<string, List<ClientUnit>>();
        foreach (var u in unidades)
        {
            if (u.AccountId.Trim().Length > 0) existentes.TryAdd(ChaveDaConta(u.AccountId), u);
            var cliente = nomeDaEmpresa.GetValueOrDefault(u.CompanyId, "");
            existentes.TryAdd(ChaveDaPlanta(cliente, u.NomeUnidade, u.Cidade, u.Estado), u);
            var lugar = ChaveDoLugar(cliente, u.Cidade, u.Estado);
            if (!existentesPorLugar.TryGetValue(lugar, out var l)) existentesPorLugar[lugar] = l = new();
            l.Add(u);
        }

        // equipamentos já na base (para não duplicar quando não substitui)
        var porId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var porSerieOuTag = new Dictionary<string, string>();
        if (!substituir)
            foreach (var b in baseAtual)
            {
                porId.TryAdd(b.Id, b.Id);
                if (b.IdEquipamento.Length > 0) porId.TryAdd(b.IdEquipamento, b.Id);
                if (b.IdAfmHsa.Length > 0) porId.TryAdd(b.IdAfmHsa, b.Id);
                var planta = b.ClientUnitId;
                if (b.SerialNo.Trim().Length > 0) porSerieOuTag.TryAdd($"{planta}|s|{ChaveDaColuna(b.SerialNo)}", b.Id);
                if (b.Tag.Trim().Length > 0) porSerieOuTag.TryAdd($"{planta}|t|{ChaveDaColuna(b.Tag)}", b.Id);
            }

        var vistosId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var vistosSerie = new Dictionary<string, int>();
        var lugaresDaImportacao = new Dictionary<string, string>();   // lugar → primeira chave de planta nova vista

        for (int n = 0; n < linhas.Count; n++)
        {
            var r = linhas[n];
            if (r.All(string.IsNullOrWhiteSpace)) continue;
            plano.TotalDeLinhas++;
            var numero = n + 2;   // a linha 1 é o cabeçalho
            var campos = new Dictionary<string, string>();
            foreach (var c in Colunas)
                campos[c] = indice.TryGetValue(ChaveDaColuna(c), out var i) && i < r.Length ? (r[i] ?? "").Trim() : "";
            var linha = new Linha(numero, campos);

            var faltam = DaPlanta.Where(c => linha[c].Length == 0).ToList();
            if (faltam.Count > 0) plano.Incompletas.Add(new Incompleta(numero, "Sem " + string.Join(", ", faltam), Resumo(linha)));
            plano.Validas.Add(linha);

            // a planta: pelo Accountid quando há; senão cliente + site + cidade + UF
            // (sem Accountid, sem cliente e sem site não há planta: o equipamento entra sem planta)
            var conta = linha.AccountId;
            var semPlanta = conta.Length == 0 && linha.Cliente.Length == 0 && linha.Site.Length == 0;
            var chaveDoNome = ChaveDaPlanta(linha.Cliente, linha.Site, linha.Cidade, linha.Uf);
            var chave = semPlanta ? "" : conta.Length > 0 ? ChaveDaConta(conta) : chaveDoNome;
            plano.PlantaDaLinha[numero] = chave;
            var p = semPlanta ? new Planta() : null;
            if (!semPlanta && !plano.Plantas.TryGetValue(chave, out p))
            {
                p = new Planta
                {
                    Chave = chave, Cliente = linha.Cliente, Site = linha.Site, Cidade = linha.Cidade, Uf = linha.Uf,
                    Pais = linha["País"], Segmento = linha["Segmento"], AccountId = conta, Endereco = linha["Endereço"],
                    CidadeConhecida = MapaDasPlantas.CidadeConhecida(linha.Cidade, linha.Uf),
                };
                // pelo Accountid; a planta antiga ainda sem código é achada pelo nome (e ganha o código)
                if (existentes.TryGetValue(chave, out var u) || (conta.Length > 0 && existentes.TryGetValue(chaveDoNome, out u) && u.AccountId.Trim().Length == 0))
                {
                    p.UnidadeId = u.Id; p.UnidadeExistente = u.NomeUnidade;
                    p.PosicaoManual = manuais?.ContainsKey(u.Id) == true;
                }
                plano.Plantas[chave] = p;

                // mesmo cliente, mesma cidade e UF, outro nome de site: provável repetição
                // (com Accountid não: o código diz se é a mesma planta)
                if (p.UnidadeId.Length == 0 && conta.Length == 0 && linha.Cliente.Length > 0 && (linha.Cidade.Length > 0 || linha.Uf.Length > 0))
                {
                    var lugar = ChaveDoLugar(linha.Cliente, linha.Cidade, linha.Uf);
                    if (existentesPorLugar.TryGetValue(lugar, out var mesmas) && mesmas.Count > 0)
                    {
                        var d = mesmas[0];
                        p.UnidadeProvavel = d.Id;
                        p.PosicaoManual = manuais?.ContainsKey(d.Id) == true || MapaDasPlantas.CidadeConhecida(d.Cidade, d.Estado);
                        plano.Parecidas.Add(new Parecida(chave, p.Cliente, p.Site, p.Cidade, p.Uf,
                            ChaveDaPlanta(nomeDaEmpresa.GetValueOrDefault(d.CompanyId, ""), d.NomeUnidade, d.Cidade, d.Estado),
                            $"{nomeDaEmpresa.GetValueOrDefault(d.CompanyId, "")} — {d.NomeUnidade} ({d.Cidade}/{d.Estado})", true, 0));
                    }
                    else if (lugaresDaImportacao.TryGetValue(lugar, out var primeira))
                    {
                        var d = plano.Plantas[primeira];
                        plano.Parecidas.Add(new Parecida(chave, p.Cliente, p.Site, p.Cidade, p.Uf, primeira,
                            $"{d.Cliente} — {d.Site} ({d.Cidade}/{d.Uf})", false, 0));
                    }
                    else lugaresDaImportacao[lugar] = chave;
                }
            }
            p!.Equipamentos++;

            // equipamento repetido: mesmo ID equipamento, mesmo ID AFM_HSA, ou mesma planta + nº de série / tag
            var idEq = linha.IdEquipamento;
            var idAfm = linha["ID AFM_HSA"];
            var serie = ChaveDaColuna(linha["Nº de série"]);
            var tag = ChaveDaColuna(linha["Tag / item"]);
            var ident = idEq.Length > 0 ? $"ID equipamento {idEq}" : idAfm.Length > 0 ? $"ID {idAfm}" : serie.Length > 0 ? $"série {linha["Nº de série"]}" : tag.Length > 0 ? $"tag {linha["Tag / item"]}" : "";
            int? repete = null;
            if (idEq.Length > 0) { if (vistosId.TryGetValue("eq|" + idEq, out var re)) repete = re; }
            else if (idAfm.Length > 0 && vistosId.TryGetValue(idAfm, out var ri)) repete = ri;
            else if (serie.Length > 0 && vistosSerie.TryGetValue($"{chave}|s|{serie}", out var rs)) repete = rs;
            else if (serie.Length == 0 && tag.Length > 0 && vistosSerie.TryGetValue($"{chave}|t|{tag}", out var rt)) repete = rt;
            if (repete is int rep)
            {
                plano.Ignoradas.Add(numero);
                plano.Repetidos.Add(new Repetido(numero, rep, p.Rotulo, ident, false));
                continue;
            }
            if (idEq.Length > 0) vistosId["eq|" + idEq] = numero;
            else
            {
                if (idAfm.Length > 0) vistosId[idAfm] = numero;
                if (serie.Length > 0) vistosSerie[$"{chave}|s|{serie}"] = numero;
                else if (tag.Length > 0) vistosSerie[$"{chave}|t|{tag}"] = numero;
            }

            // já está na base: atualiza o mesmo registro (não duplica)
            string? existente = null;
            var unidade = p.UnidadeId.Length > 0 ? p.UnidadeId : p.UnidadeProvavel;
            if (idEq.Length > 0) { if (porId.TryGetValue(idEq, out var e0)) existente = e0; }
            else if (idAfm.Length > 0 && porId.TryGetValue(idAfm, out var e1)) existente = e1;
            else if (unidade.Length > 0 && serie.Length > 0 && porSerieOuTag.TryGetValue($"{unidade}|s|{serie}", out var e2)) existente = e2;
            else if (unidade.Length > 0 && serie.Length == 0 && tag.Length > 0 && porSerieOuTag.TryGetValue($"{unidade}|t|{tag}", out var e3)) existente = e3;
            if (existente is not null)
            {
                plano.Atualiza[numero] = existente;
                if (p.UnidadeId.Length == 0 && idAfm.Length == 0 && idEq.Length == 0) plano.AtualizaPelaParecida.Add(numero);
                plano.Repetidos.Add(new Repetido(numero, 0, p.Rotulo, ident, true));
            }
        }

        // quantos equipamentos cada parecida traz
        for (int i = 0; i < plano.Parecidas.Count; i++)
            plano.Parecidas[i] = plano.Parecidas[i] with { Equipamentos = plano.Plantas[plano.Parecidas[i].Chave].Equipamentos };
        return plano;
    }

    private static string Resumo(Linha l) =>
        string.Join(" · ", new[] { l.Cliente, l.Site, l.Cidade, l.Uf, l["Modelo"], l["Nº de série"] }.Where(s => s.Length > 0)) is { Length: > 0 } s ? s : "(linha sem dados de planta)";

    // ---------------------------------------------------------------------

    public sealed record Resultado(int Equipamentos, int Atualizados, int PlantasNovas, int PlantasExistentes, int ClientesNovos, int ModelosNovos);

    /// <summary>
    /// Grava o plano: clientes e plantas novas, modelos novos no catálogo e os
    /// equipamentos da base. <paramref name="outrasPlantas"/> são as parecidas que
    /// a pessoa marcou como outra planta (as demais juntam na planta de destino).
    /// </summary>
    public static Resultado Aplicar(Plano plano, ISet<string> outrasPlantas, bool substituir, ParquetStore store,
        IReadOnlyList<Company> empresas, IReadOnlyList<ClientUnit> unidades, IReadOnlyList<Equipment> equipamentos,
        IReadOnlyDictionary<string, Localizacao>? locais = null, string usuario = "")
    {
        locais ??= new Dictionary<string, Localizacao>();
        // a cidade/UF confirmadas na conferência valem para a planta nova e para as linhas dela
        foreach (var (k, loc) in locais)
            if (plano.Plantas.TryGetValue(k, out var pc) && pc.UnidadeId.Length == 0)
            {
                if (loc.Cidade.Trim().Length > 0) pc.Cidade = loc.Cidade.Trim();
                if (loc.Uf.Trim().Length > 0) pc.Uf = loc.Uf.Trim().ToUpperInvariant();
            }
        var posicoes = new PosicaoDaPlantaRepository(store);
        // junções: parecida → destino (a não ser que seja outra planta)
        var juntar = plano.Parecidas.Where(p => !outrasPlantas.Contains(p.Chave)).ToDictionary(p => p.Chave, p => p.DestinoChave);
        string Destino(string chave)
        {
            for (int i = 0; i < 5 && juntar.TryGetValue(chave, out var d); i++) chave = d;
            return chave;
        }

        var empresaPorNome = empresas.GroupBy(e => ChaveDaColuna(e.Nome)).ToDictionary(g => g.Key, g => g.First().Id);
        var nomeDaEmpresa = empresas.GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First().Nome);
        var unidadePorChave = new Dictionary<string, string>();
        var unidadePorId = unidades.GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var u in unidades)
        {
            unidadePorChave.TryAdd(ChaveDaPlanta(nomeDaEmpresa.GetValueOrDefault(u.CompanyId, ""), u.NomeUnidade, u.Cidade, u.Estado), u.Id);
            if (u.AccountId.Trim().Length > 0) unidadePorChave.TryAdd(ChaveDaConta(u.AccountId), u.Id);
        }
        // as plantas achadas na análise (pelo Accountid, ou pelo nome a que ganha o código)
        foreach (var p in plano.Plantas.Values.Where(p => p.UnidadeId.Length > 0)) unidadePorChave.TryAdd(p.Chave, p.UnidadeId);
        var idsUsados = unidades.Select(u => u.Id).ToHashSet();

        var novasEmpresas = new List<IReadOnlyList<KeyValuePair<string, object?>>>();
        var novasUnidades = new List<IReadOnlyList<KeyValuePair<string, object?>>>();
        int plantasNovas = 0;

        var plantasAtualizadas = new HashSet<string>();
        string UnidadeDa(Planta p)
        {
            if (unidadePorChave.TryGetValue(p.Chave, out var id))
            {
                // com Accountid, a planta já cadastrada fica com os dados da planilha (o código é o mesmo; o nome pode ter mudado)
                if (p.AccountId.Length > 0 && plantasAtualizadas.Add(id) && unidadePorId.TryGetValue(id, out var ja))
                {
                    var clienteNovo = p.Cliente.Length > 0 ? p.Cliente : nomeDaEmpresa.GetValueOrDefault(ja.CompanyId, p.Site);
                    var kE = ChaveDaColuna(clienteNovo);
                    if (!empresaPorNome.TryGetValue(kE, out var eId))
                    {
                        eId = "co-" + Guid.NewGuid().ToString("N")[..8];
                        empresaPorNome[kE] = eId;
                        novasEmpresas.Add(R(("id", eId), ("nome", clienteNovo), ("segmento", p.Segmento), ("cidade", p.Cidade),
                            ("estado", p.Uf), ("regiao", RegiaoDa(p.Uf))));
                    }
                    novasUnidades.Add(R(("id", id), ("company_id", eId),
                        ("nome_unidade", p.Site.Length > 0 ? p.Site : ja.NomeUnidade), ("cidade", p.Cidade.Length > 0 ? p.Cidade : ja.Cidade),
                        ("estado", p.Uf.Length > 0 ? p.Uf : ja.Estado), ("segmento", p.Segmento.Length > 0 ? p.Segmento : ja.Segmento),
                        ("regiao", RegiaoDa(p.Uf.Length > 0 ? p.Uf : ja.Estado)), ("vendedor_id", ja.VendedorId), ("cnpj", ja.Cnpj),
                        ("account_id", p.AccountId),
                        // sem a coluna na planilha (ou em branco), o endereço e o país gravados ficam
                        ("endereco", p.Endereco.Length > 0 ? p.Endereco : ja.Endereco), ("pais", p.Pais.Length > 0 ? p.Pais : ja.Pais)));
                }
                // sem Accountid (achada pelo nome): só o endereço e o país da planilha entram na planta
                else if (p.AccountId.Length == 0 && unidadePorId.TryGetValue(id, out var pelaChave) && plantasAtualizadas.Add(id)
                         && ((p.Endereco.Length > 0 && p.Endereco != pelaChave.Endereco) || (p.Pais.Length > 0 && p.Pais != pelaChave.Pais)))
                {
                    novasUnidades.Add(R(("id", id), ("company_id", pelaChave.CompanyId), ("nome_unidade", pelaChave.NomeUnidade),
                        ("cidade", pelaChave.Cidade), ("estado", pelaChave.Estado), ("segmento", pelaChave.Segmento), ("regiao", pelaChave.Regiao),
                        ("vendedor_id", pelaChave.VendedorId), ("cnpj", pelaChave.Cnpj), ("account_id", pelaChave.AccountId),
                        ("endereco", p.Endereco.Length > 0 ? p.Endereco : pelaChave.Endereco), ("pais", p.Pais.Length > 0 ? p.Pais : pelaChave.Pais)));
                }
                return id;
            }
            var cliente = p.Cliente.Length > 0 ? p.Cliente : p.Site;
            var kEmp = ChaveDaColuna(cliente);
            if (!empresaPorNome.TryGetValue(kEmp, out var empId))
            {
                empId = "co-" + Guid.NewGuid().ToString("N")[..8];
                empresaPorNome[kEmp] = empId;
                novasEmpresas.Add(R(("id", empId), ("nome", cliente), ("segmento", p.Segmento), ("cidade", p.Cidade),
                    ("estado", p.Uf), ("regiao", RegiaoDa(p.Uf))));
            }
            // com Accountid, o id da planta sai do código: reimportar a base depois de excluí-la
            // devolve a mesma planta (os contatos e a posição no mapa continuam ligados a ela)
            id = p.AccountId.Length > 0 && IdSeguro(p.AccountId) is { Length: > 0 } seguro && !idsUsados.Contains("cu-" + seguro)
                ? "cu-" + seguro : "cu-" + Guid.NewGuid().ToString("N")[..8];
            idsUsados.Add(id);
            unidadePorChave[p.Chave] = id;
            plantasNovas++;
            novasUnidades.Add(R(("id", id), ("company_id", empId), ("nome_unidade", p.Site.Length > 0 ? p.Site : p.Cidade.Length > 0 ? p.Cidade : cliente), ("cidade", p.Cidade),
                ("estado", p.Uf), ("segmento", p.Segmento), ("regiao", RegiaoDa(p.Uf)), ("vendedor_id", ""), ("cnpj", ""), ("account_id", p.AccountId),
                ("endereco", p.Endereco), ("pais", p.Pais)));
            return id;
        }

        var modeloPorChave = equipamentos.GroupBy(e => ChaveDaColuna(e.Modelo)).ToDictionary(g => g.Key, g => g.First().Id);
        var novosModelos = new List<IReadOnlyList<KeyValuePair<string, object?>>>();
        int doc = equipamentos.Count;

        var registros = new List<IReadOnlyList<KeyValuePair<string, object?>>>();
        int atualizados = 0;
        var plantasUsadas = new HashSet<string>();
        foreach (var l in plano.Validas)
        {
            if (plano.Ignoradas.Contains(l.Numero)) continue;
            var chave = Destino(plano.PlantaDaLinha[l.Numero]);
            var planta = chave.Length > 0 && plano.Plantas.TryGetValue(chave, out var pl) ? pl : null;
            var unidadeId = planta is not null ? UnidadeDa(planta) : chave.Length > 0 ? unidadePorChave.GetValueOrDefault(chave, "") : "";
            if (unidadeId.Length > 0) plantasUsadas.Add(unidadeId);

            var modelo = l["Modelo"];
            var eqId = "";
            if (modelo.Length > 0 && !modeloPorChave.TryGetValue(ChaveDaColuna(modelo), out eqId))
            {
                eqId = "eq-" + Guid.NewGuid().ToString("N")[..8];
                modeloPorChave[ChaveDaColuna(modelo)] = eqId;
                doc++;
                novosModelos.Add(R(("id", eqId), ("doc_num", doc.ToString("D2")), ("tipo", l["Tipo"]), ("modelo", modelo),
                    ("nome", $"{l["Tipo"]} {modelo}".Trim()), ("aplicacao", l["Aplicação"]), ("segmento", Def(l["Segmento"], "Indústria")),
                    ("fabricante", l["Fabricante"]), ("valor_completo", "0")));
            }

            // a parecida marcada como outra planta não atualiza o equipamento da planta já cadastrada
            var atualiza = plano.Atualiza.TryGetValue(l.Numero, out var ex) &&
                           !(plano.AtualizaPelaParecida.Contains(l.Numero) && outrasPlantas.Contains(plano.PlantaDaLinha[l.Numero]));
            var id = atualiza ? ex!
                : l.IdEquipamento.Length > 0 ? l.IdEquipamento
                : l["ID AFM_HSA"].Length > 0 ? l["ID AFM_HSA"] : "ib-" + Guid.NewGuid().ToString("N")[..8];
            if (atualiza) atualizados++;
            var ano = l["Ano"];
            var situacao = l["Situação (campo)"];
            // juntada numa planta já cadastrada: os nomes dela
            var existente = planta is null ? unidadePorId.GetValueOrDefault(unidadeId) : null;
            var siteDaPlanta = planta?.Site ?? existente?.NomeUnidade ?? l.Site;
            var clienteDaPlanta = planta?.Cliente ?? (existente is not null ? nomeDaEmpresa.GetValueOrDefault(existente.CompanyId, l.Cliente) : l.Cliente);
            registros.Add(R(
                ("id", id),
                ("client_unit_id", unidadeId), ("equipment_id", eqId ?? ""),
                ("quantidade", QuantidadeDa(l["Quantidade"]).ToString(System.Globalization.CultureInfo.InvariantCulture)), ("ano_instalacao", int.TryParse(ano, out var a) ? a.ToString() : ""),
                ("criticidade", "média"), ("status", StatusDoMotor(situacao)), ("vendedor_id", ""),
                ("hp_fan_reference_id", ""), ("plant_name", siteDaPlanta),
                ("city", planta is not null && locais.ContainsKey(planta.Chave) ? planta.Cidade : l.Cidade),
                ("state", planta is not null && locais.ContainsKey(planta.Chave) ? planta.Uf : l.Uf),
                ("country", l["País"]), ("industry", l["Segmento"]), ("process", ""), ("site_unit", l.Site),
                ("product_type", l["Tipo"]), ("brand", l["Fabricante"]), ("model_family", modelo), ("designation", ""),
                ("contract_no", ""), ("serial_no", l["Nº de série"]), ("client_ref_no", ""), ("ga_drawing_no", ""),
                ("application_type", l["Aplicação"]), ("fans_per_boiler", ""), ("product_company", ""),
                ("install_year", ano), ("operating_status", situacao), ("end_customer", ""), ("client", clienteDaPlanta),
                ("client_country", ""), ("project_name", ""), ("ref_no", l["Nº referência"]), ("agent", ""),
                ("tag", l["Tag / item"]),
                ("status_fonte", l["Status (fonte)"]), ("detalhe_aplicacao", l["Detalhe da aplicação"]),
                ("aplicacao_fonte", l["Aplicação na fonte"]), ("fontes", l["Fontes"]),
                ("id_afm_hsa", l["ID AFM_HSA"]), ("codigo_interno", l["Código interno"]), ("id_equipamento", l.IdEquipamento)));
        }

        if (novasEmpresas.Count > 0) store.WriteBatch("companies", novasEmpresas);
        // a posição confirmada (latitude, longitude) fica marcada no mapa da planta
        foreach (var (k, loc) in locais)
        {
            if (loc.Lat is not double lat || loc.Lon is not double lon) continue;
            var uid = unidadePorChave.GetValueOrDefault(Destino(k), "");
            if (uid.Length == 0 && plano.Plantas.TryGetValue(k, out var pk)) uid = pk.UnidadeId;
            if (uid.Length > 0) posicoes.Gravar(uid, lat, lon, usuario);
        }
        if (novasUnidades.Count > 0) store.WriteBatch("clientUnits", novasUnidades);
        if (novosModelos.Count > 0) store.WriteBatch("equipment", novosModelos);
        if (substituir && registros.Count > 0) store.Clear("installedBase");
        if (registros.Count > 0) store.WriteBatch("installedBase", registros);
        return new Resultado(registros.Count, atualizados, plantasNovas, plantasUsadas.Count - plantasNovas, novasEmpresas.Count, novosModelos.Count);
    }

    /// <summary>O status que o motor usa: "inativo" quando a situação de campo diz que o equipamento não opera.</summary>
    public static string StatusDoMotor(string situacao)
    {
        var s = ChaveDaColuna(situacao);
        foreach (var p in new[] { "inativ", "desativ", "parad", "sucat", "fora de operacao", "desmont", "baixad", "removid" })
            if (s.Contains(p)) return "inativo";
        return "ativo";
    }

    /// <summary>"3", "3,0", "3 un" → 3; vazia ou inválida → 1.</summary>
    public static int QuantidadeDa(string? texto)
    {
        var t = new string((texto ?? "").Trim().TakeWhile(c => char.IsDigit(c) || c is ',' or '.').ToArray()).Replace(',', '.');
        return decimal.TryParse(t, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var q) && q >= 1
            ? (int)Math.Round(q) : 1;
    }

    public static string RegiaoDa(string uf) => (uf ?? "").Trim().ToUpperInvariant() switch
    {
        "AC" or "AP" or "AM" or "PA" or "RO" or "RR" or "TO" => "Norte",
        "AL" or "BA" or "CE" or "MA" or "PB" or "PE" or "PI" or "RN" or "SE" => "Nordeste",
        "DF" or "GO" or "MT" or "MS" => "Centro-Oeste",
        "ES" or "MG" or "RJ" or "SP" => "Sudeste",
        "PR" or "RS" or "SC" => "Sul",
        _ => "",
    };

    private static string Def(string s, string padrao) => string.IsNullOrWhiteSpace(s) ? padrao : s;

    private static IReadOnlyList<KeyValuePair<string, object?>> R(params (string k, object? v)[] pares) =>
        pares.Select(p => new KeyValuePair<string, object?>(p.k, p.v)).ToList();
}
