using Client.Main.Content;
using Client.Main.Controls.UI;
using Client.Main.Core.Client;
using Client.Main.Networking;
using MUnique.OpenMU.Network.Packets;
using System.Threading.Tasks;

namespace Client.Main.Objects.NPCS
{
    [NpcInfo(408, "Gatekeeper")]
    public class Gatekeeper : NPCObject
    {
        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"NPC/Npc_Castel_Gate.bmd");
            await base.Load();
        }
        protected override void HandleClick()
        {
            var svc = MuGame.Network?.GetCharacterService();
            var state = MuGame.Network?.GetCharacterState();
            if (svc == null)
            {
                return;
            }

            if (state == null)
            {
                RequestDialog.ShowInfo("Character state is not available.");
                return;
            }

            // Devin Part 3 (quest index 6)
            var questState = state.GetLegacyQuestState(6);
            if (questState != LegacyQuestState.Active)
            {
                string msg = questState == LegacyQuestState.Complete
                    ? "你已完成该阶段转职任务。"
                    : "需先接取黛彬「深入黑暗（三转）」任务。";
                RequestDialog.ShowInfo(msg);
                return;
            }

            if (state.Level < 400)
            {
                RequestDialog.ShowInfo("需要达到 400 级才能进入巴卡斯休息室。");
                return;
            }

            RequestDialog.Show(
                "确定进入【巴卡斯休息室】？",
                onAccept: () => _ = svc.SendEnterOnGatekeeperRequestAsync(),
                onReject: () => { },
                acceptText: "进入",
                rejectText: "取消");
        }
    }
}
