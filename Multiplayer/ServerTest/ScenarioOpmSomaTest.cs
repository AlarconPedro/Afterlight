using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.System;
using Server.System.Scenario;

namespace ServerTest
{
    /// <summary>LMP-OPM: ganhos e gastos de jogadores diferentes se somam (nenhum apaga o outro).</summary>
    [TestClass]
    public class ScenarioOpmSomaTest
    {
        [TestMethod]
        public void VariacoesDeDoisJogadoresSomam()
        {
            ScenarioStoreSystem.CurrentScenarios["Funding"] = new ConfigNode("funds = 1000\n") { Name = "Funding" };

            ScenarioDataUpdater.SomarValorCenario("Funding", "funds", +100);   // jogador A ganhou 100
            var total = ScenarioDataUpdater.SomarValorCenario("Funding", "funds", -50); // jogador B gastou 50

            Assert.AreEqual(1050d, total);
            Assert.AreEqual("1050", ScenarioStoreSystem.CurrentScenarios["Funding"].GetValue("funds").Value);
        }

        [TestMethod]
        public void SemCenarioRetornaNulo()
        {
            ScenarioStoreSystem.CurrentScenarios.TryRemove("Reputation", out _);
            Assert.IsNull(ScenarioDataUpdater.SomarValorCenario("Reputation", "rep", 5));
        }
    }
}
