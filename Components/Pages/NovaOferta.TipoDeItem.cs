using System.Globalization;
using System.Text.RegularExpressions;
using AfmHsa.Data;

namespace AfmHsa.Components.Pages;

/// <summary>
/// O começo da proposta: itens importados ou nacionais e o tipo do item
/// (compressor, pré-aquecedor, ventilador centrífugo… e os incluídos pelo
/// "+"), com a NCM cadastrada de cada tipo, que vira a NCM dos itens. E a
/// confirmação (o resumo) antes de gerar o Word/PDF.
/// </summary>
public partial class NovaOferta
{
    private List<TiposDeItem.Tipo> _tiposDeItem = new();

    /// <summary>O cadastro aberto (incluir um tipo pelo "+" ou trocar a NCM de um tipo); null = fechado.</summary>
    private FormDoTipo? _formTipo;
    private string? _erroTipo;

    private sealed class FormDoTipo
    {
        public string Origem = "";
        public string Nome = "";
        public string Ncm = "";
        public string IpiPct = "";
        public string Descricao = "";
        /// <summary>Trocando a NCM de um tipo que já existe (o nome não muda).</summary>
        public bool Editando;
    }

    private void LerTiposDeItem() => _tiposDeItem = TiposRepo.Todos();

    private string OrigemEscolhida => TiposDeItem.OrigemDa(_o);

    private TiposDeItem.Tipo? TipoEscolhido
    {
        get
        {
            var origem = OrigemEscolhida;
            var nome = TiposDeItem.NomeDo(_o);
            return origem.Length == 0 || nome.Length == 0 ? null
                : _tiposDeItem.FirstOrDefault(t => t.Origem == origem && t.Id == TiposDeItem.Id(origem, nome));
        }
    }

    /// <summary>A NCM que os itens novos recebem: a do tipo escolhido; sem tipo, a de compressor.</summary>
    private string NcmDaProposta() => TipoEscolhido is { Ncm.Length: > 0 } t ? t.Ncm : ListasDaProposta.NcmDeCompressor;

    private void EscolherOrigem(string origem)
    {
        if (OrigemEscolhida == origem) return;
        var ncmAntes = NcmDaProposta();
        _o.OrigemDosItens = origem;
        // o tipo escolhido só continua se existir na outra origem (compressor existe nas duas)
        var nome = TiposDeItem.NomeDo(_o);
        var mesmo = nome.Length > 0 ? _tiposDeItem.FirstOrDefault(t => t.Origem == origem && t.Id == TiposDeItem.Id(origem, nome)) : null;
        if (mesmo is null)
        {
            _o.TipoDeItem = ""; _o.TipoEquipamento = "";
            TrocarNcmPadrao(ncmAntes, NcmDaProposta());
        }
        else AplicarTipo(mesmo, ncmAntes);
        _formTipo = null;
    }

    private void EscolherTipoDeItem(TiposDeItem.Tipo t)
    {
        var ncmAntes = NcmDaProposta();
        _o.OrigemDosItens = t.Origem;
        AplicarTipo(t, ncmAntes);
        if (_formTipo is { Editando: true }) _formTipo = null;
    }

    /// <summary>Marca o tipo na proposta e leva a NCM dele aos itens que estavam com a NCM padrão (ou sem NCM).</summary>
    private void AplicarTipo(TiposDeItem.Tipo t, string ncmAntes)
    {
        _o.TipoDeItem = t.Nome;
        _o.TipoEquipamento = t.AbreFichaDeVentilador ? VentiladorCentrifugo.Ventiladores : "";
        // completo ↔ partes e peças: as abas de ventilador já criadas acompanham (tipo da oferta, descrição e NCM)
        if (t.AbreFichaDeVentilador)
        {
            var tipoOferta = TiposDeItem.TipoDaOfertaPadrao(t.Nome);
            var ncmDaOferta = TiposRepo.DoTipoDaOferta(tipoOferta)?.Ncm;
            foreach (var it in _items)
            {
                if (VentiladorCentrifugo.Ler(it) is not { } ficha) continue;
                if (ficha.TipoOferta is not ("Ventilador completo" or "Partes e Peças para Ventiladores")) continue;
                ficha.TipoOferta = tipoOferta;
                VentiladorCentrifugo.Aplicar(ficha, it, ncmDaOferta);
            }
        }
        if (t.Ncm.Length > 0) TrocarNcmPadrao(ncmAntes, t.Ncm);
    }

    /// <summary>Os itens (e o item novo) que estavam com a NCM padrão anterior, ou sem NCM, recebem a nova; os trocados à mão ficam.</summary>
    private void TrocarNcmPadrao(string ncmAntes, string ncmNova)
    {
        if (string.IsNullOrWhiteSpace(_novoItem.Ncm) || _novoItem.Ncm == ncmAntes) _novoItem.Ncm = ncmNova;
        var mudou = false;
        foreach (var it in _items)
        {
            if (it == _itemDemais || !(string.IsNullOrWhiteSpace(it.Ncm) || it.Ncm == ncmAntes)) continue;
            if (it.Ncm != ncmNova) { it.Ncm = ncmNova; mudou = true; }
        }
        if (mudou) AtualizarPrecos();
    }

    private void AbrirNovoTipo()
    {
        _erroTipo = null;
        _formTipo = new FormDoTipo { Origem = OrigemEscolhida.Length > 0 ? OrigemEscolhida : TiposDeItem.Importados };
    }

    private void EditarNcmDoTipo(TiposDeItem.Tipo t)
    {
        _erroTipo = null;
        _formTipo = new FormDoTipo
        {
            Origem = t.Origem, Nome = t.Nome, Ncm = t.Ncm, Descricao = t.Descricao, Editando = true,
            IpiPct = (t.Ipi * 100m).ToString("0.##", new CultureInfo("pt-BR")),
        };
    }

    private static readonly Regex FormatoDaNcm = new(@"^\d{4}\.\d{2}\.\d{2}$");

    private void GravarTipo()
    {
        if (_formTipo is not { } f) return;
        _erroTipo = null;
        var nome = f.Nome.Trim();
        var ncm = NormalizarNcm(f.Ncm);
        if (nome.Length == 0) { _erroTipo = "Diga o nome do item (ex.: Trocador de calor)."; return; }
        if (!FormatoDaNcm.IsMatch(ncm)) { _erroTipo = "A NCM tem 8 dígitos, no formato 0000.00.00."; return; }
        var textoIpi = f.IpiPct.Replace("%", "").Trim();
        if (!decimal.TryParse(textoIpi.Length == 0 ? "0" : textoIpi, NumberStyles.Number, new CultureInfo("pt-BR"), out var ipiPct) || ipiPct < 0m || ipiPct > 100m)
        { _erroTipo = "O IPI é um percentual de 0 a 100 (ex.: 3,25)."; return; }
        if (!f.Editando && _tiposDeItem.Any(t => t.Origem == f.Origem && t.Id == TiposDeItem.Id(f.Origem, nome)))
        { _erroTipo = $"\"{nome}\" já está na lista de {TiposDeItem.RotuloDaOrigem(f.Origem).ToLowerInvariant()}: escolha e troque a NCM dele."; return; }

        var tipo = new TiposDeItem.Tipo(f.Origem, nome, ncm, Math.Round(ipiPct / 100m, 6), f.Descricao.Trim());
        var ncmAntes = NcmDaProposta();
        TiposRepo.Gravar(tipo, _usuario);
        ListasDaProposta.Reler();
        LerTiposDeItem();
        _formTipo = null;
        // o tipo cadastrado (ou com a NCM nova) passa a ser o da proposta
        if (TiposRepo.Do(tipo.Origem, tipo.Nome) is { } gravado)
        {
            _o.OrigemDosItens = gravado.Origem;
            AplicarTipo(gravado, ncmAntes);
        }
        _msg = f.Editando ? $"NCM de {nome} cadastrada: {TiposDeItem.TextoDaNcm(ncm, tipo.Ipi)}." : $"{nome} incluído em {TiposDeItem.RotuloDaOrigem(f.Origem).ToLowerInvariant()}.";
    }

    private void ExcluirTipo(TiposDeItem.Tipo t)
    {
        if (t.DoSistema) return;
        TiposRepo.Excluir(t);
        ListasDaProposta.Reler();
        LerTiposDeItem();
        if (TipoEscolhido is null && TiposDeItem.NomeDo(_o) == t.Nome)
        {
            _o.TipoDeItem = ""; _o.TipoEquipamento = "";
            TrocarNcmPadrao(t.Ncm, NcmDaProposta());
        }
        _formTipo = null;
        _msg = $"{t.Nome} saiu da lista.";
    }

    /// <summary>"84049010" → "8404.90.10".</summary>
    private static string NormalizarNcm(string texto)
    {
        var digitos = new string((texto ?? "").Where(char.IsDigit).ToArray());
        return digitos.Length == 8 ? $"{digitos[..4]}.{digitos[4..6]}.{digitos[6..]}" : (texto ?? "").Trim();
    }

    // =====================================================================
    // confirmação antes de gerar o Word/PDF
    // =====================================================================

    /// <summary>"word" ou "pdf" esperando a confirmação; null = sem confirmação aberta.</summary>
    private string? _confirmarDoc;

    /// <summary>O botão "Salvar e gerar Word": confere o que impede o documento e abre o resumo para confirmar.</summary>
    private void SalvarEGerarWord() => PedirConfirmacao("word");

    private void SalvarEGerarPdf() => PedirConfirmacao("pdf");

    private void PedirConfirmacao(string formato)
    {
        if (_gerando) return;
        if (Cambio.BloqueioDosDocumentos(_o) is { } bloqueio) { _erro = bloqueio; return; }
        if (_items.Count == 0) { _erro = "Inclua ao menos um item: a proposta comercial é a lista deles."; return; }
        _erro = null;
        _confirmarDoc = formato;
    }

    private async Task ConfirmarDocumento()
    {
        var formato = _confirmarDoc;
        _confirmarDoc = null;
        if (formato == "pdf") await GerarPdfConfirmado();
        else await GerarWordConfirmado();
    }

    /// <summary>As NCMs dos itens, para o resumo: "8404.90.10 = 3,25% de IPI (3 itens)".</summary>
    private List<string> NcmsDoResumo() => _items
        .Where(i => i != _itemDemais)
        .GroupBy(i => (i.Ncm ?? "").Trim())
        .OrderByDescending(g => g.Count())
        .Select(g =>
        {
            var qtd = g.Count() == 1 ? "1 item" : $"{g.Count()} itens";
            if (g.Key.Length == 0) return $"a definir ({qtd})";
            var n = ListasDaProposta.NcmDo(g.Key);
            return (n is null ? g.Key : TiposDeItem.TextoDaNcm(n.Codigo, n.Ipi)) + $" ({qtd})";
        })
        .ToList();
}
