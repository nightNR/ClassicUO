// SPDX-License-Identifier: BSD-2-Clause
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.PluginAbi;
using Microsoft.Xna.Framework;
using Xunit;

namespace ClassicUO.UnitTests.Game.Managers
{
    public class PluginContainerLayoutEngineTests
    {
        private const ushort A = 0x0F7A, B = 0x0F7B, C = 0x0F7C, Other = 0x0EED;
        private const uint Container = 0x40000001;

        private static readonly ContainerLayoutBounds Wide = new(0, 0, 200, 200);

        private static ContainerLayoutItem Item(uint serial, ushort graphic = A, ushort hue = 0, int x = 0, int y = 0, int w = 20, int h = 20)
            => new(serial, graphic, hue, x, y, w, h);

        private static ContainerLayoutRule Rule(ushort graphic = A) => new() { Graphic = graphic };

        private static ContainerLayoutSection Section(params ContainerLayoutRule[] rules)
        {
            var section = new ContainerLayoutSection { Step = 10, WrapShift = 20, GroupGap = 5 };
            section.Rules.AddRange(rules);

            return section;
        }

        private static List<ContainerLayoutPosition> Arrange(ContainerLayoutSection section, ContainerLayoutBounds bounds, params ContainerLayoutItem[] items)
            => PluginContainerLayoutEngine.Arrange(items, section, bounds, Container);

        private static (int, int)[] Run(ContainerLayoutSection section, ContainerLayoutBounds bounds, params ContainerLayoutItem[] items)
            => Arrange(section, bounds, items).Select(p => (p.X, p.Y)).ToArray();

        private static (int, int)[] At(params (int, int)[] expected) => expected;

        [Fact]
        public void Pieces_step_from_the_default_container_edge()
        {
            var bounds = new ContainerLayoutBounds(44, 65, 186, 159);

            Assert.Equal(At((44, 65), (54, 65), (64, 65)), Run(Section(Rule()), bounds, Item(1), Item(2), Item(3)));
        }

        [Fact]
        public void Pieces_are_ordered_by_serial()
        {
            var result = Arrange(Section(Rule()), Wide, Item(3), Item(1), Item(2));

            Assert.Equal(new uint[] { 1, 2, 3 }, result.Select(p => p.Serial));
        }

        [Fact]
        public void A_row_wraps_at_the_container_edge()
        {
            var section = Section(Rule());
            section.Step = 20;
            section.WrapShift = 25;

            Assert.Equal(At((0, 0), (20, 0), (0, 25), (20, 25)),
                Run(section, new ContainerLayoutBounds(0, 0, 50, 100), Item(1), Item(2), Item(3), Item(4)));
        }

        [Fact]
        public void Wrapped_rows_are_indented()
        {
            var section = Section(Rule());
            section.Step = 20;
            section.WrapShift = 25;
            section.WrapIndent = 5;

            Assert.Equal(At((0, 0), (20, 0), (5, 25), (25, 25)),
                Run(section, new ContainerLayoutBounds(0, 0, 50, 100), Item(1), Item(2), Item(3), Item(4)));
        }

        [Fact]
        public void Flow_next_group_sits_beside_the_last_piece()
        {
            Assert.Equal(At((0, 0), (10, 0), (35, 0)),
                Run(Section(Rule(A), Rule(B)), Wide, Item(1), Item(2), Item(3, B)));
        }

        [Fact]
        public void Flow_group_whose_first_piece_does_not_fit_moves_down()
        {
            Assert.Equal(At((0, 0), (10, 0), (0, 20), (10, 20)),
                Run(Section(Rule(A), Rule(B)), new ContainerLayoutBounds(0, 0, 50, 100), Item(1), Item(2), Item(3, B), Item(4, B)));
        }

        [Fact]
        public void Flow_group_wraps_back_to_the_chain_origin()
        {
            var section = Section(Rule(A), Rule(B));
            section.Step = 20;

            Assert.Equal(At((0, 0), (25, 0), (0, 20), (20, 20)),
                Run(section, new ContainerLayoutBounds(0, 0, 60, 100), Item(1), Item(2, B), Item(3, B), Item(4, B)));
        }

        [Fact]
        public void Flow_line_length_limits_the_line()
        {
            var section = Section(Rule());
            section.Step = 20;
            section.LineLength = 30;

            Assert.Equal(At((0, 0), (0, 20), (0, 40)), Run(section, Wide, Item(1), Item(2), Item(3)));
        }

        [Fact]
        public void Blocks_next_block_sits_beside_the_bounding_box()
        {
            var first = Rule(A);
            first.MaxGroupLength = 40;
            var section = Section(first, Rule(B));
            section.Mode = ContainerLayoutMode.Blocks;
            section.Step = 20;

            Assert.Equal(At((0, 0), (20, 0), (0, 20), (45, 0)),
                Run(section, Wide, Item(1), Item(2), Item(3), Item(4, B)));
        }

        [Fact]
        public void Blocks_block_that_does_not_fit_starts_a_new_line()
        {
            var section = Section(Rule(A), Rule(B));
            section.Mode = ContainerLayoutMode.Blocks;
            section.Step = 20;
            section.LineLength = 40;

            Assert.Equal(At((0, 0), (20, 0), (0, 20), (0, 45)),
                Run(section, Wide, Item(1), Item(2), Item(3), Item(4, B)));
        }

        [Fact]
        public void Blocks_wrap_back_to_the_block_start()
        {
            var section = Section(Rule(A), Rule(B));
            section.Mode = ContainerLayoutMode.Blocks;
            section.Step = 20;

            Assert.Equal(At((0, 0), (25, 0), (45, 0), (25, 20)),
                Run(section, new ContainerLayoutBounds(0, 0, 70, 100), Item(1), Item(2, B), Item(3, B), Item(4, B)));
        }

        [Fact]
        public void New_line_rule_starts_below_everything_placed()
        {
            var second = Rule(B);
            second.Placement = ContainerLayoutPlacement.NewLine;
            second.GroupGap = 7;

            Assert.Equal(At((0, 0), (10, 0), (0, 27)),
                Run(Section(Rule(A), second), Wide, Item(1), Item(2), Item(3, B)));
        }

        [Fact]
        public void Absolute_rule_starts_a_new_chain()
        {
            var second = Rule(B);
            second.Placement = ContainerLayoutPlacement.Absolute;
            second.X = 100;
            second.Y = 50;

            Assert.Equal(At((0, 0), (100, 50), (125, 50)),
                Run(Section(Rule(A), second, Rule(C)), Wide, Item(1), Item(2, B), Item(3, C)));
        }

        [Fact]
        public void Empty_absolute_rule_still_moves_the_chain()
        {
            var second = Rule(B);
            second.Placement = ContainerLayoutPlacement.Absolute;
            second.X = 100;
            second.Y = 50;

            Assert.Equal(At((0, 0), (100, 50)), Run(Section(Rule(A), second, Rule(C)), Wide, Item(1), Item(2, C)));
        }

        [Fact]
        public void Empty_group_takes_no_space()
        {
            Assert.Equal(At((0, 0), (25, 0)), Run(Section(Rule(A), Rule(B), Rule(C)), Wide, Item(1), Item(2, C)));
        }

        [Fact]
        public void Left_direction_mirrors_the_row()
        {
            var section = Section(Rule());
            section.Direction = ContainerLayoutDirection.Left;
            section.Step = 20;
            section.StartX = 80;
            section.StartY = 0;

            Assert.Equal(At((80, 0), (60, 0), (40, 0), (20, 0), (0, 0), (80, 20)),
                Run(section, new ContainerLayoutBounds(0, 0, 100, 100), Item(1), Item(2), Item(3), Item(4), Item(5), Item(6)));
        }

        [Fact]
        public void Left_line_length_is_measured_from_the_first_piece()
        {
            var section = Section(Rule());
            section.Direction = ContainerLayoutDirection.Left;
            section.Step = 20;
            section.StartX = 80;
            section.StartY = 0;
            section.LineLength = 40;

            Assert.Equal(At((80, 0), (60, 0), (80, 20)),
                Run(section, new ContainerLayoutBounds(0, 0, 100, 100), Item(1), Item(2), Item(3)));
        }

        [Fact]
        public void Up_direction_wraps_to_the_right()
        {
            var section = Section(Rule());
            section.Direction = ContainerLayoutDirection.Up;
            section.WrapDirection = ContainerLayoutDirection.Right;
            section.Step = 20;
            section.StartY = 40;

            Assert.Equal(At((0, 40), (0, 20), (0, 0), (20, 40)),
                Run(section, new ContainerLayoutBounds(0, 0, 100, 100), Item(1), Item(2), Item(3), Item(4)));
        }

        [Fact]
        public void Parallel_wrap_direction_falls_back()
        {
            var section = Section(Rule());
            section.WrapDirection = ContainerLayoutDirection.Left;
            section.Step = 20;

            Assert.Equal(At((0, 0), (0, 20)), Run(section, new ContainerLayoutBounds(0, 0, 30, 100), Item(1), Item(2)));
        }

        private static readonly ContainerLayoutBounds Backpack = new(44, 65, 186, 159);

        private static ContainerLayoutItem Flat(uint serial, ushort graphic = A) => Item(serial, graphic, w: 30, h: 15);

        [Fact]
        public void Unset_start_with_left_direction_begins_at_the_right_edge()
        {
            var section = Section(Rule());
            section.Direction = ContainerLayoutDirection.Left;
            section.Step = 20;
            section.WrapShift = 25;

            Assert.Equal(At((156, 65), (136, 65), (116, 65), (96, 65), (76, 65), (56, 65), (156, 90), (136, 90)),
                Run(section, Backpack, Flat(1), Flat(2), Flat(3), Flat(4), Flat(5), Flat(6), Flat(7), Flat(8)));
        }

        [Fact]
        public void Unset_start_with_up_direction_begins_at_the_bottom_edge()
        {
            var section = Section(Rule());
            section.Direction = ContainerLayoutDirection.Up;
            section.Step = 20;
            section.WrapShift = 35;

            Assert.Equal(At((44, 144), (44, 124), (44, 104), (44, 84), (79, 144), (79, 124)),
                Run(section, Backpack, Flat(1), Flat(2), Flat(3), Flat(4), Flat(5), Flat(6)));
        }

        [Fact]
        public void Unset_start_with_up_wrap_stacks_rows_from_the_bottom_edge()
        {
            var section = Section(Rule());
            section.WrapDirection = ContainerLayoutDirection.Up;
            section.Step = 40;

            Assert.Equal(At((44, 144), (84, 144), (124, 144), (44, 124), (84, 124)),
                Run(section, Backpack, Flat(1), Flat(2), Flat(3), Flat(4), Flat(5)));
        }

        [Fact]
        public void Unset_start_with_left_wrap_stacks_columns_from_the_right_edge()
        {
            var section = Section(Rule());
            section.Direction = ContainerLayoutDirection.Down;
            section.WrapDirection = ContainerLayoutDirection.Left;
            section.Step = 40;
            section.WrapShift = 35;

            Assert.Equal(At((156, 65), (156, 105), (121, 65), (121, 105)),
                Run(section, Backpack, Flat(1), Flat(2), Flat(3), Flat(4)));
        }

        [Fact]
        public void Unset_start_with_left_direction_places_blocks_leftwards()
        {
            var first = Rule(A);
            first.MaxGroupLength = 40;
            var section = Section(first, Rule(B));
            section.Mode = ContainerLayoutMode.Blocks;
            section.Direction = ContainerLayoutDirection.Left;
            section.Step = 20;

            Assert.Equal(At((166, 65), (146, 65), (166, 85), (121, 65), (101, 65)),
                Run(section, Backpack, Item(1), Item(2), Item(3), Item(4, B), Item(5, B)));
        }

        [Fact]
        public void Unset_start_is_decided_per_axis()
        {
            var section = Section(Rule());
            section.Direction = ContainerLayoutDirection.Left;
            section.WrapDirection = ContainerLayoutDirection.Up;
            section.Step = 20;
            section.StartX = 100;

            Assert.Equal(At((100, 144), (80, 144)), Run(section, Backpack, Flat(1), Flat(2)));

            section.StartX = null;
            section.StartY = 80;

            Assert.Equal(At((156, 80), (136, 80)), Run(section, Backpack, Flat(1), Flat(2)));
        }

        [Fact]
        public void Unset_start_is_sized_by_the_first_piece_of_the_first_matching_rule()
        {
            var section = Section(Rule(A), Rule(B));
            section.Direction = ContainerLayoutDirection.Left;
            section.WrapDirection = ContainerLayoutDirection.Up;
            section.Step = 20;

            Assert.Equal(At((156, 144), (136, 144)),
                Run(section, Backpack, Item(2, B, w: 10, h: 10), Flat(1, B)));
        }

        [Fact]
        public void Unset_start_ignores_rule_direction_overrides()
        {
            var rule = Rule();
            rule.Direction = ContainerLayoutDirection.Right;
            var section = Section(rule);
            section.Direction = ContainerLayoutDirection.Left;
            section.Step = 20;
            section.WrapShift = 25;

            Assert.Equal(At((156, 65), (156, 90)), Run(section, Backpack, Flat(1), Flat(2)));
        }

        [Fact]
        public void Pile_stops_at_the_limit()
        {
            var rule = Rule();
            rule.Overflow = ContainerLayoutOverflow.Pile;
            rule.PileLimit = 3;

            Assert.Equal(At((0, 0), (10, 0), (20, 0), (20, 0), (20, 0)),
                Run(Section(rule), Wide, Item(1), Item(2), Item(3), Item(4), Item(5)));
        }

        [Fact]
        public void Rule_overrides_direction_and_step()
        {
            var rule = Rule();
            rule.Direction = ContainerLayoutDirection.Down;
            rule.Step = 5;

            Assert.Equal(At((0, 0), (0, 5), (0, 10)), Run(Section(rule), Wide, Item(1), Item(2), Item(3)));
        }

        [Fact]
        public void The_chain_advances_in_the_section_direction()
        {
            var first = Rule(A);
            first.Direction = ContainerLayoutDirection.Down;

            Assert.Equal(At((0, 0), (0, 10), (25, 10)),
                Run(Section(first, Rule(B)), Wide, Item(1), Item(2), Item(3, B)));
        }

        [Fact]
        public void Max_group_length_wraps_from_the_group_start()
        {
            var second = Rule(B);
            second.MaxGroupLength = 40;
            var section = Section(Rule(A), second);
            section.Step = 20;

            Assert.Equal(At((0, 0), (25, 0), (45, 0), (25, 20)),
                Run(section, Wide, Item(1), Item(2, B), Item(3, B), Item(4, B)));
        }

        [Fact]
        public void Positions_are_clamped_to_the_container()
        {
            var section = Section(Rule());
            section.StartX = -30;
            section.StartY = -10;

            Assert.Equal(At((0, 0)), Run(section, new ContainerLayoutBounds(0, 0, 100, 100), Item(1)));

            section.AllowOutside = true;

            Assert.Equal(At((-30, -10)), Run(section, new ContainerLayoutBounds(0, 0, 100, 100), Item(1)));
        }

        [Fact]
        public void Clamping_does_not_move_later_groups()
        {
            var section = Section(Rule(A), Rule(B));
            section.StartX = -30;

            Assert.Equal(At((0, 0), (0, 0)), Run(section, new ContainerLayoutBounds(0, 0, 100, 100), Item(1), Item(2, B)));
        }

        [Fact]
        public void Item_bigger_than_the_container_sits_at_its_left_top()
        {
            Assert.Equal(At((10, 10)), Run(Section(Rule()), new ContainerLayoutBounds(10, 10, 100, 100), Item(1, w: 300, h: 300)));
        }

        [Fact]
        public void First_matching_rule_wins_and_hue_zero_is_a_colour()
        {
            var plain = new ContainerLayoutRule { Graphic = A, Hue = 0, Placement = ContainerLayoutPlacement.Absolute, X = 10, Y = 10 };
            var any = new ContainerLayoutRule { Graphic = A, Placement = ContainerLayoutPlacement.Absolute, X = 50, Y = 50 };

            var result = Arrange(Section(plain, any), Wide, Item(1, hue: 5), Item(2, hue: 0));

            Assert.Equal(new[] { new ContainerLayoutPosition(2, 10, 10), new ContainerLayoutPosition(1, 50, 50) }, result);
        }

        [Fact]
        public void Rule_hue_is_normalised_like_an_item_hue()
        {
            var rule = new ContainerLayoutRule { Graphic = A, Hue = 0x1000, Placement = ContainerLayoutPlacement.Absolute, X = 10, Y = 10 };

            Assert.Equal(At((10, 10)), Run(Section(rule), Wide, Item(1, hue: 1)));
        }

        [Theory]
        [InlineData(0x0000, 0x0000)]
        [InlineData(0x0035, 0x0035)]
        [InlineData(0x0BB7, 0x0BB7)]
        [InlineData(0x0BB8, 0x0001)]
        [InlineData(0x8000, 0x8000)]
        [InlineData(0x8005, 0x8005)]
        [InlineData(0x4BB8, 0x4001)]
        public void Normalize_hue(int hue, int expected)
        {
            Assert.Equal((ushort)expected, Entity.NormalizeHue((ushort)hue));
        }

        [Fact]
        public void Unplaced_items_keep_the_server_position_and_are_drawn_first()
        {
            var result = Arrange(Section(Rule()), Wide, Item(1), Item(2, Other, x: 150, y: -5));

            Assert.Equal(new[] { new ContainerLayoutPosition(2, 150, -5), new ContainerLayoutPosition(1, 0, 0) }, result);
        }

        [Fact]
        public void Scatter_leaves_items_that_cover_no_row()
        {
            var section = Section(Rule());
            section.Step = 20;
            section.Unplaced = ContainerLayoutUnplaced.Scatter;

            // Rows are (0,0,40,20) and (0,20,20,20); (25,25) lies inside their bounding box but on neither.
            var result = Arrange(section, new ContainerLayoutBounds(0, 0, 50, 100),
                Item(1), Item(2), Item(3), Item(4, Other, x: 25, y: 25, w: 10, h: 10));

            Assert.Equal(new ContainerLayoutPosition(4, 25, 25), result[0]);
        }

        [Fact]
        public void Scatter_moves_covering_items_deterministically_inside_the_container()
        {
            var section = Section(Rule());
            section.Unplaced = ContainerLayoutUnplaced.Scatter;
            var bounds = new ContainerLayoutBounds(0, 0, 100, 100);
            var items = new[] { Item(1), Item(2, Other, x: 5, y: 5, w: 10, h: 10) };

            ContainerLayoutPosition moved = Arrange(section, bounds, items)[0];

            Assert.Equal(moved, Arrange(section, bounds, items)[0]);
            Assert.InRange(moved.X, 0, 90);
            Assert.InRange(moved.Y, 0, 90);
            Assert.False(new Rectangle(moved.X, moved.Y, 10, 10).Intersects(new Rectangle(0, 0, 20, 20)));
        }

        [Fact]
        public void Scatter_without_room_keeps_the_server_position()
        {
            var section = Section(Rule());
            section.Unplaced = ContainerLayoutUnplaced.Scatter;

            var result = Arrange(section, new ContainerLayoutBounds(0, 0, 20, 20), Item(1), Item(2, Other, x: 5, y: 5, w: 10, h: 10));

            Assert.Equal(new ContainerLayoutPosition(2, 5, 5), result[0]);
        }

        [Theory]
        [InlineData(22, 33, false, 1.1f, 20, 30)]
        [InlineData(13, 13, false, 1.3f, 10, 10)]
        [InlineData(22, 33, true, 1.5f, 22, 33)]
        [InlineData(0, 0, false, 2f, 44, 44)]
        public void Item_size_is_in_container_units(int artWidth, int artHeight, bool scaleItems, float scale, int width, int height)
        {
            Assert.Equal((width, height), PluginContainerLayoutEngine.ItemSize(artWidth, artHeight, scaleItems, scale));
        }
    }
}
