using Client.Main.Content;
using Client.Main.Networking;
using System.Threading.Tasks;

namespace Client.Main.Objects.NPCS
{
    [NpcInfo(545, "Christine the General Goods Merchant")]
    public class Christine : NPCObject
    {
        public override bool CanRepair => true;

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare("NPC/UnitedMarketPlace_christine.bmd");
            await base.Load();
            AnimationSpeed = 3f;
        }

        protected override void HandleClick()
        {
            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
                _ = svc.SendTalkToNpcRequestAsync(NetworkId);
        }
    }
}
