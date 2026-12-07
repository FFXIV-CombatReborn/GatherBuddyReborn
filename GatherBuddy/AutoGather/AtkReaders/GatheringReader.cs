using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.Automation;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace GatherBuddy.AutoGather.AtkReaders;

public unsafe class GatheringReader : AtkReader
{
    public GatheringReader(AtkUnitBase* addon) : base(addon)
    {
        var builder = ImmutableArray.CreateBuilder<ItemSlot>();
        var i = 0;
        foreach (var slot in ItemSlotReaders)
        {
            builder.Add(new ItemSlot(i++, slot, ItemSlotFlags, GatherChances, ItemLevel));
        }

        ItemSlots = builder.ToImmutable();
    }

    private uint GatherChancesRaw1
        => ReadUInt(1).GetValueOrDefault();

    private uint GatherChancesRaw2
        => ReadUInt(2).GetValueOrDefault();

    private uint GatherChances
        => GatherChancesRaw1 != 0 && GatherChancesRaw1 != 0xFFFFFFFF ? BinaryPrimitives.ReverseEndianness(GatherChancesRaw1) : BinaryPrimitives.ReverseEndianness(GatherChancesRaw2);

    private uint ItemLevelRaw1
        => ReadUInt(3).GetValueOrDefault();

    private uint ItemLevelRaw2
        => ReadUInt(4).GetValueOrDefault();

    private uint ItemLevel
        => ItemLevelRaw1 != 0 && ItemLevelRaw1 != 0xFFFFFFFF ? BinaryPrimitives.ReverseEndianness(ItemLevelRaw1) : BinaryPrimitives.ReverseEndianness(ItemLevelRaw2);

    private IEnumerable<ItemSlotReader> ItemSlotReaders
        => Loop<ItemSlotReader>(5, 11, 8);

    public readonly ImmutableArray<ItemSlot> ItemSlots;

    private uint ItemSlotFlags
        => ReadUInt(98).GetValueOrDefault();

    public bool QuickGatheringAllowed
        => ReadBool(105).GetValueOrDefault();

    public bool QuickGatheringEnabled
        => ReadBool(106).GetValueOrDefault();

    public bool QuickGatheringInProgress
        => ReadBool(107).GetValueOrDefault();

    private uint LastSelectedSlot
        => ReadUInt(108).GetValueOrDefault();

    public int IntegrityRemaining
        => (int)ReadUInt(109).GetValueOrDefault();

    public int IntegrityMax
        => (int)ReadUInt(110).GetValueOrDefault();

    public bool Touched
        => IntegrityRemaining != IntegrityMax;

    public bool HasUnhidden
    {
        get
        {
            foreach (var i in ItemSlots)
            {
                if (!i.IsEmpty && i.IsHidden)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
