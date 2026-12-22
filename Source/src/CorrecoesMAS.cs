using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// OPM-KSP: correção do MAS (Avionics Systems 1.3.7) com as pernas de pouso do KPBS.
    /// MASVesselComputer.UpdateGear percorre as peças com ModuleWheelDeployment e lê ModuleWheelDamage com o mesmo
    /// índice; as pernas KPBS não têm ModuleWheelDamage, o índice estoura dentro do Awake do computador da nave e o
    /// MAS fica pela metade: os botões das telas passam a mostrar "INITIALIZATION ERROR". Aqui o erro do UpdateGear é
    /// absorvido (só a leitura de trem dessas pernas fica sem dado) e a inicialização vai até o fim.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class CorrecoesMAS : MonoBehaviour
    {
        static bool avisado;

        void Awake()
        {
            DontDestroyOnLoad(this);
            try
            {
                var t = AssemblyLoader.loadedAssemblies.SelectMany(a => { try { return a.assembly.GetTypes(); } catch { return new Type[0]; } })
                    .FirstOrDefault(x => x.FullName == "AvionicsSystems.MASVesselComputer");
                if (t == null) return;
                var m = t.GetMethod("UpdateGear", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (m == null) { Debug.LogWarning("[OPM MAS] UpdateGear não encontrado; correção não aplicada"); return; }
                new Harmony("opm.correcoes.mas").Patch(m, finalizer: new HarmonyMethod(typeof(CorrecoesMAS).GetMethod(nameof(Absorver), BindingFlags.Static | BindingFlags.NonPublic)));
                Debug.Log("[OPM MAS] correção do UpdateGear aplicada");
            }
            catch (Exception e) { Debug.LogWarning("[OPM MAS] correção não aplicada: " + e.Message); }
        }

        static Exception Absorver(Exception __exception)
        {
            if (__exception is IndexOutOfRangeException)
            {
                if (!avisado) { avisado = true; Debug.Log("[OPM MAS] UpdateGear: trem sem ModuleWheelDamage (pernas KPBS) — erro absorvido"); }
                return null;
            }
            return __exception;
        }
    }
}
