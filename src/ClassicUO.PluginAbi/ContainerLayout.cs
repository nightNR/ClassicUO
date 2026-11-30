// SPDX-License-Identifier: BSD-2-Clause

using System.Collections.Generic;

namespace ClassicUO.PluginAbi;

// Container layouts: how the client arranges items inside a container gump. Positions and lengths
// are in the server's container space (unscaled gump pixels, top-left corner of the sprite).

public enum ContainerLayoutMode : byte { Flow = 0, Blocks = 1 }

public enum ContainerLayoutDirection : byte { Right = 0, Left = 1, Down = 2, Up = 3 }

public enum ContainerLayoutOverflow : byte { Wrap = 0, Pile = 1 }

public enum ContainerLayoutPlacement : byte { SameLine = 0, NewLine = 1, Absolute = 2 }

public enum ContainerLayoutUnplaced : byte { Keep = 0, Scatter = 1 }

/// <summary>One group of items (a graphic, optionally a hue) and where it goes. Null settings inherit the section.</summary>
public sealed class ContainerLayoutRule
{
    public ushort Graphic { get; set; }

    /// <summary>Null matches any hue. Hue 0 is a real colour.</summary>
    public ushort? Hue { get; set; }

    public ContainerLayoutPlacement Placement { get; set; } = ContainerLayoutPlacement.SameLine;

    /// <summary>Position of the first piece; used with <see cref="ContainerLayoutPlacement.Absolute"/>.</summary>
    public int X { get; set; }

    public int Y { get; set; }

    /// <summary>Pile: number of distinct positions, further pieces share the last one. 0 = no limit.</summary>
    public int PileLimit { get; set; }

    /// <summary>Wrap: largest extent of the group along its direction. 0 = not set.</summary>
    public int MaxGroupLength { get; set; }

    public ContainerLayoutDirection? Direction { get; set; }

    public ContainerLayoutDirection? WrapDirection { get; set; }

    public int? Step { get; set; }

    public ContainerLayoutOverflow? Overflow { get; set; }

    public int? WrapShift { get; set; }

    public int? WrapIndent { get; set; }

    public int? GroupGap { get; set; }
}

/// <summary>The layout of one container.</summary>
public sealed class ContainerLayoutSection
{
    /// <summary>Container serial; 0 means the player's backpack, resolved by the client.</summary>
    public uint Serial { get; set; }

    public ContainerLayoutMode Mode { get; set; }

    /// <summary>
    /// Top-left corner of the first piece; null = the container's left / top edge. When the direction
    /// or wrap direction is Left (X) or Up (Y), null instead puts the piece against the right / bottom
    /// edge. A wrap direction parallel to the direction does not count.
    /// </summary>
    public int? StartX { get; set; }

    public int? StartY { get; set; }

    public ContainerLayoutDirection Direction { get; set; } = ContainerLayoutDirection.Right;

    public ContainerLayoutDirection WrapDirection { get; set; } = ContainerLayoutDirection.Down;

    /// <summary>Distance between the top-left corners of consecutive pieces.</summary>
    public int Step { get; set; } = 20;

    public ContainerLayoutOverflow Overflow { get; set; } = ContainerLayoutOverflow.Wrap;

    /// <summary>Distance from one wrapped row to the next, along the wrap direction.</summary>
    public int WrapShift { get; set; } = 20;

    /// <summary>Offset along the direction added to every wrapped row.</summary>
    public int WrapIndent { get; set; }

    /// <summary>Free space between the edges of neighbouring groups.</summary>
    public int GroupGap { get; set; } = 5;

    /// <summary>Largest extent of a line along the direction. 0 = up to the container edge.</summary>
    public int LineLength { get; set; }

    public ContainerLayoutUnplaced Unplaced { get; set; }

    public bool AllowOutside { get; set; }

    public List<ContainerLayoutRule> Rules { get; set; } = new();
}
