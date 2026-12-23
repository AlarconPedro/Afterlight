using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Log;
using Server.Server;
using Server.System.Scenario;

namespace Server.System
{
    public static class ShareFundsSystem
    {
        public static void FundsReceived(ClientStructure client, ShareProgressFundsMsgData data)
        {
            LunaLog.Debug($"Funds received: {data.Funds} Reason: {data.Reason}");

            //LMP-OPM: com variação, o servidor soma e devolve o total oficial a TODOS (inclusive quem enviou),
            //evitando que um jogador apague o ganho/gasto do outro (antes: último valor recebido vencia).
            if (!double.IsNaN(data.Delta))
            {
                var total = ScenarioDataUpdater.SomarValorCenario("Funding", "funds", data.Delta);
                if (total.HasValue)
                {
                    data.Funds = total.Value;
                    data.Delta = double.NaN;
                    MessageQueuer.SendToAllClients<ShareProgressSrvMsg>(data);
                    return;
                }
            }
            //send the funds update to all other clients
            MessageQueuer.RelayMessage<ShareProgressSrvMsg>(client, data);
            ScenarioDataUpdater.WriteFundsDataToFile(data.Funds);
        }
    }
}
