using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Client.Data.BMD
{
    public class ItemBMDReader : BaseReader<List<ItemBMD>>
    {
        protected override List<ItemBMD> Read(byte[] buffer)
        {
            List<ItemBMD> items = [];
            var len = buffer.Length;
            using var br = new BinaryReader(new MemoryStream(buffer));
            var itemCount = br.ReadInt32();
            var bytesPerItem = (len - 8) / itemCount; // len minus 4 bytes item count and 4 bytes crc at the end
            while (br.BaseStream.Position <= br.BaseStream.Length - 4 - bytesPerItem)
            {
                var itemBytes = br.ReadBytes(bytesPerItem);
                XOR3(ref itemBytes);
                items.Add(ParseItem(itemBytes));
            }
            return items;
        }

        // Pure managed Span parser (zero Marshal.PtrToStructure) so Mono FullAOT / LLVM never needs JIT struct marshaling.
        private static ItemBMD ParseItem(ReadOnlySpan<byte> s)
        {
            int o = 0;
            var item = new ItemBMD();
            item.ItemIndex = BinaryPrimitives.ReadInt32LittleEndian(s.Slice(o, 4)); o += 4;
            item.ItemSubGroup = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.ItemSubIndex = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.szModelFolder = ReadNullTerminatedAscii(s.Slice(o, 260)); o += 260;
            item.szModelName = ReadNullTerminatedAscii(s.Slice(o, 260)); o += 260;
            item.szItemName = s.Slice(o, 64).ToArray(); o += 64;
            item.KindA = s[o++];
            item.KindB = s[o++];
            item.Type = s[o++];
            item.TwoHands = s[o++];
            item.DropLevel = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.Slot = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.SkillIndex = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.Width = s[o++];
            item.Height = s[o++];
            item.DamageMin = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.DamageMax = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.DefenseRate = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.Defense = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.MagicResistance = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.AttackSpeed = s[o++];
            item.WalkSpeed = s[o++];
            item.Durability = s[o++];
            item.MagicDur = s[o++];
            item.GAP_2 = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.MagicPower = BinaryPrimitives.ReadInt32LittleEndian(s.Slice(o, 4)); o += 4;
            item.CombatPower = BinaryPrimitives.ReadInt32LittleEndian(s.Slice(o, 4)); o += 4;
            item.ReqStr = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.ReqDex = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.ReqEne = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.ReqVit = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.ReqCmd = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.ReqLvl = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(o, 2)); o += 2;
            item.ItemValue = BinaryPrimitives.ReadInt32LittleEndian(s.Slice(o, 4)); o += 4;
            item.Money = BinaryPrimitives.ReadInt32LittleEndian(s.Slice(o, 4)); o += 4;
            item.SetAttr = s[o++];
            item.DW = s[o++];
            item.DK = s[o++];
            item.FE = s[o++];
            item.MG = s[o++];
            item.DL = s[o++];
            item.SU = s[o++];
            item.RF = s[o++];
            item.GL = s[o++];
            item.RW = s[o++];
            item.SL = s[o++];
            item.GC = s[o++];
            item.KM = s[o++];
            item.LM = s[o++];
            item.IK = s[o++];
            item.AL = s[o++];
            item.Resist_0 = s[o++];
            item.Resist_1 = s[o++];
            item.Resist_2 = s[o++];
            item.Resist_3 = s[o++];
            item.Resist_4 = s[o++];
            item.Resist_5 = s[o++];
            item.Resist_6 = s[o++];
            item.Dump = s[o++];
            item.Transaction = s[o++];
            item.PersonalStore = s[o++];
            item.Warehouse = s[o++];
            item.SellNpc = s[o++];
            item.Expensive = s[o++];
            item.Repair = s[o++];
            item.Overlap = s[o++];
            item.PcFlag = s[o++];
            item.MuunFlag = s[o++];
            int remaining = Math.Min(19, Math.Max(0, s.Length - o));
            item.leftover = remaining > 0 ? s.Slice(o, remaining).ToArray() : Array.Empty<byte>();
            return item;
        }

        private static string ReadNullTerminatedAscii(ReadOnlySpan<byte> span)
        {
            int idx = span.IndexOf((byte)0);
            if (idx == 0) return string.Empty;
            var slice = idx > 0 ? span.Slice(0, idx) : span;
            return Encoding.ASCII.GetString(slice);
        }

        private void XOR3(ref byte[] data)
        {
            byte[] XOR_3_KEY = { 0xFC, 0xCF, 0xAB };
            for (int i = 0; i < data.Length; i++)
            {
                data[i] ^= XOR_3_KEY[i % 3];
            }
        }
    }
}
