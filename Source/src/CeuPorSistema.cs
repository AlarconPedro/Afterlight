using System.Collections.Generic;
using UnityEngine;

namespace OPMIntegracoes
{
    /// <summary>
    /// OPM-KSP: céu de acordo com o sistema estelar. Cada sistema (Kerbol, Kcalbeloh, Cosmic Serenity, Starpunk Cluster)
    /// tem o próprio céu: ao passar por um buraco de minhoca ou ao olhar outro sistema no mapa, o céu troca. O menu
    /// principal usa o céu indicado em "menu". O Sigma Replacements SkyBox deixa de trocar o céu (CeuDoMenu.cfg tira as
    /// listas dele); as texturas continuam carregadas pelo GameDatabase, então nada é lido do disco na troca.
    /// Configuração: nó OPM_CEU { menu = caminho; SISTEMA { estrela = Nome; ceu = caminho } } — "caminho" sem o
    /// sufixo _PositiveX etc. Estrela sem entrada (Kerbol) fica com o céu original do KSP.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class CeuPorSistema : CeuBase { }

    /// <summary>O AllGameScenes não roda no menu principal; esta classe põe o céu do menu.</summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, false)]
    public class CeuMenuPrincipal : CeuBase { }

    public class CeuBase : MonoBehaviour
    {
        static readonly string[] Lados = { "_PositiveX", "_NegativeX", "_PositiveY", "_NegativeY", "_PositiveZ", "_NegativeZ" };
        // mesma correspondência de faces do Sigma (YP recebe NegativeY e YN recebe PositiveY)
        static readonly Dictionary<string, int> Face = new Dictionary<string, int>
        {
            { "XP", 0 }, { "XN", 1 }, { "YP", 3 }, { "YN", 2 }, { "ZP", 4 }, { "ZN", 5 }
        };

        static string ceuMenu;
        static Dictionary<string, string> porEstrela;
        static readonly Dictionary<string, Texture[]> cache = new Dictionary<string, Texture[]>();
        // textura original de cada face, para voltar ao céu do KSP no sistema de Kerbol
        static readonly Dictionary<Renderer, Texture> originais = new Dictionary<Renderer, Texture>();

        string aplicado;   // caminho do céu atual ("" = original, null = ainda não aplicado nesta cena)
        float proxima;

        static void Ler()
        {
            if (porEstrela != null) return;
            porEstrela = new Dictionary<string, string>();
            foreach (var n in GameDatabase.Instance.GetConfigNodes("OPM_CEU"))
            {
                if (n.HasValue("menu")) ceuMenu = n.GetValue("menu");
                foreach (var s in n.GetNodes("SISTEMA"))
                {
                    string e = s.GetValue("estrela"), c = s.GetValue("ceu");
                    if (!string.IsNullOrEmpty(e) && !string.IsNullOrEmpty(c)) porEstrela[e] = c;
                }
            }
        }

        static Texture[] Texturas(string caminho)
        {
            if (string.IsNullOrEmpty(caminho)) return null;
            if (cache.TryGetValue(caminho, out var t)) return t;
            t = new Texture[6];
            for (int i = 0; i < 6; i++)
            {
                t[i] = GameDatabase.Instance.GetTexture(caminho + Lados[i], false);
                if (t[i] == null) { Debug.LogWarning("[OPM Céu] textura não encontrada: " + caminho + Lados[i]); t = null; break; }
            }
            cache[caminho] = t;
            return t;
        }

        void Start()
        {
            Ler();
            proxima = 0;
            if (HighLogic.LoadedScene == GameScenes.MAINMENU) Aplicar(GameObject.Find("MainMenuGalaxy"), ceuMenu);
        }

        void LateUpdate()
        {
            if (HighLogic.LoadedScene == GameScenes.MAINMENU)
            {
                // o menu monta a galáxia uma vez; reaplica só se ela aparecer depois do Start
                if (aplicado != (ceuMenu ?? "") && Time.time > proxima) { proxima = Time.time + 1f; Aplicar(GameObject.Find("MainMenuGalaxy"), ceuMenu); }
                return;
            }
            if (Time.time < proxima) return;
            proxima = Time.time + 0.5f;
            var corpo = CorpoAtual();
            if (corpo == null || GalaxyCubeControl.Instance == null) return;
            var estrela = Estrela(corpo);
            string ceu = estrela != null && porEstrela.TryGetValue(estrela.bodyName, out var c) ? c : "";
            if (ceu != aplicado) Aplicar(GalaxyCubeControl.Instance.gameObject, ceu);
        }

        static CelestialBody CorpoAtual()
        {
            if ((HighLogic.LoadedScene == GameScenes.TRACKSTATION || MapView.MapIsEnabled) && PlanetariumCamera.fetch != null)
            {
                var alvo = PlanetariumCamera.fetch.target;
                if (alvo != null)
                {
                    if (alvo.celestialBody != null) return alvo.celestialBody;
                    if (alvo.vessel != null) return alvo.vessel.mainBody;
                }
            }
            if (HighLogic.LoadedSceneIsFlight) return FlightGlobals.currentMainBody;
            return FlightGlobals.GetHomeBody();
        }

        /// <summary>A estrela do sistema: o corpo que orbita o Sol central (ou o próprio Sol).</summary>
        static CelestialBody Estrela(CelestialBody b)
        {
            var sol = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
            for (int i = 0; i < 20 && b != null; i++)
            {
                if (b == sol || b.referenceBody == null || b.referenceBody == b) return b;
                if (b.referenceBody == sol) return b;
                b = b.referenceBody;
            }
            return b;
        }

        void Aplicar(GameObject ceu, string caminho)
        {
            if (ceu == null) return;
            var tex = Texturas(caminho);
            foreach (var r in ceu.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !Face.TryGetValue(r.name, out int f)) continue;
                var m = r.material;
                if (m == null) continue;
                if (!originais.ContainsKey(r)) originais[r] = m.mainTexture;
                var nova = tex != null ? tex[f] : originais[r];
                if (nova == null) continue;
                var antiga = m.mainTexture;
                if (antiga != null && tex != null) { nova.anisoLevel = antiga.anisoLevel; nova.wrapMode = antiga.wrapMode; }
                m.mainTexture = nova;
            }
            aplicado = tex != null ? caminho : "";
            Debug.Log("[OPM Céu] " + (tex != null ? caminho : "céu original do KSP"));
        }

        void OnDestroy()
        {
            // os renderers da cena que saiu deixam de existir
            var mortos = new List<Renderer>();
            foreach (var r in originais.Keys) if (r == null) mortos.Add(r);
            foreach (var r in mortos) originais.Remove(r);
        }
    }
}
