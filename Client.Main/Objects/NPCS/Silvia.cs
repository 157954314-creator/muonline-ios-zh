using Client.Main.Content;
using Client.Main.Networking;
using System.Threading.Tasks;

namespace Client.Main.Objects.NPCS
{
    [NpcInfo(415, "Silvia")]
    public class Silvia : NPCObject
    {
        public override bool CanRepair => true;

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare("NPC/silvia.bmd");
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
