using LmpClient.Base;

namespace LmpClient.Systems.ShareReputation
{
    public class ShareReputationEvents : SubSystem<ShareReputationSystem>
    {
        public void ReputationChanged(float reputation, TransactionReasons reason)
        {
            //LMP-OPM: sempre atualiza o último valor conhecido (mesmo ignorando eventos) e envia a variação
            var variacao = System.LastKnownReputation.HasValue ? reputation - System.LastKnownReputation.Value : double.NaN;
            System.LastKnownReputation = reputation;

            if (System.IgnoreEvents) return;

            LunaLog.Log($"Reputation changed to: {reputation} reason: {reason}");
            System.MessageSender.SendReputationMsg(reputation, reason.ToString(), variacao);
        }

        public void RevertingDetected()
        {
            System.Reverting = true;
            System.StartIgnoringEvents();
        }

        public void RevertingToEditorDetected(EditorFacility data)
        {
            System.Reverting = true;
            System.StartIgnoringEvents();
        }

        public void LevelLoaded(GameScenes data)
        {
            //LMP-OPM: recalibra o último valor conhecido (carregar cena muda valores sem disparar evento)
            System.LastKnownReputation = Reputation.Instance != null ? Reputation.CurrentRep : (float?)null;

            if (System.Reverting)
            {
                System.Reverting = false;
                System.StopIgnoringEvents(true);
            }
        }
    }
}
