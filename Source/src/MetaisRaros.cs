using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// Opções do OPM-KSP na criação do mundo (Configurações de dificuldade → OPM-KSP). Na carreira e no modo ciência
    /// aparecem com o padrão de cada dificuldade; no sandbox fica o valor padrão (100%).
    /// </summary>
    public class OPMRecursosParams : GameParameters.CustomParameterNode
    {
        public override string Title { get { return "Recursos"; } }
        public override string DisplaySection { get { return "OPM-KSP"; } }
        public override string Section { get { return "OPM-KSP"; } }
        public override int SectionOrder { get { return 1; } }
        public override GameParameters.GameMode GameMode { get { return GameParameters.GameMode.CAREER | GameParameters.GameMode.SCIENCE; } }
        public override bool HasPresets { get { return true; } }

        [GameParameters.CustomFloatParameterUI("Abundância do metal raro", toolTip = "Quanto minério de metal raro existe em relação ao padrão. Menos = bases mais difíceis.",
            minValue = 0.2f, maxValue = 2f, stepCount = 37, displayFormat = "P0", asPercentage = true)]
        public float metalRaro = 1f;

        public override void SetDifficultyPreset(GameParameters.Preset preset)
        {
            switch (preset)
            {
                case GameParameters.Preset.Easy: metalRaro = 1.5f; break;
                case GameParameters.Preset.Normal: metalRaro = 1f; break;
                case GameParameters.Preset.Moderate: metalRaro = 0.75f; break;
                case GameParameters.Preset.Hard: metalRaro = 0.5f; break;
            }
        }
    }

    /// <summary>
    /// Abundância do minério de metal raro (RareMetals) multiplicada pela opção do save: vale para brocas (do jogo e do
    /// EL), scanners e mapa de recursos, porque todos perguntam ao ResourceMap.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class MetaisRaros : MonoBehaviour
    {
        public const string Minerio = "RareMetals";
        public const string Componentes = "SpecializedParts";

        public static float Fator
        {
            get
            {
                var g = HighLogic.CurrentGame;
                if (g == null || g.Mode != Game.Modes.CAREER && g.Mode != Game.Modes.SCIENCE_SANDBOX) return 1f;
                try { return Mathf.Clamp(g.Parameters.CustomParams<OPMRecursosParams>().metalRaro, 0.05f, 5f); } catch { return 1f; }
            }
        }

        void Awake()
        {
            DontDestroyOnLoad(this);
            try
            {
                var m = typeof(ResourceMap).GetMethod("GetAbundance", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(AbundanceRequest) }, null);
                if (m == null) { Debug.LogWarning("[OPM-KSP] metal raro: ResourceMap.GetAbundance não encontrado"); return; }
                new Harmony("opm.metalraro").Patch(m, postfix: new HarmonyMethod(typeof(MetaisRaros).GetMethod(nameof(Ajustar), BindingFlags.Static | BindingFlags.NonPublic)));
                Debug.Log("[OPM-KSP] metal raro: abundância segue a dificuldade do save");
            }
            catch (Exception e) { Debug.LogWarning("[OPM-KSP] metal raro: " + e.Message); }
        }

        static void Ajustar(AbundanceRequest request, ref float __result)
        {
            if (__result > 0f && request.ResourceName == Minerio) __result *= Fator;
        }

        /// <summary>Parte da massa da peça em componentes avançados, pela receita do EL (EL_Recipe/Resources).</summary>
        public static double ParteAvancada(AvailablePart av)
        {
            var res = av?.partConfig?.GetNode("EL_Recipe")?.GetNode("Resources");
            if (res == null) return 0;
            double rp = 0, sp = 0;
            double.TryParse(res.GetValue("RocketParts"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rp);
            double.TryParse(res.GetValue(Componentes), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sp);
            return rp + sp > 0 && PartResourceLibrary.Instance.GetDefinition(Componentes) != null ? sp / (rp + sp) : 0;
        }
    }
}
