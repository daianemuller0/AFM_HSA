namespace AfmHsa.Data;

/// <summary>
/// Busca aproximada para o que a equipe digita: sem acento nem caixa, cada
/// palavra digitada tem de aparecer no texto — inteira, como começo de uma
/// palavra ou com uma ou duas letras trocadas ("petrobas" acha "Petrobras",
/// "gerdal" acha "Gerdau"). Devolve uma nota (maior = melhor); null = não combina.
/// </summary>
public static class BuscaAproximada
{
    public static int? Nota(string digitado, string texto)
    {
        var termos = Palavras(digitado);
        if (termos.Length == 0) return 0;
        var alvo = Textos.Simples(texto);
        var palavras = Palavras(texto);
        var nota = 0;
        foreach (var t in termos)
        {
            if (palavras.Any(p => p.StartsWith(t, StringComparison.Ordinal))) nota += 6;   // começo de palavra
            else if (alvo.Contains(t, StringComparison.Ordinal)) nota += 4;                 // no meio
            else if (Parecida(t, palavras)) nota += 1;                                       // com erro de digitação
            else return null;
        }
        if (alvo.StartsWith(termos[0], StringComparison.Ordinal)) nota += 3;
        return nota;
    }

    /// <summary>Os itens que combinam, do melhor para o pior.</summary>
    public static List<T> Filtrar<T>(IEnumerable<T> itens, string digitado, Func<T, string> texto, int maximo = 15) =>
        itens.Select(i => (Item: i, Nota: Nota(digitado, texto(i)), Texto: texto(i)))
            .Where(x => x.Nota is not null)
            .OrderByDescending(x => x.Nota).ThenBy(x => x.Texto, StringComparer.CurrentCultureIgnoreCase)
            .Take(maximo).Select(x => x.Item).ToList();

    private static string[] Palavras(string s)
    {
        var t = Textos.Simples(s);
        var limpo = new string(t.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());
        return limpo.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>A palavra digitada bate, com até 1 erro (3 a 5 letras) ou 2 (6 ou mais), com uma palavra do texto ou o começo dela.</summary>
    private static bool Parecida(string termo, string[] palavras)
    {
        var limite = termo.Length >= 6 ? 2 : termo.Length >= 3 ? 1 : 0;
        if (limite == 0) return false;
        foreach (var p in palavras)
        {
            if (Distancia(termo, p) <= limite) return true;
            if (p.Length > termo.Length && Distancia(termo, p[..termo.Length]) <= limite) return true;
        }
        return false;
    }

    /// <summary>Distância de edição (Levenshtein): quantas letras trocar, pôr ou tirar.</summary>
    private static int Distancia(string a, string b)
    {
        var d = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) d[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var anterior = d[0];
            d[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var guarda = d[j];
                d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), anterior + (a[i - 1] == b[j - 1] ? 0 : 1));
                anterior = guarda;
            }
        }
        return d[b.Length];
    }
}
