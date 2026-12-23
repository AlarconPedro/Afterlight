using HarmonyLib;
using LmpClient.Events;
using LmpClient.ModuleStore;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to trigger an event when pressing a part action button
    /// </summary>
    [HarmonyPatch(typeof(UIPartActionButton))]
    [HarmonyPatch("OnClick")]
    public class UIPartActionButton_OnClick
    {
        [HarmonyPrefix]
        private static bool PrefixOnClick(UIPartActionButton __instance, ref PartModule ___partModule, ref BaseEvent ___evt)
        {
            //LMP-OPM: tripulante não aciona peças que mudam o movimento da nave (motores, desacopladores, RCS...)
            if (LmpClient.VesselUtilities.VesselCommon.IsSpectating && ___partModule != null &&
                LmpClient.VesselUtilities.EspectadorPolicy.AfetaMovimento(___partModule.moduleName))
            {
                ScreenMessages.PostScreenMessage("Só quem pilota a nave pode usar esta peça.", 3f, ScreenMessageStyle.UPPER_CENTER);
                return false;
            }

            if (__instance.IsModule && ___partModule != null && ___evt != null)
            {
                if (FieldModuleStore.CustomizedModuleBehaviours.TryGetValue(___partModule.moduleName, out var moduleCustomization) &&
                    moduleCustomization.CustomizedMethods.ContainsKey(___evt.name))
                {
                    PartModuleEvent.onPartModuleMethodCalling.Fire(___partModule, ___evt.name);
                }
            }
            return true;
        }
    }
}
