using UnityEngine;

namespace OPMIntegracoes
{
    /// <summary>
    /// Afterlight: link discreto de apoio no canto superior esquerdo do menu principal. Só aparece no menu (nunca em
    /// voo); ao clicar abre a página de doação no navegador. Configuração opcional: nó AFTERLIGHT_APOIO { mostrar = false }
    /// esconde o link; url = ... troca o destino.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, false)]
    public class BotaoApoio : MonoBehaviour
    {
        const string UrlPadrao = "https://github.com/sponsors/AlarconPedro";
        const string Texto = "\u2665  Support Afterlight";
        const string Dica = "Afterlight is free. If you enjoy it, you can support it on GitHub Sponsors.";

        string url = UrlPadrao;
        bool mostrar = true;
        GUIStyle estilo, estiloDica;
        float inicio;

        void Start()
        {
            inicio = Time.realtimeSinceStartup;
            foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("AFTERLIGHT_APOIO"))
            {
                bool b;
                if (n.HasValue("mostrar") && bool.TryParse(n.GetValue("mostrar"), out b)) mostrar = b;
                if (n.HasValue("url") && n.GetValue("url").StartsWith("https://")) url = n.GetValue("url");
            }
        }

        void OnGUI()
        {
            if (!mostrar) return;
            if (estilo == null)
            {
                estilo = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
                estilo.normal.textColor = new Color(1f, 0.82f, 0.55f, 0.55f);
                estilo.hover.textColor = new Color(1f, 0.86f, 0.6f, 1f);
                estiloDica = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
                estiloDica.normal.textColor = new Color(1f, 1f, 1f, 0.75f);
            }
            // aparece suavemente depois que o menu termina de entrar
            float a = Mathf.Clamp01((Time.realtimeSinceStartup - inicio - 1.5f) / 1.5f);
            if (a <= 0f) return;
            Color antes = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);

            float escala = GameSettings.UI_SCALE;
            Rect r = new Rect(14f * escala, 10f * escala, 190f * escala, 24f * escala);
            estilo.fontSize = Mathf.RoundToInt(13 * escala);
            estiloDica.fontSize = Mathf.RoundToInt(11 * escala);
            if (GUI.Button(r, Texto, estilo)) Application.OpenURL(url);
            if (r.Contains(Event.current.mousePosition))
                GUI.Label(new Rect(r.x, r.yMax, 300f * escala, 40f * escala), Dica, estiloDica);
            GUI.color = antes;
        }
    }
}
