using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.System.Scenario;
using System.Linq;

namespace ServerTest
{
    /// <summary>LMP-OPM: colônias e prédios de jogadores diferentes não podem se apagar.</summary>
    [TestClass]
    public class ScenarioOpmMergeTest
    {
        private static ConfigNode Kc(params (string corpo, string colonia, string nivel)[] colonias)
        {
            var txt = "version = 4.2.0\ncolonyNode\n{\n";
            foreach (var grupo in colonias.GroupBy(c => c.corpo))
            {
                txt += $"\t{grupo.Key}\n\t{{\n";
                foreach (var c in grupo) txt += $"\t\tcolonyClass\n\t\t{{\n\t\t\tname = {c.colonia}\n\t\t\tnivel = {c.nivel}\n\t\t}}\n";
                txt += "\t}\n";
            }
            txt += "}\n";
            return new ConfigNode(txt) { Name = "KCSaveGame" };
        }

        private static string[] Colonias(ConfigNode kc) =>
            kc.GetNode("colonyNode").Value.GetAllNodes()
              .SelectMany(corpo => corpo.GetAllNodes().Select(c => corpo.Name + "/" + c.GetValue("name").Value))
              .OrderBy(x => x).ToArray();

        [TestMethod]
        public void ColoniasDeJogadoresDiferentesSaoMantidas()
        {
            var servidor = Kc(("Mun", "KC_Mun_1", "0"));                       // jogador A já enviou a colônia da Mun
            var recebido = Kc(("Minmus", "KC_Minmus_1", "0"));                 // jogador B só conhece a dele

            var resultado = ScenarioDataUpdater.MesclarCenario("KCSaveGame", servidor, recebido);

            CollectionAssert.AreEqual(new[] { "Minmus/KC_Minmus_1", "Mun/KC_Mun_1" }, Colonias(resultado));
        }

        [TestMethod]
        public void MesmaColoniaFicaComAVersaoRecebida()
        {
            var servidor = Kc(("Mun", "KC_Mun_1", "0"), ("Mun", "KC_Mun_2", "0"));
            var recebido = Kc(("Mun", "KC_Mun_1", "2"));

            var resultado = ScenarioDataUpdater.MesclarCenario("KCSaveGame", servidor, recebido);

            CollectionAssert.AreEqual(new[] { "Mun/KC_Mun_1", "Mun/KC_Mun_2" }, Colonias(resultado));
            var mun1 = resultado.GetNode("colonyNode").Value.GetNode("Mun").Value.GetAllNodes()
                .Single(n => n.GetValue("name").Value == "KC_Mun_1");
            Assert.AreEqual("2", mun1.GetValue("nivel").Value);
        }

        [TestMethod]
        public void PrediosDoKerbalKonstructsSaoUnidosPorUuid()
        {
            var servidor = new ConfigNode("initialized = True\nKKBuildings\n{\n\tInstance\n\t{\n\t\tUUID = aaa\n\t}\n}\nKKGroups\n{\n\tGroup\n\t{\n\t\tGroup = G1\n\t\tCelestialBody = Mun\n\t}\n}\n") { Name = "KerbalKonstructsSettings" };
            var recebido = new ConfigNode("initialized = True\nKKBuildings\n{\n\tInstance\n\t{\n\t\tUUID = bbb\n\t}\n}\n") { Name = "KerbalKonstructsSettings" };

            var resultado = ScenarioDataUpdater.MesclarCenario("KerbalKonstructsSettings", servidor, recebido);

            var uuids = resultado.GetNode("KKBuildings").Value.GetAllNodes().Select(n => n.GetValue("UUID").Value).OrderBy(x => x).ToArray();
            CollectionAssert.AreEqual(new[] { "aaa", "bbb" }, uuids);
            Assert.IsNotNull(resultado.GetNode("KKGroups"), "grupo que só existia no servidor deve continuar");
        }

        [TestMethod]
        public void InstalacaoPerdidaPorUmJogadorContinuaNoServidor()
        {
            var servidor = new ConfigNode("colonyNode\n{\n\tMun\n\t{\n\t\tcolonyClass\n\t\t{\n\t\t\tname = KC_Mun_1\n\t\t\tfacility\n\t\t\t{\n\t\t\t\tfacilityNode\n\t\t\t\t{\n\t\t\t\t\tid = 1\n\t\t\t\t}\n\t\t\t}\n\t\t\tfacility\n\t\t\t{\n\t\t\t\tfacilityNode\n\t\t\t\t{\n\t\t\t\t\tid = 2\n\t\t\t\t}\n\t\t\t}\n\t\t}\n\t}\n}\n") { Name = "KCSaveGame" };
            var recebido = new ConfigNode("colonyNode\n{\n\tMun\n\t{\n\t\tcolonyClass\n\t\t{\n\t\t\tname = KC_Mun_1\n\t\t\tfacility\n\t\t\t{\n\t\t\t\tfacilityNode\n\t\t\t\t{\n\t\t\t\t\tid = 1\n\t\t\t\t}\n\t\t\t}\n\t\t}\n\t}\n}\n") { Name = "KCSaveGame" };

            var resultado = ScenarioDataUpdater.MesclarCenario("KCSaveGame", servidor, recebido);

            var colonia = resultado.GetNode("colonyNode").Value.GetNode("Mun").Value.GetAllNodes().Single();
            var ids = colonia.GetAllNodes().Where(n => n.Name == "facility")
                .Select(f => f.GetAllNodes().Single().GetValue("id").Value).OrderBy(x => x).ToArray();
            CollectionAssert.AreEqual(new[] { "1", "2" }, ids);
        }

        [TestMethod]
        public void OutrosCenariosContinuamSubstituidos()
        {
            Assert.IsFalse(ScenarioDataUpdater.DeveMesclar("ResearchAndDevelopment"));
        }
    }
}
