using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OPMColonias
{
    /// <summary>
    /// OPM-KSP: o KSP Retooled é o KSP 1.12.5 em Unity 6, mas se apresenta como versão 1.13.0. Alguns mods conferem
    /// "versão == 1.12" e se desligam sozinhos (o MechJeb mostra o aviso de incompatível e não funciona).
    /// Só quando o jogo é o Retooled (1.13.x), esta correção faz a checagem desses mods aceitar a versão.
    /// No KSP normal (1.12.5) nada é alterado.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class CompatRetooled : MonoBehaviour
    {
        // tipo.método de checagem de versão -> mod
        static readonly (string tipo, string metodo, string mod)[] Checagens =
        {
            ("MuMech.CompatibilityChecker", "IsCompatible", "MechJeb2"),
        };

        void Awake()
        {
            DontDestroyOnLoad(this);
            if (Versioning.version_major != 1 || Versioning.version_minor != 13) return; // só no Retooled
            var harmony = new Harmony("opm.compat.retooled");
            foreach (var (tipo, metodo, mod) in Checagens)
            {
                try
                {
                    var t = AssemblyLoader.loadedAssemblies.Select(a => a.assembly.GetType(tipo)).FirstOrDefault(x => x != null);
                    var m = t?.GetMethod(metodo, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (m == null) continue;
                    harmony.Patch(m, postfix: new HarmonyMethod(typeof(CompatRetooled).GetMethod(nameof(Aceitar), BindingFlags.Static | BindingFlags.NonPublic)));
                    Debug.Log($"[OPM-KSP] Retooled: checagem de versão do {mod} aceita a 1.13 (é o KSP 1.12.5 em Unity 6)");
                }
                catch (Exception e) { Debug.LogWarning($"[OPM-KSP] Retooled: não corrigi a checagem do {mod}: {e.Message}"); }
            }
        }

        static void Aceitar(ref bool __result) => __result = true;
    }
}
