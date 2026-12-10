using System.Data;
using DuckDB.NET.Data;

namespace AfmHsa.Data;

/// <summary>
/// Camada de dados no padrão recomendado pela equipe de melhoria (Edson):
/// DuckDB como MOTOR sobre arquivos Parquet numa pasta de rede.
///
/// Cada gravação (adição/edição) cria um pequeno arquivo .parquet novo dentro
/// da subpasta da entidade (ex.: clientes/). Nada de "um único banco na rede"
/// (que com SQLite trava e fica lento). Na leitura, o DuckDB lê a pasta inteira
/// e CONSOLIDA: para cada id, mantém a versão mais recente (_ts) e ignora os
/// registros marcados como apagados (_deleted).
///
/// Como cada operação abre um DuckDB em memória (Data Source=:memory:) e só
/// toca os Parquet, não há arquivo de banco compartilhado sendo travado —
/// vários usuários podem gravar ao mesmo tempo, cada um no seu arquivinho.
/// </summary>
public sealed class ParquetStore
{
    public string Folder { get; }

    public ParquetStore(string folder)
    {
        Folder = Path.GetFullPath(folder);
        try
        {
            Directory.CreateDirectory(Folder);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Não foi possível acessar a pasta de dados '{Folder}'. " +
                "Verifique a chave \"Data:Folder\" no appsettings e se o caminho de rede " +
                "está acessível a partir desta máquina.", ex);
        }
    }

    // as pastas já criadas (criar de novo é uma ida à rede a cada leitura)
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _pastasCriadas = new();

    private string EntityDir(string entity)
    {
        var dir = Path.Combine(Folder, entity);
        if (_pastasCriadas.ContainsKey(dir) && Directory.Exists(dir)) return dir;
        Directory.CreateDirectory(dir);
        _pastasCriadas[dir] = true;
        return dir;
    }

    private static DuckDBConnection Open()
    {
        var conn = new DuckDBConnection("Data Source=:memory:");
        conn.Open();
        return conn;
    }

    private static void AddParam(IDbCommand cmd, object? value)
    {
        var p = cmd.CreateParameter();
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    private static long _ultimoInstante;

    /// <summary>
    /// Reserva <paramref name="quantos"/> instantes (_ts) seguidos, sempre maiores que
    /// os já usados por este programa: duas gravações no mesmo tique do relógio
    /// não empatam (no empate, nenhuma leitura saberia qual vale).
    /// </summary>
    private static long ProximosInstantes(int quantos)
    {
        while (true)
        {
            var ultimo = Interlocked.Read(ref _ultimoInstante);
            var inicio = Math.Max(DateTime.UtcNow.Ticks, ultimo + 1);
            if (Interlocked.CompareExchange(ref _ultimoInstante, inicio + Math.Max(quantos, 1) - 1, ultimo) == ultimo) return inicio;
        }
    }

    // Caminho no formato que o DuckDB entende (barras normais, mesmo no Windows).
    private static string Duck(string path) => path.Replace('\\', '/');

    /// <summary>Grava uma linha como um novo arquivo Parquet na subpasta da entidade.</summary>
    public void WriteRow(string entity, IReadOnlyList<KeyValuePair<string, object?>> row, bool deleted = false)
    {
        try { GravarLinha(entity, row, deleted); }
        finally { Mudou(entity); }
    }

    private void GravarLinha(string entity, IReadOnlyList<KeyValuePair<string, object?>> row, bool deleted)
    {
        using var conn = Open();

        var colDefs = string.Join(", ", row.Select(kv => $"\"{kv.Key}\" VARCHAR")) + ", _ts BIGINT, _deleted BOOLEAN";
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"CREATE TABLE t ({colDefs});";
            cmd.ExecuteNonQuery();
        }

        var placeholders = string.Join(", ", row.Select(_ => "?")) + ", ?, ?";
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"INSERT INTO t VALUES ({placeholders});";
            foreach (var kv in row) AddParam(cmd, kv.Value);
            AddParam(cmd, ProximosInstantes(1));
            AddParam(cmd, deleted);
            cmd.ExecuteNonQuery();
        }

        var dir = EntityDir(entity);
        var fileName = $"{DateTime.UtcNow.Ticks:D19}_{Guid.NewGuid():N}.parquet";
        var full = Duck(Path.Combine(dir, fileName));
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"COPY t TO '{full}' (FORMAT PARQUET);";
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Grava VÁRIAS linhas de uma vez, num ÚNICO arquivo Parquet e uma só conexão.
    /// Muito mais rápido que WriteRow em loop (ex.: seed inicial) — evita abrir
    /// centenas de conexões e escrever centenas de arquivos na pasta de rede.
    /// As linhas podem ter colunas diferentes; usa-se a união (faltantes = NULL).
    /// </summary>
    public void WriteBatch(string entity, IReadOnlyList<IReadOnlyList<KeyValuePair<string, object?>>> rows, bool deleted = false)
    {
        try { GravarLote(entity, rows, deleted); }
        finally { Mudou(entity); }
    }

    private void GravarLote(string entity, IReadOnlyList<IReadOnlyList<KeyValuePair<string, object?>>> rows, bool deleted)
    {
        if (rows.Count == 0) return;

        // União das colunas, preservando a ordem de primeira aparição.
        var cols = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
            foreach (var kv in row)
                if (seen.Add(kv.Key)) cols.Add(kv.Key);

        using var conn = Open();

        var colDefs = string.Join(", ", cols.Select(c => $"\"{c}\" VARCHAR")) + ", _ts BIGINT, _deleted BOOLEAN";
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"CREATE TABLE t ({colDefs});";
            cmd.ExecuteNonQuery();
        }

        var placeholders = string.Join(", ", cols.Select(_ => "?")) + ", ?, ?";
        // cada linha do lote com um instante próprio, na ordem: o mesmo id duas vezes no lote, vale a última
        var ts = ProximosInstantes(rows.Count);
        foreach (var row in rows)
        {
            var map = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var kv in row) map[kv.Key] = kv.Value;

            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"INSERT INTO t VALUES ({placeholders});";
            foreach (var c in cols) AddParam(cmd, map.TryGetValue(c, out var v) ? v : null);
            AddParam(cmd, ts++);
            AddParam(cmd, deleted);
            cmd.ExecuteNonQuery();
        }

        var dir = EntityDir(entity);
        var fileName = $"{DateTime.UtcNow.Ticks:D19}_{Guid.NewGuid():N}.parquet";
        var full = Duck(Path.Combine(dir, fileName));
        using (var copy = conn.CreateCommand())
        {
            copy.CommandText = $"COPY t TO '{full}' (FORMAT PARQUET);";
            copy.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Lê a entidade já consolidada: versão mais recente por id, sem os apagados.
    /// Retorna vazio se ainda não houver nenhum arquivo (primeira execução).
    /// </summary>
    public List<T> ReadLatest<T>(string entity, string selectCols, Func<IDataReader, T> map, string orderBy = "",
        Func<IDataRecord, bool>? onde = null)
    {
        // A lista fica na memória. Quando a pasta muda (uma gravação, de
        // qualquer pessoa), só os arquivos NOVOS são lidos e juntados ao que já
        // estava — e não a pasta inteira de novo pela rede. Se algum arquivo lido
        // sumiu (a pasta foi juntada, limpa ou restaurada), lê tudo de novo.
        // Os objetos são montados de novo a cada leitura (quem altera um não altera o guardado).
        var assinatura = Assinatura(entity);
        if (assinatura.EndsWith("|0|", StringComparison.Ordinal)) return new List<T>();
        var chave = $"{Folder}|{entity}|{selectCols}|{orderBy}";
        var leitura = _leituras.GetOrAdd(chave, _ => new Leitura());
        DataTable tabela;
        lock (leitura)
        {
            if (leitura.Resultado is null || leitura.Assinatura != assinatura)
                AtualizarComNovaTentativa(leitura, entity, selectCols, orderBy, assinatura);
            tabela = leitura.Resultado!;
        }
        // "onde": só as linhas que interessam viram objetos (ex.: as referências de uma proposta)
        var list = new List<T>(onde is null ? tabela.Rows.Count : 16);
        using var r = tabela.CreateDataReader();
        while (r.Read()) if (onde is null || onde(r)) list.Add(map(r));
        return list;
    }

    /// <summary>O que já foi lido de uma entidade: os arquivos, a última versão de cada id (com os apagados) e a lista pronta.</summary>
    private sealed class Leitura
    {
        public string Assinatura = "";
        public HashSet<string> Arquivos = new(StringComparer.OrdinalIgnoreCase);
        public DataTable? Base;
        public Dictionary<string, DataRow> PorId = new(StringComparer.Ordinal);
        public DataTable? Resultado;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Leitura> _leituras = new();

    /// <summary>Se um arquivo sumir no meio da leitura (outro computador acabou de juntar a pasta), lê tudo de novo.</summary>
    private void AtualizarComNovaTentativa(Leitura leitura, string entity, string selectCols, string orderBy, string assinatura)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try { Atualizar(leitura, entity, selectCols, orderBy, assinatura, completa: tentativa > 1); return; }
            catch (Exception) when (tentativa < 4)
            {
                Mudou(entity);
                Thread.Sleep(150 * tentativa);
            }
        }
    }

    private const string ColId = "__id", ColTs = "__ts", ColApagado = "__del";

    private void Atualizar(Leitura leitura, string entity, string selectCols, string orderBy, string assinatura, bool completa)
    {
        var dir = EntityDir(entity);
        var arquivos = Directory.GetFiles(dir, "*.parquet");
        var conjunto = new HashSet<string>(arquivos, StringComparer.OrdinalIgnoreCase);
        var incremental = !completa && leitura.Base is not null && leitura.Arquivos.All(conjunto.Contains);
        var novos = incremental ? arquivos.Where(f => !leitura.Arquivos.Contains(f)).ToList() : arquivos.ToList();

        var colunas = selectCols.Split(',').Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        // a coluna da ordem precisa estar na leitura, mesmo que a tela não a peça
        var colOrdem = string.IsNullOrWhiteSpace(orderBy) ? null : orderBy.Trim().Split(' ', ',')[0];
        var internas = colOrdem is not null && !colunas.Contains(colOrdem, StringComparer.OrdinalIgnoreCase)
            ? colunas.Append(colOrdem).ToList() : colunas;

        if (novos.Count > 0)
        {
            var lidas = LerUltimas(entity, incremental ? novos : null, internas);
            if (!incremental)
            {
                lidas.Locale = System.Globalization.CultureInfo.InvariantCulture;
                lidas.CaseSensitive = true;
                leitura.Base = lidas;
                leitura.PorId = new Dictionary<string, DataRow>(StringComparer.Ordinal);
                foreach (DataRow linha in lidas.Rows) leitura.PorId[(string)linha[ColId]] = linha;
            }
            else
            {
                var b = leitura.Base!;
                foreach (DataRow nova in lidas.Rows)
                {
                    var id = (string)nova[ColId];
                    var ts = nova[ColTs] is long t ? t : 0L;
                    if (leitura.PorId.TryGetValue(id, out var atual))
                    {
                        if ((atual[ColTs] is long ta ? ta : 0L) >= ts) continue;   // a guardada é mais nova
                        foreach (DataColumn c in b.Columns) atual[c.ColumnName] = nova[c.ColumnName];
                    }
                    else
                    {
                        var linha = b.NewRow();
                        foreach (DataColumn c in b.Columns) linha[c.ColumnName] = nova[c.ColumnName];
                        b.Rows.Add(linha);
                        leitura.PorId[id] = linha;
                    }
                }
            }
        }
        else if (!incremental)
        {
            leitura.Base = null;
            leitura.PorId.Clear();
        }

        leitura.Arquivos = conjunto;
        leitura.Assinatura = assinatura;
        if (leitura.Base is null) { leitura.Resultado = new DataTable(); foreach (var c in colunas) leitura.Resultado.Columns.Add(c, typeof(string)); return; }
        var visao = new DataView(leitura.Base, $"{ColApagado} = false", string.IsNullOrWhiteSpace(orderBy) ? "" : orderBy, DataViewRowState.CurrentRows);
        leitura.Resultado = visao.ToTable(false, colunas.ToArray());
    }

    /// <summary>
    /// A última versão de cada id (inclusive as apagadas, para comparar depois)
    /// nos arquivos pedidos — ou na pasta inteira (arquivos = null).
    /// </summary>
    private DataTable LerUltimas(string entity, IReadOnlyCollection<string>? arquivos, IReadOnlyList<string> colunas)
    {
        var dir = EntityDir(entity);
        var fonte = arquivos is null
            ? $"'{Duck(Path.Combine(dir, "*.parquet"))}'"
            : "[" + string.Join(", ", arquivos.Select(f => $"'{Duck(f).Replace("'", "''")}'")) + "]";
        using var conn = Open();
        // evolução de esquema: as colunas que não existem nesses arquivos vêm vazias
        var presentes = arquivos is null ? ColunasDa(entity, conn, fonte) : Descrever(conn, fonte);
        var cols = string.Join(", ", colunas.Select(c => presentes.Contains(c) ? $"CAST({c} AS VARCHAR) AS {c}" : $"CAST(NULL AS VARCHAR) AS {c}"));
        var apagado = presentes.Contains("_deleted") ? "COALESCE(_deleted, false)" : "false";
        var sql = $@"
SELECT {cols}, CAST(id AS VARCHAR) AS {ColId}, CAST(_ts AS BIGINT) AS {ColTs}, {apagado} AS {ColApagado}
FROM (
    SELECT *, row_number() OVER (PARTITION BY id ORDER BY _ts DESC) AS _rn
    FROM read_parquet({fonte}, union_by_name=true)
)
WHERE _rn = 1 AND id IS NOT NULL;";
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var tabela = new DataTable();
        tabela.Load(r);
        return tabela;
    }

    /// <summary>
    /// TODAS as versões gravadas da entidade (não só a mais recente), em ordem
    /// de gravação, com o instante (_ts) e se era uma exclusão. Nada se perde
    /// numa regravação: é daqui que se recupera o que foi gravado por cima.
    /// </summary>
    public List<(T Linha, long Ts, bool Apagado, string Arquivo)> ReadHistory<T>(string entity, string selectCols, Func<IDataReader, T> map,
        IReadOnlyCollection<string>? soArquivos = null)
    {
        var dir = EntityDir(entity);
        // arquivos pedidos que já foram juntados (compactação): lê a pasta inteira
        if (soArquivos is { Count: > 0 } && soArquivos.Any(f => !File.Exists(f))) soArquivos = null;
        if (soArquivos is { Count: 0 } || !Directory.EnumerateFiles(dir, "*.parquet").Any())
            return new List<(T, long, bool, string)>();

        // a pasta inteira, ou só os arquivos pedidos (ler o que interessa, e não tudo de novo)
        var fonte = soArquivos is null
            ? $"'{Duck(Path.Combine(dir, "*.parquet"))}'"
            : "[" + string.Join(", ", soArquivos.Select(f => $"'{Duck(f).Replace("'", "''")}'")) + "]";
        using var conn = Open();

        // a pasta inteira: as colunas guardadas; só alguns arquivos: as deles
        var presentes = soArquivos is null ? ColunasDa(entity, conn, fonte) : Descrever(conn, fonte);

        var lista = selectCols.Split(',').Select(c => c.Trim()).ToList();
        var cols = string.Join(", ", lista.Select(c => presentes.Contains(c) ? c : $"NULL AS {c}"));
        using var cmd = conn.CreateCommand();
        // a mesma versão (id e _ts) em dois arquivos — junção interrompida — conta uma vez só
        var dedup = presentes.Contains("id") ? " QUALIFY row_number() OVER (PARTITION BY id, _ts ORDER BY filename) = 1" : "";
        cmd.CommandText = $"SELECT {cols}, _ts, _deleted, filename FROM read_parquet({fonte}, union_by_name=true, filename=true){dedup} ORDER BY _ts;";
        using var r = cmd.ExecuteReader();
        var saida = new List<(T, long, bool, string)>();
        var n = lista.Count;
        while (r.Read())
            saida.Add((map(r), r.IsDBNull(n) ? 0 : Convert.ToInt64(r.GetValue(n)), !r.IsDBNull(n + 1) && Convert.ToBoolean(r.GetValue(n + 1)),
                r.IsDBNull(n + 2) ? "" : r.GetString(n + 2)));
        return saida;
    }

    // As colunas que existem nos arquivos da entidade (evolução de esquema). Descobrir
    // isso abre todos os arquivos — tanto quanto a própria leitura —, então fica
    // guardado enquanto a pasta não muda (mesma quantidade de arquivos e o mesmo mais novo).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Assinatura, HashSet<string> Colunas)> _colunas = new();

    private HashSet<string> ColunasDa(string entity, DuckDBConnection conn, string fonte)
    {
        var chave = $"{Folder}|{entity}";
        var assinatura = Assinatura(entity);
        if (_colunas.TryGetValue(chave, out var c) && c.Assinatura == assinatura) return c.Colunas;
        var colunas = Descrever(conn, fonte);
        _colunas[chave] = (assinatura, colunas);
        return colunas;
    }

    private static HashSet<string> Descrever(DuckDBConnection conn, string fonte)
    {
        var presentes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var describe = conn.CreateCommand();
        describe.CommandText = $"DESCRIBE SELECT * FROM read_parquet({fonte}, union_by_name=true);";
        using var dr = describe.ExecuteReader();
        while (dr.Read()) presentes.Add(dr.GetString(0));
        return presentes;
    }

    /// <summary>
    /// Um retrato barato da pasta da entidade (quantos arquivos e o nome do
    /// mais novo, que começa pelo instante da gravação): muda a cada gravação,
    /// exclusão ou restauração. Serve para não reler a pasta quando nada mudou.
    /// </summary>
    public string Assinatura(string entity)
    {
        // a mesma tela pede várias listas seguidas: a pasta é listada no máximo
        // uma vez por instante (as gravações deste computador renovam na hora)
        var chave = $"{Folder}|{entity}";
        if (_assinaturas.TryGetValue(chave, out var a) && DateTime.UtcNow - a.Em < ValidadeDaAssinatura) return a.Valor;
        var valor = LerAssinatura(entity);
        _assinaturas[chave] = (DateTime.UtcNow, valor);
        return valor;
    }

    /// <summary>Por quanto tempo a lista de arquivos da pasta vale sem ir à rede de novo.</summary>
    private static readonly TimeSpan ValidadeDaAssinatura = TimeSpan.FromSeconds(2);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Em, string Valor)> _assinaturas = new();

    /// <summary>A pasta mudou por este computador: a próxima leitura confere a lista de arquivos.</summary>
    private void Mudou(string entity) => _assinaturas.TryRemove($"{Folder}|{entity}", out _);

    private string LerAssinatura(string entity)
    {
        var dir = EntityDir(entity);
        var n = 0;
        var maior = "";
        foreach (var f in Directory.EnumerateFiles(dir, "*.parquet"))
        {
            n++;
            var nome = Path.GetFileName(f);
            if (string.CompareOrdinal(nome, maior) > 0) maior = nome;
        }
        return $"{Folder}|{entity}|{n}|{maior}";
    }

    /// <summary>
    /// Devolve à entidade os Parquet de um backup (.zip com os arquivos da
    /// pasta dela). Junta com o que já existe: arquivo de mesmo nome não é
    /// tocado, e por id vale a gravação mais recente. Devolve quantos voltaram.
    /// </summary>
    public int RestaurarDe(string entity, string zip)
    {
        Mudou(entity);
        var dir = EntityDir(entity);
        var n = 0;
        using var arquivo = System.IO.Compression.ZipFile.OpenRead(zip);
        foreach (var e in arquivo.Entries)
        {
            var nome = Path.GetFileName(e.FullName);
            if (!nome.EndsWith(".parquet", StringComparison.OrdinalIgnoreCase) || nome != e.FullName) continue;
            var destino = Path.Combine(dir, nome);
            if (File.Exists(destino)) continue;
            System.IO.Compression.ZipFileExtensions.ExtractToFile(e, destino);
            n++;
        }
        return n;
    }

    /// <summary>A subpasta da entidade (onde ficam os Parquet dela).</summary>
    public string PastaDa(string entity) => EntityDir(entity);

    public bool IsEmpty(string entity)
    {
        var dir = EntityDir(entity);
        return !Directory.EnumerateFiles(dir, "*.parquet").Any();
    }

    /// <summary>
    /// Apaga todos os Parquet da entidade (usado pela importação em modo "substituir").
    /// </summary>
    public void Clear(string entity)
    {
        var dir = EntityDir(entity);
        foreach (var f in Directory.EnumerateFiles(dir, "*.parquet"))
            File.Delete(f);
        Mudou(entity);
    }

    // ================= compactação =================

    /// <summary>As entidades (subpastas) da pasta de dados.</summary>
    public IEnumerable<string> Entidades() =>
        Directory.Exists(Folder)
            ? Directory.EnumerateDirectories(Folder).Select(Path.GetFileName).Where(n => n is { Length: > 0 } && n != "backups").Select(n => n!)
            : Enumerable.Empty<string>();

    public int QuantosArquivos(string entity) => Directory.EnumerateFiles(EntityDir(entity), "*.parquet").Count();

    /// <summary>
    /// Junta os arquivinhos da entidade (um por gravação) num arquivo só, com
    /// TODAS as linhas — nenhuma versão se perde (o histórico e as recuperações
    /// continuam iguais); só fica mais rápido ler pela rede. Um computador por
    /// vez (trava na pasta); o que for gravado durante a junção fica no seu
    /// arquivo e entra na próxima. Devolve quantos arquivos foram juntados.
    /// </summary>
    public int Compactar(string entity, int minimo = 30)
    {
        var dir = EntityDir(entity);
        if (QuantosArquivos(entity) < minimo) return 0;
        FileStream trava;
        try { trava = new FileStream(Path.Combine(dir, ".compactando"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (IOException) { return 0; }   // outro computador está juntando
        using (trava)
        {
            var arquivos = Directory.GetFiles(dir, "*.parquet").OrderBy(f => f, StringComparer.Ordinal).ToList();
            if (arquivos.Count < minimo) return 0;
            var nome = $"{DateTime.UtcNow.Ticks:D19}_compactado_{Guid.NewGuid():N}";
            var tmp = Path.Combine(dir, nome + ".tmp");
            var final = Path.Combine(dir, nome + ".parquet");
            try
            {
                using (var conn = Open())
                using (var cmd = conn.CreateCommand())
                {
                    var lista = "[" + string.Join(", ", arquivos.Select(f => $"'{Duck(f).Replace("'", "''")}'")) + "]";
                    cmd.CommandText = $"COPY (SELECT * FROM read_parquet({lista}, union_by_name=true) ORDER BY _ts) TO '{Duck(tmp).Replace("'", "''")}' (FORMAT PARQUET);";
                    cmd.ExecuteNonQuery();
                }
                // confere antes de apagar: o arquivo novo tem todas as linhas
                using (var conn = Open())
                using (var cmd = conn.CreateCommand())
                {
                    var lista = "[" + string.Join(", ", arquivos.Select(f => $"'{Duck(f).Replace("'", "''")}'")) + "]";
                    cmd.CommandText = $"SELECT (SELECT count(*) FROM read_parquet({lista}, union_by_name=true)) = (SELECT count(*) FROM read_parquet('{Duck(tmp).Replace("'", "''")}'));";
                    if (!Convert.ToBoolean(cmd.ExecuteScalar())) { File.Delete(tmp); return 0; }
                }
                File.Move(tmp, final);
            }
            catch (Exception)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return 0;
            }
            var apagados = 0;
            foreach (var f in arquivos)
            {
                try { File.Delete(f); apagados++; } catch { /* em uso: fica (a leitura descarta a duplicata pelo _ts) */ }
            }
            Mudou(entity);
            return apagados;
        }
    }
}
