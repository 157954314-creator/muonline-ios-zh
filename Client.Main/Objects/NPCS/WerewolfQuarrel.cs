using Client.Main.Content;
using Client.Main.Controls.UI;
using Client.Main.Core.Client;
using Client.Main.Networking;
using MUnique.OpenMU.Network.Packets;
using System.Threading.Tasks;

namespace Client.Main.Objects.NPCS
{
    [NpcInfo(407, "Werewolf Quarrel")]
    public class WerewolfQuarrel : NPCObject
    {
        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"NPC/Npc_Quarrel.bmd");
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

            // Devin Part 2 (quest 5) or Part 3 (quest 6) both enter Barracks of Balgass
            var quest5 = state.GetLegacyQuestState(5);
            var quest6 = state.GetLegacyQuestState(6);
            if (quest5 != LegacyQuestState.Active && quest6 != LegacyQuestState.Active)
            {
                string msg = quest6 == LegacyQuestState.Complete
                    ? "你已完成该阶段转职任务。"
                    : "需先接取黛彬「潜入巴卡斯兵营」或「深入黑暗」任务。";
                RequestDialog.ShowInfo(msg);
                return;
            }

            if (state.Level < 400)
            {
                RequestDialog.ShowInfo("需要达到 400 级才能进入巴卡斯兵营。");
                return;
            }

            if (state.InventoryZen < 3_000_000)
            {
                RequestDialog.ShowInfo("进入巴卡斯兵营需要 3,000,000 金币。");
                return;
            }

            RequestDialog.Show(
                "确定进入【巴卡斯兵营】？（需消耗 3,000,000 金币）",
                onAccept: () => _ = svc.SendEnterOnWerewolfRequestAsync(),
                onReject: () => { },
                acceptText: "进入",
                rejectText: "取消");
        }
    }
}
