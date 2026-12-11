using Client.Main.Content;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Client.Main.Objects.Monsters
{
    [NpcInfo(220, "Guard")]
    public class GuardsmanKnight : MonsterObject
    {
        public GuardsmanKnight()
        {
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster71.bmd");
            await base.Load();
        }
    }
}
