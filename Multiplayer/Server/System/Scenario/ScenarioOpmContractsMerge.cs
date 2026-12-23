using LunaConfigNode.CfgNode;
using Server.Log;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Server.System.Scenario
{
    /// <summary>
    /// LMP-OPM: regras para contratos "só andarem para frente" no servidor.
    /// - Um contrato nunca volta de estado (ex.: Completed não volta para Active por causa de uma cópia antiga).
    /// - Um objetivo (PARAM) cumprido nunca volta a ficar pendente.
    /// - Quando quem tem o Contract lock envia o ContractSystem inteiro, os contratos aceitos/terminados dos outros
    ///   jogadores são preservados; só as ofertas seguem a lista de quem gera as ofertas.
    /// </summary>
    public partial class ScenarioDataUpdater
    {
        /// <summary>Ordem do ciclo de vida do contrato.</summary>
        internal static int RankEstado(string estado)
        {
            switch (estado)
            {
                case "Generated":
                case "Offered":
                    return 0;
                case "Declined":
                case "OfferExpired":
                    return 1;
                case "Active":
                    return 2;
                case "Completed":
                case "Cancelled":
                case "DeadlineExpired":
                case "Failed":
                case "Withdrawn":
                    return 3;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// Decide o que guardar quando chega uma versão de um contrato que o servidor já tem.
        /// Retorna o nó vencedor (com os objetivos cumpridos dos dois lados).
        /// </summary>
        internal static ConfigNode EscolherContrato(ConfigNode existente, ConfigNode recebido)
        {
            if (existente == null) return recebido;
            var rankExistente = RankEstado(existente.GetValue("state")?.Value);
            var rankRecebido = RankEstado(recebido.GetValue("state")?.Value);

            if (rankExistente > rankRecebido)
            {
                // Cópia atrasada: mantém o estado mais avançado, mas aproveita objetivos cumpridos que vieram.
                MesclarObjetivos(recebido, existente);
                return existente;
            }

            MesclarObjetivos(existente, recebido);
            return recebido;
        }

        /// <summary>Marca como cumprido no destino todo objetivo (PARAM) cumprido na origem, pela mesma posição na árvore.</summary>
        internal static void MesclarObjetivos(ConfigNode origem, ConfigNode destino)
        {
            var paramsOrigem = origem.GetAllNodes().Where(n => n.Name == "PARAM").ToList();
            var paramsDestino = destino.GetAllNodes().Where(n => n.Name == "PARAM").ToList();
            var total = Math.Min(paramsOrigem.Count, paramsDestino.Count);

            for (var i = 0; i < total; i++)
            {
                var o = paramsOrigem[i];
                var d = paramsDestino[i];

                // Só mescla se for o mesmo objetivo (mesmo nome/tipo).
                if ((o.GetValue("name")?.Value ?? "") != (d.GetValue("name")?.Value ?? "")) continue;

                if (o.GetValue("state")?.Value == "Complete" && d.GetValue("state") != null && d.GetValue("state").Value != "Complete")
                    d.UpdateValue("state", "Complete");

                MesclarObjetivos(o, d);
            }
        }

        /// <summary>
        /// Mescla o cenário ContractSystem inteiro recebido (envio imediato de quem gera ofertas) com o do servidor.
        /// </summary>
        public static ConfigNode MesclarContractSystem(ConfigNode existente, ConfigNode recebido)
        {
            try
            {
                var paiExistente = existente?.GetAllNodes().FirstOrDefault(n => n.Name == ContractsParentNodeName);
                var paiRecebido = recebido.GetAllNodes().FirstOrDefault(n => n.Name == ContractsParentNodeName);
                if (paiExistente == null) return recebido;
                if (paiRecebido == null)
                {
                    recebido.AddNode(paiExistente);
                    return recebido;
                }

                var porGuid = new Dictionary<string, ConfigNode>();
                var semGuid = new List<ConfigNode>();
                var outros = paiRecebido.GetAllNodes().Where(n => n.Name != ActiveContractNodeName && n.Name != FinishedContractNodeName).ToList();

                foreach (var c in paiRecebido.GetAllNodes().Where(n => n.Name == ActiveContractNodeName || n.Name == FinishedContractNodeName))
                {
                    var guid = c.GetValue("guid")?.Value;
                    if (string.IsNullOrEmpty(guid)) semGuid.Add(c); else porGuid[guid] = c;
                }

                foreach (var c in paiExistente.GetAllNodes().Where(n => n.Name == ActiveContractNodeName || n.Name == FinishedContractNodeName))
                {
                    var guid = c.GetValue("guid")?.Value;
                    if (string.IsNullOrEmpty(guid)) continue;

                    if (porGuid.TryGetValue(guid, out var veio))
                    {
                        porGuid[guid] = EscolherContrato(c, veio);
                    }
                    else if (RankEstado(c.GetValue("state")?.Value) >= 2)
                    {
                        // Aceito ou terminado por outro jogador: não some só porque quem gera ofertas não o tinha.
                        porGuid[guid] = c;
                    }
                    // Ofertas antigas que quem gera ofertas já não tem: descartadas (ele é a autoridade das ofertas).
                }

                foreach (var c in porGuid.Values)
                    c.Name = IsFinishedContractState(c.GetValue("state")?.Value) ? FinishedContractNodeName : ActiveContractNodeName;

                paiRecebido.Nodes.Clear();
                foreach (var n in outros) paiRecebido.AddNode(n);
                foreach (var n in porGuid.Values) paiRecebido.AddNode(n);
                foreach (var n in semGuid) paiRecebido.AddNode(n);
                return recebido;
            }
            catch (Exception e)
            {
                LunaLog.Error($"[LMP-OPM] Falha ao mesclar ContractSystem; mantendo o do servidor. {e}");
                return existente ?? recebido;
            }
        }
    }
}
