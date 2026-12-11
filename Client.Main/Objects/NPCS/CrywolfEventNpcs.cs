using Client.Main.Content;
using System.Threading.Tasks;

namespace Client.Main.Objects.NPCS
{
    [NpcInfo(204, "Wolf Statue")]
    public class WolfStatue : NPCObject
    {
        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare("NPC/songsom.bmd");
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

    public abstract class WolfAltarBase : NPCObject
    {
        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare("NPC/songko.bmd");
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

    [NpcInfo(205, "Wolf Altar 1")]
    public class WolfAltar1 : WolfAltarBase { }

    [NpcInfo(206, "Wolf Altar 2")]
    public class WolfAltar2 : WolfAltarBase { }

    [NpcInfo(207, "Wolf Altar 3")]
    public class WolfAltar3 : WolfAltarBase { }

    [NpcInfo(208, "Wolf Altar 4")]
    public class WolfAltar4 : WolfAltarBase { }

    [NpcInfo(209, "Wolf Altar 5")]
    public class WolfAltar5 : WolfAltarBase { }
}
