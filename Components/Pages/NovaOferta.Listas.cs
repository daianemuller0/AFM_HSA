using AfmHsa.Data;
using AfmHsa.Models;
using Microsoft.AspNetCore.Components;

namespace AfmHsa.Components.Pages;

/// <summary>
/// As listas suspensas dos itens, que aprendem com o que a equipe digita
/// (<see cref="ListasCompartilhadasRepository"/>): equipamento (um campo só —
/// equipamento e modelo são a mesma coisa), part number com a descrição,
/// serial e TAG de cada modelo. Ao salvar a proposta, o que foi digitado
/// entra nas listas e aparece para todos.
/// </summary>
public partial class NovaOferta
{
    [Inject] private ListasCompartilhadasRepository Listas { get; set; } = default!;

    private List<ValorDeLista> _listas = new();

    private void LerListas() { _listas = Listas.Todas(); _pnsConhecidos = null; }

    /// <summary>O que os itens desta proposta trazem de novo vai para as listas.</summary>
    private void GravarListas()
    {
        var novos = new List<(string, string, string, string)>();
        foreach (var it in _items.Where(i => i != _itemDemais))
        {
            var modelo = ModeloDoItem(it).Trim();
            novos.Add((ListasCompartilhadasRepository.Modelo, "", modelo, ""));
            if (it.Importado && it.OrigemImportacao.Trim().Length > 0)
                novos.Add((ListasCompartilhadasRepository.OrigemImportacao, "", it.OrigemImportacao.Trim(), ""));
            if (it.PartNumber.Trim().Length > 0)
                novos.Add((ListasCompartilhadasRepository.PartNumber, IntelligenceService.NormPn(it.PartNumber), it.PartNumber.Trim(), DescricaoSemPn(it)));
            if (modelo.Length > 0)
            {
                foreach (var sn in SerialDoItem(it).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    novos.Add((ListasCompartilhadasRepository.Serial, modelo, sn, ""));
                foreach (var tag in TagDoItem(it).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    novos.Add((ListasCompartilhadasRepository.Tag, modelo, tag, ""));
            }
        }
        try
        {
            // relê as sugestões só se entrou algo novo
            if (Listas.Gravar(novos, _listas, _usuario) > 0) LerListas();
        }
        catch (Exception) { /* a lista é ajuda: não impede a proposta de salvar */ }
    }

    // ================= vendedor novo (o "+" ao lado do vendedor) =================

    /// <summary>"1" = vendedor, "2" = 2º vendedor; null = fechado.</summary>
    private string? _novoVendedorPara;
    private string _nvNome = "", _nvCargo = "", _nvArea = "", _nvFone = "", _nvEmail = "";
    private string? _erroVendedor;

    private void AbrirNovoVendedor(string qual)
    {
        _novoVendedorPara = qual;
        _nvNome = _nvCargo = _nvArea = _nvFone = _nvEmail = "";
        _erroVendedor = null;
    }

    private void IncluirVendedor()
    {
        _erroVendedor = null;
        var nome = _nvNome.Trim();
        if (nome.Length == 0) { _erroVendedor = "Escreva o nome do vendedor."; return; }
        var email = _nvEmail.Trim();
        if (email.Length > 0 && !email.Contains('@')) { _erroVendedor = "O e-mail não parece certo."; return; }
        if (ContatosHowden.Do(nome) is { } jaTem && Textos.Igual(jaTem.Nome, nome) && _nvCargo.Trim().Length == 0 && _nvFone.Trim().Length == 0 && email.Length == 0)
        {
            // já está na lista e nada novo foi digitado: só escolhe
            Escolher(jaTem.Nome);
            return;
        }
        var fones = _nvFone.Split(new[] { '/', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        try { ContatosHowden.Incluir(new ContatoHowden(nome, _nvCargo.Trim(), _nvArea.Trim(), fones, email)); }
        catch (Exception ex) { _erroVendedor = "Não deu para gravar na base: " + ex.Message; return; }
        Escolher(nome);
        _msg = $"{nome} incluído na lista de vendedores.";

        void Escolher(string n)
        {
            if (_novoVendedorPara == "2") _o.Vendedor2 = n; else _o.Vendedor = n;
            _novoVendedorPara = null;
        }
    }

    // ================= equipamento (= modelo) =================

    /// <summary>"VX 2025.00.00" — com o serial só quando a proposta tem dois equipamentos do mesmo modelo.</summary>
    private string RotuloCurto(EquipamentoDaProposta eq)
    {
        var modelo = (eq.Modelo ?? "").Trim();
        var repetido = _o.EquipamentosDaProposta.Count(x => Textos.Igual(x.Modelo, modelo)) > 1;
        return repetido && (eq.SerialNumber ?? "").Trim().Length > 0 ? $"{modelo} · SN {eq.SerialNumber!.Trim()}" : modelo;
    }

    // ---- os equipamentos instalados da planta da proposta ----

    /// <summary>As plantas da base que estão na proposta (a principal primeiro).</summary>
    private List<ClientUnit> PlantasDaPropostaNaBase() => _o.Plantas.Where(p => p.Cadastrada)
        .Select(p => _units.FirstOrDefault(u => u.Id == p.UnitId)).Where(u => u is not null).Select(u => u!).ToList();

    /// <summary>A planta do item: a escolhida nele (se ainda está na proposta); senão a principal.</summary>
    private string PlantaDoItemId(CommercialOfferItem it) =>
        it.PlantaUnitId.Length > 0 && _o.Plantas.Any(p => p.UnitId == it.PlantaUnitId) ? it.PlantaUnitId : _unitId;

    private ClientUnit? PlantaDoItemNaBase(CommercialOfferItem it) => _units.FirstOrDefault(u => u.Id == PlantaDoItemId(it));

    /// <summary>Os equipamentos instalados na planta do item (só os dela).</summary>
    private List<InstalledBase> EquipsDaPlanta(CommercialOfferItem it)
    {
        var planta = PlantaDoItemId(it);
        return planta.Length == 0 ? new()
            : _base.Where(b => b.ClientUnitId == planta).OrderBy(b => ModeloDoInstalado(b)).ThenBy(b => b.Tag).ToList();
    }

    /// <summary>Trocar a planta do item: o equipamento de outra planta deixa de valer. "__nova__" abre a busca para acrescentar uma planta.</summary>
    private void MudarPlantaDoItem(CommercialOfferItem it, ChangeEventArgs e)
    {
        var v = e.Value?.ToString() ?? "";
        if (v == "__nova__") { _novaPlantaDoItem = it; _buscaNovaPlanta = ""; return; }
        DefinirPlantaDoItem(it, v);
    }

    private void DefinirPlantaDoItem(CommercialOfferItem it, string unitId)
    {
        it.PlantaUnitId = unitId == _unitId ? "" : unitId;
        if (InstaladoDoItem(it) is { } ib && ib.ClientUnitId != PlantaDoItemId(it))
        {
            it.InstalledBaseId = ""; it.SerialNumber = ""; it.Tag = ""; it.Modelo = "";
        }
    }

    /// <summary>O item que está escolhendo uma planta que ainda não está na proposta (a busca aparece nele).</summary>
    private CommercialOfferItem? _novaPlantaDoItem;
    private string _buscaNovaPlanta = "";

    private void PlantaNovaParaOItem(ClientUnit u)
    {
        AdicionarOutraPlanta(u);
        if (_novaPlantaDoItem is { } it) DefinirPlantaDoItem(it, u.Id);
        _novaPlantaDoItem = null;
    }

    private string ModeloDoInstalado(InstalledBase b) =>
        b.EquipmentId.Length > 0 && _equipamentos.FirstOrDefault(e => e.Id == b.EquipmentId) is { } e && e.Modelo.Trim().Length > 0 ? e.Modelo.Trim() : b.ModelFamily.Trim();

    /// <summary>"VX 2025 · TAG K-201 · SN 1234": o que distingue o equipamento na lista.</summary>
    private string RotuloDoInstalado(InstalledBase b) =>
        string.Join(" · ", new[] { ModeloDoInstalado(b), b.Tag.Trim().Length > 0 ? "TAG " + b.Tag.Trim() : "", b.SerialNo.Trim().Length > 0 ? "SN " + b.SerialNo.Trim() : "" }
            .Where(x => x.Length > 0)) is { Length: > 0 } r ? r : b.Id;

    private InstalledBase? InstaladoDoItem(CommercialOfferItem it) =>
        it.InstalledBaseId.Length > 0 ? _base.FirstOrDefault(b => b.Id == it.InstalledBaseId) : null;

    // ---- validação da base: quem faz a proposta confirma se o equipamento está em operação ou parado ----

    [Inject] private ValidacaoDaBaseRepository Validacoes { get; set; } = default!;
    private Dictionary<string, ValidacaoDoEquipamento>? _validacoes;
    private Dictionary<string, ValidacaoDoEquipamento> ValidacoesDaBase => _validacoes ??= Validacoes.Todas();

    private void ValidarSituacao(InstalledBase b, bool operando)
    {
        var v = Validacoes.Validar(b, operando, _usuario, _o.OfferCode);
        ValidacoesDaBase[b.Id] = v;
        _msg = $"Situação de {RotuloDoInstalado(b)} validada: {v.Situacao}.";
    }

    /// <summary>Liga o item no equipamento instalado: o modelo, o serial e a TAG vêm dele.</summary>
    private void LigarAoInstalado(CommercialOfferItem it, InstalledBase b)
    {
        it.InstalledBaseId = b.Id;
        it.PlantaUnitId = b.ClientUnitId == _unitId ? "" : b.ClientUnitId;
        it.EquipmentId = "";
        it.Modelo = ModeloDoInstalado(b);
        it.SerialNumber = b.SerialNo.Trim();
        it.Tag = b.Tag.Trim();
        if (string.IsNullOrWhiteSpace(it.Ncm)) it.Ncm = NcmDaProposta();
    }

    // ---- cadastrar um equipamento novo na planta, de dentro do item ----

    private CommercialOfferItem? _novoEqDoItem;
    private string _neModelo = "", _neTipo = "", _neTag = "", _neSerie = "", _neAno = "";
    private string? _neErro;

    private void AbrirNovoEquipamento(CommercialOfferItem it)
    {
        _novoEqDoItem = it;
        _neModelo = it.InstalledBaseId.Length == 0 ? ModeloDoItem(it).Trim() : "";
        _neTipo = _neTag = _neSerie = _neAno = "";
        _neErro = null;
    }

    /// <summary>Grava o equipamento na base instalada da planta (o modelo entra no catálogo, se for novo) e liga o item nele.</summary>
    private void CadastrarEquipamentoNaPlanta()
    {
        _neErro = null;
        if (_novoEqDoItem is not { } it) return;
        var planta = PlantaDoItemNaBase(it);
        if (planta is null) { _neErro = "Escolha antes a planta no campo Nome do cliente (etapa 2)."; return; }
        var modelo = _neModelo.Trim();
        if (modelo.Length == 0) { _neErro = "Informe o modelo do equipamento."; return; }
        try
        {
            var cat = _equipamentos.FirstOrDefault(e => Textos.Igual(e.Modelo, modelo));
            if (cat is null)
            {
                cat = new Equipment
                {
                    Id = "eq-" + Guid.NewGuid().ToString("N")[..8], Modelo = modelo, Tipo = _neTipo.Trim(),
                    Nome = $"{_neTipo.Trim()} {modelo}".Trim(), Segmento = planta.Segmento,
                    DocNum = (_equipamentos.Count + 1).ToString("D2"),
                };
                Equipamentos.Save(cat);
                _equipamentos.Add(cat);
            }
            var b = new InstalledBase
            {
                Id = "ib-" + Guid.NewGuid().ToString("N")[..8], ClientUnitId = planta.Id, EquipmentId = cat.Id, Quantidade = 1,
                AnoInstalacao = int.TryParse(_neAno.Trim(), out var ano) ? ano : 0, InstallYear = _neAno.Trim(),
                Criticidade = "média", Status = "ativo", Tag = _neTag.Trim(), SerialNo = _neSerie.Trim(),
                PlantName = planta.NomeUnidade, City = planta.Cidade, State = planta.Estado, Industry = planta.Segmento,
                ProductType = cat.Tipo, ModelFamily = modelo, Client = Intel.CompanyName(planta.CompanyId),
                Fontes = $"cadastrado na proposta {_o.OfferCode}".Trim(),
            };
            Base.Save(b);
            _base.Add(b);
            LigarAoInstalado(it, b);
            _novoEqDoItem = null;
            _msg = $"Equipamento {RotuloDoInstalado(b)} cadastrado na planta {planta.NomeUnidade} e ligado ao item.";
        }
        catch (Exception ex) { _neErro = "Não deu para cadastrar: " + ex.Message; }
    }

    /// <summary>O que o campo Equipamento do item mostra: o instalado da planta (modelo · TAG · SN), ou o equipamento / modelo do item.</summary>
    private string CampoEquipamentoDoItem(CommercialOfferItem it) =>
        InstaladoDoItem(it) is { } ib ? RotuloDoInstalado(ib) : EquipamentoDoItem(it);

    /// <summary>O equipamento do item (o modelo): o do instalado da planta, o da proposta, ou o digitado.</summary>
    private string EquipamentoDoItem(CommercialOfferItem it)
    {
        if (InstaladoDoItem(it) is { } ib) return ModeloDoInstalado(ib);
        if (it.Modelo.Trim().Length > 0) return it.Modelo.Trim();
        return EquipDoItem(it) is { } eq ? RotuloCurto(eq) : it.EquipmentId.Length > 0 ? ModeloDe(it.EquipmentId) : "";
    }

    /// <summary>
    /// Um campo só para equipamento e modelo: o que for digitado ou escolhido
    /// liga o item no equipamento da proposta com esse modelo; se não houver,
    /// cria um não cadastrado (que passa a aparecer na lista).
    /// </summary>
    private void MudarEquipamentoDoItem(CommercialOfferItem it, ChangeEventArgs e, bool novo)
    {
        var t = (e.Value?.ToString() ?? "").Trim();
        if (t.Length == 0) { it.EquipmentId = ""; it.Modelo = ""; it.InstalledBaseId = ""; return; }
        // um equipamento instalado da planta (escolhido na lista): o item fica ligado a ele
        if (EquipsDaPlanta(it).FirstOrDefault(b => Textos.Igual(RotuloDoInstalado(b), t)) is { } ib)
        {
            LigarAoInstalado(it, ib);
            return;
        }
        if (it.InstalledBaseId.Length > 0) { it.InstalledBaseId = ""; it.SerialNumber = ""; it.Tag = ""; }
        var eq = _o.EquipamentosDaProposta.FirstOrDefault(x => Textos.Igual(RotuloCurto(x), t))
                 ?? _o.EquipamentosDaProposta.FirstOrDefault(x => Textos.Igual(x.Modelo, t));
        if (eq is not null)
        {
            it.EquipmentId = eq.Id;
            it.Modelo = ""; it.SerialNumber = ""; it.Tag = "";
            if (string.IsNullOrWhiteSpace(it.Ncm)) it.Ncm = NcmDaProposta();
            return;
        }
        it.EquipmentId = "";
        it.Modelo = t;
        if (!novo) LigarAoEquipamento(it);
    }

    /// <summary>
    /// A lista do campo Equipamento do item: com planta, só os equipamentos instalados
    /// nela; sem planta (cliente fora da base), os da proposta e os modelos já usados.
    /// </summary>
    private IEnumerable<(string Valor, string Rotulo)> OpcoesDoItem(CommercialOfferItem it)
    {
        if (PlantaDoItemId(it).Length == 0) return OpcoesDeEquipamento();
        var planta = PlantaDoItemNaBase(it)?.NomeUnidade ?? "";
        return EquipsDaPlanta(it).Select(b => (RotuloDoInstalado(b), planta + (b.ApplicationType.Trim().Length > 0 ? " · " + b.ApplicationType.Trim() : "")))
            .DistinctBy(x => x.Item1, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A lista de modelos (sem planta): os da proposta primeiro, depois os modelos já usados por alguém.</summary>
    private IEnumerable<(string Valor, string Rotulo)> OpcoesDeEquipamento()
    {
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var eq in _o.EquipamentosDaProposta.Where(x => (x.Modelo ?? "").Trim().Length > 0))
        {
            var v = RotuloCurto(eq);
            if (vistos.Add(v)) yield return (v, "nesta proposta" + (eq.Tag.Trim().Length > 0 ? $" · TAG {eq.Tag.Trim()}" : ""));
        }
        foreach (var m in ModelosConhecidos.Concat(_listas.Where(l => l.Lista == ListasCompartilhadasRepository.Modelo).Select(l => l.Valor)))
            if (vistos.Add(m.Trim())) yield return (m.Trim(), "");
    }

    // ================= part number (com a descrição) =================

    private List<(string Pn, string Descricao)>? _pnsConhecidos;

    /// <summary>Os part numbers já usados (listas e referências), com a última descrição de cada um.</summary>
    private List<(string Pn, string Descricao)> PartNumbersConhecidos() => _pnsConhecidos ??= _listas
        .Where(l => l.Lista == ListasCompartilhadasRepository.PartNumber).Select(l => (l.Valor, l.Extra, l.Data))
        .Concat(_refsCusto.Where(r => r.PartNumber.Trim().Length > 0).Select(r => (r.PartNumber.Trim(), r.Descricao, r.Data)))
        .GroupBy(x => IntelligenceService.NormPn(x.Item1))
        .Select(g => g.OrderByDescending(x => x.Item3).First())
        .Select(x => (x.Item1, x.Item2)).OrderBy(x => x.Item1).Take(3000).ToList();

    /// <summary>A descrição já conhecida do part number: a da BOM, senão a que alguém já digitou.</summary>
    private string DescricaoConhecida(string pn)
    {
        var n = IntelligenceService.NormPn(pn);
        if (n.Length == 0) return "";
        var bom = _bom.FirstOrDefault(b => IntelligenceService.NormPn(b.PartNumber) == n);
        var daBom = (bom?.DescricaoPt ?? "").Trim() is { Length: > 0 } pt ? pt : (bom?.DescricaoEn ?? "").Trim();
        if (daBom.Length > 0) return daBom;
        return PartNumbersConhecidos().FirstOrDefault(x => IntelligenceService.NormPn(x.Pn) == n).Descricao ?? "";
    }

    // ================= serial e TAG (os do modelo) =================

    /// <summary>Serial / TAG já usados com o modelo do equipamento não cadastrado.</summary>
    private IEnumerable<string> ValoresDoModeloEq(string lista, EquipamentoDaProposta eq) =>
        _listas.Where(l => l.Lista == lista && Textos.Igual(l.Chave, eq.Modelo) && (eq.Modelo ?? "").Trim().Length > 0)
            .Select(l => l.Valor).Distinct(StringComparer.OrdinalIgnoreCase).Take(100);

    private IEnumerable<string> ValoresDoModelo(string lista, CommercialOfferItem it)
    {
        var modelo = ModeloDoItem(it).Trim();
        if (modelo.Length == 0) return Array.Empty<string>();
        return _listas.Where(l => l.Lista == lista && Textos.Igual(l.Chave, modelo)).Select(l => l.Valor)
            .Concat(_o.EquipamentosDaProposta.Where(x => Textos.Igual(x.Modelo, modelo))
                .Select(x => lista == ListasCompartilhadasRepository.Serial ? x.SerialNumber : x.Tag))
            .Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(200);
    }
}
