using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// Compatibilidade do ramo "Colonização" (ArvoreColonizacao.cfg) com carreiras que já estavam em andamento.
    /// Roda uma única vez por save (Carreira ou Ciência), marcado pelo arquivo OPM-arvore-colonizacao.txt na pasta do save:
    ///  - nós novos cujos pré-requisitos do jogo padrão (OPM_ARVORE/NO/liberarSe) já estavam pesquisados viram pesquisados;
    ///  - peças movidas para um nó ainda fechado, mas cujo nó de origem (opmTecnologiaOriginal) já estava pesquisado,
    ///    continuam liberadas (peça experimental).
    /// Numa carreira nova nada disso se aplica e o ramo segue a sequência normal.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class ArvoreColonizacao : MonoBehaviour
    {
        const string Marca = "OPM-arvore-colonizacao.txt";

        IEnumerator Start()
        {
            var cena = HighLogic.LoadedScene;
            if (cena != GameScenes.SPACECENTER && cena != GameScenes.EDITOR && cena != GameScenes.FLIGHT && cena != GameScenes.TRACKSTATION) yield break;
            var jogo = HighLogic.CurrentGame;
            if (jogo == null || string.IsNullOrEmpty(HighLogic.SaveFolder)) yield break;
            if (jogo.Mode != Game.Modes.CAREER && jogo.Mode != Game.Modes.SCIENCE_SANDBOX) yield break;
            var marca = System.IO.Path.Combine(KSPUtil.ApplicationRootPath, "saves", HighLogic.SaveFolder, Marca);
            if (System.IO.File.Exists(marca)) yield break;
            for (int i = 0; i < 600 && ResearchAndDevelopment.Instance == null; i++) yield return null;
            if (ResearchAndDevelopment.Instance == null) yield break;
            yield return null;
            try
            {
                var r = Migrar();
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(marca));
                System.IO.File.WriteAllText(marca, $"Ramo Colonização do OPM-KSP aplicado em {DateTime.Now:yyyy-MM-dd HH:mm}. {r}\n" +
                    "Apagar este arquivo faz a compatibilidade rodar de novo na próxima vez que o save abrir.\n");
            }
            catch (Exception e) { Debug.LogError("[OPM Árvore] falha na compatibilidade: " + e); }
        }

        static bool Pesquisado(string id) =>
            !string.IsNullOrEmpty(id) && ResearchAndDevelopment.GetTechnologyState(id.Trim()) == RDTech.State.Available;

        static string Migrar()
        {
            var cfg = GameDatabase.Instance.GetConfigNodes("OPM_ARVORE").FirstOrDefault();
            if (cfg == null) return "sem OPM_ARVORE";
            var arvore = AssetBase.RnDTechTree.GetTreeTechs();
            int nos = 0, pecas = 0;

            foreach (var no in cfg.GetNodes("NO"))
            {
                var id = no.GetValue("id");
                if (string.IsNullOrEmpty(id) || Pesquisado(id)) continue;
                var exige = (no.GetValue("liberarSe") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (exige.Length == 0 || !exige.All(Pesquisado)) continue;
                var proto = arvore.FirstOrDefault(t => t.techID == id);
                if (proto == null) continue;
                proto.state = RDTech.State.Available;
                proto.partsPurchased = PartLoader.LoadedPartsList.Where(p => p.TechRequired == id).ToList();
                ResearchAndDevelopment.Instance.SetTechState(id, proto);
                nos++;
            }

            foreach (var ap in PartLoader.LoadedPartsList)
            {
                var original = ap.partConfig?.GetValue("opmTecnologiaOriginal");
                if (string.IsNullOrEmpty(original) || Pesquisado(ap.TechRequired)) continue;
                if (!Pesquisado(original) || ResearchAndDevelopment.IsExperimentalPart(ap)) continue;
                ResearchAndDevelopment.AddExperimentalPart(ap);
                pecas++;
            }
            var r = $"{nos} nós do ramo liberados, {pecas} peças mantidas liberadas";
            Debug.Log("[OPM Árvore] " + r);
            if (nos > 0 || pecas > 0) GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            return r;
        }
    }

    /// <summary>
    /// Esconde no hangar as peças do suporte à vida TAC quando o save está com o TAC desligado
    /// (Configurações de dificuldade → TAC LS → Enabled). Vale para qualquer modo de jogo.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class FiltroTAC : MonoBehaviour
    {
        static readonly HashSet<string> RecursosTac = new HashSet<string> { "Food", "Water", "Oxygen", "CarbonDioxide", "Waste", "WasteWater" };
        EditorPartListFilter<AvailablePart> filtro;

        IEnumerator Start()
        {
            yield return null;
            yield return null;
            if (TacLigado() || EditorPartList.Instance == null) yield break;
            filtro = new EditorPartListFilter<AvailablePart>("OPM-sem-TAC", ap => !DoTac(ap));
            EditorPartList.Instance.ExcludeFilters.AddFilter(filtro);
            EditorPartList.Instance.Refresh();
            Debug.Log("[OPM] TAC desligado neste save: peças de suporte à vida escondidas no hangar");
        }

        void OnDestroy()
        {
            if (filtro != null && EditorPartList.Instance != null)
                EditorPartList.Instance.ExcludeFilters.RemoveFilter(filtro);
        }

        static bool TacLigado()
        {
            Type tipo = null;
            foreach (var a in AssemblyLoader.loadedAssemblies)
            {
                tipo = a.assembly.GetType("Tac.TAC_SettingsParms");
                if (tipo != null) break;
            }
            if (tipo == null || HighLogic.CurrentGame == null) return true; // sem TAC: nada a esconder
            var p = HighLogic.CurrentGame.Parameters.CustomParams(tipo);
            var campo = tipo.GetField("enabled");
            return p == null || campo == null || (bool)campo.GetValue(p);
        }

        static bool DoTac(AvailablePart ap)
        {
            if (ap == null) return false;
            if (ap.partUrl != null && ap.partUrl.StartsWith("ThunderAerospace/")) return true;
            if (ap.tags != null && ap.tags.Contains("tacls")) return true;
            if (ap.name.StartsWith("KKAOSS_LS_container")) return true;
            var prefab = ap.partPrefab;
            if (prefab != null && prefab.CrewCapacity == 0 && ap.resourceInfos != null && ap.resourceInfos.Count > 0)
                return ap.resourceInfos.All(r => RecursosTac.Contains(r.resourceName));
            return false;
        }
    }
}
