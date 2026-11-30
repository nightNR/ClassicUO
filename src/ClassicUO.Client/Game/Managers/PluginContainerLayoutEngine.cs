// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Game.GameObjects;
using ClassicUO.PluginAbi;
using Microsoft.Xna.Framework;
using Dir = ClassicUO.PluginAbi.ContainerLayoutDirection;

namespace ClassicUO.Game.Managers
{
    internal readonly record struct ContainerLayoutItem(uint Serial, ushort Graphic, ushort Hue, int X, int Y, int Width, int Height);

    /// <summary>Edges of the usable area of a container, in container units.</summary>
    internal readonly record struct ContainerLayoutBounds(int Left, int Top, int Right, int Bottom);

    internal readonly record struct ContainerLayoutPosition(uint Serial, int X, int Y);

    /// <summary>
    /// Computes where the items of a container are drawn under a layout section. Pure: no UI or world
    /// access. All "along a direction" numbers grow in that direction (negated for Left and Up):
    /// <c>Pos</c> is the top-left corner, <c>Trail</c> the first edge, <c>Lead</c> the last edge.
    /// </summary>
    internal static class PluginContainerLayoutEngine
    {
        private const int MissingArtSize = 44;
        private const uint ScatterAttempts = 64;

        private readonly record struct Piece(Rectangle Rect, int Row);

        private readonly record struct GroupStyle(
            Dir Direction, Dir Wrap, ContainerLayoutOverflow Overflow, int Step, int WrapShift, int WrapIndent, int Gap);

        /// <summary>Groups placed relative to each other, starting at one origin.</summary>
        private sealed class Chain
        {
            public Chain(int x, int y)
            {
                Origin = new Point(x, y);
            }

            public Point Origin { get; }

            /// <summary>First piece of the chain.</summary>
            public Rectangle First;

            /// <summary>Pieces of the previous non-empty group; null while the chain is empty.</summary>
            public List<Piece> Previous;

            public readonly List<Rectangle> All = new List<Rectangle>();
        }

        /// <summary>Size of an item's art in container units.</summary>
        public static (int Width, int Height) ItemSize(int artWidth, int artHeight, bool scaleItems, float scale)
        {
            if (artWidth <= 0 || artHeight <= 0)
            {
                return (MissingArtSize, MissingArtSize);
            }

            if (scaleItems || scale <= 0f)
            {
                return (artWidth, artHeight);
            }

            // The small subtraction absorbs float noise such as 13 / 1.3f = 10.0000004.
            return ((int)Math.Ceiling(artWidth / (double)scale - 1e-4), (int)Math.Ceiling(artHeight / (double)scale - 1e-4));
        }

        /// <returns>Every item exactly once, in draw order: unplaced items first, then rule order.</returns>
        public static List<ContainerLayoutPosition> Arrange(
            IReadOnlyList<ContainerLayoutItem> items,
            ContainerLayoutSection section,
            ContainerLayoutBounds bounds,
            uint containerSerial)
        {
            var groups = new List<ContainerLayoutItem>[section.Rules.Count];

            for (int i = 0; i < groups.Length; i++)
            {
                groups[i] = new List<ContainerLayoutItem>();
            }

            var unplaced = new List<ContainerLayoutItem>();

            foreach (ContainerLayoutItem item in items)
            {
                int rule = MatchRule(section.Rules, item);
                (rule < 0 ? unplaced : groups[rule]).Add(item);
            }

            foreach (List<ContainerLayoutItem> group in groups)
            {
                group.Sort(static (a, b) => a.Serial.CompareTo(b.Serial));
            }

            var arranged = new List<ContainerLayoutPosition>(items.Count);
            var reserved = new List<Rectangle>();
            Point unset = DefaultStart(groups, section, bounds);
            var chain = new Chain(section.StartX ?? unset.X, section.StartY ?? unset.Y);

            for (int i = 0; i < groups.Length; i++)
            {
                ContainerLayoutRule rule = section.Rules[i];

                if (rule.Placement == ContainerLayoutPlacement.Absolute)
                {
                    chain = new Chain(rule.X, rule.Y);
                }

                List<ContainerLayoutItem> group = groups[i];

                if (group.Count == 0)
                {
                    continue;
                }

                List<Piece> pieces = PlaceGroup(group, rule, section, bounds, chain);

                chain.Previous = pieces;
                int row = -1;

                for (int p = 0; p < pieces.Count; p++)
                {
                    chain.All.Add(pieces[p].Rect);

                    Rectangle rect = section.AllowOutside ? pieces[p].Rect : Clamp(pieces[p].Rect, bounds);
                    arranged.Add(new ContainerLayoutPosition(group[p].Serial, rect.X, rect.Y));

                    if (pieces[p].Row == row)
                    {
                        reserved[reserved.Count - 1] = Rectangle.Union(reserved[reserved.Count - 1], rect);
                    }
                    else
                    {
                        reserved.Add(rect);
                        row = pieces[p].Row;
                    }
                }
            }

            var result = new List<ContainerLayoutPosition>(items.Count);

            foreach (ContainerLayoutItem item in unplaced)
            {
                result.Add(
                    section.Unplaced == ContainerLayoutUnplaced.Scatter
                        ? Scatter(item, reserved, bounds, containerSerial)
                        : new ContainerLayoutPosition(item.Serial, item.X, item.Y)
                );
            }

            result.AddRange(arranged);

            return result;
        }

        private static int MatchRule(List<ContainerLayoutRule> rules, ContainerLayoutItem item)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                ContainerLayoutRule rule = rules[i];

                if (rule.Graphic == item.Graphic && (!rule.Hue.HasValue || Entity.NormalizeHue(rule.Hue.Value) == item.Hue))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Start used for the coordinates the section leaves unset: the left / top edge, or the right /
        /// bottom edge when the layout runs Left / Up, so that it has room. <paramref name="groups"/>
        /// must be sorted.
        /// </summary>
        private static Point DefaultStart(
            List<ContainerLayoutItem>[] groups, ContainerLayoutSection section, ContainerLayoutBounds bounds)
        {
            Dir main = section.Direction;
            Dir cross = ResolveWrap(main, section.WrapDirection);
            int width = 0;
            int height = 0;

            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i].Count > 0 && section.Rules[i].Placement != ContainerLayoutPlacement.Absolute)
                {
                    width = groups[i][0].Width;
                    height = groups[i][0].Height;

                    break;
                }
            }

            return new Point(
                main == Dir.Left || cross == Dir.Left ? bounds.Right - width : bounds.Left,
                main == Dir.Up || cross == Dir.Up ? bounds.Bottom - height : bounds.Top
            );
        }

        private static List<Piece> PlaceGroup(
            List<ContainerLayoutItem> group,
            ContainerLayoutRule rule,
            ContainerLayoutSection section,
            ContainerLayoutBounds bounds,
            Chain chain)
        {
            GroupStyle style = Style(section, rule);
            Dir main = section.Direction;
            Dir cross = ResolveWrap(main, section.WrapDirection);
            int width = group[0].Width;
            int height = group[0].Height;
            bool opens = chain.Previous == null;

            if (opens)
            {
                chain.First = new Rectangle(chain.Origin.X, chain.Origin.Y, width, height);
            }

            int originPos = Pos(chain.First, main);
            int lineEnd = section.LineLength > 0 ? Trail(chain.First, main) + section.LineLength : Edge(bounds, main);

            List<Piece> From(Rectangle first) => LayOut(group, first, style, rule, section, bounds, originPos, lineEnd);

            Rectangle NewLine()
            {
                int furthest = int.MinValue;

                foreach (Rectangle other in chain.All)
                {
                    furthest = Math.Max(furthest, Lead(other, cross));
                }

                var start = new Rectangle(0, 0, width, height);
                SetPos(ref start, main, originPos);
                SetTrail(ref start, cross, furthest + style.Gap);

                return start;
            }

            if (opens)
            {
                return From(chain.First);
            }

            if (rule.Placement == ContainerLayoutPlacement.NewLine)
            {
                return From(NewLine());
            }

            var beside = new Rectangle(0, 0, width, height);

            if (section.Mode == ContainerLayoutMode.Flow)
            {
                Rectangle last = chain.Previous[chain.Previous.Count - 1].Rect;
                SetTrail(ref beside, main, Lead(last, main) + style.Gap);
                SetPos(ref beside, cross, Pos(last, cross));

                if (Lead(beside, main) > lineEnd)
                {
                    SetPos(ref beside, main, originPos + style.WrapIndent);
                    SetPos(ref beside, cross, Pos(last, cross) + style.WrapShift);
                }

                return From(beside);
            }

            Rectangle box = chain.Previous[0].Rect;

            foreach (Piece piece in chain.Previous)
            {
                box = Rectangle.Union(box, piece.Rect);
            }

            SetTrail(ref beside, main, Lead(box, main) + style.Gap);
            SetTrail(ref beside, cross, Trail(box, cross));

            List<Piece> block = From(beside);

            return block.Exists(p => Lead(p.Rect, main) > lineEnd) ? From(NewLine()) : block;
        }

        private static List<Piece> LayOut(
            List<ContainerLayoutItem> group,
            Rectangle first,
            GroupStyle style,
            ContainerLayoutRule rule,
            ContainerLayoutSection section,
            ContainerLayoutBounds bounds,
            int originPos,
            int lineEnd)
        {
            Dir direction = style.Direction;
            Dir wrap = style.Wrap;
            var pieces = new List<Piece>(group.Count) { new Piece(first, 0) };

            int along = Pos(first, direction);
            int across = Pos(first, wrap);
            int rowStart = along;
            int limit;

            if (rule.MaxGroupLength > 0)
            {
                limit = Trail(first, direction) + rule.MaxGroupLength;
            }
            else if (section.Mode == ContainerLayoutMode.Blocks)
            {
                limit = section.LineLength > 0 ? Trail(first, direction) + section.LineLength : Edge(bounds, direction);
            }
            else if (direction == section.Direction)
            {
                limit = lineEnd;
                rowStart = originPos;
            }
            else
            {
                limit = Edge(bounds, direction);
            }

            int row = 0;

            for (int i = 1; i < group.Count; i++)
            {
                if (style.Overflow == ContainerLayoutOverflow.Pile)
                {
                    int index = rule.PileLimit > 0 ? Math.Min(i, rule.PileLimit - 1) : i;
                    pieces.Add(new Piece(RectAt(group[i], direction, Pos(first, direction) + index * style.Step, wrap, across), 0));

                    continue;
                }

                along += style.Step;
                Rectangle rect = RectAt(group[i], direction, along, wrap, across);

                if (Lead(rect, direction) > limit)
                {
                    row++;
                    across += style.WrapShift;
                    along = rowStart + style.WrapIndent;
                    rect = RectAt(group[i], direction, along, wrap, across);
                }

                pieces.Add(new Piece(rect, row));
            }

            return pieces;
        }

        private static GroupStyle Style(ContainerLayoutSection section, ContainerLayoutRule rule)
        {
            Dir direction = rule.Direction ?? section.Direction;

            return new GroupStyle(
                direction,
                ResolveWrap(direction, rule.WrapDirection ?? section.WrapDirection),
                rule.Overflow ?? section.Overflow,
                Math.Max(0, rule.Step ?? section.Step),
                Math.Max(0, rule.WrapShift ?? section.WrapShift),
                rule.WrapIndent ?? section.WrapIndent,
                rule.GroupGap ?? section.GroupGap
            );
        }

        private static bool Horizontal(Dir d) => d == Dir.Right || d == Dir.Left;

        /// <summary>A wrap direction parallel to the direction falls back to Down or Right.</summary>
        private static Dir ResolveWrap(Dir direction, Dir wrap)
        {
            if (Horizontal(direction) != Horizontal(wrap))
            {
                return wrap;
            }

            return Horizontal(direction) ? Dir.Down : Dir.Right;
        }

        private static int Pos(Rectangle r, Dir d) => d switch
        {
            Dir.Right => r.X,
            Dir.Left => -r.X,
            Dir.Down => r.Y,
            _ => -r.Y,
        };

        private static int Trail(Rectangle r, Dir d) => d switch
        {
            Dir.Right => r.X,
            Dir.Left => -(r.X + r.Width),
            Dir.Down => r.Y,
            _ => -(r.Y + r.Height),
        };

        private static int Lead(Rectangle r, Dir d) => Trail(r, d) + (Horizontal(d) ? r.Width : r.Height);

        private static int Edge(ContainerLayoutBounds b, Dir d) => d switch
        {
            Dir.Right => b.Right,
            Dir.Left => -b.Left,
            Dir.Down => b.Bottom,
            _ => -b.Top,
        };

        private static void SetPos(ref Rectangle r, Dir d, int value)
        {
            switch (d)
            {
                case Dir.Right: r.X = value; break;
                case Dir.Left: r.X = -value; break;
                case Dir.Down: r.Y = value; break;
                default: r.Y = -value; break;
            }
        }

        private static void SetTrail(ref Rectangle r, Dir d, int value)
        {
            switch (d)
            {
                case Dir.Right: r.X = value; break;
                case Dir.Left: r.X = -value - r.Width; break;
                case Dir.Down: r.Y = value; break;
                default: r.Y = -value - r.Height; break;
            }
        }

        private static Rectangle RectAt(ContainerLayoutItem item, Dir direction, int along, Dir wrap, int across)
        {
            var rect = new Rectangle(0, 0, item.Width, item.Height);
            SetPos(ref rect, direction, along);
            SetPos(ref rect, wrap, across);

            return rect;
        }

        private static Rectangle Clamp(Rectangle r, ContainerLayoutBounds b)
        {
            r.X = Math.Max(b.Left, Math.Min(r.X, b.Right - r.Width));
            r.Y = Math.Max(b.Top, Math.Min(r.Y, b.Bottom - r.Height));

            return r;
        }

        /// <summary>
        /// Keeps the server position unless it covers an arranged row; then picks a spot seeded by the
        /// two serials, so it stays put between redraws.
        /// </summary>
        private static ContainerLayoutPosition Scatter(
            ContainerLayoutItem item, List<Rectangle> reserved, ContainerLayoutBounds bounds, uint containerSerial)
        {
            var kept = new ContainerLayoutPosition(item.Serial, item.X, item.Y);

            if (!Covers(reserved, new Rectangle(item.X, item.Y, item.Width, item.Height)))
            {
                return kept;
            }

            int spanX = bounds.Right - item.Width - bounds.Left + 1;
            int spanY = bounds.Bottom - item.Height - bounds.Top + 1;

            if (spanX <= 0 || spanY <= 0)
            {
                return kept;
            }

            uint seed = Mix(item.Serial ^ Mix(containerSerial));

            for (uint attempt = 0; attempt < ScatterAttempts; attempt++)
            {
                int x = bounds.Left + (int)(Mix(unchecked(seed + attempt * 2)) % (uint)spanX);
                int y = bounds.Top + (int)(Mix(unchecked(seed + attempt * 2 + 1)) % (uint)spanY);

                if (!Covers(reserved, new Rectangle(x, y, item.Width, item.Height)))
                {
                    return new ContainerLayoutPosition(item.Serial, x, y);
                }
            }

            return kept;
        }

        private static bool Covers(List<Rectangle> reserved, Rectangle rect)
        {
            foreach (Rectangle other in reserved)
            {
                if (other.Intersects(rect))
                {
                    return true;
                }
            }

            return false;
        }

        private static uint Mix(uint v)
        {
            unchecked
            {
                v ^= v >> 16;
                v *= 0x7feb352d;
                v ^= v >> 15;
                v *= 0x846ca68b;
                v ^= v >> 16;

                return v;
            }
        }
    }
}
