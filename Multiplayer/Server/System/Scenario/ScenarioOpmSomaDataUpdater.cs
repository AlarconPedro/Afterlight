using System.Globalization;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// LMP-OPM: soma uma variação ao valor guardado no cenário (fundos, ciência, reputação) de forma atômica
        /// e retorna o novo total. Retorna null se o cenário ou o valor não existirem.
        /// </summary>
        public static double? SomarValorCenario(string cenario, string chave, double variacao)
        {
            lock (Semaphore.GetOrAdd(cenario, new object()))
            {
                if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue(cenario, out var scenario)) return null;
                var atual = scenario.GetValue(chave)?.Value;
                if (atual == null || !double.TryParse(atual, NumberStyles.Float, CultureInfo.InvariantCulture, out var valor)) return null;

                var total = valor + variacao;
                scenario.UpdateValue(chave, total.ToString(CultureInfo.InvariantCulture));
                return total;
            }
        }
    }
}
