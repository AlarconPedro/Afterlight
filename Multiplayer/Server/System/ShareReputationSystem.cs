using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Log;
using Server.Server;
using Server.System.Scenario;

namespace Server.System
{
    public static class ShareReputationSystem
    {
        public static void ReputationReceived(ClientStructure client, ShareProgressReputationMsgData data)
        {
            LunaLog.Debug($"Reputation received: {data.Reputation} Reason: {data.Reason}");

            //LMP-OPM: com variação, o servidor soma e devolve o total oficial a TODOS (inclusive quem enviou),
            //evitando que um jogador apague o ganho/gasto do outro (antes: último valor recebido vencia).
            if (!double.IsNaN(data.Delta))
            {
                var total = ScenarioDataUpdater.SomarValorCenario("Reputation", "rep", data.Delta);
                if (total.HasValue)
                {
                    data.Reputation = (float)total.Value;
                    data.Delta = double.NaN;
                    MessageQueuer.SendToAllClients<ShareProgressSrvMsg>(data);
                    return;
                }
            }
            //send the reputation update to all other clients
            MessageQueuer.RelayMessage<ShareProgressSrvMsg>(client, data);
            ScenarioDataUpdater.WriteReputationDataToFile(data.Reputation);
        }
    }
}
