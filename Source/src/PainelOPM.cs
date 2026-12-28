using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;
using static OPMColonias.Txt;

namespace OPMColonias
{
    /// <summary>
    /// Ajustes do painel OPM: o que o jogador muda no painel fica em PluginData/Painel.cfg (vale para todos os saves)
    /// e é copiado por cima dos nós de configuração (OPM_CONSTRUCAO, OPM_CULLING...) assim que o jogo carrega — cada
    /// recurso continua lendo a própria configuração do jeito de sempre.
    /// </summary>
    public static class Ajustes
    {
        static readonly string Arq = KSPUtil.ApplicationRootPath + "GameData/OPMIntegracoes/PluginData/Painel.cfg";
        static ConfigNode dados;

        static ConfigNode Dados()
        {
            if (dados != null) return dados;
            try { dados = File.Exists(Arq) ? ConfigNode.Load(Arq) : null; } catch { dados = null; }
            if (dados == null) dados = new ConfigNode();
            return dados;
        }

        static ConfigNode Original(string no) { return GameDatabase.Instance?.GetConfigNodes(no).FirstOrDefault(); }

        public static string Ler(string no, string chave, string padrao)
        {
            return Dados().GetNode(no)?.GetValue(chave) ?? Original(no)?.GetValue(chave) ?? padrao;
        }

        public static void Gravar(string no, string chave, string valor)
        {
            var n = Dados().GetNode(no) ?? Dados().AddNode(no);
            n.SetValue(chave, valor, true);
            Original(no)?.SetValue(chave, valor, true);
            try { Directory.CreateDirectory(Path.GetDirectoryName(Arq)); Dados().Save(Arq); }
            catch (Exception e) { Debug.LogWarning("[OPM Painel] não salvou: " + e.Message); }
        }

        public static void Gravar(string no, string chave, bool v) { Gravar(no, chave, v ? "true" : "false"); }
        public static void Gravar(string no, string chave, double v) { Gravar(no, chave, v.ToString("R", CultureInfo.InvariantCulture)); }

        /// <summary>Copia os ajustes salvos por cima dos nós de configuração carregados.</summary>
        public static void Aplicar()
        {
            int n = 0;
            foreach (ConfigNode no in Dados().nodes)
            {
                var o = Original(no.name);
                if (o == null) continue;
                foreach (ConfigNode.Value v in no.values) { o.SetValue(v.name, v.value, true); n++; }
            }
            if (n > 0) Debug.Log($"[OPM Painel] {n} ajustes do painel aplicados");
        }

        /// <summary>Apaga os ajustes do painel (vale ao reiniciar o jogo).</summary>
        public static void Restaurar()
        {
            dados = new ConfigNode();
            try { if (File.Exists(Arq)) File.Delete(Arq); } catch { }
        }

        public static bool TemAjustes { get { return Dados().CountNodes > 0; } }
    }

    /// <summary>Aplica os ajustes salvos antes de qualquer recurso ler a configuração.</summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class AjustesIniciais : MonoBehaviour
    {
        void Awake() { Ajustes.Aplicar(); }
    }

    /// <summary>
    /// Painel OPM: botão na barra lateral do jogo (voo, centro espacial e estação de rastreamento) com as obras de todas
    /// as bases (mesmo em outros planetas), simulador de tempo e as configurações dos recursos do OPM-KSP.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class PainelOPM : MonoBehaviour
    {
        static PainelOPM inst;
        ApplicationLauncherButton botao;
        bool aberto;
        Rect janela = new Rect(120, 80, 1010, 620);
        int aba;
        static string[] Abas { get { return new[] { Tx("Aba0"), Tx("Aba1"), Tx("Aba2") }; } }
        Vector2 rolBases, rolObras, rolCfg;
        Vessel baseSel; string idSel;
        List<Vessel> bases = new List<Vessel>();
        float proxLista;
        int simKerbals = -1;
        static Texture2D icone;

        static bool CenaComPainel
        {
            get
            {
                var c = HighLogic.LoadedScene;
                return c == GameScenes.FLIGHT || c == GameScenes.SPACECENTER || c == GameScenes.TRACKSTATION;
            }
        }

        void Start()
        {
            if (!CenaComPainel) { Destroy(this); return; }
            inst = this;
            ConfigConstrucao.Carregar();
            if (ApplicationLauncher.Ready) CriarBotao();
            else GameEvents.onGUIApplicationLauncherReady.Add(CriarBotao);
        }

        void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(CriarBotao);
            if (botao != null && ApplicationLauncher.Instance != null) ApplicationLauncher.Instance.RemoveModApplication(botao);
            if (inst == this) inst = null;
        }

        void CriarBotao()
        {
            if (botao != null || ApplicationLauncher.Instance == null) return;
            if (icone == null) icone = GameDatabase.Instance.GetTexture("OPMIntegracoes/Icones/painel", false) ?? Texture2D.whiteTexture;
            botao = ApplicationLauncher.Instance.AddModApplication(() => aberto = true, () => aberto = false, null, null, null, null,
                ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW | ApplicationLauncher.AppScenes.SPACECENTER | ApplicationLauncher.AppScenes.TRACKSTATION,
                icone);
        }

        /// <summary>Para o teste da bancada.</summary>
        public static void Abrir(int qualAba) { if (inst != null) { inst.aberto = true; inst.aba = qualAba; inst.botao?.SetTrue(false); } }
        public static void Fechar() { if (inst != null) { inst.aberto = false; inst.botao?.SetFalse(false); } }

        void OnGUI()
        {
            if (!aberto) return;
            GUI.skin = HighLogic.Skin;
            janela = GUILayout.Window(GetInstanceID(), janela, Desenhar, "Afterlight");
        }

        void Desenhar(int id)
        {
            GUILayout.BeginHorizontal();
            var abas = Abas;
            for (int i = 0; i < abas.Length; i++) if (GUILayout.Toggle(aba == i, abas[i], "Button", GUILayout.Width(150))) aba = i;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Tx("Fechar"), GUILayout.Width(80))) { aberto = false; botao?.SetFalse(false); }
            GUILayout.EndHorizontal();
            try
            {
                if (aba == 0) AbaObras();
                else if (aba == 1) AbaMinimapa();
                else AbaConfig();
            }
            catch (Exception e) { GUILayout.Label("<color=orange>" + e.Message + "</color>"); }
            GUI.DragWindow();
        }

        // ------------------------------------------------------------------ obras

        /// <summary>Fila de obras de uma nave: o módulo dela (editável) ou, se não houver, uma cópia lida do save (só leitura).</summary>
        static OPMObras Modulo(Vessel v) { try { return v?.FindVesselModuleImplementing<OPMObras>(); } catch { return null; } }

        static List<Obra> FilaDoSave(Vessel v)
        {
            var no = v?.protoVessel?.vesselModules?.GetNode("OPMObras");
            return no == null ? new List<Obra>() : no.GetNodes("OBRA").Select(Obra.Ler).ToList();
        }

        static bool TemOficina(Vessel v)
        {
            if (v.loaded) return v.parts.Any(p => p.FindModuleImplementing<OPMConstrutorBase>() != null);
            return v.protoVessel != null && v.protoVessel.protoPartSnapshots.Any(pp => pp.modules.Any(m => m.moduleName == "OPMConstrutorBase"));
        }

        void AtualizarLista()
        {
            if (Time.realtimeSinceStartup < proxLista) return;
            proxLista = Time.realtimeSinceStartup + 2f;
            bases = FlightGlobals.Vessels.Where(v => v != null && v.vesselType != VesselType.SpaceObject && v.vesselType != VesselType.Debris
                && v.vesselType != VesselType.Flag && (TemOficina(v) || (Modulo(v)?.Fila.Count ?? FilaDoSave(v).Count) > 0))
                .OrderBy(v => v.mainBody?.bodyName).ThenBy(v => v.vesselName).ToList();
            if (baseSel == null && idSel != null) baseSel = bases.FirstOrDefault(v => v.id.ToString() == idSel);
            if (baseSel == null || !bases.Contains(baseSel))
                baseSel = bases.FirstOrDefault(v => v == FlightGlobals.ActiveVessel) ?? bases.FirstOrDefault();
        }

        static string Corpo(Vessel v) { return v.mainBody == null ? "?" : KSP.Localization.Localizer.Format("<<1>>", v.mainBody.displayName); }

        static string Tempo(double s)
        {
            if (double.IsInfinity(s) || double.IsNaN(s)) return "—";
            return KSPUtil.PrintTimeCompact(s, false);
        }

        void AbaObras()
        {
            AtualizarLista();
            GUILayout.BeginHorizontal();
            // bases (todas, em qualquer planeta)
            GUILayout.BeginVertical(GUILayout.Width(230));
            GUILayout.Label("<b>" + Tx("BasesOficina") + "</b>");
            rolBases = GUILayout.BeginScrollView(rolBases, GUILayout.Height(520));
            foreach (var v in bases)
            {
                var m = Modulo(v);
                var fila = m != null ? m.Fila : FilaDoSave(v);
                string txt = $"{v.vesselName}\n<size=11>{Corpo(v)} • {TxN("NObras", fila.Count)}</size>";
                if (GUILayout.Toggle(baseSel == v, txt, "Button")) { if (baseSel != v) { baseSel = v; idSel = v.id.ToString(); simKerbals = -1; } }
            }
            if (bases.Count == 0) GUILayout.Label(Tx("NenhumaBase"));
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.BeginVertical();
            if (baseSel != null) DetalheBase(baseSel);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        void DetalheBase(Vessel v)
        {
            var m = Modulo(v);
            bool editavel = m != null;
            var fila = editavel ? m.Fila : FilaDoSave(v);
            var tripulacao = (editavel ? m.Tripulacao() : v.protoVessel?.GetVesselCrew()) ?? new List<ProtoCrewMember>();
            var prods = OPMObras.Produtividades(tripulacao);
            int livres = OPMObras.Dividir(fila, prods);
            if (editavel) m.Livres = livres;
            double rp = Recursos.Total(v, "RocketParts"), spTem = Recursos.Total(v, MetaisRaros.Componentes);
            double precisa = fila.Sum(o => Math.Max(0, o.Custo - o.Feito) * o.PorUnidadeRP);
            double precisaAv = fila.Sum(o => Math.Max(0, o.Custo - o.Feito) * o.PorUnidadeAv);
            int engenheiros = tripulacao.Count(k => k.trait == "Engineer");

            GUILayout.Label($"<b>{v.vesselName}</b> — {Corpo(v)} ({Tx(v.loaded ? "Carregada" : "Longe")})");
            GUILayout.Label(Tx("LinhaDetalhe", tripulacao.Count, TxN("Engenheiros", engenheiros), livres, $"{rp:F0}", $"{precisa:F0}")
                + (rp + 1e-6 < precisa ? " <color=orange>" + Tx("Faltam", $"{precisa - rp:F0}") + "</color>" : "")
                + (precisaAv > 0 || spTem > 0 ? "\n" + Tx("LinhaComp", $"{spTem:F0}", $"{precisaAv:F0}") + (spTem + 1e-6 < precisaAv ? " <color=orange>" + Tx("Faltam", $"{precisaAv - spTem:F0}") + "</color>" : "") : ""));
            if (!editavel) GUILayout.Label("<color=orange>" + Tx("SoLeitura") + "</color>");

            // turno da base
            if (editavel)
            {
                if (OPMObras.ComTAC) EscolherTurno(m, true);
                else GUILayout.Label(Tx("TurnoContinuo"));
            }

            // obras
            GUILayout.Label("<b>" + Tx("Aba0") + "</b>");
            rolObras = GUILayout.BeginScrollView(rolObras, GUILayout.Height(250));
            double[] fimReal = OPMObras.Simular(fila, prods);
            double fator = OPMObras.ComTAC && (m == null || !m.Turnos) ? 2 : 1;
            for (int i = 0; i < fila.Count; i++)
            {
                var o = fila[i];
                var av = PartLoader.getPartInfoByName(o.Peca);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{av?.title ?? o.Peca}{(o.DaPlanta ? " " + Tx("DaPlanta") : "")}\n<size=11>{Tx("LinhaObra", $"{100 * o.Feito / Math.Max(o.Custo, 1e-9):F0}", o.TextoCusto(), o.TextoCusto(true), Tempo(fimReal[i] * fator))}{(o.Estado.Length > 0 ? " • " + o.Estado : "")}</size>", GUILayout.Width(320));
                GUI.enabled = editavel;
                for (int p = 0; p < 3; p++)
                    if (GUILayout.Toggle(o.Prioridade == p, Obra.NomesPrioridade[p], "Button", GUILayout.Width(62)) && o.Prioridade != p) { o.Prioridade = p; }
                if (GUILayout.Button("−", GUILayout.Width(24)) && editavel) m.PedirKerbal(o, -1);
                GUILayout.Label($"{o.Kerbals}/{OPMObras.Limite(o)}{(o.Manual >= 0 ? "*" : "")}", GUILayout.Width(36));
                if (GUILayout.Button("+", GUILayout.Width(24)) && editavel) { var e = m.PedirKerbal(o, +1); if (e != null) ScreenMessages.PostScreenMessage(e, 3f); }
                if (o.Manual >= 0 && GUILayout.Button(Tx("Auto2"), GUILayout.Width(44))) o.Manual = -1;
                if (GUILayout.Button(o.Pausada ? Tx("Retomar") : Tx("Parar"), GUILayout.Width(66))) o.Pausada = !o.Pausada;
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            if (fila.Count == 0) GUILayout.Label(Tx("NenhumaObraDica"));
            GUILayout.EndScrollView();

            double totalReal = fimReal.Where(x => !double.IsInfinity(x)).DefaultIfEmpty(0).Max() * fator;
            bool algumaNunca = fila.Any(o => !o.Pausada && !o.Pronta) && fimReal.Any(double.IsInfinity);
            GUILayout.Label($"<b>{Tx("Total")}</b>: {fila.Sum(o => o.CustoRP):F0} RP" + (precisaAv > 0 ? " + " + Tx("CompAv", $"{fila.Sum(o => o.CustoAv):F0}") : "") + " " + Tx("TotalLinha", $"{precisa:F0} RP" + (precisaAv > 0 ? " + " + Tx("CompAv", $"{precisaAv:F0}") : "")) + " • " + Tx("ProntoEm", fila.Count == 0 ? "—" : Tempo(totalReal))
                + (algumaNunca ? " <color=orange>" + Tx("AlgumaParada") + "</color>" : "") + (fator > 1 ? " • " + Tx("SoTurno") : ""));

            // simulador
            if (fila.Count > 0)
            {
                if (simKerbals < 0) simKerbals = Math.Max(1, tripulacao.Count);
                GUILayout.BeginHorizontal();
                GUILayout.Label(Tx("SimularCom", TxN("NKerbals", simKerbals)), GUILayout.Width(190));
                simKerbals = Mathf.RoundToInt(GUILayout.HorizontalSlider(simKerbals, 1, Math.Max(12, tripulacao.Count * 2), GUILayout.Width(220)));
                if (GUILayout.Button("−", GUILayout.Width(24))) simKerbals = Math.Max(1, simKerbals - 1);
                if (GUILayout.Button("+", GUILayout.Width(24))) simKerbals++;
                GUILayout.EndHorizontal();
                // os que já estão na base + engenheiros nível 0 para os que faltam
                var simProds = prods.OrderByDescending(x => x).Take(simKerbals).ToList();
                while (simProds.Count < simKerbals) simProds.Add(1.0);
                var copia = fila.Select(o => new Obra { Peca = o.Peca, Custo = o.Custo, Feito = o.Feito, Avancado = o.Avancado, Prioridade = o.Prioridade, Manual = -1, Pausada = o.Pausada }).ToList();
                var fimSim = OPMObras.Simular(copia, simProds);
                double totalSim = fimSim.Where(x => !double.IsInfinity(x)).DefaultIfEmpty(0).Max() * fator;
                GUILayout.Label(Tx("SimResultado", simKerbals, Tempo(totalSim), Tempo(totalReal))
                    + (simKerbals > tripulacao.Count ? " • " + Tx("SimFaltam") : "")
                    + "\n<size=11>" + string.Join(" • ", fila.Select((o, i) => $"{PartLoader.getPartInfoByName(o.Peca)?.title ?? o.Peca}: {Tempo(fimSim[i] * fator)}").Take(8)) + "</size>");
            }
        }

        /// <summary>Botões de turno da base (diurno / noturno / integral), também usados na janela "Obras da base".</summary>
        public static void EscolherTurno(OPMObras m, bool comPadrao = false)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Tx("Turno"), GUILayout.Width(50));
            int atual = m.Turno, novo = atual;
            if (comPadrao && GUILayout.Toggle(atual < 0, Tx("Padrao", ConfigConstrucao.NomesTurno[ConfigConstrucao.TurnoPadrao]), "Button") && atual >= 0) novo = -1;
            for (int t = 0; t < 3; t++)
            {
                bool marcado = comPadrao ? atual == t : m.TurnoEfetivo == t;
                if (GUILayout.Toggle(marcado, ConfigConstrucao.NomesTurno[t], "Button") && !marcado) novo = t;
            }
            m.Turno = novo;
            GUILayout.EndHorizontal();
            GUILayout.Label("<size=11>" + Tx("TurnosDica", $"{ConfigConstrucao.ConsumoExtraTurnos * 100:F0}") + "</size>");
        }

        // ------------------------------------------------------------------ minimapa

        void AbaMinimapa()
        {
            GUILayout.Label("<b>" + Tx("Aba1") + "</b> " + Tx("MinimapaOnde"));
            bool b;
            b = GUILayout.Toggle(Minimapa.Grade, " " + Tx("MmGrade")); if (b != Minimapa.Grade) Minimapa.Grade = b;
            b = GUILayout.Toggle(Minimapa.Biomas, " " + Tx("MmBiomas")); if (b != Minimapa.Biomas) Minimapa.Biomas = b;
            b = GUILayout.Toggle(Minimapa.Quadrado, " " + Tx("MmQuadrado")); if (b != Minimapa.Quadrado) Minimapa.Quadrado = b;
            b = GUILayout.Toggle(Minimapa.ExigirEscaneamento, " " + Tx("MmEscaneado"));
            if (b != Minimapa.ExigirEscaneamento) { Minimapa.ExigirEscaneamento = b; Ajustes.Gravar("OPM_MINIMAPA", "exigirEscaneamento", b); }
        }

        // ------------------------------------------------------------------ configurações

        static bool Chave(string titulo, bool v) { return GUILayout.Toggle(v, " " + titulo); }

        static double Deslizar(string titulo, double v, double min, double max, string formato)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(titulo, GUILayout.Width(380));
            // só vale o que o jogador arrastou: um valor fora da faixa no arquivo não é "corrigido" só de abrir a aba
            bool antes = GUI.changed; GUI.changed = false;
            double n = GUILayout.HorizontalSlider((float)v, (float)min, (float)max, GUILayout.Width(260));
            bool mexeu = GUI.changed; GUI.changed = antes || mexeu;
            GUILayout.Label(string.Format(CultureInfo.CurrentCulture, formato, mexeu ? n : v), GUILayout.Width(110));
            GUILayout.EndHorizontal();
            return mexeu && Math.Abs(n - v) > 1e-6 ? Math.Round(n, 3) : v;
        }

        static int Opcoes(string titulo, int v, string[] nomes)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(titulo, GUILayout.Width(200));
            for (int i = 0; i < nomes.Length; i++) if (GUILayout.Toggle(v == i, nomes[i], "Button", GUILayout.Width(110))) v = i;
            GUILayout.EndHorizontal();
            return v;
        }

        void AbaConfig()
        {
            rolCfg = GUILayout.BeginScrollView(rolCfg, GUILayout.Height(560));
            const string C = "OPM_CONSTRUCAO";
            GUILayout.Label("<b>" + Tx("ObrasDaBase") + "</b> " + Tx("CfgObras"));
            double d;
            d = Deslizar(Tx("CfgRitmo"), ConfigConstrucao.ToneladasPorHora, 0.05, 2, "{0:F2} t/h");
            if (d != ConfigConstrucao.ToneladasPorHora) { ConfigConstrucao.ToneladasPorHora = d; Ajustes.Gravar(C, "toneladasPorHora", d); }
            d = Deslizar(Tx("CfgBonus"), ConfigConstrucao.BonusPorNivel, 0, 1, "+{0:P0}");
            if (d != ConfigConstrucao.BonusPorNivel) { ConfigConstrucao.BonusPorNivel = d; Ajustes.Gravar(C, "bonusPorNivel", d); }
            d = Deslizar(Tx("CfgAjudante"), ConfigConstrucao.Ajudante, 0, 1, Tx("DeUmEngenheiro", "{0:P0}"));
            if (d != ConfigConstrucao.Ajudante) { ConfigConstrucao.Ajudante = d; Ajustes.Gravar(C, "ajudante", d); }
            d = Deslizar(Tx("CfgExtra"), ConfigConstrucao.ConsumoExtraTurnos, 0, 2, "+{0:P0}");
            if (d != ConfigConstrucao.ConsumoExtraTurnos) { ConfigConstrucao.ConsumoExtraTurnos = d; Ajustes.Gravar(C, "consumoExtraTurnos", d); }
            int t = Opcoes(Tx("CfgTurno"), ConfigConstrucao.TurnoPadrao, ConfigConstrucao.NomesTurno);
            if (t != ConfigConstrucao.TurnoPadrao) { ConfigConstrucao.TurnoPadrao = t; Ajustes.Gravar(C, "turnoPadrao", t); }
            int p = Opcoes(Tx("CfgPrio"), ConfigConstrucao.PrioridadePadrao, Obra.NomesPrioridade);
            if (p != ConfigConstrucao.PrioridadePadrao) { ConfigConstrucao.PrioridadePadrao = p; Ajustes.Gravar(C, "prioridadePadrao", p); }
            bool b;
            b = Chave(Tx("CfgBonecos"), ConfigConstrucao.Bonecos);
            if (b != ConfigConstrucao.Bonecos) { ConfigConstrucao.Bonecos = b; Ajustes.Gravar(C, "bonecos", b); }
            b = Chave(Tx("CfgSons"), ConfigConstrucao.Sons);
            if (b != ConfigConstrucao.Sons) { ConfigConstrucao.Sons = b; Ajustes.Gravar(C, "sons", b); }
            b = Chave(Tx("CfgUnir"), ConfigConstrucao.UnirCanteiros);
            if (b != ConfigConstrucao.UnirCanteiros) { ConfigConstrucao.UnirCanteiros = b; Ajustes.Gravar(C, "unirCanteiros", b); Canteiros.Refazer(); }

            GUILayout.Space(8);
            GUILayout.Label("<b>" + Tx("Colonias") + "</b> " + Tx("CfgColonias"));
            b = Chave(Tx("CfgMortes"), Config.Mortes);
            if (b != Config.Mortes) { Config.Mortes = b; Ajustes.Gravar("OPM_COLONIAS", "mortes", b); }
            d = Deslizar(Tx("CfgConsumo"), Config.MultiplicadorConsumo, 0.1, 3, "{0:F2}x");
            if (d != Config.MultiplicadorConsumo) { Config.MultiplicadorConsumo = d; Ajustes.Gravar("OPM_COLONIAS", "multiplicadorConsumo", d); }

            GUILayout.Space(8);
            GUILayout.Label("<b>" + Tx("Desempenho") + "</b> " + Tx("CfgDesempenho"));
            const string K = "OPM_CULLING";
            b = Chave(Tx("CfgIva1"), Culling.MundoPelaJanela);
            if (b != Culling.MundoPelaJanela) { Culling.MundoPelaJanela = b; Ajustes.Gravar(K, "mundoPelaJanela", b); }
            b = Chave(Tx("CfgIva2"), Culling.RecortarJanela);
            if (b != Culling.RecortarJanela) { Culling.RecortarJanela = b; Ajustes.Gravar(K, "recortarJanela", b); }
            b = Chave(Tx("CfgIva3"), Culling.InterioresPorEscotilha);
            if (b != Culling.InterioresPorEscotilha) { Culling.InterioresPorEscotilha = b; Ajustes.Gravar(K, "interioresPorEscotilha", b); }
            b = Chave(Tx("CfgIva4"), Culling.Portais);
            if (b != Culling.Portais) { Culling.Portais = b; Ajustes.Gravar(K, "portais", b); }
            b = Chave(Tx("CfgVsync"), Culling.VsyncDesligado);
            if (b != Culling.VsyncDesligado) { Culling.VsyncDesligado = b; Ajustes.Gravar(K, "vsyncDesligado", b); }
            d = Deslizar(Tx("CfgFps"), Culling.LimiteFps, 30, 240, "{0:F0} FPS");
            if ((int)d != Culling.LimiteFps) { Culling.LimiteFps = (int)Math.Round(d); Ajustes.Gravar(K, "limiteFps", Culling.LimiteFps); }
            b = Chave(Tx("CfgMas"), Ajustes.Ler("OPM_DESPERDICIO", "telasMAS", "true") != "false");
            if (b != (Ajustes.Ler("OPM_DESPERDICIO", "telasMAS", "true") != "false")) Ajustes.Gravar("OPM_DESPERDICIO", "telasMAS", b);
            b = Chave(Tx("CfgRetratos"), Ajustes.Ler("OPM_DESPERDICIO", "retratos", "true") != "false");
            if (b != (Ajustes.Ler("OPM_DESPERDICIO", "retratos", "true") != "false")) Ajustes.Gravar("OPM_DESPERDICIO", "retratos", b);
            b = Chave(Tx("CfgBrilhos"), Ajustes.Ler("OPM_SCATTERER", "cortarBrilhosDistantes", "true") != "false");
            if (b != (Ajustes.Ler("OPM_SCATTERER", "cortarBrilhosDistantes", "true") != "false")) Ajustes.Gravar("OPM_SCATTERER", "cortarBrilhosDistantes", b);

            GUILayout.Space(8);
            GUILayout.Label("<size=11>" + Tx("CfgCalor") + "</size>");
            if (Ajustes.TemAjustes && GUILayout.Button(Tx("CfgPadrao"), GUILayout.Width(420)))
            { Ajustes.Restaurar(); ScreenMessages.PostScreenMessage(Tx("CfgApagado"), 5f); }
            GUILayout.EndScrollView();
        }
    }
}
