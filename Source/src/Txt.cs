using KSP.Localization;

namespace OPMColonias
{
    /// <summary>
    /// Textos na tela. Ficam em Traducoes/&lt;idioma&gt;.cfg (chaves #OPM_...) e seguem o idioma do KSP; o que não existir no
    /// idioma do jogador aparece em inglês (o próprio KSP carrega en-us primeiro). &lt;&lt;1&gt;&gt;, &lt;&lt;2&gt;&gt;... são os valores.
    /// </summary>
    public static class Txt
    {
        public static string Tx(string chave, params object[] valores)
        {
            if (!Localizer.TryGetStringByTag("#OPM_" + chave, out var s)) return chave;
            s = s.Replace("\\n", "\n");
            for (int i = 0; i < valores.Length; i++) s = s.Replace("<<" + (i + 1) + ">>", valores[i]?.ToString() ?? "");
            return s;
        }

        /// <summary>Singular ou plural: chave + "_1" ou chave + "_n".</summary>
        public static string TxN(string chave, int n) { return Tx(chave + (n == 1 ? "_1" : "_n"), n); }
    }
}
