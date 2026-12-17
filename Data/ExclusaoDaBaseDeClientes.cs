using System.Globalization;
using System.IO.Compression;

namespace AfmHsa.Data;

/// <summary>
/// Exclui a base de Clientes e Unidades inteira (clientes, plantas e base
/// instalada) para subir a base nova. Só o administrador, com a senha de
/// excluir (a mesma das Referências de preço). Antes de apagar, grava um .zip
/// de cada entidade na pasta de dados (backups\clientes_e_unidades); sem os
/// backups gravados, nada é apagado. Os contatos das plantas e as posições
/// marcadas no mapa ficam: reimportando com o mesmo Accountid, a planta volta
/// com o mesmo id e eles continuam ligados a ela.
/// </summary>
public sealed class ExclusaoDaBaseDeClientes
{
    private static readonly string[] Entidades = { "companies", "clientUnits", "installedBase" };

    private readonly ParquetStore _store;
    private readonly CompanyRepository _empresas;
    private readonly ClientUnitRepository _unidades;
    private readonly InstalledBaseRepository _base;

    public ExclusaoDaBaseDeClientes(ParquetStore store, CompanyRepository empresas, ClientUnitRepository unidades, InstalledBaseRepository baseInstalada)
    {
        _store = store; _empresas = empresas; _unidades = unidades; _base = baseInstalada;
    }

    public string PastaDosBackups => Path.Combine(_store.Folder, "backups", "clientes_e_unidades");

    public sealed record Resultado(int Clientes, int Plantas, int Equipamentos, string Pasta);

    public Resultado Excluir(string usuario)
    {
        var (clientes, plantas, equipamentos) = (_empresas.All().Count, _unidades.All().Count, _base.All().Count);
        var pasta = PastaDosBackups;
        Directory.CreateDirectory(pasta);
        var carimbo = DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
        var gravados = new List<string>();
        foreach (var e in Entidades)
        {
            var origem = _store.PastaDa(e);
            if (!Directory.Exists(origem) || !Directory.EnumerateFiles(origem).Any()) continue;
            var zip = Path.Combine(pasta, $"{e}_{carimbo}.zip");
            ZipFile.CreateFromDirectory(origem, zip);
            if (!File.Exists(zip) || new FileInfo(zip).Length == 0)
                throw new InvalidOperationException($"o backup de {e} não foi gravado; nada foi apagado.");
            gravados.Add(Path.GetFileName(zip));
        }
        File.AppendAllText(Path.Combine(pasta, "exclusoes.log"),
            $"{DateTime.Now:dd/MM/yyyy HH:mm:ss}\t{usuario}\t{clientes} cliente(s), {plantas} planta(s), {equipamentos} equipamento(s)\t{string.Join(", ", gravados)}{Environment.NewLine}");

        _base.ClearAll();
        _unidades.ClearAll();
        _empresas.ClearAll();
        return new Resultado(clientes, plantas, equipamentos, pasta);
    }
}
