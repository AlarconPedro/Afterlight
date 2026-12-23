using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Log;
using Server.Server;
using Server.System.Scenario;

namespace Server.System
{
    public static class ShareScienceSystem
    {
        public static void ScienceReceived(ClientStructure client, ShareProgressScienceMsgData data)
        {
            LunaLog.Debug($"Science received: {data.Science} Reason: {data.Reason}");

            //LMP-OPM: com variação, o servidor soma e devolve o total oficial a TODOS (inclusive quem enviou),
            //evitando que um jogador apague o ganho/gasto do outro (antes: último valor recebido vencia).
            if (!double.IsNaN(data.Delta))
            {
                var total = ScenarioDataUpdater.SomarValorCenario("ResearchAndDevelopment", "sci", data.Delta);
                if (total.HasValue)
                {
                    data.Science = (float)total.Value;
                    data.Delta = double.NaN;
                    MessageQueuer.SendToAllClients<ShareProgressSrvMsg>(data);
                    return;
                }
            }
            //send the science update to all other clients
            MessageQueuer.RelayMessage<ShareProgressSrvMsg>(client, data);
            ScenarioDataUpdater.WriteScienceDataToFile(data.Science);
        }
    }
}
