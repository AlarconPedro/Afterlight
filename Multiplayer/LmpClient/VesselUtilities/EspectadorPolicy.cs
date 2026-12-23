using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselRemoveSys;
using System;
using System.Linq;

namespace LmpClient.VesselUtilities
{
    /// <summary>
    /// LMP-OPM: regras para quem está a bordo da nave de outro jogador sem pilotar (espectador/tripulante).
    /// Pode olhar o IVA, usar monitores e mexer em peças que não afetam o movimento (luzes, ciência, painéis...).
    /// Pilotar, estágios, motores, desacopladores, RCS, SAS, rodas etc. continuam só com quem tem o controle.
    /// </summary>
    public static class EspectadorPolicy
    {
        private static readonly string[] PrefixosQueMovem =
        {
            "ModuleEngines", "ModuleDecouple", "ModuleAnchoredDecoupler", "ModuleDockingNode", "ModuleGrappleNode",
            "ModuleParachute", "ModuleRCS", "ModuleReactionWheel", "ModuleControlSurface", "ModuleAeroSurface",
            "ModuleGimbal", "ModuleWheel", "ModuleCommand", "ModuleSAS", "ModuleLiftingSurface", "ModuleRobotic",
            "ModuleProceduralFairing", "LaunchClamp", "ModuleResourceIntake", "ModuleDeployableLiftingSurface",
            "ModuleLandingLeg", "ModuleLandingGear", "ModuleAdvancedLandingGear", "FSwheel", "KSPWheel",
            "MechJebCore", "ModuleTundra", "ModuleInfernalRobotics", "ModuleIR_", "ModuleEnginesFX", "MultiModeEngine",
            "ModuleKerbetrotter", "ModuleB9EngineSwitch",
        };

        /// <summary>O módulo pode mudar o movimento/estrutura da nave?</summary>
        public static bool AfetaMovimento(string moduleName)
        {
            if (string.IsNullOrEmpty(moduleName)) return true;
            return PrefixosQueMovem.Any(p => moduleName.StartsWith(p, StringComparison.Ordinal));
        }

        /// <summary>Lado do espectador: a ação nesta peça pode ser enviada ao dono da nave?</summary>
        public static bool EspectadorPodeUsar(PartModule module)
        {
            return VesselCommon.IsSpectating
                   && module?.vessel != null
                   && module.vessel == FlightGlobals.ActiveVessel
                   && !AfetaMovimento(module.moduleName);
        }

        /// <summary>
        /// Lado de quem recebe: aplica uma ação de peça vinda da rede?
        /// O dono da nave aceita ações de tripulantes, mas só em módulos que não afetam o movimento.
        /// </summary>
        public static bool AplicarAcaoDePeca(Guid vesselId, string moduleName)
        {
            if (VesselRemoveSystem.Singleton.VesselWillBeKilled(vesselId))
                return false;

            if (LockSystem.LockQuery.ControlLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName))
                return !AfetaMovimento(moduleName);

            return VesselCommon.DoVesselChecks(vesselId);
        }
    }
}
