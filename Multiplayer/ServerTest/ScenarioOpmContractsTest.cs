using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.System.Scenario;
using System.Linq;

namespace ServerTest
{
    /// <summary>LMP-OPM: contratos e objetivos só andam para frente.</summary>
    [TestClass]
    public class ScenarioOpmContractsTest
    {
        private static string Contrato(string guid, string estado, params (string nome, string estado)[] objetivos)
        {
            var t = $"\tCONTRACT\n\t{{\n\t\tguid = {guid}\n\t\tstate = {estado}\n";
            foreach (var o in objetivos) t += $"\t\tPARAM\n\t\t{{\n\t\t\tname = {o.nome}\n\t\t\tstate = {o.estado}\n\t\t}}\n";
            return t + "\t}\n";
        }

        private static ConfigNode Cenario(params string[] contratos) =>
            new ConfigNode("update = 1\nCONTRACTS\n{\n" + string.Concat(contratos) + "}\n") { Name = "ContractSystem" };

        private static ConfigNode Pegar(ConfigNode cenario, string guid) =>
            cenario.GetNode("CONTRACTS").Value.GetAllNodes().Single(n => n.GetValue("guid").Value == guid);

        [TestMethod]
        public void ObjetivoCumpridoNaoVoltaAFicarPendente()
        {
            var existente = new ConfigNode(Contrato("c1", "Active", ("Orbitar", "Complete"), ("Pousar", "Incomplete")));
            var recebido = new ConfigNode(Contrato("c1", "Active", ("Orbitar", "Incomplete"), ("Pousar", "Complete")));

            var vencedor = ScenarioDataUpdater.EscolherContrato(existente.GetAllNodes().Single(), recebido.GetAllNodes().Single());

            var estados = vencedor.GetAllNodes().Where(n => n.Name == "PARAM").Select(p => p.GetValue("state").Value).ToArray();
            CollectionAssert.AreEqual(new[] { "Complete", "Complete" }, estados);
        }

        [TestMethod]
        public void ContratoConcluidoNaoVoltaParaAtivo()
        {
            var existente = new ConfigNode(Contrato("c1", "Completed")).GetAllNodes().Single();
            var recebido = new ConfigNode(Contrato("c1", "Active")).GetAllNodes().Single();

            var vencedor = ScenarioDataUpdater.EscolherContrato(existente, recebido);

            Assert.AreEqual("Completed", vencedor.GetValue("state").Value);
        }

        [TestMethod]
        public void EnvioDoContractSystemNaoApagaContratosDeOutros()
        {
            // Servidor: B aceitou c2 e concluiu c3; c1 era uma oferta antiga.
            var servidor = Cenario(Contrato("c1", "Offered"), Contrato("c2", "Active"), Contrato("c3", "Completed"));
            // Quem gera ofertas (A) manda o ContractSystem inteiro só com as ofertas novas.
            var recebido = Cenario(Contrato("c4", "Offered"));

            var resultado = ScenarioDataUpdater.MesclarCenario("ContractSystem", servidor, recebido);

            var guids = resultado.GetNode("CONTRACTS").Value.GetAllNodes().Select(n => n.GetValue("guid").Value).OrderBy(x => x).ToArray();
            CollectionAssert.AreEqual(new[] { "c2", "c3", "c4" }, guids, "c1 (oferta antiga) sai; c2/c3 dos outros ficam");
            Assert.AreEqual("CONTRACT_FINISHED", Pegar(resultado, "c3").Name);
        }

        [TestMethod]
        public void EnvioDoContractSystemComCopiaAtrasadaNaoRegride()
        {
            var servidor = Cenario(Contrato("c2", "Completed"));
            var recebido = Cenario(Contrato("c2", "Active"));

            var resultado = ScenarioDataUpdater.MesclarCenario("ContractSystem", servidor, recebido);

            Assert.AreEqual("Completed", Pegar(resultado, "c2").GetValue("state").Value);
        }
    }
}
