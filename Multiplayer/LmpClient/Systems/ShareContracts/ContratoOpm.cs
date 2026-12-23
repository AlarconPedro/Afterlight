using Contracts;
using HarmonyLib;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace LmpClient.Systems.ShareContracts
{
    /// <summary>LMP-OPM: contratos e objetivos só andam para frente entre jogadores.</summary>
    internal static class ContratoOpm
    {
        private static readonly MethodInfo SetComplete = AccessTools.Method(typeof(ContractParameter), "SetComplete");

        public static int Rank(Contract.State estado)
        {
            switch (estado)
            {
                case Contract.State.Generated:
                case Contract.State.Offered:
                    return 0;
                case Contract.State.Declined:
                case Contract.State.OfferExpired:
                    return 1;
                case Contract.State.Active:
                    return 2;
                default: // Completed, Cancelled, DeadlineExpired, Failed, Withdrawn
                    return 3;
            }
        }

        /// <summary>Posição (na ordem de AllParameters) + tipo dos objetivos cumpridos.</summary>
        public static HashSet<string> ObjetivosCumpridos(Contract contrato)
        {
            var r = new HashSet<string>();
            var i = 0;
            foreach (var p in contrato.AllParameters)
            {
                if (p.State == ParameterState.Complete) r.Add(Chave(i, p));
                i++;
            }
            return r;
        }

        public static void ReaplicarCumpridos(Contract contrato, HashSet<string> cumpridos)
        {
            if (cumpridos == null || cumpridos.Count == 0 || SetComplete == null) return;
            var i = 0;
            foreach (var p in contrato.AllParameters.ToList())
            {
                if (p.State != ParameterState.Complete && cumpridos.Contains(Chave(i, p)))
                {
                    try { SetComplete.Invoke(p, null); }
                    catch (System.Exception e) { LunaLog.LogError($"[LMP-OPM] Não consegui remarcar objetivo cumprido: {e.Message}"); }
                }
                i++;
            }
        }

        private static string Chave(int indice, ContractParameter p) => indice + ":" + p.GetType().Name;
    }
}
