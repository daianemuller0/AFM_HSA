namespace AfmHsa.Models;

// Entidades centrais da base industrial — mesmos campos do app original
// (src/lib/types.ts do projeto Leonardo). Persistidas em Parquet com os mesmos
// nomes de coluna (snake_case), preservando o formato do sistema de origem.

// companies
public class Company
{
    public string Id { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Segmento { get; set; } = "";
    public string Cidade { get; set; } = "";
    public string Estado { get; set; } = "";
    public string Regiao { get; set; } = "";
}

// clientUnits
public class ClientUnit
{
    public string Id { get; set; } = "";
    public string CompanyId { get; set; } = "";
    public string NomeUnidade { get; set; } = "";
    public string Cnpj { get; set; } = "";
    public string Cidade { get; set; } = "";
    public string Estado { get; set; } = "";
    public string Segmento { get; set; } = "";
    public string Regiao { get; set; } = "";
    public string VendedorId { get; set; } = "";
    /// <summary>Accountid da base: o código que identifica a planta (o nome pode mudar; o código fica).</summary>
    public string AccountId { get; set; } = "";
    /// <summary>Endereço da planta (rua, número, bairro…): o mapa procura primeiro por ele.</summary>
    public string Endereco { get; set; } = "";
    /// <summary>País da planta (vazio = Brasil).</summary>
    public string Pais { get; set; } = "";
}

// salespeople
public class Salesperson
{
    public string Id { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Email { get; set; } = "";
    public string Telefone { get; set; } = "";
    public string Cargo { get; set; } = "";
    public string Regiao { get; set; } = "";
    public string GestorId { get; set; } = "";
    public bool Ativo { get; set; } = true;
    public string Perfil { get; set; } = "";
    /// <summary>
    /// Segmentos de atuação. Um vendedor pode cuidar de mais de um segmento, e um
    /// segmento pode ter mais de um vendedor — a ligação com as plantas é por aqui.
    /// </summary>
    public List<string> Segmentos { get; set; } = new();
}

/// <summary>
/// Segmento de mercado (cimento, mineração, siderurgia…). É o eixo de divisão
/// comercial: cada vendedor atua num segmento e cada planta pertence a um,
/// o que define o responsável pela planta.
/// </summary>
public class Segment
{
    public string Id { get; set; } = "";
    public string Nome { get; set; } = "";
}

// equipment
public class Equipment
{
    public string Id { get; set; } = "";
    public string DocNum { get; set; } = "";
    public string Tipo { get; set; } = "";
    public string Modelo { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Aplicacao { get; set; } = "";
    public string Segmento { get; set; } = "";
    public string Fabricante { get; set; } = "";
    public decimal ValorCompleto { get; set; }
}

// installedBase
public class InstalledBase
{
    public string Id { get; set; } = "";

    // --- Campos usados pelo motor (oportunidades, dashboards, etc.) --------
    // Preenchidos a partir da planilha na importação; mantidos para não
    // quebrar o restante do sistema.
    public string ClientUnitId { get; set; } = "";
    public string EquipmentId { get; set; } = "";
    /// <summary>Quantos equipamentos iguais esta linha representa (a coluna Quantidade da planilha; 0 = 1).</summary>
    public int Quantidade { get; set; }
    /// <summary>A quantidade para contar (no mínimo 1).</summary>
    public int Unidades => Math.Max(Quantidade, 1);
    public int AnoInstalacao { get; set; }
    public string Criticidade { get; set; } = "";
    public string Status { get; set; } = "";
    public string VendedorId { get; set; } = "";

    /// <summary>
    /// Identificação da unidade física dentro da planta (TAG). Equipamentos iguais
    /// se distinguem pela tag, pelo número de série e pelo ano de instalação —
    /// por isso cada unidade é um registro próprio, e não uma linha com quantidade.
    /// </summary>
    public string Tag { get; set; } = "";

    // --- Colunas da planilha-mestre da Howden (HP Fan References) ----------
    // Exibidas na aba Base Instalada, na mesma ordem da planilha.
    public string HpFanReferenceId { get; set; } = "";
    public string PlantName { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public string Country { get; set; } = "";
    public string Industry { get; set; } = "";
    public string Process { get; set; } = "";
    public string SiteUnit { get; set; } = "";
    public string ProductType { get; set; } = "";
    public string Brand { get; set; } = "";
    public string ModelFamily { get; set; } = "";
    public string Designation { get; set; } = "";
    public string ContractNo { get; set; } = "";
    public string SerialNo { get; set; } = "";
    public string ClientRefNo { get; set; } = "";
    public string GaDrawingNo { get; set; } = "";
    public string ApplicationType { get; set; } = "";
    public string FansPerBoiler { get; set; } = "";
    public string ProductCompany { get; set; } = "";
    public string InstallYear { get; set; } = "";
    public string OperatingStatus { get; set; } = "";
    public string EndCustomer { get; set; } = "";
    public string Client { get; set; } = "";
    public string ClientCountry { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string RefNo { get; set; } = "";
    public string Agent { get; set; } = "";

    // --- Colunas do modelo novo (planilha da base de equipamentos) -------
    // Segmento → Industry, Cliente → Client, Site → PlantName/SiteUnit,
    // Cidade → City, UF → State, País → Country, Tipo → ProductType,
    // Fabricante → Brand, Modelo → ModelFamily, Nº referência → RefNo,
    // Nº de série → SerialNo, Tag / item → Tag, Ano → InstallYear,
    // Situação (campo) → OperatingStatus, Aplicação → ApplicationType.
    public string StatusFonte { get; set; } = "";
    public string DetalheAplicacao { get; set; } = "";
    public string AplicacaoFonte { get; set; } = "";
    public string Fontes { get; set; } = "";
    public string IdAfmHsa { get; set; } = "";
    public string CodigoInterno { get; set; } = "";
    /// <summary>ID equipamento da base: o código do equipamento (o que mudar nele, o código mostra o original).</summary>
    public string IdEquipamento { get; set; } = "";
}

// parts
public class Part
{
    public string Id { get; set; } = "";
    public string EquipmentId { get; set; } = "";
    public string Nome { get; set; } = "";
    public int CicloMeses { get; set; }
    public bool Critica { get; set; }
    public string Descritivo { get; set; } = "";
    public string Codigo { get; set; } = "";
    public decimal ValorEstimado { get; set; }
    public bool VenderJunto { get; set; }
    public string PecaComplementar { get; set; } = "";
    public string Observacao { get; set; } = "";
    public bool Ativo { get; set; } = true;
}

// salesHistory
public class SalesRecord
{
    public string Id { get; set; } = "";
    public string DataVenda { get; set; } = "";
    public string Pedido { get; set; } = "";
    public string ClientUnitId { get; set; } = "";
    public string EquipmentId { get; set; } = "";
    public string ItemVendido { get; set; } = "";
    public int Quantidade { get; set; }
    public decimal Valor { get; set; }
    public string VendedorId { get; set; } = "";
    public string Origem { get; set; } = "";

    /// <summary>TAG e nº de série da unidade física atendida — permite saber em
    /// qual dos equipamentos iguais da planta a venda foi feita.</summary>
    public string Tag { get; set; } = "";
    public string SerialNo { get; set; } = "";

    /// <summary>Partnumber do item vendido (liga a venda ao BOM do equipamento).</summary>
    public string PartNumber { get; set; } = "";

    /// <summary>
    /// Valor de uma unidade. <see cref="Valor"/> continua sendo o total da linha —
    /// é ele que alimenta dashboards e previsões. Quando a planilha antiga só
    /// trazia o total, o unitário é deduzido dele na leitura.
    /// </summary>
    public decimal ValorUnitario { get; set; }

    /// <summary>
    /// Como a peça é importada: "total" (declarada pelo valor do conjunto) ou
    /// "item" (item a item). Muda o custo da importação, por isso entra no
    /// histórico junto com o preço.
    /// </summary>
    public string TipoImportacao { get; set; } = "";

    /// <summary>Prazo de entrega combinado — texto livre ("45 dias", "10 semanas").</summary>
    public string PrazoEntrega { get; set; } = "";

    public string Observacao { get; set; } = "";
}

// users
public class AppUser
{
    public string Id { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string Perfil { get; set; } = "";
    public string Telefone { get; set; } = "";
    public string SalespersonId { get; set; } = "";
    /// <summary>As páginas que o usuário vê, separadas por vírgula (chaves de Acessos.Paginas); vazio = as do perfil.</summary>
    public string Paginas { get; set; } = "";
    public bool Ativo { get; set; } = true;
    public string CriadoEm { get; set; } = "";
}
