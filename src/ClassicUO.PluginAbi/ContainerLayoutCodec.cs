// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace ClassicUO.PluginAbi;

/// <summary>
/// Wire format of <see cref="GenericOpcodes.SetContainerLayouts"/>: a version byte, a section count and
/// the sections, all little-endian. Hand written because the client is NativeAOT.
/// </summary>
public static class ContainerLayoutCodec
{
    public const byte Version = 1;
    public const int MaxCount = 1024;
    public const int MaxMagnitude = 100_000;

    private const byte FlagStartX = 1;
    private const byte FlagStartY = 2;
    private const byte FlagAllowOutside = 4;

    private const byte HasDirection = 1;
    private const byte HasWrapDirection = 2;
    private const byte HasStep = 4;
    private const byte HasOverflow = 8;
    private const byte HasWrapShift = 16;
    private const byte HasWrapIndent = 32;
    private const byte HasGroupGap = 64;

    /// <summary>False for a section the codec cannot carry: missing rules or undefined enum values.</summary>
    public static bool IsValid(ContainerLayoutSection? section)
    {
        if (section?.Rules is null || section.Rules.Count > MaxCount)
            return false;

        return Enum.IsDefined(section.Mode)
            && Enum.IsDefined(section.Direction)
            && Enum.IsDefined(section.WrapDirection)
            && Enum.IsDefined(section.Overflow)
            && Enum.IsDefined(section.Unplaced)
            && section.Rules.TrueForAll(IsValidRule);
    }

    private static bool IsValidRule(ContainerLayoutRule? rule) =>
        rule is not null
        && Enum.IsDefined(rule.Placement)
        && (rule.Direction is not { } direction || Enum.IsDefined(direction))
        && (rule.WrapDirection is not { } wrap || Enum.IsDefined(wrap))
        && (rule.Overflow is not { } overflow || Enum.IsDefined(overflow));

    public static byte[] Encode(IReadOnlyList<ContainerLayoutSection> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);

        if (sections.Count > MaxCount)
            throw new ArgumentException($"At most {MaxCount} sections.", nameof(sections));

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        writer.Write(Version);
        writer.Write(sections.Count);

        foreach (ContainerLayoutSection section in sections)
        {
            if (!IsValid(section))
                throw new ArgumentException("Invalid container layout section.", nameof(sections));

            Write(writer, section);
        }

        writer.Flush();

        return stream.ToArray();
    }

    private static void Write(BinaryWriter writer, ContainerLayoutSection section)
    {
        byte flags = 0;
        if (section.StartX.HasValue) flags |= FlagStartX;
        if (section.StartY.HasValue) flags |= FlagStartY;
        if (section.AllowOutside) flags |= FlagAllowOutside;

        writer.Write(section.Serial);
        writer.Write((byte)section.Mode);
        writer.Write(flags);
        writer.Write(section.StartX ?? 0);
        writer.Write(section.StartY ?? 0);
        writer.Write((byte)section.Direction);
        writer.Write((byte)section.WrapDirection);
        writer.Write((byte)section.Overflow);
        writer.Write((byte)section.Unplaced);
        writer.Write(section.Step);
        writer.Write(section.WrapShift);
        writer.Write(section.WrapIndent);
        writer.Write(section.GroupGap);
        writer.Write(section.LineLength);
        writer.Write(section.Rules.Count);

        foreach (ContainerLayoutRule rule in section.Rules)
            Write(writer, rule);
    }

    private static void Write(BinaryWriter writer, ContainerLayoutRule rule)
    {
        writer.Write(rule.Graphic);
        writer.Write(rule.Hue.HasValue ? rule.Hue.Value : -1); // int on the wire, -1 = any
        writer.Write((byte)rule.Placement);
        writer.Write(rule.X);
        writer.Write(rule.Y);
        writer.Write(rule.PileLimit);
        writer.Write(rule.MaxGroupLength);

        byte mask = 0;
        if (rule.Direction.HasValue) mask |= HasDirection;
        if (rule.WrapDirection.HasValue) mask |= HasWrapDirection;
        if (rule.Step.HasValue) mask |= HasStep;
        if (rule.Overflow.HasValue) mask |= HasOverflow;
        if (rule.WrapShift.HasValue) mask |= HasWrapShift;
        if (rule.WrapIndent.HasValue) mask |= HasWrapIndent;
        if (rule.GroupGap.HasValue) mask |= HasGroupGap;
        writer.Write(mask);

        if (rule.Direction is { } direction) writer.Write((byte)direction);
        if (rule.WrapDirection is { } wrap) writer.Write((byte)wrap);
        if (rule.Step is { } step) writer.Write(step);
        if (rule.Overflow is { } overflow) writer.Write((byte)overflow);
        if (rule.WrapShift is { } shift) writer.Write(shift);
        if (rule.WrapIndent is { } indent) writer.Write(indent);
        if (rule.GroupGap is { } gap) writer.Write(gap);
    }

    /// <summary>False on an unknown version, truncation, trailing bytes, bad counts or bad enum values.</summary>
    public static bool TryDecode(ReadOnlySpan<byte> payload, out List<ContainerLayoutSection> sections)
    {
        sections = new List<ContainerLayoutSection>();

        var reader = new Reader(payload);

        if (reader.Byte() != Version)
            return false;

        int count = reader.Count();
        var decoded = new List<ContainerLayoutSection>();

        for (int i = 0; i < count && !reader.Failed; i++)
            decoded.Add(ReadSection(ref reader));

        if (reader.Failed || !reader.AtEnd)
            return false;

        sections = decoded;

        return true;
    }

    private static ContainerLayoutSection ReadSection(ref Reader reader)
    {
        var section = new ContainerLayoutSection
        {
            Serial = reader.UInt32(),
            Mode = (ContainerLayoutMode)reader.Choice((byte)ContainerLayoutMode.Blocks),
        };

        byte flags = reader.Byte();
        int startX = reader.Number();
        int startY = reader.Number();

        section.StartX = (flags & FlagStartX) != 0 ? startX : null;
        section.StartY = (flags & FlagStartY) != 0 ? startY : null;
        section.AllowOutside = (flags & FlagAllowOutside) != 0;
        section.Direction = reader.Direction();
        section.WrapDirection = reader.Direction();
        section.Overflow = (ContainerLayoutOverflow)reader.Choice((byte)ContainerLayoutOverflow.Pile);
        section.Unplaced = (ContainerLayoutUnplaced)reader.Choice((byte)ContainerLayoutUnplaced.Scatter);
        section.Step = reader.Number();
        section.WrapShift = reader.Number();
        section.WrapIndent = reader.Number();
        section.GroupGap = reader.Number();
        section.LineLength = reader.Number();

        int rules = reader.Count();

        for (int i = 0; i < rules && !reader.Failed; i++)
            section.Rules.Add(ReadRule(ref reader));

        return section;
    }

    private static ContainerLayoutRule ReadRule(ref Reader reader)
    {
        var rule = new ContainerLayoutRule { Graphic = reader.UInt16() };

        int hue = reader.Int32();

        if (hue < -1 || hue > ushort.MaxValue)
            reader.Failed = true;

        rule.Hue = hue < 0 ? null : (ushort)hue;
        rule.Placement = (ContainerLayoutPlacement)reader.Choice((byte)ContainerLayoutPlacement.Absolute);
        rule.X = reader.Number();
        rule.Y = reader.Number();
        rule.PileLimit = reader.Number();
        rule.MaxGroupLength = reader.Number();

        byte mask = reader.Byte();

        if ((mask & HasDirection) != 0) rule.Direction = reader.Direction();
        if ((mask & HasWrapDirection) != 0) rule.WrapDirection = reader.Direction();
        if ((mask & HasStep) != 0) rule.Step = reader.Number();
        if ((mask & HasOverflow) != 0) rule.Overflow = (ContainerLayoutOverflow)reader.Choice((byte)ContainerLayoutOverflow.Pile);
        if ((mask & HasWrapShift) != 0) rule.WrapShift = reader.Number();
        if ((mask & HasWrapIndent) != 0) rule.WrapIndent = reader.Number();
        if ((mask & HasGroupGap) != 0) rule.GroupGap = reader.Number();

        return rule;
    }

    /// <summary>Sequential reader that latches <see cref="Failed"/> instead of throwing.</summary>
    private ref struct Reader
    {
        private ReadOnlySpan<byte> _rest;

        public bool Failed;

        public Reader(ReadOnlySpan<byte> data)
        {
            _rest = data;
            Failed = false;
        }

        public readonly bool AtEnd => _rest.IsEmpty;

        private ReadOnlySpan<byte> Take(int length)
        {
            if (Failed || _rest.Length < length)
            {
                Failed = true;

                return default;
            }

            ReadOnlySpan<byte> head = _rest.Slice(0, length);
            _rest = _rest.Slice(length);

            return head;
        }

        public byte Byte()
        {
            ReadOnlySpan<byte> bytes = Take(1);

            return bytes.IsEmpty ? (byte)0 : bytes[0];
        }

        public ushort UInt16()
        {
            ReadOnlySpan<byte> bytes = Take(2);

            return bytes.IsEmpty ? (ushort)0 : BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        }

        public int Int32()
        {
            ReadOnlySpan<byte> bytes = Take(4);

            return bytes.IsEmpty ? 0 : BinaryPrimitives.ReadInt32LittleEndian(bytes);
        }

        public uint UInt32() => unchecked((uint)Int32());

        /// <summary>A coordinate or length, clamped to a sane magnitude.</summary>
        public int Number() => Math.Clamp(Int32(), -MaxMagnitude, MaxMagnitude);

        public int Count()
        {
            int count = Int32();

            if (count < 0 || count > MaxCount)
            {
                Failed = true;

                return 0;
            }

            return count;
        }

        /// <summary>An enum byte in [0, max].</summary>
        public byte Choice(byte max)
        {
            byte value = Byte();

            if (value > max)
            {
                Failed = true;

                return 0;
            }

            return value;
        }

        public ContainerLayoutDirection Direction() => (ContainerLayoutDirection)Choice((byte)ContainerLayoutDirection.Up);
    }
}
