using LunaConfigNode.CfgNode;
using Server.Log;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Server.System.Scenario
{
    /// <summary>
    /// LMP-OPM: alguns cenários guardam "coleções" (colônias, grupos e prédios do Kerbal Konstructs) que cada
    /// jogador só conhece em parte. Substituir o módulo inteiro (último a escrever vence) apagaria as colônias
    /// dos outros jogadores. Para esses cenários o servidor junta as coleções por chave: o que chega atualiza ou
    /// acrescenta, e o que só existia no servidor é mantido.
    /// Limite conhecido: apagar uma colônia/prédio não se propaga (o item continua no servidor).
    /// </summary>
    public partial class ScenarioDataUpdater
    {
        private delegate string KeyOf(ConfigNode node);

        private sealed class Colecao
        {
            public string[] CaminhoPai;   // nós a partir da raiz do cenário até o pai da coleção ("*" = cada filho)
            public string NomeItem;       // nome dos nós-item
            public KeyOf Chave;           // chave única do item
            public (string Nome, KeyOf Chave)[] SubItens = new (string, KeyOf)[0]; // filhos mesclados dentro de itens iguais
        }

        private static readonly Dictionary<string, Colecao[]> CenariosMesclados = new Dictionary<string, Colecao[]>
        {
            ["KCSaveGame"] = new[]
            {
                // colonyNode { <Corpo> { colonyClass { name = ... } } }
                new Colecao
                {
                    CaminhoPai = new[] { "colonyNode", "*" }, NomeItem = "colonyClass", Chave = n => Val(n, "name"),
                    // Instalações de uma mesma colônia: se o jogo de um jogador perder uma ao carregar, o servidor mantém.
                    SubItens = new (string, KeyOf)[]
                    {
                        ("facility", n => Val(Filho(n, "facilityNode"), "id")),
                        ("buildable", n => Val(Filho(n, "buildableNode"), "id")),
                    }
                },
            },
            ["KerbalKonstructsSettings"] = new[]
            {
                new Colecao { CaminhoPai = new[] { "KKGroups" }, NomeItem = "Group", Chave = n => Val(n, "Group") + "|" + Val(n, "CelestialBody") },
                new Colecao { CaminhoPai = new[] { "KKBuildings" }, NomeItem = "Instance", Chave = n => Val(n, "UUID") },
            },
        };

        public static bool DeveMesclar(string scenarioModule) => CenariosMesclados.ContainsKey(scenarioModule) || scenarioModule == "ContractSystem";

        /// <summary>Junta o cenário recebido com o que já está no servidor. Retorna o cenário a guardar.</summary>
        public static ConfigNode MesclarCenario(string scenarioModule, ConfigNode existente, ConfigNode recebido)
        {
            if (scenarioModule == "ContractSystem")
                return MesclarContractSystem(existente, recebido);

            if (existente == null || !CenariosMesclados.TryGetValue(scenarioModule, out var colecoes))
                return recebido;

            try
            {
                foreach (var colecao in colecoes)
                    MesclarNoCaminho(existente, recebido, colecao, 0);
            }
            catch (Exception e)
            {
                LunaLog.Error($"[LMP-OPM] Falha ao mesclar o cenário {scenarioModule}; mantendo o do servidor. {e}");
                return existente;
            }
            return recebido;
        }

        private static void MesclarNoCaminho(ConfigNode existente, ConfigNode recebido, Colecao colecao, int nivel)
        {
            if (nivel == colecao.CaminhoPai.Length)
            {
                MesclarItens(existente, recebido, colecao);
                return;
            }

            var passo = colecao.CaminhoPai[nivel];
            if (passo == "*")
            {
                // Cada filho do servidor (ex.: cada corpo celeste) precisa existir no recebido.
                foreach (var filhoExistente in existente.GetAllNodes().ToList())
                {
                    var filhoRecebido = Filho(recebido, filhoExistente.Name);
                    if (filhoRecebido == null)
                    {
                        recebido.AddNode(filhoExistente);
                        continue;
                    }
                    MesclarNoCaminho(filhoExistente, filhoRecebido, colecao, nivel + 1);
                }
                return;
            }

            var paiExistente = Filho(existente, passo);
            if (paiExistente == null) return;          // o servidor não tem nada a preservar
            var paiRecebido = Filho(recebido, passo);
            if (paiRecebido == null)
            {
                recebido.AddNode(paiExistente);         // o cliente não mandou a coleção: mantém a do servidor
                return;
            }
            MesclarNoCaminho(paiExistente, paiRecebido, colecao, nivel + 1);
        }

        private static void MesclarItens(ConfigNode paiExistente, ConfigNode paiRecebido, Colecao colecao)
        {
            var itensRecebidos = paiRecebido.GetAllNodes().Where(n => n.Name == colecao.NomeItem).ToList();
            var chavesRecebidas = new HashSet<string>(itensRecebidos.Select(n => colecao.Chave(n)).Where(k => !string.IsNullOrEmpty(k)));

            // Itens presentes nos dois lados: mescla os sub-itens (ex.: instalações da colônia).
            if (colecao.SubItens.Length > 0)
            {
                var existentesPorChave = paiExistente.GetAllNodes().Where(n => n.Name == colecao.NomeItem)
                    .GroupBy(n => colecao.Chave(n)).Where(g => !string.IsNullOrEmpty(g.Key)).ToDictionary(g => g.Key, g => g.First());
                foreach (var itemRecebido in itensRecebidos)
                {
                    if (!existentesPorChave.TryGetValue(colecao.Chave(itemRecebido), out var itemExistente)) continue;
                    foreach (var (nome, chave) in colecao.SubItens)
                        MesclarItens(itemExistente, itemRecebido, new Colecao { NomeItem = nome, Chave = chave });
                }
            }

            var preservados = paiExistente.GetAllNodes()
                .Where(n => n.Name == colecao.NomeItem)
                .Where(n =>
                {
                    var k = colecao.Chave(n);
                    return !string.IsNullOrEmpty(k) && !chavesRecebidas.Contains(k);
                })
                .ToList();

            if (preservados.Count == 0) return;

            // Reconstrói (Clear + AddNode) como no código de contratos, por causa do RemoveNode do LunaConfigNode.
            var todos = paiRecebido.GetAllNodes().ToList();
            paiRecebido.Nodes.Clear();
            foreach (var n in todos) paiRecebido.AddNode(n);
            foreach (var n in preservados) paiRecebido.AddNode(n);

            LunaLog.Debug($"[LMP-OPM] {colecao.NomeItem}: {preservados.Count} item(ns) de outros jogadores preservado(s).");
        }

        private static ConfigNode Filho(ConfigNode pai, string nome) => pai?.GetAllNodes().FirstOrDefault(n => n.Name == nome);

        private static string Val(ConfigNode n, string chave) => n?.GetValue(chave)?.Value ?? string.Empty;
    }
}
