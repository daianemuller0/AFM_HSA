using System.Globalization;
using AfmHsa.Models;

namespace AfmHsa.Data;

/// <summary>
/// A confirmação de quem fez a proposta: o equipamento está em operação ou
/// parado (entidade "validacoes_base", um registro por equipamento — vale a
/// última). Fica à parte da base instalada: reimportar a planilha não apaga o
/// que a equipe validou. Ao validar, a situação em campo do equipamento também
/// é atualizada.
/// </summary>
public sealed record ValidacaoDoEquipamento(string Id, string Situacao, string Usuario, string Data, string Proposta, string PlantaId)
{
    public bool Operando => Situacao == ValidacaoDaBaseRepository.EmOperacao;
    public DateTime? Quando => DateTime.TryParseExact(Data, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}

public sealed class ValidacaoDaBaseRepository
{
    public const string EmOperacao = "Em operação";
    public const string Parado = "Parado";
    private const string Entidade = "validacoes_base";
    private readonly ParquetStore _store;
    private readonly InstalledBaseRepository _base;

    public ValidacaoDaBaseRepository(ParquetStore store, InstalledBaseRepository baseInstalada) { _store = store; _base = baseInstalada; }

    public Dictionary<string, ValidacaoDoEquipamento> Todas() => _store
        .ReadLatest(Entidade, "id, situacao, usuario, data, proposta, planta_id", r => new ValidacaoDoEquipamento(
            Fmt.S(r, 0), Fmt.S(r, 1), Fmt.S(r, 2), Fmt.S(r, 3), Fmt.S(r, 4), Fmt.S(r, 5)))
        .GroupBy(v => v.Id).ToDictionary(g => g.Key, g => g.Last());

    /// <summary>Grava a validação e atualiza a situação em campo do equipamento.</summary>
    public ValidacaoDoEquipamento Validar(InstalledBase b, bool operando, string usuario, string proposta)
    {
        var v = new ValidacaoDoEquipamento(b.Id, operando ? EmOperacao : Parado, usuario,
            DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), proposta, b.ClientUnitId);
        _store.WriteRow(Entidade, new KeyValuePair<string, object?>[]
        {
            new("id", v.Id), new("situacao", v.Situacao), new("usuario", v.Usuario), new("data", v.Data),
            new("proposta", v.Proposta), new("planta_id", v.PlantaId),
        });
        b.Status = operando ? "ativo" : "inativo";
        b.OperatingStatus = v.Situacao;
        _base.Save(b);
        return v;
    }
}
