using LmpClient.Base;

namespace LmpClient.Systems.ShareScience
{
    public class ShareScienceEvents : SubSystem<ShareScienceSystem>
    {
        public void ScienceChanged(float science, TransactionReasons reason)
        {
            //LMP-OPM: sempre atualiza o último valor conhecido (mesmo ignorando eventos) e envia a variação
            var variacao = System.LastKnownScience.HasValue ? science - System.LastKnownScience.Value : double.NaN;
            System.LastKnownScience = science;

            if (System.IgnoreEvents) return;

            System.MessageSender.SendScienceMessage(science, reason.ToString(), variacao);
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
            System.LastKnownScience = ResearchAndDevelopment.Instance != null ? ResearchAndDevelopment.Instance.Science : (float?)null;

            if (System.Reverting)
            {
                System.Reverting = false;
                System.StopIgnoringEvents(true);
            }
        }
    }
}
