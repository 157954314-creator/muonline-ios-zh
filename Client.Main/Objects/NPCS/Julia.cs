using Client.Main.Content;
using Client.Main.Networking;
using System.Threading.Tasks;

namespace Client.Main.Objects.NPCS
{
    [NpcInfo(547, "Market Union Member Julia")]
    public class Julia : NPCObject
    {
        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare("NPC/UnitedMarkedPlace_julia.bmd");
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
